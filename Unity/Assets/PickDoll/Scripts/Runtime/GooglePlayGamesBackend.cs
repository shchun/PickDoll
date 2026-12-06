using System;
using System.Linq;
using System.Text;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using GooglePlayGames;
#endif
#if UNITY_ANDROID || UNITY_EDITOR
using GooglePlayGames.BasicApi;
using GooglePlayGames.BasicApi.SavedGame;
#endif

namespace PickDoll
{
    public sealed class GooglePlayGamesBackend : IGameServicesBackend, ISavedGamesBackend
    {
        const string CollectionSnapshotName = "pickdoll_collection_v1";
        readonly bool configured;
        readonly string applicationId;
        public GooglePlayGamesBackend(GameServicesConfiguration configuration)
        {
            configured = configuration && configuration.IsConfigured;
            applicationId = configuration ? (configuration.applicationId ?? "").Trim() : "";
        }
        public GameServicesAvailability Availability
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!configured) return GameServicesAvailability.SetupRequired;
                var sdk = PlayGamesSettings.LoadInstance();
                return sdk && string.Equals(sdk.AppId, applicationId, StringComparison.Ordinal)
                    ? GameServicesAvailability.Ready : GameServicesAvailability.SetupRequired;
#else
                return GameServicesAvailability.Unsupported;
#endif
            }
        }
        public bool SavedGamesAvailable
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return Availability == GameServicesAvailability.Ready && PlayGamesPlatform.Instance.IsAuthenticated() && PlayGamesPlatform.Instance.SavedGame != null;
#else
                return false;
#endif
            }
        }
        public string CurrentPlayerId
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return Availability == GameServicesAvailability.Ready && PlayGamesPlatform.Instance.IsAuthenticated()
                    ? PlayGamesPlatform.Instance.GetUserId() : "";
#else
                return "";
#endif
            }
        }
        public void SignIn(bool interactive, Action<GameSignInResult, string> completed)
        {
            if (Availability != GameServicesAvailability.Ready) { completed(GameSignInResult.Failed, ""); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            Action<SignInStatus> result = status =>
            {
                if (status == SignInStatus.Success)
                    completed(GameSignInResult.Success, PlayGamesPlatform.Instance.GetUserId());
                else completed(status == SignInStatus.Canceled ? GameSignInResult.Cancelled : GameSignInResult.Failed, "");
            };
            // Authentication is optional. The game never waits for this callback to allow play.
            if (interactive) PlayGamesPlatform.Instance.ManuallyAuthenticate(result);
            else PlayGamesPlatform.Instance.Authenticate(result);
#endif
        }
        public void UnlockAchievement(string achievementId, Action<bool> completed)
        {
            if (Availability != GameServicesAvailability.Ready || string.IsNullOrWhiteSpace(achievementId))
            { completed(false); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!PlayGamesPlatform.Instance.IsAuthenticated()) { completed(false); return; }
            // Standard achievements: absolute completion is idempotent. Never increment collection data.
            PlayGamesPlatform.Instance.ReportProgress(achievementId, 100.0, completed);
#endif
        }

        public void SynchronizeCollection(string localSnapshotJson, Func<bool> isCurrent, Func<byte[], byte[], string> preserveConflict, Action<SavedGamesSyncResult> completed)
        {
            if (completed == null || isCurrent == null || !isCurrent()) return;
            if (!SavedGamesAvailable || string.IsNullOrWhiteSpace(localSnapshotJson))
            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "Saved Games is unavailable for this session." }); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            SynchronizeCollectionWithClient(PlayGamesPlatform.Instance.SavedGame, localSnapshotJson, isCurrent, preserveConflict, completed);
#else
            completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "Saved Games is only available in an authenticated Android player." });
#endif
        }

