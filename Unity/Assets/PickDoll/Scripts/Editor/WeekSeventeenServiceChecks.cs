using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
#if UNITY_EDITOR
using GooglePlayGames.BasicApi;
using GooglePlayGames.BasicApi.SavedGame;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
#endif

namespace PickDoll.Checks
{
    // The same production session source is compiled by Unity and by the small CI console project.
    // Fake callbacks test client behavior; they are never evidence of real Google authentication.
    public static class WeekSeventeenServiceChecks
    {
        sealed class Send
        {
            public string Id, Player;
            public Action<bool> Callback;
        }
        sealed class Backend : IGameServicesBackend
        {
            public GameServicesAvailability Availability { get; set; } = GameServicesAvailability.Ready;
            string currentPlayer = "";
            public bool ThrowIdentity;
            public string CurrentPlayerId
            {
                get { if (ThrowIdentity) throw new InvalidOperationException("test identity failure"); return currentPlayer; }
                set { currentPlayer = value; }
            }
            public readonly List<Action<GameSignInResult, string>> Auth = new List<Action<GameSignInResult, string>>();
            public readonly List<Send> Sends = new List<Send>();
            public int SendCalls;
            public bool ThrowSignIn, ThrowSend;
            public Action<string, Action<bool>> ImmediateSend;
            public void SignIn(bool interactive, Action<GameSignInResult, string> completed)
            { Auth.Add(completed); if (ThrowSignIn) throw new InvalidOperationException("test provider failure"); }
            public void CompleteAuth(int index, GameSignInResult result = GameSignInResult.Success, string player = "test-A")
            {
                CurrentPlayerId = result == GameSignInResult.Success ? player : "";
                Auth[index](result, player);
            }
            public void UnlockAchievement(string id, Action<bool> completed)
            {
                SendCalls++;
                if (ThrowSend) throw new InvalidOperationException("test transport failure");
                Sends.Add(new Send { Id = id, Player = CurrentPlayerId, Callback = completed });
                ImmediateSend?.Invoke(id, completed);
            }
        }
        sealed class ConflictSyncBackend : ISavedGamesBackend
        {
            public bool SavedGamesAvailable => true;
            public int Calls;
            public void SynchronizeCollection(string snapshot, Func<bool> isCurrent, Func<byte[], byte[], string> preserveConflict, Action<SavedGamesSyncResult> completed)
            {
                Calls++;
                if (Calls == 1)
                {
                    string archive = preserveConflict(Encoding.UTF8.GetBytes("bad-original"), Encoding.UTF8.GetBytes("bad-unmerged"));
                    completed(new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Failed, RequiresReview = true,
                        RecoveryArchivePreserved = !string.IsNullOrEmpty(archive), Error = "Synthetic conflict." });
                }
            }
            public void RunSyntheticProbe(string operation, string slot, string nonce, Action<SavedGamesSyncResult> completed) { }
        }
        sealed class Fixture : IDisposable
        {
            public int Count;
            public double Now;
            public bool Online = true;
            public readonly Backend Backend = new Backend();
            public readonly GameServicesSession Session;
            public Fixture(int count = 0, AchievementCatalog catalog = null)
            {
                Count = count;
                Session = new GameServicesSession(Backend, catalog ?? Catalog(), () => Count, () => Now, () => Online);
            }
            public void SignIn()
            { Session.SignIn(false); Backend.CompleteAuth(Backend.Auth.Count - 1); }
            public void Dispose() => Session.Dispose();
        }
        static AchievementCatalog Catalog() => new AchievementCatalog("test-10", "test-20", "test-50");
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        static readonly List<string> results = new List<string>();
        static int failures;
        static void Case(string name, Action test)
        {
            try { test(); results.Add("PASS " + name); }
            catch (Exception e) { failures++; results.Add("FAIL " + name + ": " + e.Message); }
        }

