using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PickDoll
{
    public enum GameServicesAvailability { Ready, SetupRequired, Unsupported }
    public enum GameSignInResult { Success, Cancelled, Failed }
    public enum GameServicesState { Guest, SetupRequired, Unsupported, SigningIn, SignedIn, Offline, Cancelled, Failed, TimedOut }
    public enum MilestoneSyncState { Locked, WaitingForSetup, WaitingForSignIn, Pending, Sending, RetryWaiting, RetryRequired, Sent }
    public enum SavedGamesSyncStatus { Success, Unavailable, Failed }
    public sealed class SavedGamesSyncResult
    {
        public SavedGamesSyncStatus Status;
        public string SnapshotJson, Error, ProbeChallenge;
        public byte[] ObservedPayload;
        public int CloudReceiptCountBeforeSync = -1;
        public bool RequiresReview;
        // True only when the conflict callback returned a durable local recovery archive.
        public bool RecoveryArchivePreserved;
        // The bundled SDK does not expose whether a successful read came from server or cache.
        public bool ServerReadConfirmed;
        public bool SaveRequestAccepted;

        public string LocalSyncStatus(bool newerProgressPending)
        {
            string status = SaveRequestAccepted
                ? "Saved Games accepted the save request."
                : "Saved Games snapshot compared with local progress.";
            if (newerProgressPending) status += " Newer local progress is pending.";
            return status + " Other devices are not verified.";
        }
    }

    // Implementations deliver callbacks on the game thread. Neither this interface nor
    // the session can write collection receipts, counts, or credentials.
    public interface IGameServicesBackend
    {
        GameServicesAvailability Availability { get; }
        string CurrentPlayerId { get; }
        void SignIn(bool interactive, Action<GameSignInResult, string> completed);
        void UnlockAchievement(string achievementId, Action<bool> completed);
    }

    public interface ISavedGamesBackend
    {
        bool SavedGamesAvailable { get; }
        void SynchronizeCollection(string localSnapshotJson, Func<bool> isCurrent, Func<byte[], byte[], string> preserveConflict, Action<SavedGamesSyncResult> completed);
        void RunSyntheticProbe(string operation, string slot, string nonce, Action<SavedGamesSyncResult> completed);
    }

    public sealed class AchievementCatalog
    {
        public sealed class Rule
        {
            public readonly int Threshold;
            public readonly string Id;
            public Rule(int threshold, string id) { Threshold = threshold; Id = (id ?? "").Trim(); }
        }
        internal const int FirstThreshold = 10, SecondThreshold = 20, ThirdThreshold = 50;
        readonly Rule[] rules;
        public IReadOnlyList<Rule> Rules => Array.AsReadOnly(rules);
        public bool IsConfigured { get; }
        public AchievementCatalog(string ten, string twenty, string fifty)
        {
            rules = new[] { new Rule(FirstThreshold, ten), new Rule(SecondThreshold, twenty), new Rule(ThirdThreshold, fifty) };
            IsConfigured = rules.All(r => r.Id.Length > 0) && rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == rules.Length;
        }
    }

    public sealed class GameServicesSession : IDisposable
    {
        const double SignInTimeout = 20, SendTimeout = 15;
        const int MaxSendAttempts = 3; // First attempt and at most two automatic retries.
        sealed class Delivery
        {
            public AchievementCatalog.Rule Rule;
            public bool Sent, InFlight;
            public int Attempts, Generation;
            public double Deadline, NextAttempt;
        }
        readonly IGameServicesBackend backend;
        readonly AchievementCatalog catalog;
        readonly Func<int> count;
        readonly Func<double> clock;
        readonly Func<bool> online;
        readonly Delivery[] deliveries;
        int authGeneration;
        double signInDeadline, pausedAt;
        bool authenticated, paused, disposed;
        string playerId = ""; // Session memory only; never logged or persisted.
        public GameServicesState State { get; private set; } = GameServicesState.Guest;
        public int Total => Math.Max(0, count());
        public bool IsAuthenticated => authenticated && !disposed;
        public string AccountKey => IsAuthenticated ? AccountOwnerKey(playerId) : "";

        internal static string AccountOwnerKey(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return "";
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(playerId.Trim())).Select(b => b.ToString("x2")));
        }
        public bool CanSignIn => !disposed && catalog.IsConfigured && backend.Availability == GameServicesAvailability.Ready;
        public IReadOnlyList<AchievementCatalog.Rule> Milestones => catalog.Rules;

        public GameServicesSession(IGameServicesBackend backend, AchievementCatalog catalog,
            Func<int> count, Func<double> clock, Func<bool> online)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.online = online ?? throw new ArgumentNullException(nameof(online));
            deliveries = catalog.Rules.Select(r => new Delivery { Rule = r }).ToArray();
            RefreshAvailability();
        }

        bool RefreshAvailability()
        {
            if (backend.Availability == GameServicesAvailability.Unsupported)
            { State = GameServicesState.Unsupported; return false; }
            if (!catalog.IsConfigured || backend.Availability != GameServicesAvailability.Ready)
            { State = GameServicesState.SetupRequired; return false; }
            return true;
        }

        public void SignIn(bool interactive)
        {
            if (disposed || paused || State == GameServicesState.SigningIn || !RefreshAvailability()) return;
            if (!online()) { State = GameServicesState.Offline; return; }
            if (authenticated) { RetryAchievements(); return; }
            State = GameServicesState.SigningIn;
            int generation = ++authGeneration;
            signInDeadline = clock() + SignInTimeout;
            try { backend.SignIn(interactive, (result, id) => CompleteSignIn(generation, result, id)); }
            catch (Exception) { CompleteSignIn(generation, GameSignInResult.Failed, ""); }
        }

        void CompleteSignIn(int generation, GameSignInResult result, string id)
        {
            if (disposed || generation != authGeneration || State != GameServicesState.SigningIn) return;
            if (result == GameSignInResult.Success && !string.IsNullOrWhiteSpace(id))
            {
                if (!string.Equals(playerId, id, StringComparison.Ordinal))
                    foreach (var delivery in deliveries) Reset(delivery);
                playerId = id;
                authenticated = true;
                State = online() ? GameServicesState.SignedIn : GameServicesState.Offline;
            }
            else
            {
                authenticated = false;
                State = result == GameSignInResult.Cancelled ? GameServicesState.Cancelled : GameServicesState.Failed;
            }
        }

        static void Reset(Delivery delivery)
        {
            delivery.Sent = delivery.InFlight = false;
            delivery.Attempts = 0; delivery.NextAttempt = 0; delivery.Generation++;
        }

        // Used when an account is invalidated or the owning scene is torn down. It
        // invalidates callbacks; it does not claim to sign out the device's Google account.
        public void InvalidateAuthentication()
        {
            if (disposed) return;
            authGeneration++; authenticated = false; playerId = "";
            foreach (var delivery in deliveries) Reset(delivery);
            State = GameServicesState.Guest;
            RefreshAvailability();
        }

        public void SetPaused(bool value)
        {
            if (disposed || paused == value) return;
            if (value) pausedAt = clock();
            else
            {
                // Account-selection UI can pause the app. Time spent there must not
                // consume authentication/transport timeout budgets on return.
                double elapsed = Math.Max(0, clock() - pausedAt);
                if (State == GameServicesState.SigningIn) signInDeadline += elapsed;
                foreach (var delivery in deliveries) if (delivery.InFlight) delivery.Deadline += elapsed;
            }
            paused = value;
        }

        public void RetryAchievements()
        {
            if (disposed) return;
            foreach (var delivery in deliveries)
                if (!delivery.Sent && !delivery.InFlight) { delivery.Attempts = 0; delivery.NextAttempt = 0; delivery.Generation++; }
        }

        public MilestoneSyncState MilestoneState(int threshold)
        {
            var delivery = deliveries.First(d => d.Rule.Threshold == threshold);
            if (Total < threshold) return MilestoneSyncState.Locked;
            if (delivery.Sent) return MilestoneSyncState.Sent;
            if (!CanSignIn) return MilestoneSyncState.WaitingForSetup;
            if (!authenticated) return MilestoneSyncState.WaitingForSignIn;
            if (delivery.InFlight) return MilestoneSyncState.Sending;
            if (delivery.Attempts >= MaxSendAttempts) return MilestoneSyncState.RetryRequired;
            return clock() < delivery.NextAttempt ? MilestoneSyncState.RetryWaiting : MilestoneSyncState.Pending;
        }

        internal bool IsCurrentPlatformAccount()
        {
            if (!IsAuthenticated) return false;
            try { return string.Equals(playerId, backend.CurrentPlayerId, StringComparison.Ordinal); }
            catch (Exception) { return false; }
        }

        public void Tick(bool allowAchievementSends = true)
        {
            if (disposed || paused) return;
            double now = clock();
            if (State == GameServicesState.SigningIn && now >= signInDeadline)
            { authGeneration++; State = GameServicesState.TimedOut; }
            if (!authenticated) return;
            try
            {
                if (!string.Equals(playerId, backend.CurrentPlayerId, StringComparison.Ordinal))
                { InvalidateAuthentication(); return; }
            }
            catch (Exception) { InvalidateAuthentication(); State = GameServicesState.Failed; return; }
            State = online() ? GameServicesState.SignedIn : GameServicesState.Offline;
            foreach (var delivery in deliveries)
            {
                if (delivery.InFlight && now >= delivery.Deadline)
                    CompleteDelivery(delivery, authGeneration, delivery.Generation, false);
                if (!allowAchievementSends || !online() || delivery.Sent || delivery.InFlight || Total < delivery.Rule.Threshold ||
                    delivery.Attempts >= MaxSendAttempts || now < delivery.NextAttempt) continue;
                delivery.Attempts++; delivery.InFlight = true; delivery.Deadline = now + SendTimeout;
                int auth = authGeneration, attempt = ++delivery.Generation;
                try { backend.UnlockAchievement(delivery.Rule.Id, success => CompleteDelivery(delivery, auth, attempt, success)); }
                catch (Exception) { CompleteDelivery(delivery, auth, attempt, false); }
            }
        }

        void CompleteDelivery(Delivery delivery, int auth, int attempt, bool success)
        {
            if (disposed || !authenticated || auth != authGeneration || attempt != delivery.Generation || !delivery.InFlight) return;
            delivery.InFlight = false;
            delivery.Generation++; // Late or repeated completion cannot acknowledge a later attempt.
            delivery.Sent = success;
            if (!success) delivery.NextAttempt = clock() + (delivery.Attempts == 1 ? 2 : 5);
        }

        public void Dispose()
        {
            if (disposed) return;
            InvalidateAuthentication(); disposed = true;
        }
    }
}
