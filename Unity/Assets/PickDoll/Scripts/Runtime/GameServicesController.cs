using System;
using System.Collections.Generic;
using UnityEngine;

namespace PickDoll
{
    [DefaultExecutionOrder(275)]
    public sealed class GameServicesController : MonoBehaviour
    {
        const double SavedGamesRequestTimeout = 30;
        public static bool DiagnosticsPathIsIsolated => !WeekSeventeenCheckIsolation.Requested ||
            WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath);
        public GameServicesConfiguration configuration;
        public GameServicesSession Session { get; private set; }
        public bool NeedsAccountChoice => !string.IsNullOrEmpty(pendingAccountKey);
        public bool IsAccountCollectionActive => Session != null && Session.IsAuthenticated &&
            receiver?.Store != null && receiver.Store.ActiveOwner == Session.AccountKey;
        public bool CanManuallySync => CanRequestManualSync(IsAccountCollectionActive, NeedsAccountChoice,
            Application.internetReachability != NetworkReachability.NotReachable, SavedGamesNeedsReview,
            syncQueued, syncBusy, syncBlockedUntilRestart);
        public bool SavedGamesSyncPending => syncQueued || syncBusy;
        public bool SavedGamesNeedsReview => Session != null && Session.IsAuthenticated && reviewRequiredOwners.Contains(Session.AccountKey);
        public bool CanAcknowledgeSavedGamesReview => !syncBlockedUntilRestart && !SavedGamesSyncPending &&
            SavedGamesNeedsReview && reviewAcknowledgementAvailableOwners.Contains(Session.AccountKey);
        public string SavedGamesMessage { get; private set; } = "Guest collection stays on this device.";
        public string CollectionBackupWarning => receiver?.Store?.BackupWarning;
        public int GetGuestTotal() => receiver != null && receiver.Store != null ? receiver.Store.GuestTotal : 0;
        public int GetPendingAccountTotal() => receiver != null && receiver.Store != null ? receiver.Store.CountForOwner(pendingAccountKey) : 0;
        public string GetPendingMergePreview() => receiver != null && receiver.Store != null && receiver.Store.TryPreviewGuestMerge(pendingAccountKey, out var total) ? total.ToString() : "conflict";
        PrizeReceiver receiver;
        ISavedGamesBackend savedGames;
        string pendingAccountKey = "";
        bool syncQueued, syncBusy, retryOnReconnect, lastOnline;
        bool manualSyncQueued;
        static bool syncBlockedUntilRestart;
        bool probeStarted, probeInFlight;
        readonly HashSet<string> reviewRequiredOwners = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> reviewAcknowledgementAvailableOwners = new HashSet<string>(StringComparer.Ordinal);
        double syncAt, syncDeadline, probeDeadline;
        int syncGeneration, probeGeneration;
        int guestCountAtConnection, accountCountAtConnection;
        bool guestConnectedToAccount;
        string lastStoreError = "";
        bool appPaused, focused = true, initiallyAttempted;
        GameServicesState lastState;

        public static bool CanReviewCloudConflict(CollectionStore store, bool authenticated, string sessionOwner) =>
            authenticated && !string.IsNullOrEmpty(sessionOwner) && store != null && store.ActiveOwner == sessionOwner && store.HasUnreviewedCloudConflict(sessionOwner);

        public static bool IsCurrentSavedGamesResponse(int responseGeneration, int currentGeneration, bool authenticated,
            string sessionOwner, string activeOwner, string requestOwner) =>
            responseGeneration == currentGeneration && authenticated && !string.IsNullOrEmpty(requestOwner) && sessionOwner == requestOwner && activeOwner == requestOwner;

        public static bool CanRequestManualSync(bool matchingOwner, bool choicePending, bool online,
            bool reviewRequired, bool queued, bool busy, bool blocked) =>
            matchingOwner && !choicePending && online && !reviewRequired && !queued && !busy && !blocked;