        static void RunAll()
        {
            results.Clear(); failures = 0;
            Case("expanded_achievements_thresholds_and_optional_ids", () =>
            {
                var catalog = new AchievementCatalog("legacy-10", "legacy-20", "legacy-50",
                    "new-100", "new-200", "new-500", "new-1000", "new-3", "new-6", "new-12");
                Require(catalog.Rules.Select(r => r.Threshold).SequenceEqual(new[] { 10, 20, 50, 100, 200, 500, 1000, 3, 6, 12 }),
                    "unexpected achievement thresholds");
                foreach (var rule in catalog.Rules)
                {
                    int total = rule.DistinctSpecies ? 1000 : rule.Threshold - 1;
                    int species = rule.DistinctSpecies ? rule.Threshold - 1 : 12;
                    var backend = new Backend();
                    using var session = new GameServicesSession(backend, catalog, () => total, () => 0, () => true, () => species);
                    session.SignIn(false);
                    backend.CompleteAuth(0);
                    session.Tick();
                    Require(rule.Progress(total, species) == rule.Threshold - 1 && backend.Sends.All(send => send.Id != rule.Id),
                        "achievement unlocked below its threshold: " + rule.Id);
                    if (rule.DistinctSpecies) species++; else total++;
                    session.Tick();
                    session.Tick();
                    Require(backend.Sends.Count(send => send.Id == rule.Id) == 1, "threshold did not deliver once: " + rule.Id);
                }
                var partial = new AchievementCatalog("legacy-10", "legacy-20", "legacy-50",
                    "legacy-10", "same", "same", "", "", "new-6");
                var transport = new Backend();
                int activeSpecies = 6;
                using var partialSession = new GameServicesSession(transport, partial, () => 1000, () => 0, () => true, () => activeSpecies);
                partialSession.SignIn(false);
                transport.CompleteAuth(0);
                partialSession.Tick(false);
                Require(partialSession.IsAuthenticated && transport.Sends.Count == 0, "existing authentication or owner gate broke");
                partialSession.Tick();
                Require(transport.Sends.Select(send => send.Id).SequenceEqual(new[] { "legacy-10", "legacy-20", "legacy-50", "new-6" }),
                    "an empty or duplicate optional ID changed existing delivery");
                var previous = transport.Sends.Last();
                partialSession.InvalidateAuthentication();
                partialSession.SignIn(false);
                transport.CompleteAuth(1, player: "test-B");
                activeSpecies = 3;
                previous.Callback(true);
                partialSession.Tick();
                Require(transport.Sends.All(send => send.Player != "test-B" || send.Id != "new-6"), "species progress crossed accounts");
                activeSpecies = 6;
                partialSession.Tick();
                Require(transport.Sends.Count(send => send.Player == "test-B" && send.Id == "new-6") == 1,
                    "new account did not receive its own earned achievement");
            });
            Case("saved_games_status_distinguishes_commit_acceptance_from_read", () =>
            {
                var read = new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success };
                var write = new SavedGamesSyncResult { Status = SavedGamesSyncStatus.Success, SaveRequestAccepted = true };
                Require(read.LocalSyncStatus(false) == "Saved Games snapshot compared with local progress. Other devices are not verified.",
                    "read-only success implied a write or cross-device confirmation");
                Require(write.LocalSyncStatus(false) == "Saved Games accepted the save request. Other devices are not verified.",
                    "write success implied cross-device confirmation");
                Require(write.LocalSyncStatus(true) == "Saved Games accepted the save request. Newer local progress is pending. Other devices are not verified.",
                    "pending local progress was hidden");
            });
            foreach (int threshold in new[] { 10, 20, 50 })
                Case("boundary_" + (threshold-1) + "_to_" + threshold, () =>
                {
                    using (var f = new Fixture(threshold - 1))
                    {
                        f.SignIn(); f.Session.Tick();
                        string id = "test-" + threshold;
                        Require(!f.Backend.Sends.Any(s => s.Id == id), "unearned achievement sent");
                        f.Count = threshold; f.Session.Tick();
                        Require(f.Backend.Sends.Count(s => s.Id == id) == 1, "boundary was not sent exactly once");
                        foreach (var send in f.Backend.Sends) send.Callback(true);
                        for (int i = 0; i < 20; i++) f.Session.Tick();
                        Require(f.Count == threshold && f.Backend.Sends.Count(s => s.Id == id) == 1, "duplicate or count mutation");
                    }
                });
            Case("existing_231_catches_up_without_adding_collection", () =>
            {
                using (var f = new Fixture(231))
                {
                    f.SignIn(); f.Session.Tick(); f.Session.Tick();
                    Require(f.Backend.Sends.Select(s => s.Id).OrderBy(x => x).SequenceEqual(new[] { "test-10", "test-20", "test-50" }), "expected three absolute unlocks");
                    foreach (var send in f.Backend.Sends) { send.Callback(true); send.Callback(true); }
                    f.Session.RetryAchievements(); f.Session.Tick();
                    Require(f.Count == 231 && f.Backend.SendCalls == 3, "catch-up/retry changed collection or repeated confirmed work");
                }
            });
            Case("missing_or_duplicate_ids_never_authenticate", () =>
            {
                foreach (var catalog in new[] { new AchievementCatalog("", "", ""), new AchievementCatalog("same", "same", "different") })
                    using (var f = new Fixture(231, catalog))
                    {
                        f.Session.SignIn(true); f.Session.Tick();
                        Require(f.Session.State == GameServicesState.SetupRequired && f.Backend.Auth.Count == 0 && f.Backend.SendCalls == 0, "invalid setup reached provider");
                    }
            });
            Case("unsupported_platform_keeps_guest_collection", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.Backend.Availability = GameServicesAvailability.Unsupported;
                    f.Session.SignIn(true); f.Session.Tick();
                    Require(f.Session.State == GameServicesState.Unsupported && f.Count == 50 && f.Backend.Auth.Count == 0, "unsupported path authenticated or changed count");
                }
            });
            foreach (var outcome in new[] { GameSignInResult.Cancelled, GameSignInResult.Failed })
                Case("authentication_" + outcome + "_does_not_block_collection", () =>
                {
                    using (var f = new Fixture(9))
                    {
                        f.Session.SignIn(true); f.Backend.CompleteAuth(0, outcome);
                        f.Count++; f.Session.Tick();
                        Require(!f.Session.IsAuthenticated && f.Count == 10 && f.Backend.SendCalls == 0, "guest collection blocked or unauthenticated send");
                        Require(f.Session.State == (outcome == GameSignInResult.Cancelled ? GameServicesState.Cancelled : GameServicesState.Failed), "failure and cancellation were conflated");
                    }
                });
            Case("success_without_player_identity_is_not_success", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.Session.SignIn(false); f.Backend.CompleteAuth(0, GameSignInResult.Success, ""); f.Session.Tick();
                    Require(f.Session.State == GameServicesState.Failed && !f.Session.IsAuthenticated && f.Backend.SendCalls == 0, "empty identity accepted");
                }
            });
            Case("offline_guest_then_reconnect_catches_up", () =>
            {
                using (var f = new Fixture(20))
                {
                    f.Online = false; f.Session.SignIn(true); f.Session.Tick();
                    Require(f.Session.State == GameServicesState.Offline && f.Backend.Auth.Count == 0, "offline authentication called provider");
                    f.Count = 50; f.Online = true; f.SignIn(); f.Session.Tick();
                    Require(f.Backend.SendCalls == 3 && f.Count == 50, "offline earned milestones not recovered");
                }
            });
            Case("offline_authenticated_does_not_send_until_online", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.SignIn(); f.Online = false; f.Session.Tick();
                    Require(f.Session.IsAuthenticated && f.Session.State == GameServicesState.Offline && f.Backend.SendCalls == 0, "offline transport was attempted");
                    f.Online = true; f.Session.Tick();
                    Require(f.Backend.SendCalls == 3, "reconnect did not resume eligible work");
                }
            });
            Case("concurrent_signin_and_duplicate_callback_are_ignored", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.Session.SignIn(false); f.Session.SignIn(true);
                    Require(f.Backend.Auth.Count == 1, "concurrent sign-in requested");
                    f.Backend.CompleteAuth(0); f.Backend.Auth[0](GameSignInResult.Cancelled, ""); f.Session.Tick();
                    Require(f.Session.IsAuthenticated && f.Backend.SendCalls == 1, "duplicate callback changed completed auth");
                }
            });
            Case("signin_timeout_and_stale_success_do_not_authenticate", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.Session.SignIn(false); f.Now = 20; f.Session.Tick();
                    Require(f.Session.State == GameServicesState.TimedOut, "sign-in never timed out");
                    f.Backend.CompleteAuth(0); f.Session.Tick();
                    Require(!f.Session.IsAuthenticated && f.Backend.SendCalls == 0, "stale success changed session");
                    f.Session.SignIn(true); f.Backend.CompleteAuth(1); f.Session.Tick();
                    Require(f.Backend.SendCalls == 3, "manual retry failed after timeout");
                }
            });
            Case("account_picker_pause_preserves_timeout_budget", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.Session.SignIn(true); f.Now = 3; f.Session.SetPaused(true); f.Now = 123; f.Session.Tick();
                    f.Session.SetPaused(false); f.Session.Tick();
                    Require(f.Session.State == GameServicesState.SigningIn, "account picker consumed timeout budget");
                    f.Backend.CompleteAuth(0); f.Session.Tick();
                    Require(f.Session.IsAuthenticated && f.Backend.SendCalls == 1, "sign-in lost across pause/resume");
                }
            });
            Case("send_timeout_retries_and_late_callbacks_cannot_ack_next_attempt", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.SignIn(); f.Session.Tick(); f.Now = 15; f.Session.Tick();
                    Require(f.Session.MilestoneState(10) == MilestoneSyncState.RetryWaiting, "send timeout not retained for retry");
                    f.Now = 17; f.Session.Tick(); f.Backend.Sends[0].Callback(true);
                    Require(f.Session.MilestoneState(10) == MilestoneSyncState.Sending, "late callback acknowledged a different attempt");
                    f.Backend.Sends[1].Callback(true); f.Session.Tick();
                    Require(f.Session.MilestoneState(10) == MilestoneSyncState.Sent && f.Backend.SendCalls == 2, "retry did not complete exactly once");
                }
            });
            Case("two_automatic_retries_then_explicit_retry", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.SignIn(); f.Session.Tick(); f.Backend.Sends[0].Callback(false);
                    f.Now = 2; f.Session.Tick(); f.Backend.Sends[1].Callback(false);
                    f.Now = 7; f.Session.Tick(); f.Backend.Sends[2].Callback(false);
                    f.Now = 1000; for (int i = 0; i < 40; i++) f.Session.Tick();
                    Require(f.Backend.SendCalls == 3 && f.Session.MilestoneState(10) == MilestoneSyncState.RetryRequired, "automatic retry budget exceeded");
                    f.Session.RetryAchievements(); f.Session.Tick(); f.Backend.Sends[3].Callback(true);
                    Require(f.Session.MilestoneState(10) == MilestoneSyncState.Sent && f.Count == 10, "explicit retry lost progress");
                }
            });
            Case("provider_exceptions_leave_guest_and_bounded_pending_work", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.Backend.ThrowSignIn = true; f.Session.SignIn(true);
                    Require(f.Session.State == GameServicesState.Failed && !f.Session.IsAuthenticated, "provider exception escaped auth state");
                    f.Backend.ThrowSignIn = false; f.SignIn(); f.Backend.ThrowSend = true;
                    f.Session.Tick(); f.Now = 2; f.Session.Tick(); f.Now = 7; f.Session.Tick(); f.Now = 99; f.Session.Tick();
                    Require(f.Backend.SendCalls == 3 && f.Count == 10, "provider exceptions caused unbounded retries/count mutation");
                }
            });
            Case("synchronous_completion_and_repeated_ticks_do_not_duplicate", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.Backend.ImmediateSend = (id, callback) => callback(true); f.SignIn();
                    for (int i = 0; i < 30; i++) f.Session.Tick();
                    Require(f.Backend.SendCalls == 3 && f.Session.Milestones.Count(r => f.Session.MilestoneState(r.Threshold) == MilestoneSyncState.Sent) == 3, "synchronous completion duplicated deliveries");
                }
            });
            Case("account_change_invalidates_inflight_callbacks_and_confirmations", () =>
            {
                using (var f = new Fixture(10))
                {
                    f.SignIn(); f.Session.Tick(); var old = f.Backend.Sends[0];
                    f.Backend.CurrentPlayerId = "test-B"; f.Session.Tick(); old.Callback(true);
                    Require(!f.Session.IsAuthenticated && f.Session.MilestoneState(10) != MilestoneSyncState.Sent, "old account callback crossed account boundary");
                    f.Session.SignIn(true); f.Backend.CompleteAuth(1, GameSignInResult.Success, "test-B"); f.Session.Tick();
                    Require(f.Backend.Sends.Count == 2 && f.Backend.Sends[1].Player == "test-B" && f.Count == 10, "new account reused old delivery/count");
                }
            });
            Case("new_session_recalculates_saved_count_instead_of_adding_it", () =>
            {
                using (var first = new Fixture(231)) { first.SignIn(); first.Session.Tick(); foreach (var send in first.Backend.Sends) send.Callback(true); }
                using (var next = new Fixture(231)) { next.SignIn(); next.Session.Tick(); Require(next.Backend.SendCalls == 3 && next.Count == 231, "session restart did not recompute existing totals"); }
            });
            Case("disposed_session_ignores_pending_callbacks", () =>
            {
                var f = new Fixture(50); f.Session.SignIn(false); f.Dispose();
                f.Backend.CompleteAuth(0); f.Session.Tick();
                Require(!f.Session.IsAuthenticated && f.Backend.SendCalls == 0 && f.Count == 50, "disposed scene was revived by callback");
            });
            Case("identity_refresh_exception_returns_to_guest_without_transport", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.SignIn(); f.Backend.ThrowIdentity = true; f.Session.Tick();
                    Require(!f.Session.IsAuthenticated && f.Session.State == GameServicesState.Failed && f.Backend.SendCalls == 0 && f.Count == 50,
                        "identity failure escaped or sent achievements");
                }
            });
            Case("achievement_gate_preserves_auth_and_delivery_timeouts", () =>
            {
                using (var f = new Fixture(50))
                {
                    f.Session.SignIn(false);
                    f.Now = 21;
                    f.Session.Tick(false);
                    Require(f.Session.State == GameServicesState.TimedOut && f.Backend.SendCalls == 0, "gated auth did not time out");
                    f.Session.SignIn(true);
                    f.Backend.CompleteAuth(1);
                    f.Session.Tick(false);
                    Require(f.Session.IsAuthenticated && f.Backend.SendCalls == 0, "gated auth sent achievements");
                    f.Session.Tick();
                    Require(f.Backend.SendCalls == 3, "opening the gate did not send earned achievements");
                    f.Now = 40;
                    f.Session.Tick(false);
                    Require(f.Session.MilestoneState(10) == MilestoneSyncState.RetryWaiting && f.Backend.SendCalls == 3,
                        "gated delivery did not time out or incorrectly retried");
                }
            });
