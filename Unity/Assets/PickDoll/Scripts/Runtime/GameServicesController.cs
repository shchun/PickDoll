using System;
using System.Collections.Generic;
using UnityEngine;

namespace PickDoll
{
    [DefaultExecutionOrder(275)]
    public sealed class GameServicesController : MonoBehaviour
    {
        const double SavedGamesRequestTimeout = 30;
#if UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC && !UNITY_EDITOR
        static bool achievementDiagnosticStarted;
        bool achievementDiagnosticRequested;
        AchievementListDiagnostic achievementDiagnostic;
#endif
        public static bool DiagnosticsPathIsIsolated => !WeekSeventeenCheckIsolation.Requested ||
            WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath);
        public GameServicesConfiguration configuration;
        public GameServicesSession Session { get; private set; }
        public bool NeedsAccountChoice => !string.IsNullOrEmpty(pendingAccountKey);
        public bool IsAccountCollectionActive => Session != null && Session.IsAuthenticated &&
            receiver?.Store != null && receiver.Store.ActiveOwner == Session.AccountKey;
        internal bool CanSendAchievements => !WeekEighteenSavedGamesProbe.Requested &&
            !NeedsAccountChoice && IsAccountCollectionActive;
        public bool CanManuallySync => CanRequestManualSync(IsAccountCollectionActive, NeedsAccountChoice,
            Application.internetReachability != NetworkReachability.NotReachable, SavedGamesNeedsReview,
            syncQueued, syncBusy, syncBlockedUntilRestart);
        public bool SavedGamesSyncPending => syncQueued || syncBusy;
        public bool SavedGamesNeedsReview => Session != null && Session.IsAuthenticated && reviewRequiredOwners.Contains(Session.AccountKey);
        public bool CanAcknowledgeSavedGamesReview => !syncBlockedUntilRestart && !SavedGamesSyncPending &&
            SavedGamesNeedsReview && reviewAcknowledgementAvailableOwners.Contains(Session.AccountKey);
        public string SavedGamesMessage { get; private set; } = "게스트 도감은 이 기기에 저장돼요.";
        public string CollectionBackupWarning => receiver?.Store?.BackupWarning;
        public int GetGuestTotal() => receiver != null && receiver.Store != null ? receiver.Store.GuestTotal : 0;
        public int GetPendingAccountTotal() => receiver != null && receiver.Store != null ? receiver.Store.CountForOwner(pendingAccountKey) : 0;
        public string GetPendingMergePreview() => receiver != null && receiver.Store != null && receiver.Store.TryPreviewGuestMerge(pendingAccountKey, out var total) ? total.ToString() : "충돌";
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
            var book = FindAnyObjectByType<CollectionBook>();
            Session = new GameServicesSession(backend,
                configuration ? configuration.Catalog : new AchievementCatalog("", "", ""),
                () => receiver.Count, () => Time.realtimeSinceStartupAsDouble,
                () => Application.internetReachability != NetworkReachability.NotReachable,
                () => book ? book.CollectedSpecies : 0);
#if UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC && !UNITY_EDITOR
            achievementDiagnosticRequested = AndroidAchievementListDiagnostic.IsRequested();
#endif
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
                                ? "시험 동기화가 끝났어요. 서버 보존 여부는 확인되지 않았어요."
                                : "시험 동기화에 실패했어요. 사용자 도감은 그대로예요.";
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
                SavedGamesMessage = "동기화 시간이 초과됐어요. 이 기기의 기록은 안전해요. 앱을 다시 시작한 뒤 시도하세요.";
                LocalDiagnostics.Write("saved_games", "stage=timeout");
            }
#if UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC && !UNITY_EDITOR
            TickAchievementDiagnostic();
#endif
            if (syncQueued && !syncBusy && Time.realtimeSinceStartupAsDouble >= syncAt) StartSavedGamesSync();
            if (lastState != Session.State)
            {
                lastState = Session.State;
                if (!WeekEighteenSavedGamesProbe.Requested)
                    LocalDiagnostics.Write("game_services", "state=" + lastState); // No player ID or credentials.
            }
        }
#if UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC && !UNITY_EDITOR
        void TickAchievementDiagnostic()
        {
            if (achievementDiagnostic == null)
            {
                if (!achievementDiagnosticRequested || achievementDiagnosticStarted || !CanSendAchievements ||
                    !Session.IsCurrentPlatformAccount() || Session.State != GameServicesState.SignedIn) return;
                foreach (int threshold in AchievementListDiagnostic.Thresholds)
                {
                    var state = Session.MilestoneState(threshold, true);
                    if (state == MilestoneSyncState.Pending || state == MilestoneSyncState.Sending ||
                        state == MilestoneSyncState.RetryWaiting) return;
                }
                // Observe after the ordinary sends settle, so forceReload cannot affect those attempts.
                var ids = Array.ConvertAll(AchievementListDiagnostic.Thresholds, threshold =>
                    System.Linq.Enumerable.First(Session.Milestones, rule => rule.Threshold == threshold).Id);
                if (Array.Exists(ids, string.IsNullOrEmpty)) return;
                achievementDiagnosticStarted = true;
                var session = Session;
                int generation = session.AuthenticationGeneration;
                achievementDiagnostic = new AchievementListDiagnostic(
                    () => this && Session == session && session.AuthenticationGeneration == generation &&
                        CanSendAchievements && session.IsCurrentPlatformAccount(),
                    () => Time.realtimeSinceStartupAsDouble,
                    (force, done) => AndroidAchievementListDiagnostic.Load(ids, force, done),
                    line => Debug.Log("PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC " + line));
            }
            achievementDiagnostic.Tick();
        }