#if UNITY_ANDROID || UNITY_EDITOR
        public static void SynchronizeCollectionWithClient(ISavedGameClient client, string localSnapshotJson,
            Func<bool> isCurrent, Func<byte[], byte[], string> preserveConflict, Action<SavedGamesSyncResult> completed)
        {
            if (!isCurrent()) return;
            string conflictError = null;
            bool conflictArchivePreserved = false;
            try
            {
                client.OpenWithManualConflictResolution(CollectionSnapshotName, DataSource.ReadNetworkOnly, true,
                    isCurrent,
                    (resolver, original, originalData, unmerged, unmergedData) =>
                    {
                        if (!isCurrent()) return;
                        if (CollectionStore.TryMergeCloudSnapshots(originalData, unmergedData, out var merged))
                        {
                            LocalDiagnostics.Write("saved_games", "stage=conflict_resolution_requested");
                            var update = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("PickDoll collection").Build();
                            if (isCurrent()) resolver.ResolveConflict(original, update, merged);
                        }
                        else
                        {
                            LocalDiagnostics.Write("saved_games", "stage=conflict_review_required");
                            // The SDK requires a resolution. Archive both raw branches locally
                            // before selecting metadata and report failure; never claim a merge.
                            string archivePath = preserveConflict != null ? preserveConflict(originalData, unmergedData) : "";
                            conflictArchivePreserved = !string.IsNullOrEmpty(archivePath);
                            conflictError = !string.IsNullOrEmpty(archivePath)
                                ? "Saved Games returned an incompatible conflict. A local recovery copy was preserved before the SDK kept its original branch. Review is required before retrying."
                                : "Saved Games conflict payloads were incompatible and the local recovery archive failed; local collection remains unchanged. Do not retry until reviewed.";
                            if (isCurrent()) resolver.ChooseMetadata(original);
                        }
                    },
                    (status, metadata) =>
                    {
                        if (!isCurrent()) return;
                        if (status != SavedGameRequestStatus.Success || metadata == null)
                        { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Saved Games open failed: " + status }); return; }
                        if (conflictError != null)
                        { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = conflictError, RequiresReview = true, RecoveryArchivePreserved = conflictArchivePreserved }); return; }
                        client.ReadBinaryData(metadata, (readStatus, bytes) =>
                        {
                            if (!isCurrent()) return;
                            if (readStatus != SavedGameRequestStatus.Success)
                            {
                                LocalDiagnostics.Write("saved_games", "stage=pre_read_failed");
                                completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Saved Games read failed: " + readStatus });
                                return;
                            }
                            LocalDiagnostics.Write("saved_games", "stage=pre_read_returned");
                            var cloud = bytes == null || bytes.Length == 0 ? Encoding.UTF8.GetBytes(CollectionStore.EmptyCloudSnapshot()) : bytes;
                            if (!CollectionStore.TryMergeCloudSnapshots(Encoding.UTF8.GetBytes(localSnapshotJson), cloud, out var mergedSnapshot))
                            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Local and cloud receipts conflict or the cloud save is invalid." }); return; }
                            int cloudCount = CollectionStore.CloudReceiptCount(Encoding.UTF8.GetString(cloud));
                            if (mergedSnapshot.SequenceEqual(cloud))
                            {
                                LocalDiagnostics.Write("saved_games", "stage=commit_skipped");
                                completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success, SnapshotJson = Encoding.UTF8.GetString(mergedSnapshot), CloudReceiptCountBeforeSync = cloudCount, ServerReadConfirmed = false });
                                return;
                            }
                            var update = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("PickDoll collection").Build();
                            if (!isCurrent()) return;
                            client.CommitUpdate(metadata, update, mergedSnapshot, (writeStatus, _) =>
                            {
                                if (!isCurrent()) return;
                                LocalDiagnostics.Write("saved_games", writeStatus == SavedGameRequestStatus.Success ? "stage=commit_accepted" : "stage=commit_failed");
                                if (writeStatus == SavedGameRequestStatus.Success)
                                    completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success, SnapshotJson = Encoding.UTF8.GetString(mergedSnapshot), CloudReceiptCountBeforeSync = cloudCount, ServerReadConfirmed = false, SaveRequestAccepted = true });
                                else completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Saved Games write failed: " + writeStatus });
                            });
                        });
                    });
            }
            catch (Exception e)
            {
                if (isCurrent())
                    completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Saved Games request failed: " + e.GetType().Name });
            }
        }