        void Start()
        {
            if (WeekSeventeenCheckIsolation.ManualPlayRequested || WeekSeventeenCheckIsolation.SuppressSceneStartup) return;
            receiver = GetComponent<ClawCycle>().receiver;
            receiver.Initialize();
            RefreshStoreError();
            if (!configuration) configuration = Resources.Load<GameServicesConfiguration>("GameServicesConfiguration");
            var backend = new GooglePlayGamesBackend(configuration);
            savedGames = backend;
            Session = new GameServicesSession(backend,
                configuration ? configuration.Catalog : new AchievementCatalog("", "", ""),
                () => receiver.Count, () => Time.realtimeSinceStartupAsDouble,
                () => Application.internetReachability != NetworkReachability.NotReachable);
            receiver.Acquired += Acquired;
            focused = Application.isFocused;
            UpdatePause();
        }
        void Update()
        {
            if (Session == null) return;
            bool probeRequested = WeekEighteenSavedGamesProbe.Requested;
            string probeOperation = "", probeSlot = "", probeNonce = "";
            bool validProbe = probeRequested && WeekEighteenSavedGamesProbe.TryGetRequest(out probeOperation, out probeSlot, out probeNonce);
            if (probeRequested && !validProbe)
            {
                if (!probeStarted) { probeStarted = true; WeekEighteenSavedGamesProbe.WriteRejectedReport(); }
                return;
            }
            if (!appPaused && focused && !initiallyAttempted)
            { initiallyAttempted = true; Session.SignIn(false); }
            TickAccountSession();
            RefreshStoreError();
            if (!probeRequested) PrepareAccount();
            bool online = Session.IsAuthenticated && Application.internetReachability != NetworkReachability.NotReachable;
            if (!lastOnline && online && retryOnReconnect && !NeedsAccountChoice) QueueSavedGamesSync(0);
            lastOnline = online;
            if (probeRequested)
            {
                if (probeInFlight && Time.realtimeSinceStartupAsDouble >= probeDeadline)
                {
                    probeInFlight = false; probeGeneration++;
                    WeekEighteenSavedGamesProbe.WriteReport(probeOperation, probeSlot,
                        new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Probe request timed out." });
                }
                if (!probeStarted && Session.IsAuthenticated)
                {
                    probeStarted = true;
                    if (savedGames == null) WeekEighteenSavedGamesProbe.WriteReport(probeOperation, probeSlot, null);
                    else
                    {
                        int activeProbeGeneration = ++probeGeneration;
                        probeInFlight = true; probeDeadline = Time.realtimeSinceStartupAsDouble + SavedGamesRequestTimeout;
                        savedGames.RunSyntheticProbe(probeOperation, probeSlot, probeNonce, result =>
                        {
                            if (probeGeneration != activeProbeGeneration) return;
                            probeInFlight = false;
                            WeekEighteenSavedGamesProbe.WriteReport(probeOperation, probeSlot, result);
                            SavedGamesMessage = result != null && result.Status == SavedGamesSyncStatus.Success
                                ? "Synthetic probe completed. Server durability is unconfirmed."
                                : "Synthetic probe failed. No user collection was touched.";
                        });
                    }
                }
                else if (!probeStarted && (Session.State == GameServicesState.Failed || Session.State == GameServicesState.Cancelled ||
                    Session.State == GameServicesState.TimedOut || Session.State == GameServicesState.SetupRequired || Session.State == GameServicesState.Unsupported))
                {
                    probeStarted = true;
                    WeekEighteenSavedGamesProbe.WriteReport(probeOperation, probeSlot,
                        new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "Probe authentication was unavailable: " + Session.State });
                }
                return;
            }
            if (syncBusy && Time.realtimeSinceStartupAsDouble >= syncDeadline)
            {
                syncBusy = false; syncQueued = false; syncGeneration++;
                syncBlockedUntilRestart = true;
                retryOnReconnect = false;
                SavedGamesMessage = "Saved Games timed out. Local progress is safe. Restart before trying again.";
                LocalDiagnostics.Write("saved_games", "stage=timeout");
            }
            if (syncQueued && !syncBusy && Time.realtimeSinceStartupAsDouble >= syncAt) StartSavedGamesSync();
            if (lastState != Session.State)
            {
                lastState = Session.State;
                if (!WeekEighteenSavedGamesProbe.Requested)
                    LocalDiagnostics.Write("game_services", "state=" + lastState); // No player ID or credentials.
            }
        }
        void Acquired(PrizeIdentity prize)
        {
            TickAccountSession();
            if (Session != null && Session.IsAuthenticated && receiver.Store != null && receiver.Store.ActiveOwner == Session.AccountKey)
                QueueSavedGamesSync(2);
        }