#endif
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
            else if (!string.IsNullOrEmpty(SavedGamesMessage) && SavedGamesMessage.StartsWith("기기 저장 오류:", StringComparison.Ordinal))
                SavedGamesMessage = "기기 저장이 복구됐어요. 새 수집 기록은 이 기기에 저장돼요.";
        }

        void TickAccountSession() => Session?.Tick(CanSendAchievements);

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
                SavedGamesMessage = "게스트로 플레이 중이에요. 기존 계정 기록은 따로 보존돼요.";
            }
            if (accountKey.Length == 0) { pendingAccountKey = ""; return; }
            if (store.ActiveOwner == accountKey || pendingAccountKey == accountKey) return;
            pendingAccountKey = "";
            if (store.TryRestoreAccountChoice(accountKey, out bool connectedGuest))
            {
                guestCountAtConnection = store.GuestTotal;
                accountCountAtConnection = store.Total;
                guestConnectedToAccount = connectedGuest;
                FinishAccountSelection("계정 도감 복원 완료 · " + store.Total + "개가 이 기기에 저장돼 있어요.");
            }
            else if (store.GuestTotal > 0)
            {
                pendingAccountKey = accountKey;
                SavedGamesMessage = "아래에서 한 가지를 선택하세요.";
            }
            else
            {
                if (store.SetActiveOwner(accountKey))
                {
                    guestCountAtConnection = 0;
                    accountCountAtConnection = store.Total;
                    guestConnectedToAccount = false;
                    FinishAccountSelection("계정 도감 열림 · " + store.Total + "개가 이 기기에 저장돼 있어요.");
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
                SavedGamesMessage = "계정 선택을 저장하지 못했어요. 두 도감 기록은 그대로예요.";
                return false;
            }
            guestConnectedToAccount = connectGuest;
            FinishAccountSelection(connectGuest
                ? "게스트 도감 연결 완료 · " + added + "개를 추가했어요. 같은 기록은 한 번만 집계했어요."
                : "계정 도감을 선택했어요. 게스트 도감은 이 기기에 따로 남아요.");
            return true;
        }

        void FinishAccountSelection(string localStatus)
        {
            pendingAccountKey = "";
            SavedGamesMessage = localStatus + " 클라우드 동기화 대기 중이에요.";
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
                ? "동기화 충돌을 확인한 뒤 다시 시도하세요. 기기 도감과 복구본은 보존됐어요."
                : "충돌을 보관하지 못해 자동 재시도를 멈췄어요. 기기 도감은 보존됐어요.";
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
                SavedGamesMessage = "오프라인 상태예요. 온라인에 연결한 뒤 다시 시도하세요.";
                return;
            }
            if (savedGames == null || !savedGames.SavedGamesAvailable || Session == null || !Session.IsAuthenticated)
            { retryOnReconnect = true; SavedGamesMessage = "동기화를 사용할 수 없어요. 이 기기 기록은 안전해요."; return; }
            var owner = Session.AccountKey;
            if (MarkCloudReviewRequired(owner)) return;
            var snapshot = receiver.Store.ExportActiveCloudSnapshot();
            if (string.IsNullOrEmpty(snapshot)) { retryOnReconnect = true; SavedGamesMessage = "계정 저장을 준비하지 못했어요. 기기 기록은 안전해요."; return; }
            int generation = ++syncGeneration;
            syncDeadline = Time.realtimeSinceStartupAsDouble + SavedGamesRequestTimeout;
            syncBusy = true; SavedGamesMessage = "계정 도감 동기화 중…";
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
                            SavedGamesMessage = "클라우드 충돌을 기록했어요. 확인 후 다시 시도하세요. 기기 도감과 복구본은 보존됐어요.";
                        }
                        else
                        {
                            reviewAcknowledgementAvailableOwners.Remove(owner);
                            receiver.Store.BlockCloudOwnerForReview(owner);
                            SavedGamesMessage = "클라우드 충돌을 보관하지 못해 재시도를 멈췄어요. 기기 도감은 보존됐어요.";
                        }
                    }
                    else { retryOnReconnect = !manual; SavedGamesMessage = "동기화하지 못했어요. 기기 기록은 안전해요."; }
                    return;
                }
                if (!receiver.Store.MergeCloudSnapshot(result.SnapshotJson, out _))
                {
                    retryOnReconnect = !manual; SavedGamesMessage = "클라우드 기록을 합치지 못했어요. 기기 기록은 그대로예요."; return;
                }
                bool newerProgressPending = !CollectionStore.CloudSnapshotIncludes(result.SnapshotJson, receiver.Store.ExportActiveCloudSnapshot());
                retryOnReconnect = !manual && newerProgressPending;
                string syncStatus = result.SaveRequestAccepted ? "클라우드가 저장 요청을 받았어요." : "클라우드 기록과 기기 기록을 비교했어요.";
                string pendingStatus = newerProgressPending ? " 새 기기 기록이 동기화를 기다리고 있어요." : "";
                string guestSummary = guestConnectedToAccount ? $"게스트 {guestCountAtConnection}개 연결" : $"게스트 {guestCountAtConnection}개 별도 보관";
                string readStatus = result.ServerReadConfirmed ? " 서버 읽기 확인." : " 읽은 기록의 출처는 확인되지 않았어요.";
                SavedGamesMessage = $"{syncStatus}{pendingStatus} {guestSummary} · 기존 계정 {accountCountAtConnection}개 · 클라우드 {result.CloudReceiptCountBeforeSync}개 · 고유 기록 {receiver.Store.Total}개.{readStatus}";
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
            SavedGamesMessage = "확인 결과를 기록했어요. 복구본을 보존한 채 클라우드 기록을 다시 확인해요.";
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