#if UNITY_EDITOR
            Case("legacy_v1_primary_and_backup_remain_byte_identical", LegacyStore);
            Case("week18_migration_owner_separation_and_receipt_union", WeekEighteenCollection);
            Case("week19_account_choice_restart_and_reverse_offline_union", WeekNineteenCollectionRestart);
            Case("week19_manual_sync_rejects_each_blocked_condition", WeekNineteenManualSyncGates);
            Case("week19_late_sdk_callbacks_do_not_submit_followups", WeekNineteenLateSdkCallbacks);
            Case("week19_controller_achievement_owner_gate", WeekNineteenAchievementOwnerGate);
            Case("week19_backup_failure_respects_primary_commit", WeekNineteenBackupFailure);
            Case("week18_probe_arguments_fail_closed_and_hide_read_challenge", WeekEighteenProbeArguments);
            Case("week18_check_store_paths_stay_inside_run_root", WeekEighteenPathIsolation);
            Case("week18_review_and_late_response_require_matching_owner_and_generation", WeekEighteenOwnerGates);
            Case("week18_missing_conflict_directory_is_not_a_review_block", WeekEighteenMissingConflictDirectory);
            Case("week18_controller_reviews_preserved_conflict_and_retries", WeekEighteenControllerConflictReview);
#endif
        }

        static string Report => (failures == 0 ? "PASS" : "FAIL") + Environment.NewLine + string.Join(Environment.NewLine, results) + Environment.NewLine;
        public static int Main(string[] args)
        {
            RunAll(); Console.Write(Report);
            if (args.Length > 0) File.WriteAllText(args[0], Report);
            return failures == 0 ? 0 : 1;
        }
