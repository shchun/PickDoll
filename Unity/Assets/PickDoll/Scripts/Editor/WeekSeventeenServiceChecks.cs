using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
                    Require(f.Backend.SendCalls == 3 && f.Session.Milestones.All(r => f.Session.MilestoneState(r.Threshold) == MilestoneSyncState.Sent), "synchronous completion duplicated deliveries");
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
#if UNITY_EDITOR
            Case("legacy_v1_primary_and_backup_remain_byte_identical", LegacyStore);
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
        static void LegacyStore()
        {
            string directory = Path.Combine(Path.GetTempPath(), "PickDoll-Week17-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "collection-v1.json");
            var receipts = Enumerable.Range(0, 231).Select(i => "{\"ticket\":\"test-" + i + "\",\"species\":\"rabbit\"}");
            File.WriteAllText(path, "{\"version\":1,\"receipts\":[" + string.Join(",", receipts) + "]}");
            File.Copy(path, path + ".bak");
            var original = File.ReadAllBytes(path); var backup = File.ReadAllBytes(path + ".bak");
            try
            {
                var store = new CollectionStore(path);
                var backend = new Backend(); double now = 0;
                using (var session = new GameServicesSession(backend, Catalog(), () => store.Total, () => now, () => true))
                {
                    session.SignIn(false); backend.CompleteAuth(0); session.Tick();
                    foreach (var send in backend.Sends) send.Callback(false);
                    now = 2; session.Tick();
                    foreach (var send in backend.Sends.ToArray()) send.Callback(true);
                    session.RetryAchievements(); session.Tick();
                    Require(store.Total == 231 && store.CountFor("rabbit") == 231 && store.Error == null, "legacy collection changed");
                    Require(original.SequenceEqual(File.ReadAllBytes(path)) && backup.SequenceEqual(File.ReadAllBytes(path + ".bak")), "primary or backup was written by achievement sync");
                    Require(!File.Exists(path + ".tmp"), "achievement sync created a collection temp file");
                }
            }
            finally { File.Delete(path); File.Delete(path + ".bak"); Directory.Delete(directory); }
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