#endif

        public void RunSyntheticProbe(string operation, string slot, string nonce, Action<SavedGamesSyncResult> completed)
        {
            if (completed == null) return;
            if (!WeekEighteenSavedGamesProbe.Requested || !WeekEighteenSavedGamesProbe.TryGetRequest(out var requestedOperation, out var requestedSlot, out var requestedNonce) ||
                operation != requestedOperation || slot != requestedSlot || nonce != requestedNonce)
            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "Probe guard rejected this request." }); return; }
            if (!SavedGamesAvailable)
            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "Saved Games is unavailable for the probe account." }); return; }
            string challenge = operation == "write" ? Guid.NewGuid().ToString("N") : "";
            if (operation == "write" && !WeekEighteenSavedGamesProbe.ClaimWriteNonce(challenge))
            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "This nonce was already used on this cache. Create a new nonce-bound slot." }); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            var client = PlayGamesPlatform.Instance.SavedGame;
            bool conflictSeen = false;
            try
            {
                client.OpenWithManualConflictResolution(slot, DataSource.ReadNetworkOnly, true,
                    (resolver, original, originalData, unmerged, unmergedData) =>
                    {
                        conflictSeen = true;
                        if (operation == "read")
                        {
                            // A B-side observation never resolves a conflict with probe data.
                            resolver.ChooseMetadata(original);
                            return;
                        }
                        if (CollectionStore.TryMergeCloudSnapshots(originalData, unmergedData, out var merged))
                        {
                            var update = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("PickDoll week 18 synthetic probe").Build();
                            resolver.ResolveConflict(original, update, merged);
                        }
                        else resolver.ChooseMetadata(original);
                    },
                    (status, metadata) =>
                    {
                        if (status != SavedGameRequestStatus.Success || metadata == null || conflictSeen)
                        { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Probe slot could not be opened without a conflict: " + status }); return; }
                        client.ReadBinaryData(metadata, (readStatus, bytes) =>
                        {
                            if (readStatus != SavedGameRequestStatus.Success)
                            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Probe read failed: " + readStatus }); return; }
                            if (operation == "read")
                            {
                                if (bytes == null || bytes.Length == 0)
                                { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "The independent cache returned an empty payload; no data was written." }); return; }
                                var json = Encoding.UTF8.GetString(bytes);
                                completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success, SnapshotJson = json, ObservedPayload = bytes.ToArray(), CloudReceiptCountBeforeSync = 1, ServerReadConfirmed = false });
                                return;
                            }
                            if (operation != "write" || bytes != null && bytes.Length != 0)
                            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "The nonce-bound probe slot was not empty; no data was overwritten." }); return; }
                            var probeBytes = Encoding.UTF8.GetBytes(CollectionStore.CreateProbeCloudSnapshot(challenge));
                            var update = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("PickDoll week 18 synthetic probe").Build();
                            client.CommitUpdate(metadata, update, probeBytes, (writeStatus, _) =>
                            {
                                if (writeStatus == SavedGameRequestStatus.Success)
                                    completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success, SnapshotJson = Encoding.UTF8.GetString(probeBytes), ObservedPayload = probeBytes, ProbeChallenge = challenge, CloudReceiptCountBeforeSync = 0, ServerReadConfirmed = false });
                                else completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Probe write failed: " + writeStatus });
                            });
                        });
                    });
            }
            catch (Exception e)
            { completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, Error = "Probe request failed: " + e.GetType().Name }); }
#else
            completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Unavailable, Error = "The synthetic Saved Games probe requires an authenticated Android player." });
#endif
        }
    }
}