#if UNITY_EDITOR
        sealed class DeferredSavedGameClient : ISavedGameClient, ISavedGameMetadata, IConflictResolver
        {
            public Func<bool> IsCurrent;
            public ConflictCallback Conflict;
            public Action<SavedGameRequestStatus, ISavedGameMetadata> Opened, Committed;
            public Action<SavedGameRequestStatus, byte[]> Read;
            public int Resolves, Choices, Commits;
            public bool IsOpen => true;
            public string Filename => "test";
            public string Description => "";
            public string CoverImageURL => "";
            public TimeSpan TotalTimePlayed => TimeSpan.Zero;
            public DateTime LastModifiedTimestamp => DateTime.MinValue;

            public void OpenWithManualConflictResolution(string filename, DataSource source, bool prefetch,
                Func<bool> isCurrent, ConflictCallback conflict, Action<SavedGameRequestStatus, ISavedGameMetadata> opened)
            { IsCurrent = isCurrent; Conflict = conflict; Opened = opened; }
            public void ReadBinaryData(ISavedGameMetadata metadata, Action<SavedGameRequestStatus, byte[]> read) => Read = read;
            public void CommitUpdate(ISavedGameMetadata metadata, SavedGameMetadataUpdate update, byte[] data,
                Action<SavedGameRequestStatus, ISavedGameMetadata> committed)
            { Commits++; Committed = committed; }
            public void ResolveConflict(ISavedGameMetadata metadata, SavedGameMetadataUpdate update, byte[] data) => Resolves++;
            public void ChooseMetadata(ISavedGameMetadata metadata) => Choices++;
            public void OpenWithManualConflictResolution(string filename, DataSource source, bool prefetch,
                ConflictCallback conflict, Action<SavedGameRequestStatus, ISavedGameMetadata> opened) => throw new NotSupportedException();
            public void OpenWithAutomaticConflictResolution(string filename, DataSource source, ConflictResolutionStrategy strategy,
                Action<SavedGameRequestStatus, ISavedGameMetadata> opened) => throw new NotSupportedException();
            public void ShowSelectSavedGameUI(string title, uint count, bool create, bool delete,
                Action<SelectUIStatus, ISavedGameMetadata> callback) => throw new NotSupportedException();
            public void FetchAllSavedGames(DataSource source, Action<SavedGameRequestStatus, List<ISavedGameMetadata>> callback) => throw new NotSupportedException();
            public void Delete(ISavedGameMetadata metadata) => throw new NotSupportedException();
        }

        static void WeekNineteenLateSdkCallbacks()
        {
            bool current = true;
            int archives = 0, completions = 0;
            var empty = Encoding.UTF8.GetBytes(CollectionStore.EmptyCloudSnapshot());
            var invalid = Encoding.UTF8.GetBytes("invalid snapshot");
            DeferredSavedGameClient Start(bool invalidateOnArchive = false)
            {
                current = true;
                var client = new DeferredSavedGameClient();
                GooglePlayGamesBackend.SynchronizeCollectionWithClient(client, CollectionStore.CreateProbeCloudSnapshot("local"),
                    () => current, (original, unmerged) =>
                    {
                        archives++;
                        if (invalidateOnArchive) current = false;
                        return "local-test-archive";
                    }, result => completions++);
                return client;
            }

            var lateOpen = Start();
            current = false;
            Require(!lateOpen.IsCurrent(), "SDK open did not receive request validity");
            lateOpen.Opened(SavedGameRequestStatus.Success, lateOpen);
            lateOpen.Conflict(lateOpen, lateOpen, empty, lateOpen, empty);
            lateOpen.Conflict(lateOpen, lateOpen, invalid, lateOpen, invalid);
            Require(lateOpen.Read == null && lateOpen.Resolves == 0 && lateOpen.Choices == 0 && archives == 0,
                "invalidated open or conflict started follow-up work");

            var lateRead = Start();
            lateRead.Opened(SavedGameRequestStatus.Success, lateRead);
            current = false;
            lateRead.Read(SavedGameRequestStatus.Success, empty);
            Require(lateRead.Commits == 0, "invalidated read submitted a commit");

            var lateChoice = Start(invalidateOnArchive: true);
            lateChoice.Conflict(lateChoice, lateChoice, invalid, lateChoice, invalid);
            Require(archives == 1 && lateChoice.Choices == 0, "invalidation during archival still chose metadata");

            var active = Start();
            active.Conflict(active, active, empty, active, empty);
            active.Opened(SavedGameRequestStatus.Success, active);
            active.Read(SavedGameRequestStatus.Success, empty);
            Require(active.Resolves == 1 && active.Commits == 1, "current request did not reach resolve and commit");
            current = false;
            active.Committed(SavedGameRequestStatus.Success, active);
            Require(completions == 0, "invalidated callback published completion");

            var activeChoice = Start();
            activeChoice.Conflict(activeChoice, activeChoice, invalid, activeChoice, invalid);
            activeChoice.Opened(SavedGameRequestStatus.Success, activeChoice);
            Require(archives == 2 && activeChoice.Choices == 1 && activeChoice.Read == null && completions == 1,
                "current incompatible conflict did not preserve and report review");
        }

        static void WeekNineteenManualSyncGates()
        {
            bool Allowed(bool owner = true, bool choice = false, bool online = true, bool review = false,
                bool queued = false, bool busy = false, bool blocked = false) =>
                GameServicesController.CanRequestManualSync(owner, choice, online, review, queued, busy, blocked);
            Require(Allowed() && !Allowed(owner: false) && !Allowed(choice: true) && !Allowed(online: false) &&
                !Allowed(review: true) && !Allowed(queued: true) && !Allowed(busy: true) && !Allowed(blocked: true),
                "manual sync admitted a blocked request");
            Require(!GameServicesController.IsCurrentSavedGamesResponse(1, 2, true, "owner", "owner", "owner") &&
                !GameServicesController.IsCurrentSavedGamesResponse(1, 1, true, "other", "other", "owner"),
                "late or different-owner sync callback was accepted");
        }

        sealed class SnapshotSyncBackend : ISavedGamesBackend
        {
            public bool SavedGamesAvailable => true;
            public string ReadSnapshot;
            public void SynchronizeCollection(string snapshot, Func<bool> isCurrent, Func<byte[], byte[], string> preserve, Action<SavedGamesSyncResult> completed)
            {
                bool ok = CollectionStore.TryMergeCloudSnapshots(Encoding.UTF8.GetBytes(snapshot), Encoding.UTF8.GetBytes(ReadSnapshot), out var merged);
                completed(new SavedGamesSyncResult
                {
                    Status = ok ? SavedGamesSyncStatus.Success : SavedGamesSyncStatus.Failed,
                    SnapshotJson = ok ? Encoding.UTF8.GetString(merged) : null
                });
            }
            public void RunSyntheticProbe(string operation, string slot, string nonce, Action<SavedGamesSyncResult> completed) =>
                throw new NotSupportedException();
        }

        static void WeekNineteenAchievementOwnerGate()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "owner-gate-" + Guid.NewGuid().ToString("N"));
            var store = new CollectionStore(Path.Combine(directory, "collection.json"));
            var backend = new Backend();
            double now = 0;
            using (var session = new GameServicesSession(backend, Catalog(), () => store.Total, () => now, () => true))
            {
                var host = new UnityEngine.GameObject("week19-owner-gate");
                try
                {
                    var receiver = host.AddComponent<PrizeReceiver>();
                    var controller = host.AddComponent<GameServicesController>();
                    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    typeof(PrizeReceiver).GetField("<Store>k__BackingField", flags).SetValue(receiver, store);
                    typeof(GameServicesController).GetField("receiver", flags).SetValue(controller, receiver);
                    typeof(GameServicesController).GetField("<Session>k__BackingField", flags).SetValue(controller, session);
                    var tick = typeof(GameServicesController).GetMethod("TickAccountSession", flags);
                    var prepare = typeof(GameServicesController).GetMethod("PrepareAccount", flags);
                    var acquired = typeof(GameServicesController).GetMethod("Acquired", flags);
                    receiver.Acquired += (Action<PrizeIdentity>)Delegate.CreateDelegate(typeof(Action<PrizeIdentity>), controller, acquired);
                    receiver.prizes = Array.Empty<UnityEngine.Rigidbody>();
                    var prize = host.AddComponent<PrizeIdentity>();
                    var entered = typeof(PrizeIdentity).GetProperty("EnteredChute");
                    void Acquire()
                    {
                        prize.Rearm();
                        entered.SetValue(prize, true);
                        receiver.TouchPickupFloor(prize);
                        Require(prize.Delivered, "pickup did not raise the acquisition path");
                    }
                    for (int i = 0; i < 10; i++) Require(store.Commit("guest-" + i, "bear", out _), "guest seed failed");

                    session.SignIn(false);
                    now = 21;
                    tick.Invoke(controller, null);
                    Require(session.State == GameServicesState.TimedOut, "owner gate blocked authentication timeout");
                    session.SignIn(true);
                    backend.CompleteAuth(1, player: "owner-a");
                    tick.Invoke(controller, null);
                    prepare.Invoke(controller, null);
                    tick.Invoke(controller, null);
                    Acquire();
                    Require(controller.NeedsAccountChoice && backend.SendCalls == 0, "unconfirmed guest total sent an achievement");
                    Require(controller.ChooseAccount(false) && store.Total == 0, "keep-separate choice used guest receipts");
                    tick.Invoke(controller, null);
                    Acquire();
                    Require(backend.SendCalls == 0, "keep-separate choice awarded guest progress");

                    string other = CollectionStore.AccountOwnerKey("owner-b");
                    Require(store.ConfirmAccountChoice(other, true, out _), "different owner seed failed");
                    Acquire();
                    Require(backend.SendCalls == 0, "different active owner sent an achievement");
                    Require(store.ConfirmAccountChoice(session.AccountKey, true, out _), "confirmed merge failed");
                    Acquire();
                    Require(backend.SendCalls == 1, "matching and confirmed owner did not send earned achievement");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                    DeleteIsolatedTestTree(directory);
                }
            }
        }

        static void WeekNineteenBackupFailure()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "backup-failure-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "collection.json");
                string backup = path + ".bak";
                Directory.CreateDirectory(backup);
                string sentinel = Path.Combine(backup, "existing.txt");
                File.WriteAllText(sentinel, "preserve");
                var store = new CollectionStore(path);
                Require(store.Commit("committed", "bear", out bool added) && added && store.Total == 1 &&
                    store.Error == null && !string.IsNullOrEmpty(store.BackupWarning), "post-commit backup failure hid committed data");
                Require(new CollectionStore(path).Total == 1 && File.ReadAllText(sentinel) == "preserve",
                    "primary did not survive or blocked backup path was changed");

                string protectedPath = Path.Combine(directory, "protected.json");
                var protectedStore = new CollectionStore(protectedPath);
                Require(protectedStore.Commit("existing", "cat", out _), "primary/backup seed failed");
                Require(protectedStore.Commit("newer-primary", "bear", out _), "distinct primary seed failed");
                byte[] original = File.ReadAllBytes(protectedPath);
                byte[] originalBackup = File.ReadAllBytes(protectedPath + ".bak");
                Require(!original.SequenceEqual(originalBackup), "fixture primary and backup must differ");
                bool injected = false;
                var injection = typeof(CollectionStore).GetProperty("BeforePrimaryCommitForCheck",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                injection.SetValue(protectedStore, (Action)(() =>
                {
                    string staged = Directory.GetFiles(directory, "protected.json.bak.*.tmp").Single();
                    Require(original.SequenceEqual(File.ReadAllBytes(staged)), "previous primary was not staged");
                    Require(originalBackup.SequenceEqual(File.ReadAllBytes(protectedPath + ".bak")), "live backup changed before primary commit");
                    injected = true;
                    throw new IOException("synthetic failure before publishing primary");
                }));
                Require(!protectedStore.Commit("blocked", "bear", out _) && injected && protectedStore.Total == 2 &&
                    protectedStore.Error != null && protectedStore.BackupWarning == null &&
                    original.SequenceEqual(File.ReadAllBytes(protectedPath)) &&
                    originalBackup.SequenceEqual(File.ReadAllBytes(protectedPath + ".bak")),
                    "pre-commit failure changed primary, backup, or in-memory collection");
            }
            finally { DeleteIsolatedTestTree(directory); }
        }

        static void WeekNineteenCollectionRestart()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "week19-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string firstPath = Path.Combine(directory, "first.json");
                string secondPath = Path.Combine(directory, "second.json");
                string owner = CollectionStore.AccountOwnerKey("synthetic-owner");
                string other = CollectionStore.AccountOwnerKey("other-owner");
                var first = new CollectionStore(firstPath);
                var second = new CollectionStore(secondPath);
                foreach (var store in new[] { first, second })
                {
                    Require(store.Commit("shared", "bear", out _), "guest seed failed");
                    Require(store.ConfirmAccountChoice(owner, true, out int copied) && copied == 1, "initial merge failed");
                }

                first = new CollectionStore(firstPath);
                second = new CollectionStore(secondPath);
                Require(first.IsGuestActive && first.Total == 1, "account activated before authentication");
                Require(!first.TryRestoreAccountChoice(other, out _) && first.IsGuestActive, "another owner inherited the choice");
                Require(first.TryRestoreAccountChoice(owner, out bool connected) && connected && first.Total == 1, "confirmed owner did not restore");
                Require(second.TryRestoreAccountChoice(owner, out _), "second owner did not restore");

                string stale = first.ExportActiveCloudSnapshot();
                Require(first.Commit("offline-a", "rabbit", out _) && second.Commit("offline-b", "cat", out _), "offline writes failed");
                var backend = new SnapshotSyncBackend();
                int Sync(CollectionStore store, string returned)
                {
                    backend.ReadSnapshot = returned;
                    int added = -1;
                    backend.SynchronizeCollection(store.ExportActiveCloudSnapshot(), () => true, null, result =>
                    {
                        Require(result.Status == SavedGamesSyncStatus.Success &&
                            store.MergeCloudSnapshot(result.SnapshotJson, out added), "fake SDK result was not applied");
                    });
                    return added;
                }
                Require(Sync(second, stale) == 0 && Sync(first, stale) == 0 && first.Total == 2 && second.Total == 2,
                    "stale SDK read lost local progress or fabricated convergence");
                string beforeB = second.ExportActiveCloudSnapshot();
                Require(Sync(first, beforeB) == 1, "B to A union failed");
                Require(Sync(second, first.ExportActiveCloudSnapshot()) == 1, "A to B union failed");
                Require(Sync(first, beforeB) == 0 &&
                    first.Total == 3 && second.Total == 3 && first.CountFor("cat") == 1 && second.CountFor("rabbit") == 1,
                    "offline arrivals did not converge or replay changed totals");
                Require(first.ConfirmAccountChoice(owner, true, out int reconnected) && reconnected == 0, "reconnecting duplicated guest data");

                first.SetGuestActive();
                Require(first.Commit("new-guest", "rabbit", out _) && first.GuestTotal == 2, "new guest receipt not preserved");
                first = new CollectionStore(firstPath);
                Require(!first.TryRestoreAccountChoice(owner, out _) && first.IsGuestActive, "new guest records bypassed selection");
                Require(first.ConfirmAccountChoice(owner, false, out int separateAdded) && separateAdded == 0, "keep-separate selection failed");
                first = new CollectionStore(firstPath);
                Require(first.TryRestoreAccountChoice(owner, out connected) && !connected && first.Total == 3 && first.GuestTotal == 2,
                    "keep-separate choice or collections did not survive restart");
                Require(first.SetActiveOwner(other) && first.Commit("shared", "cat", out _), "conflicting account seed failed");
                first.SetGuestActive();
                byte[] beforeConflict = File.ReadAllBytes(firstPath);
                Require(!first.ConfirmAccountChoice(other, true, out _) && first.IsGuestActive &&
                    beforeConflict.SequenceEqual(File.ReadAllBytes(firstPath)), "failed merge changed the selection or save");
                first = new CollectionStore(firstPath);
                Require(!first.TryRestoreAccountChoice(other, out _) && first.IsGuestActive, "failed merge persisted a choice");
            }
            finally { DeleteIsolatedTestTree(directory); }
        }

        static void WeekEighteenCollection()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "week18-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string legacyPath = Path.Combine(directory, "collection-v1.json");
            string currentPath = Path.Combine(directory, "collection-v2.json");
            File.WriteAllText(legacyPath, "{\"version\":1,\"receipts\":[{\"ticket\":\"legacy-a\",\"species\":\"rabbit\"},{\"ticket\":\"legacy-b\",\"species\":\"bear\"}]}");
            File.Copy(legacyPath, legacyPath + ".bak");
            var primary = File.ReadAllBytes(legacyPath); var backup = File.ReadAllBytes(legacyPath + ".bak");
            try
            {
                var store = new CollectionStore(currentPath);
                Require(store.Total == 2 && store.CountFor("rabbit") == 1 && store.CountFor("bear") == 1, "legacy records did not migrate intact");
                Require(primary.SequenceEqual(File.ReadAllBytes(legacyPath)) && backup.SequenceEqual(File.ReadAllBytes(legacyPath + ".bak")), "migration modified version 1 source or backup");
                var ownerA = CollectionStore.AccountOwnerKey("account-A"); var ownerB = CollectionStore.AccountOwnerKey("account-B");
                Require(ownerA.Length == 64 && ownerA != "account-A" && ownerA != ownerB, "account namespaces are invalid");
                Require(store.SetActiveOwner(ownerA) && store.Total == 0, "new account did not start in a separate bucket");
                Require(store.Commit("account-a", "cat", out var added) && added, "account receipt did not commit");
                Require(store.MergeGuestIntoActive(out var merged) && merged == 2 && store.Total == 3, "guest merge lost or duplicated receipts");
                Require(store.MergeGuestIntoActive(out merged) && merged == 0 && store.Total == 3, "repeated guest link was not idempotent");
                string cloud = "{\"schema\":1,\"receipts\":[{\"ticket\":\"remote-a\",\"species\":\"bear\"},{\"ticket\":\"account-a\",\"species\":\"cat\"}]}";
                Require(store.MergeCloudSnapshot(cloud, out var cloudAdded) && cloudAdded == 1 && store.Total == 4, "cloud union did not preserve unique receipts");
                Require(store.SetActiveOwner(ownerB) && store.Total == 0, "second account inherited the first account records");
                store.SetGuestActive();
                Require(store.Total == 2, "guest bucket was not preserved after account linking");
                var reopened = new CollectionStore(currentPath);
                Require(reopened.Total == 2 && reopened.SetActiveOwner(ownerA) && reopened.Total == 4, "owner records did not survive reopening");
                Require(!reopened.MergeCloudSnapshot("{\"schema\":1,\"receipts\":[{\"ticket\":\"account-a\",\"species\":\"rabbit\"}]}", out _) && reopened.Total == 4, "ticket/species conflict mutated local progress");
                byte[] conflictA = Encoding.UTF8.GetBytes("{\"schema\":1,\"receipts\":[{\"ticket\":\"same\",\"species\":\"rabbit\"}]}");
                byte[] conflictB = Encoding.UTF8.GetBytes("{\"schema\":1,\"receipts\":[{\"ticket\":\"same\",\"species\":\"bear\"}]}");
                Require(!CollectionStore.TryMergeCloudSnapshots(conflictA, conflictB, out _), "ticket/species conflict was not rejected");
                var archive = reopened.PreserveCloudConflict(ownerA, conflictA, conflictB);
                Require(File.Exists(archive) && !File.ReadAllText(archive).Contains("account-A"), "raw cloud conflict was not preserved without the provider ID");
                Require(reopened.CloudConflictArchivePath(ownerA) == archive, "recovery archive was not discoverable to block automatic retry");
                Require(reopened.HasUnreviewedCloudConflict(ownerA) && reopened.CanAcknowledgeCloudConflictReview(ownerA), "new conflict did not require explicit review");
                bool acknowledged = reopened.AcknowledgeCloudConflictReview(ownerA);
                Require(acknowledged, "review acknowledgement could not be recorded: " + (reopened.Error ?? "no storage error"));
                Require(!reopened.HasUnreviewedCloudConflict(ownerA), "review acknowledgement did not unlock the preserved conflict set");
                Require(File.Exists(archive) && !reopened.AcknowledgeCloudConflictReview(ownerA), "acknowledgement deleted the archive or could be repeated without a new conflict");
                var newerArchive = reopened.PreserveCloudConflict(ownerA, conflictB, conflictA);
                Require(File.Exists(newerArchive) && reopened.HasUnreviewedCloudConflict(ownerA), "a later conflict reused an earlier acknowledgement");
                Require(reopened.AcknowledgeCloudConflictReview(ownerA) && File.Exists(newerArchive), "later conflict review did not preserve its recovery copy");
                string unarchivedBlock = reopened.BlockCloudOwnerForReview(ownerA);
                Require(File.Exists(unarchivedBlock) && reopened.HasUnreviewedCloudConflict(ownerA) && !reopened.CanAcknowledgeCloudConflictReview(ownerA), "failed archive after a prior review reused the old acknowledgement");
                string blocked = reopened.BlockCloudOwnerForReview(ownerB);
                Require(File.Exists(blocked) && reopened.HasUnreviewedCloudConflict(ownerB) && !reopened.CanAcknowledgeCloudConflictReview(ownerB), "missing recovery copy was incorrectly acknowledged");
                string probe = CollectionStore.CreateProbeCloudSnapshot("00112233445566778899aabbccddeeff");
                Require(CollectionStore.ProbeCloudSnapshotMatches(Encoding.UTF8.GetBytes(probe), "00112233445566778899aabbccddeeff"), "synthetic probe nonce was not preserved");
            }
            finally
            {
                DeleteIsolatedTestTree(directory);
            }
        }

        static void LegacyStore()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "week17-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "collection-v1.json");
            string migratedPath = Path.Combine(directory, "collection-v2.json");
            var receipts = Enumerable.Range(0, 231).Select(i => "{\"ticket\":\"test-" + i + "\",\"species\":\"rabbit\"}");
            File.WriteAllText(path, "{\"version\":1,\"receipts\":[" + string.Join(",", receipts) + "]}");
            File.Copy(path, path + ".bak");
            var original = File.ReadAllBytes(path); var backup = File.ReadAllBytes(path + ".bak");
            try
            {
                var store = new CollectionStore(migratedPath);
                var backend = new Backend(); double now = 0;
                using (var session = new GameServicesSession(backend, Catalog(), () => store.Total, () => now, () => true))
                {
                    session.SignIn(false); backend.CompleteAuth(0); session.Tick();
                    foreach (var send in backend.Sends) send.Callback(false);
                    now = 2; session.Tick();
                    foreach (var send in backend.Sends.ToArray()) send.Callback(true);
                    session.RetryAchievements(); session.Tick();
                    Require(store.Total == 231 && store.CountFor("rabbit") == 231 && store.Error == null, "legacy collection changed");
                    Require(original.SequenceEqual(File.ReadAllBytes(path)) && backup.SequenceEqual(File.ReadAllBytes(path + ".bak")), "version 1 primary or backup was changed during migration/sync");
                    Require(File.Exists(migratedPath) && store.Total == 231, "version 1 progress was not migrated to version 2");
                    Require(!File.Exists(path + ".tmp"), "achievement sync created a collection temp file");
                }
            }
            finally
            {
                DeleteIsolatedTestTree(directory);
            }
        }

        static void WeekEighteenProbeArguments()
        {
            const string arg = "--pickdoll-week18-savedgames-probe=";
            const string slot = "pickdoll_week18_test_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            Require(WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "write|" + slot }, true, out var op, out var parsedSlot, out var nonce) &&
                op == "write" && parsedSlot == slot && nonce.Length == 0, "valid A write arguments were rejected");
            Require(WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "read|" + slot }, true, out op, out parsedSlot, out nonce) &&
                op == "read" && parsedSlot == slot && nonce.Length == 0, "B read still requires the private challenge");
            Require(!WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "read|" + slot + "|bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb" }, true, out _, out _, out _), "B could receive the private challenge");
            Require(!WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "read|../collection-v2.json" }, true, out _, out _, out _), "non-dedicated slot path was accepted");
            Require(!WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "read|" + slot, arg + "read|" + slot }, true, out _, out _, out _), "duplicate probe flags were accepted");
            Require(!WeekEighteenSavedGamesProbe.TryParse(new[] { "PickDoll", arg + "read|" + slot }, false, out _, out _, out _), "non-debug probe execution was accepted");
            Require(WeekEighteenSavedGamesProbe.TryParsePayload("observe|" + slot, true, out op, out parsedSlot) && op == "observe" && parsedSlot == slot,
                "valid direct observer payload was rejected");
            Require(!WeekEighteenSavedGamesProbe.TryParsePayload("observe|" + slot, false, out _, out _), "observer operation was accepted on the service command-line path");
            var none = WeekEighteenSavedGamesProbe.DirectIntentDecision.None;
            var observe = WeekEighteenSavedGamesProbe.DirectIntentDecision.Observe;
            var liveWrite = WeekEighteenSavedGamesProbe.DirectIntentDecision.LiveWrite;
            var liveRead = WeekEighteenSavedGamesProbe.DirectIntentDecision.LiveRead;
            var reject = WeekEighteenSavedGamesProbe.DirectIntentDecision.Reject;
            var missingType = WeekEighteenSavedGamesProbe.IntentExtraValueType.Missing;
            var booleanType = WeekEighteenSavedGamesProbe.IntentExtraValueType.Boolean;
            var stringType = WeekEighteenSavedGamesProbe.IntentExtraValueType.String;
            var otherType = WeekEighteenSavedGamesProbe.IntentExtraValueType.Other;
            Require(WeekEighteenSavedGamesProbe.ClassifyIntentExtraValueType("java.lang.Boolean") == booleanType &&
                WeekEighteenSavedGamesProbe.ClassifyIntentExtraValueType("java.lang.String") == stringType &&
                WeekEighteenSavedGamesProbe.ClassifyIntentExtraValueType("java.lang.Integer") == otherType &&
                WeekEighteenSavedGamesProbe.ClassifyIntentExtraValueType(null) == otherType,
                "boxed Java class names were not classified exactly");
            Require(WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(missingType, missingType, missingType),
                "ordinary launch with no probe extras failed boxed-type validation");
            Require(WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, stringType, missingType) &&
                WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, stringType, booleanType),
                "valid marker/data types or an optional typed live flag were rejected");
            Require(!WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(stringType, stringType, missingType) &&
                !WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, booleanType, missingType) &&
                !WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, stringType, stringType) &&
                !WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, stringType, otherType),
                "wrong boxed type for marker, data, or live was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot, false, false, true, false,
                    WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(stringType, stringType, missingType), out _, out _) == reject &&
                WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, null, false, false, true, false,
                    WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, booleanType, missingType), out _, out _) == reject &&
                WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "write|" + slot, true, true, true, false,
                    WeekEighteenSavedGamesProbe.AreDirectIntentExtraTypesValid(booleanType, stringType, stringType), out _, out _) == reject,
                "runtime extra-type validation result did not reject each wrong boxed type");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(false, false, false, null, false, false, true, false, true, out _, out _) == none,
                "ordinary Android launch was treated as a probe request");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot, false, false, false, false, true, out _, out _) == none,
                "non-Development launch was changed by a direct request extra");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot, false, false, true, false, true, out _, out _) == observe,
                "valid observer request was rejected without a live flag");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot, true, false, true, false, true, out _, out _) == observe,
                "valid observer request was rejected with an explicit false live flag");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "write|" + slot, true, true, true, false, true, out _, out _) == liveWrite,
                "valid explicitly live write request was rejected");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "read|" + slot, true, true, true, false, true, out _, out _) == liveRead,
                "valid explicitly live read request was rejected");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "write|" + slot, false, false, true, false, true, out _, out _) == reject,
                "write request without live=true was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "write|" + slot, true, false, true, false, true, out _, out _) == reject,
                "write request with explicit live=false was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "read|" + slot, true, false, true, false, true, out _, out _) == reject,
                "read request with explicit live=false was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot, true, true, true, false, true, out _, out _) == reject,
                "observer request with contradictory live=true was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(false, false, true, "observe|" + slot, false, false, true, false, true, out _, out _) == reject,
                "payload without an explicit marker was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, false, true, "observe|" + slot, false, false, true, false, true, out _, out _) == reject,
                "false request marker was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, false, null, false, false, true, false, true, out _, out _) == reject,
                "marker without payload was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "observe|" + slot + "|extra", false, false, true, false, true, out _, out _) == reject,
                "duplicate or unknown payload fields were accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "unknown|" + slot, true, true, true, false, true, out _, out _) == reject &&
                WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "read|../collection-v2.json", true, true, true, false, true, out _, out _) == reject,
                "unknown operation or non-dedicated slot was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "read|" + slot, true, true, true, true, true, out _, out _) == reject,
                "direct Intent mixed with command-line probe arguments was accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(true, true, true, "read|" + slot, true, true, true, false, false, out _, out _) == reject,
                "malformed extra value types were accepted");
            Require(WeekEighteenSavedGamesProbe.ResolveDirectIntentRequest(false, false, false, null, true, true, true, false, true, out _, out _) == reject,
                "live flag without marker and payload was accepted");
            Require(WeekEighteenSavedGamesProbe.ApplyPreflightResult(liveWrite, false) == reject &&
                WeekEighteenSavedGamesProbe.ApplyPreflightResult(liveRead, false) == reject &&
                WeekEighteenSavedGamesProbe.ApplyPreflightResult(observe, false) == reject,
                "failed root/write preflight did not latch rejection");
            Require(WeekEighteenSavedGamesProbe.SuppressesSceneFor(WeekEighteenSavedGamesProbe.ApplyPreflightResult(liveWrite, false)),
                "failed live preflight could fall through to auth startup");
            Require(WeekEighteenSavedGamesProbe.ApplyPreflightResult(liveWrite, true) == liveWrite &&
                WeekEighteenSavedGamesProbe.ApplyPreflightResult(liveRead, true) == liveRead,
                "successful live preflight changed the selected service operation");
            Require(WeekEighteenSavedGamesProbe.SuppressesSceneFor(observe) && WeekEighteenSavedGamesProbe.SuppressesSceneFor(reject) &&
                !WeekEighteenSavedGamesProbe.SuppressesSceneFor(liveWrite) && !WeekEighteenSavedGamesProbe.SuppressesSceneFor(liveRead) &&
                !WeekEighteenSavedGamesProbe.SuppressesSceneFor(none),
                "scene startup suppression did not match None/Observe/Live/Reject flow");
        }

        static void WeekEighteenPathIsolation()
        {
            Require(WeekSeventeenCheckIsolation.Requested, "runner did not enable isolated storage mode");
            Require(WeekSeventeenCheckIsolation.IsIsolatedPath(WeekSeventeenCheckIsolation.Root), "generated temporary root was rejected");
            Require(WeekSeventeenCheckIsolation.IsPathWithinBase(WeekSeventeenCheckIsolation.Root, WeekSeventeenCheckIsolation.RootBase) &&
                WeekSeventeenCheckIsolation.IsPathWithinBase(Path.Combine(WeekSeventeenCheckIsolation.Root, "diagnostics"), WeekSeventeenCheckIsolation.RootBase),
                "selected root or its diagnostics child escaped the selected base");
            Require(!WeekSeventeenCheckIsolation.IsIsolatedPath(WeekSeventeenCheckIsolation.Root + "-outside") &&
                !WeekSeventeenCheckIsolation.IsIsolatedPath(Path.Combine(WeekSeventeenCheckIsolation.Root, "..", "sibling")),
                "lookalike sibling or parent traversal escaped the isolated run root");
            Require(!WeekSeventeenCheckIsolation.IsPathWithinBase(WeekSeventeenCheckIsolation.RootBase + "-outside", WeekSeventeenCheckIsolation.RootBase) &&
                !WeekSeventeenCheckIsolation.IsPathWithinBase(Path.Combine(WeekSeventeenCheckIsolation.RootBase, "..", "escape"), WeekSeventeenCheckIsolation.RootBase),
                "lookalike sibling or parent traversal escaped the selected base boundary");
            Require(WeekSeventeenCheckIsolation.IsIsolatedPath(CollectionStore.DefaultPath), "default collection path escaped the run root");
            bool rejected = false;
            try { new CollectionStore(Path.Combine(Path.GetTempPath(), "PickDoll-Week18-Escape-" + Guid.NewGuid().ToString("N"), "collection-v2.json")); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "explicit store path outside the current run root was accepted");
            string marker = WeekEighteenSavedGamesProbe.FormatPreflightFailureMarker("pending_write", "app_cache", "UnauthorizedAccessException");
            Require(marker == "stage=pending_write path_category=app_cache exception=UnauthorizedAccessException" &&
                !marker.Contains(WeekSeventeenCheckIsolation.Root) &&
                WeekEighteenSavedGamesProbe.FormatPreflightFailureMarker("/raw/private/path", "/raw/cache", "IOException") ==
                    "stage=unknown path_category=unknown exception=IOException",
                "preflight failure marker did not retain only bounded stage/category/type fields");
        }

        static void WeekEighteenOwnerGates()
        {
            string ownerA = CollectionStore.AccountOwnerKey("gate-account-A");
            string ownerB = CollectionStore.AccountOwnerKey("gate-account-B");
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "owner-gate-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new CollectionStore(Path.Combine(directory, "collection-v2.json"));
                Require(store.SetActiveOwner(ownerA), "test owner could not be selected");
                Require(!store.HasUnreviewedCloudConflict(ownerA) && !store.CanAcknowledgeCloudConflictReview(ownerA), "new owner without conflict files was treated as review-required");
                var left = Encoding.UTF8.GetBytes("{\"schema\":1,\"receipts\":[{\"ticket\":\"gate\",\"species\":\"rabbit\"}]}");
                var right = Encoding.UTF8.GetBytes("{\"schema\":1,\"receipts\":[{\"ticket\":\"gate\",\"species\":\"bear\"}]}");
                Require(store.PreserveCloudConflict(ownerA, left, right).Length > 0, "owner gate conflict was not archived");
                Require(GameServicesController.CanReviewCloudConflict(store, true, ownerA), "matching authenticated owner could not review");
                Require(!GameServicesController.CanReviewCloudConflict(store, false, ownerA), "unauthenticated review was allowed");
                Require(!GameServicesController.CanReviewCloudConflict(store, true, ownerB), "different account could review this owner's conflict");
                Require(GameServicesController.IsCurrentSavedGamesResponse(3, 3, true, ownerA, ownerA, ownerA), "current matching response was rejected");
                Require(!GameServicesController.IsCurrentSavedGamesResponse(2, 3, true, ownerA, ownerA, ownerA), "late response generation was accepted");
                Require(!GameServicesController.IsCurrentSavedGamesResponse(3, 3, true, ownerB, ownerA, ownerA), "account-mismatched response was accepted");
                Require(store.SetActiveOwner(ownerB), "second test owner could not be selected");
                int addedBefore = store.Total;
                bool responseAllowed = GameServicesController.IsCurrentSavedGamesResponse(3, 3, true, ownerB, ownerB, ownerA);
                if (responseAllowed) store.MergeCloudSnapshot("{\"schema\":1,\"receipts\":[{\"ticket\":\"gate\",\"species\":\"rabbit\"}]}", out _);
                Require(!responseAllowed && store.Total == addedBefore,
                    "mismatched or duplicate response altered active local progress");
            }
            finally
            {
                DeleteIsolatedTestTree(directory);
            }
        }

        static void WeekEighteenMissingConflictDirectory()
        {
            string owner = CollectionStore.AccountOwnerKey("missing-conflict-directory");
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "missing-conflict-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new CollectionStore(Path.Combine(directory, "collection-v2.json"));
                Require(store.SetActiveOwner(owner), "test owner could not be selected");
                Require(!store.HasUnreviewedCloudConflict(owner) && !store.CanAcknowledgeCloudConflictReview(owner), "absent conflict directory was treated as an IO error");
                string conflictRoot = Path.Combine(directory, "conflicts");
                Directory.CreateDirectory(conflictRoot);
                File.WriteAllText(Path.Combine(conflictRoot, owner), "not a directory");
                Require(store.HasUnreviewedCloudConflict(owner) && !store.CanAcknowledgeCloudConflictReview(owner), "an IO/path-type error was treated as no conflict");
            }
            finally { DeleteIsolatedTestTree(directory); }
        }

        static void WeekEighteenControllerConflictReview()
        {
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "controller-conflict-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var store = new CollectionStore(Path.Combine(directory, "collection-v2.json"));
            string owner = CollectionStore.AccountOwnerKey("controller-conflict-owner");
            Require(store.SetActiveOwner(owner), "synthetic owner could not be selected");
            var auth = new Backend(); auth.CurrentPlayerId = "controller-conflict-owner";
            var session = new GameServicesSession(auth, Catalog(), () => store.Total, () => 0, () => true);
            session.SignIn(false); auth.CompleteAuth(0, player: "controller-conflict-owner"); session.Tick();
            var gameObject = new UnityEngine.GameObject("week18-controller-check");
            try
            {
                var receiver = gameObject.AddComponent<PrizeReceiver>();
                typeof(PrizeReceiver).GetField("<Store>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(receiver, store);
                var controller = gameObject.AddComponent<GameServicesController>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(GameServicesController).GetField("receiver", flags).SetValue(controller, receiver);
                typeof(GameServicesController).GetField("savedGames", flags).SetValue(controller, new ConflictSyncBackend());
                typeof(GameServicesController).GetField("<Session>k__BackingField", flags).SetValue(controller, session);
                var startSync = typeof(GameServicesController).GetMethod("StartSavedGamesSync", flags);
                startSync.Invoke(controller, null);
                Require(controller.SavedGamesNeedsReview && controller.CanAcknowledgeSavedGamesReview, "preserved conflict did not reach review action");
                Require(!controller.SavedGamesMessage.Contains(owner) && !controller.SavedGamesMessage.Contains(directory), "user message exposed owner or local path");
                Require(!File.Exists(Path.Combine(directory, "conflicts", owner, ".blocked")), "successful archive was incorrectly blocked");
                controller.MainAction();
                Require(!controller.SavedGamesNeedsReview && store.HasUnreviewedCloudConflict(owner) == false, "review action did not acknowledge the archive");
                startSync.Invoke(controller, null);
                object syncBusy = typeof(GameServicesController).GetField("syncBusy", flags).GetValue(controller);
                Require(syncBusy is bool && (bool)syncBusy, "review action did not queue a fresh retry");
                Require(File.Exists(store.CloudConflictArchivePath(owner)), "retry removed the recovery archive");
                // The fake deliberately leaves its second request pending and never writes.
                typeof(GameServicesController).GetField("syncBusy", flags).SetValue(controller, false);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
                session.Dispose();
                DeleteIsolatedTestTree(directory);
            }
        }

        static void DeleteIsolatedTestTree(string directory)
        {
            if (!WeekSeventeenCheckIsolation.IsWithinRunRoot(directory))
                throw new InvalidOperationException("Refusing to clean outside the generated synthetic test root.");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
        public static void RunExpandedAchievementReview()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                !Environment.GetCommandLineArgs().Contains(WeekSeventeenCheckIsolation.Argument))
                throw new InvalidOperationException("Run this review in isolated batch Edit Mode.");
            RunAll();
            Case("issued_achievement_configuration_and_delivery", IssuedAchievementConfiguration);
            Case("expanded_achievement_migration_and_scroll_layout", ExpandedAchievementBook);
            Case("sync_panel_actual_delivery_and_active_owner", AchievementSyncPanel);
            Case("achievement_list_diagnostic_single_refresh_and_owner_isolation", AchievementListDiagnosticCheck);
            Debug.Log(Report);
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static void AchievementListDiagnosticCheck()
        {
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(GameServicesSession).Assembly.GetType("PickDoll.AchievementListDiagnostic");
            var calls = new List<bool>();
            var callbacks = new List<Action<int?, bool?, bool?[]>>();
            var logs = new List<string>();
            bool currentOwner = true;
            double now = 0;
            Action<bool, Action<int?, bool?, bool?[]>> load = (force, done) => { calls.Add(force); callbacks.Add(done); };
            Action CreateTick()
            {
                var probe = Activator.CreateInstance(type, instance, null,
                    new object[] { (Func<bool>)(() => currentOwner), (Func<double>)(() => now), load, (Action<string>)logs.Add }, null);
                return () => type.GetMethod("Tick", instance).Invoke(probe, null);
            }

            var tick = CreateTick();
            tick();
            tick();
            Require(calls.SequenceEqual(new[] { false }), "normal lookup ran more than once");
            now = 1;
            callbacks[0](0, true, new bool?[] { false, null, true });
            callbacks[0](0, true, new bool?[] { false, null, true });
            Require(calls.SequenceEqual(new[] { false, true }), "expected exactly one forced refresh");
            callbacks[1](0, false, new bool?[] { true, true, true });
            tick();
            Require(logs.Count == 2 && logs[0].Contains("stale=True") && logs[0].Contains("species-3:missing") &&
                logs[1].Contains("stale=False") && logs[1].Contains("species-3:unlocked"), "comparison did not retain distinct observations");

            calls.Clear(); callbacks.Clear(); logs.Clear();
            tick = CreateTick();
            tick();
            currentOwner = false;
            callbacks[0](0, false, new bool?[] { true, true, true });
            currentOwner = true;
            tick();
            Require(calls.SequenceEqual(new[] { false }) && logs.Count == 1 && logs[0].Contains("discarded=owner_changed"),
                "previous owner result leaked or started a fresh query");

            calls.Clear(); callbacks.Clear(); logs.Clear();
            tick = CreateTick();
            tick();
            callbacks[0](7, null, null);
            now += 15;
            callbacks[1](0, false, new bool?[] { true, true, true });
            tick();
            Require(calls.SequenceEqual(new[] { false, true }) && logs.Count == 2 &&
                logs[0].Contains("task_code=7") && logs[0].Contains("state=unknown") &&
                logs[1].Contains("discarded=timeout"), "timeout or failure was treated as a valid observation");
        }

        static void AchievementSyncPanel()
        {
            const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = new GameObject("Sync layout fixture", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var safe = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(canvas.transform, false);
            safe.sizeDelta = new Vector2(700, 1400);
            var host = new GameObject("Play Games sync fixture");
            var services = host.AddComponent<GameServicesController>();
            var receiver = host.AddComponent<PrizeReceiver>();
            var panel = host.AddComponent<GameServicesPanel>();
            panel.services = services;
            var store = new CollectionStore(Path.Combine(WeekSeventeenCheckIsolation.Root, "panel-fixture", "collection-v2.json"));
            typeof(PrizeReceiver).GetProperty("Store").SetValue(receiver, store);
            typeof(GameServicesController).GetField("receiver", privateInstance).SetValue(services, receiver);
            var backend = new Backend();
            var catalog = Resources.Load<GameServicesConfiguration>("GameServicesConfiguration").Catalog;
            int total = 11, species = 9;
            bool online = true;
            using var session = new GameServicesSession(backend, catalog, () => total, () => 0, () => online, () => species);
            typeof(GameServicesController).GetProperty("Session").SetValue(services, session);

            typeof(GameServicesPanel).GetMethod("Start", privateInstance).Invoke(panel, null);
            var modal = (RectTransform)typeof(GameServicesPanel).GetField("panel", privateInstance).GetValue(panel);
            modal.gameObject.SetActive(true);
            var list = modal.Find("Achievement sync list").GetComponent<ScrollRect>();
            void Refresh(bool english)
            {
                typeof(GameServicesPanel).GetField("englishMilestones", privateInstance).SetValue(panel, english);
                typeof(GameServicesPanel).GetMethod("Update", privateInstance).Invoke(panel, null);
                Canvas.ForceUpdateCanvases();
            }
            Refresh(false);
            var labels = list.content.GetComponentsInChildren<Text>();
            Require(labels.Length == 10 && labels[7].text.Contains("3종") && labels[7].text.Contains("로그인 필요") &&
                labels[9].text.Contains("12종") && labels[9].text.Contains("미달성"), "guest or species rows are incorrect");

            session.SignIn(false);
            backend.CompleteAuth(0, player: "panel-A");
            Refresh(true);
            Require(labels[7].text.Contains("Switch to account collection") && backend.Sends.Count == 0,
                "unconfirmed account displayed as ready to send");
            Require(store.SetActiveAccount("panel-A"), "could not activate matching collection");
            typeof(GameServicesController).GetMethod("TickAccountSession", privateInstance).Invoke(services, null);
            Refresh(true);
            Require(labels[7].text.Contains("Sending") && labels[8].text.Contains("Sending") &&
                backend.Sends.Select(send => send.Id).SequenceEqual(new[] { catalog.Rules[0].Id, catalog.Rules[7].Id, catalog.Rules[8].Id }),
                "displayed sends do not match the three earned milestones");
            backend.Sends[0].Callback(true);
            backend.Sends[1].Callback(true);
            backend.Sends[2].Callback(false);
            Refresh(true);
            Require(labels[0].text.EndsWith("Synced") && labels[7].text.EndsWith("Synced") &&
                labels[8].text.EndsWith("Waiting to retry") && labels[9].text.EndsWith("Locked"),
                "callback outcomes did not update the matching rows");
            online = false;
            session.Tick();
            Refresh(true);
            Require(labels[8].text.EndsWith("Offline") && labels[7].text.EndsWith("Synced"), "offline rows did not retain completed status");
            Require(store.SetActiveAccount("panel-B"), "could not activate different collection");
            Refresh(false);
            Require(labels[0].text.EndsWith("계정 도감 전환 필요") && labels[7].text.EndsWith("계정 도감 전환 필요"),
                "previous account status leaked into a different collection");
            typeof(GameServicesController).GetField("pendingAccountKey", privateInstance).SetValue(services, session.AccountKey);
            Refresh(false);
            Require(!list.gameObject.activeSelf, "account-choice prompt did not hide achievement statuses");
            typeof(GameServicesController).GetField("pendingAccountKey", privateInstance).SetValue(services, "");

            foreach (var size in new[] { new Vector2(380, 780), new Vector2(540, 900), new Vector2(780, 730), new Vector2(1060, 680) })
            {
                safe.sizeDelta = size;
                foreach (bool english in new[] { false, true })
                {
                    Refresh(english);
                    Require(list.viewport.rect.height < list.content.rect.height && list.verticalScrollbar,
                        "achievement list did not scroll");
                    for (int end = 0; end <= 1; end++)
                    {
                        list.verticalNormalizedPosition = end;
                        Canvas.ForceUpdateCanvases();
                        var row = labels[end == 0 ? 9 : 0].rectTransform;
                        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(list.viewport, row);
                        Require(bounds.min.y >= list.viewport.rect.yMin - 1 && bounds.max.y <= list.viewport.rect.yMax + 1,
                            "scroll endpoint clips a row at " + size);
                    }
                    foreach (var label in labels)
                    {
                        var rect = label.rectTransform.rect;
                        var settings = label.GetGenerationSettings(rect.size);
                        settings.resizeTextForBestFit = false;
                        settings.fontSize = label.resizeTextMinSize;
                        float height = new TextGenerator().GetPreferredHeight(label.text, settings) / label.pixelsPerUnit;
                        Require(height <= rect.height + 1, "sync row cannot fit at " + size + ": " + label.text);
                    }
                }
                Debug.Log("PICKDOLL_ACHIEVEMENT_SYNC_LAYOUT_PASS " + size);
            }
        }

        static void IssuedAchievementConfiguration()
        {
            var configuration = Resources.Load<GameServicesConfiguration>("GameServicesConfiguration");
            Require(configuration && configuration.IsConfigured && configuration.applicationId == "363534134272",
                "Play Games configuration or App ID changed");
            var expected = new[]
            {
                (10, false, "CgkIgNjKosoKEAIQAQ"),
                (20, false, "CgkIgNjKosoKEAIQAg"),
                (50, false, "CgkIgNjKosoKEAIQAw"),
                (100, false, "CgkIgNjKosoKEAIQBw"),
                (200, false, "CgkIgNjKosoKEAIQCw"),
                (500, false, "CgkIgNjKosoKEAIQCA"),
                (1000, false, "CgkIgNjKosoKEAIQCg"),
                (3, true, "CgkIgNjKosoKEAIQCQ"),
                (6, true, "CgkIgNjKosoKEAIQBg"),
                (12, true, "CgkIgNjKosoKEAIQBQ")
            };
            var catalog = configuration.Catalog;
            Require(catalog.Rules.Select(rule => (rule.Threshold, rule.DistinctSpecies, rule.Id)).SequenceEqual(expected),
                "resource has an incorrect or duplicate achievement ID");

            foreach (var (threshold, distinct, id) in expected)
            {
                int total = distinct ? 1000 : threshold - 1;
                int species = distinct ? threshold - 1 : 12;
                var backend = new Backend();
                using var session = new GameServicesSession(backend, catalog, () => total, () => 0, () => true, () => species);
                session.SignIn(false);
                backend.CompleteAuth(0);
                session.Tick();
                Require(!backend.Sends.Any(send => send.Id == id), "sent before threshold: " + id);
                if (distinct) species++; else total++;
                session.Tick(false);
                Require(!backend.Sends.Any(send => send.Id == id), "sent while owner gate was closed: " + id);
                session.Tick();
                session.Tick();
                Require(backend.Sends.Count(send => send.Id == id) == 1, "expected one send at threshold: " + id);
            }
        }

        static void ExpandedAchievementBook()
        {
            const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            EditorSceneManager.OpenScene("Assets/PickDoll/Scenes/Week21.unity");
            var book = UnityEngine.Object.FindAnyObjectByType<CollectionBook>();
            var species = book.models.Select(body => body.GetComponent<PrizeIdentity>().SpeciesId).ToArray();
            Require(species.Length == 12 && species.Distinct().Count() == 12, "fixture does not use the current catalog");
            string directory = Path.Combine(WeekSeventeenCheckIsolation.Root, "expanded-achievement-review");
            Directory.CreateDirectory(directory);
            string legacyPath = Path.Combine(directory, "collection-v1.json");
            string storePath = Path.Combine(directory, "collection-v2.json");
            var receipts = Enumerable.Range(0, 999).Select(i => new CollectionStore.Receipt
                { ticket = "legacy-" + i, species = species[i % 11] }).ToArray();
            string legacy = "{\"version\":1,\"receipts\":[" + string.Join(",", receipts.Select(receipt => JsonUtility.ToJson(receipt))) + "]}";
            File.WriteAllText(legacyPath, legacy);
            var store = new CollectionStore(storePath);
            var storeProperty = typeof(PrizeReceiver).GetProperty("Store");
            storeProperty.SetValue(book.receiver, store);
            var canvas = new GameObject("Achievement layout fixture", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var safe = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(canvas.transform, false);

            // Build the production UI in Edit Mode, with only the isolated receipt store attached.
            typeof(CollectionBook).GetMethod("Awake", privateInstance).Invoke(book, null);
            var modal = (RectTransform)typeof(CollectionBook).GetField("modal", privateInstance).GetValue(book);
            modal.gameObject.SetActive(true);
            typeof(CollectionBook).GetMethod("SetAchievements", privateInstance).Invoke(book, new object[] { true });
            void Refresh() => typeof(CollectionBook).GetMethod("RefreshAchievements", privateInstance).Invoke(book, null);
            var list = modal.Find("Collection achievements/Achievement list").GetComponent<ScrollRect>();
            var icons = list.content.GetComponentsInChildren<RawImage>();
            Require(icons.Length == 10 && icons.All(icon => icon.texture), "missing badge art");
            Require(icons.Skip(3).All(icon => icon.texture.width == 512 && icon.texture.height == 512),
                "new badge dimensions changed");
            Require(icons[5].color == Color.white && icons[6].color != Color.white && icons[9].color != Color.white,
                "legacy receipts did not load with correct boundary progress");
            Require(store.Commit("legacy-1", species[1], out bool duplicate) && !duplicate && store.Total == 999,
                "duplicate receipt advanced progress");
            Require(store.Commit("new-species", species[11], out bool added) && added, "new receipt failed");
            Refresh();
            Require(icons.All(icon => icon.color == Color.white), "1000 total or 12 species did not unlock at exact threshold");

            storeProperty.SetValue(book.receiver, new CollectionStore(storePath));
            Refresh();
            Require(icons.All(icon => icon.color == Color.white) && File.ReadAllText(legacyPath) == legacy,
                "restart lost progress or migration modified legacy data");
            store = book.receiver.Store;
            Require(store.SetActiveAccount("achievement-fixture-B"), "account switch failed");
            Require(store.Commit("removed-species", "not-in-catalog", out added) && added, "unknown-species fixture failed");
            Refresh();
            Require(icons.All(icon => icon.color != Color.white), "guest achievements carried over to the account");
            Require((int)typeof(CollectionBook).GetProperty("CollectedSpecies", privateInstance).GetValue(book) == 0,
                "unknown catalog ID counted as a discovered species");
            store.SetGuestActive();
            Refresh();
            Require(icons.All(icon => icon.color == Color.white), "guest achievements did not restore");

            foreach (var size in new[] { new Vector2(720, 1500), new Vector2(730, 1900), new Vector2(1040, 1340), new Vector2(1220, 1330) })
            {
                safe.sizeDelta = size;
                Canvas.ForceUpdateCanvases();
                Require(list.content.childCount == 10 && list.verticalScrollbar && list.viewport.rect.height > 112,
                    "achievement list is unavailable at " + size);
                bool overflows = list.content.rect.height > list.viewport.rect.height;
                list.verticalNormalizedPosition = overflows ? 0 : 1;
                Canvas.ForceUpdateCanvases();
                var last = (RectTransform)list.content.GetChild(9);
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(list.viewport, last);
                Require(bounds.min.y >= list.viewport.rect.yMin - 1 && bounds.max.y <= list.viewport.rect.yMax + 1,
                    "last row is clipped at the scroll endpoint " + size);
                list.verticalNormalizedPosition = 1;
                Canvas.ForceUpdateCanvases();
                var first = (RectTransform)list.content.GetChild(0);
                bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(list.viewport, first);
                Require(bounds.min.y >= list.viewport.rect.yMin - 1 && bounds.max.y <= list.viewport.rect.yMax + 1,
                    "first row is clipped at the start " + size);
                var rules = Catalog().Rules;
                foreach (bool english in new[] { false, true })
                {
                    typeof(CollectionBook).GetField("achievementsInEnglish", privateInstance).SetValue(book, english);
                    typeof(CollectionBook).GetField("displayedTotal", privateInstance).SetValue(book, -1);
                    Refresh();
                    for (int index = 0; index < rules.Count; index++)
                    {
                        var labels = list.content.GetChild(index).GetComponentsInChildren<Text>();
                        labels[0].text = rules[index].DisplayTitle(english);
                        labels[1].text = rules[index].Description(english);
                        foreach (var label in labels)
                        {
                            var rect = label.rectTransform.rect;
                            var settings = label.GetGenerationSettings(rect.size);
                            settings.resizeTextForBestFit = false;
                            settings.fontSize = label.resizeTextMinSize;
                            float height = new TextGenerator().GetPreferredHeight(label.text, settings) / label.pixelsPerUnit;
                            Require(height <= rect.height + 1, "label cannot fit at " + size + ": " + label.text);
                        }
                    }
                }
                Debug.Log("PICKDOLL_ACHIEVEMENT_LAYOUT_PASS " + size + " viewport=" + list.viewport.rect.size +
                    (overflows ? " scroll endpoints; Korean/English" : " all rows visible; Korean/English"));
            }
        }

        [UnityEditor.MenuItem("PickDoll/Week 17/Validate Game Services")]
        public static void Run()
        {
            RunAll();
            string directory = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Builds/Week17/Checks");
            Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "session-logic.txt"), Report);
            UnityEngine.Debug.Log(Report);
            if (failures == 0) UnityEngine.Debug.Log("PICKDOLL_WEEK17_SERVICES_CHECKS_PASS");
            if (UnityEngine.Application.isBatchMode) UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
#endif
    }
}