        void RefreshStoreError()
        {
            string error = receiver != null && receiver.Store != null ? receiver.Store.Error ?? "" : "";
            if (error == lastStoreError) return;
            lastStoreError = error;
            if (!string.IsNullOrEmpty(error)) SavedGamesMessage = "Local collection save error: " + error;
            else if (!string.IsNullOrEmpty(SavedGamesMessage) && SavedGamesMessage.StartsWith("Local collection save error:", StringComparison.Ordinal))
                SavedGamesMessage = "Local collection save recovered. New guest/account progress is saved locally.";
        }

        void TickAccountSession() => Session?.Tick(!WeekEighteenSavedGamesProbe.Requested &&
            !NeedsAccountChoice && IsAccountCollectionActive);

        void PrepareAccount()
        {
            var store = receiver.Store;
            if (store == null) return;
            var accountKey = Session != null && Session.IsAuthenticated ? Session.AccountKey : "";
            if (!store.IsGuestActive && store.ActiveOwner != accountKey)
            {
                store.SetGuestActive();
                if (syncBusy) syncBlockedUntilRestart = true;
                syncQueued = syncBusy = retryOnReconnect = false;
                syncGeneration++;
                SavedGamesMessage = "Guest play is active. Previously connected account records remain separate.";
            }
            if (accountKey.Length == 0) { pendingAccountKey = ""; return; }
            if (store.ActiveOwner == accountKey || pendingAccountKey == accountKey) return;
            pendingAccountKey = "";
            if (store.TryRestoreAccountChoice(accountKey, out bool connectedGuest))
            {
                guestCountAtConnection = store.GuestTotal;
                accountCountAtConnection = store.Total;
                guestConnectedToAccount = connectedGuest;
                FinishAccountSelection("Account collection restored. " + store.Total + " local receipts.");
            }
            else if (store.GuestTotal > 0)
            {
                pendingAccountKey = accountKey;
                SavedGamesMessage = "Choose one option below.";
            }
            else
            {
                if (store.SetActiveOwner(accountKey))
                {
                    guestCountAtConnection = 0;
                    accountCountAtConnection = store.Total;
                    guestConnectedToAccount = false;
                    FinishAccountSelection("Account collection opened. " + store.Total + " local receipts.");
                }
            }
        }

        public bool ChooseAccount(bool connectGuest)
        {
            if (Session == null || !Session.IsAuthenticated || pendingAccountKey.Length == 0 || pendingAccountKey != Session.AccountKey || receiver.Store == null) return false;
            guestCountAtConnection = receiver.Store.GuestTotal;
            accountCountAtConnection = receiver.Store.CountForOwner(pendingAccountKey);
            if (!receiver.Store.ConfirmAccountChoice(pendingAccountKey, connectGuest, out int added))
            {
                SavedGamesMessage = "Account choice could not be saved safely. Both local records are unchanged.";
                return false;
            }
            guestConnectedToAccount = connectGuest;
            FinishAccountSelection(connectGuest
                ? "Guest collection connected. " + added + " new receipts added; matching IDs counted once."
                : "Account collection selected. Guest collection remains separate on this device.");
            return true;
        }

        void FinishAccountSelection(string localStatus)
        {
            pendingAccountKey = "";
            SavedGamesMessage = localStatus + " Cloud sync pending.";
            bool reviewRequired = MarkCloudReviewRequired(Session.AccountKey);
            if (!reviewRequired) QueueSavedGamesSync(0);
        }

        bool MarkCloudReviewRequired(string owner)
        {
            if (reviewRequiredOwners.Contains(owner)) return true;
            bool needsReview = receiver != null && receiver.Store != null && receiver.Store.HasUnreviewedCloudConflict(owner);
            if (!needsReview) return false;
            reviewRequiredOwners.Add(owner);
            bool canAcknowledge = receiver.Store.CanAcknowledgeCloudConflictReview(owner);
            if (canAcknowledge) reviewAcknowledgementAvailableOwners.Add(owner);
            else reviewAcknowledgementAvailableOwners.Remove(owner);
            retryOnReconnect = false;
            SavedGamesMessage = canAcknowledge
                ? "A saved conflict needs review. Your local collection and recovery copy are preserved. Review the conflict notice, then choose the review-and-retry action."
                : "A saved conflict could not be safely archived. Your local collection is preserved; automatic retry is paused until support can review it.";
            return true;
        }

        void QueueSavedGamesSync(double delay, bool manual = false)
        {
            if (syncBlockedUntilRestart) return;
            if (Session == null || !Session.IsAuthenticated || NeedsAccountChoice || receiver.Store == null || receiver.Store.ActiveOwner != Session.AccountKey) return;
            if (MarkCloudReviewRequired(Session.AccountKey)) return;
            if (syncQueued) return;
            manualSyncQueued = manual;
            syncQueued = true; syncAt = Time.realtimeSinceStartupAsDouble + Math.Max(0, delay);
        }

        void StartSavedGamesSync()
        {
            if (syncBusy || syncBlockedUntilRestart) return;
            bool manual = manualSyncQueued;
            syncQueued = false;
            manualSyncQueued = false;
            if (!IsAccountCollectionActive || NeedsAccountChoice) return;
            if (manual && Application.internetReachability == NetworkReachability.NotReachable)
            {
                SavedGamesMessage = "Still offline. Local progress is safe. Try again when online.";
                return;
            }
            if (savedGames == null || !savedGames.SavedGamesAvailable || Session == null || !Session.IsAuthenticated)
            { retryOnReconnect = true; SavedGamesMessage = "Saved Games unavailable. Local progress is safe; retry when connected."; return; }
            var owner = Session.AccountKey;
            if (MarkCloudReviewRequired(owner)) return;
            var snapshot = receiver.Store.ExportActiveCloudSnapshot();
            if (string.IsNullOrEmpty(snapshot)) { retryOnReconnect = true; SavedGamesMessage = "Could not prepare the account save. Local progress is safe."; return; }
            int generation = ++syncGeneration;
            syncDeadline = Time.realtimeSinceStartupAsDouble + SavedGamesRequestTimeout;
            syncBusy = true; SavedGamesMessage = "Syncing account collection…";
            savedGames.SynchronizeCollection(snapshot, () => IsActiveSync(generation, owner),
                (original, unmerged) => IsActiveSync(generation, owner)
                    ? receiver.Store.PreserveCloudConflict(owner, original, unmerged) : "",
                result => HandleSavedGamesSyncResult(generation, owner, result, manual));
        }

        bool IsActiveSync(int generation, string owner) => syncBusy && Time.realtimeSinceStartupAsDouble < syncDeadline &&
            Session != null && receiver?.Store != null &&
            IsCurrentSavedGamesResponse(generation, syncGeneration, Session.IsAuthenticated, Session.AccountKey, receiver.Store.ActiveOwner, owner) &&
            Session.IsCurrentPlatformAccount();

        void HandleSavedGamesSyncResult(int generation, string owner, SavedGamesSyncResult result, bool manual)
        {
                if (!IsActiveSync(generation, owner)) return;
                syncBusy = false;
                syncGeneration++;
                if (result == null || result.Status != SavedGamesSyncStatus.Success || string.IsNullOrEmpty(result.SnapshotJson))
                {
                    if (result != null && result.RequiresReview)
                    {
                        reviewRequiredOwners.Add(owner);
                        retryOnReconnect = false;
                        if (result.RecoveryArchivePreserved && receiver.Store.CanAcknowledgeCloudConflictReview(owner))
                        {
                            reviewAcknowledgementAvailableOwners.Add(owner);
                            SavedGamesMessage = "A cloud conflict was saved for review. Your local collection and recovery copy are preserved. Review it, then choose review and retry.";
                        }
                        else
                        {
                            reviewAcknowledgementAvailableOwners.Remove(owner);
                            receiver.Store.BlockCloudOwnerForReview(owner);
                            SavedGamesMessage = "A cloud conflict could not be safely saved for review. Your local collection is preserved; retry is paused until support can review it.";
                        }
                    }
                    else { retryOnReconnect = !manual; SavedGamesMessage = result?.Error ?? "Saved Games sync failed. Local progress is safe."; }
                    return;
                }
                if (!receiver.Store.MergeCloudSnapshot(result.SnapshotJson, out _))
                {
                    retryOnReconnect = !manual; SavedGamesMessage = "Cloud data could not be merged safely. Local progress is unchanged."; return;
                }
                bool newerProgressPending = !CollectionStore.CloudSnapshotIncludes(result.SnapshotJson, receiver.Store.ExportActiveCloudSnapshot());
                retryOnReconnect = !manual && newerProgressPending;
                var guestSummary = guestConnectedToAccount ? "guest " + guestCountAtConnection + " connected" : "guest " + guestCountAtConnection + " kept separate";
                SavedGamesMessage = result.LocalSyncStatus(newerProgressPending) + " " +
                    guestSummary + "; account local " + accountCountAtConnection + "; SDK snapshot " + result.CloudReceiptCountBeforeSync + "; account total " + receiver.Store.Total + " unique receipts." +
                    (result.ServerReadConfirmed ? " Service read confirmed." : " Read source is unconfirmed.");
                if (retryOnReconnect) QueueSavedGamesSync(0);
        }

        public void RetrySavedGames()
        {
            if (!CanManuallySync) return;
            retryOnReconnect = false;
            QueueSavedGamesSync(0, manual: true);
        }
        public bool ReviewConflictAndRetrySavedGames()
        {
            if (Session == null || !Session.IsAuthenticated || receiver == null || receiver.Store == null ||
                syncBlockedUntilRestart || syncQueued || syncBusy) return false;
            string owner = Session.AccountKey;
            if (owner.Length == 0 || receiver.Store.ActiveOwner != owner || !receiver.Store.AcknowledgeCloudConflictReview(owner)) return false;
            reviewRequiredOwners.Remove(owner);
            reviewAcknowledgementAvailableOwners.Remove(owner);
            retryOnReconnect = true;
            SavedGamesMessage = "Review recorded. The recovery copy remains saved; retrying after a fresh cloud read and validation.";
            QueueSavedGamesSync(0);
            return true;
        }

        public void MainAction()
        {
            if (CanAcknowledgeSavedGamesReview) ReviewConflictAndRetrySavedGames();
            else SignInOrRetry();
        }

        public void SignInOrRetry()
        {
            if (Session == null) return;
            if (Session.IsAuthenticated) { Session.RetryAchievements(); RetrySavedGames(); } else Session.SignIn(true);
        }
        void UpdatePause() => Session?.SetPaused(appPaused || !focused);
        void OnApplicationPause(bool value) { appPaused = value; UpdatePause(); }
        void OnApplicationFocus(bool value) { focused = value; UpdatePause(); }
        void OnApplicationQuit() => syncGeneration++;
        void OnDestroy()
        {
            if (receiver) receiver.Acquired -= Acquired;
            if (syncBusy) syncBlockedUntilRestart = true;
            syncQueued = syncBusy = false; syncGeneration++; probeGeneration++;
            Session?.Dispose();
        }
    }
}
