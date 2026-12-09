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
    public enum MilestoneSyncState { Locked, WaitingForSetup, WaitingForSignIn, Pending, Sending, RetryWaiting, RetryRequired, Sent, WaitingForOwner, Offline }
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
            public readonly bool DistinctSpecies;
            public readonly string Title;
            public string Badge => DistinctSpecies ? "achievement-species-" + Threshold : "achievement-" + Threshold;
            public Rule(int threshold, string id, string title, bool distinctSpecies = false)
            {
                Threshold = threshold;
                Id = (id ?? "").Trim();
                Title = title;
                DistinctSpecies = distinctSpecies;
            }

            public string DisplayTitle(bool english) => !english ? Title : DistinctSpecies
                ? $"Collect {Threshold} different plushies" : $"Collect {Threshold} plushies";

            public string Description(bool english) => english
                ? (DistinctSpecies ? $"Collect {Threshold} different plush species." : $"Collect {Threshold} plushies in total.")
                : (DistinctSpecies ? $"서로 다른 인형을 {Threshold}종 획득하세요." : $"인형을 누적 {Threshold}개 획득하세요.");

            public int Progress(int total, int species) => DistinctSpecies ? species : total;
        }

        internal const int FirstThreshold = 10, SecondThreshold = 20, ThirdThreshold = 50;
        readonly Rule[] legacyRules;
        readonly Rule[] rules;
        public IReadOnlyList<Rule> Rules => Array.AsReadOnly(rules);
        public bool IsConfigured { get; }
        public AchievementCatalog(string ten, string twenty, string fifty, string hundred = "", string twoHundred = "",
            string fiveHundred = "", string thousand = "", string speciesThree = "", string speciesSix = "", string speciesTwelve = "")
        {
            legacyRules = new[]
            {
                new Rule(FirstThreshold, ten, "인형 10개 수집"),
                new Rule(SecondThreshold, twenty, "인형 20개 수집"),
                new Rule(ThirdThreshold, fifty, "인형 50개 수집")
            };
            IsConfigured = legacyRules.All(r => r.Id.Length > 0) &&
                legacyRules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == legacyRules.Length;
            rules = legacyRules.Concat(new[]
            {
                new Rule(100, hundred, "인형 100개 수집"),
                new Rule(200, twoHundred, "인형 200개 수집"),
                new Rule(500, fiveHundred, "인형 500개 수집"),
                new Rule(1000, thousand, "인형 1000개 수집"),
                new Rule(3, speciesThree, "서로 다른 인형 3종", true),
                new Rule(6, speciesSix, "서로 다른 인형 6종", true),
                new Rule(12, speciesTwelve, "서로 다른 인형 12종", true)
            }).ToArray();
        }

        internal IEnumerable<Rule> DeliveryRules()
        {
            foreach (var rule in legacyRules) yield return rule;
            foreach (var rule in rules.Skip(legacyRules.Length))
                if (rule.Id.Length > 0 && rules.Count(other => other.Id == rule.Id) == 1)
                    yield return rule;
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
        readonly Func<int> count, speciesCount;
        readonly Func<double> clock;
        readonly Func<bool> online;
        readonly Delivery[] deliveries;
        int authGeneration;
#if UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC && !UNITY_EDITOR
        internal int AuthenticationGeneration => authGeneration;
#endif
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
        public IReadOnlyList<AchievementCatalog.Rule> Milestones { get; }
        public bool HasPendingAchievements => deliveries.Any(d => !d.Sent && HasEarned(d.Rule));

        public GameServicesSession(IGameServicesBackend backend, AchievementCatalog catalog,
            Func<int> count, Func<double> clock, Func<bool> online, Func<int> speciesCount = null)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            this.speciesCount = speciesCount ?? (() => 0);
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.online = online ?? throw new ArgumentNullException(nameof(online));
            Milestones = catalog.Rules;
            deliveries = catalog.DeliveryRules().Select(r => new Delivery { Rule = r }).ToArray();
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

        public MilestoneSyncState MilestoneState(int threshold, bool allowAchievementSends = true)
        {
            var delivery = deliveries.FirstOrDefault(d => d.Rule.Threshold == threshold);
            var rule = delivery?.Rule ?? Milestones.First(r => r.Threshold == threshold);
            if (!HasEarned(rule)) return MilestoneSyncState.Locked;
            if (delivery == null || !CanSignIn) return MilestoneSyncState.WaitingForSetup;
            if (!authenticated) return MilestoneSyncState.WaitingForSignIn;
            if (!allowAchievementSends) return MilestoneSyncState.WaitingForOwner;
            if (delivery.Sent) return MilestoneSyncState.Sent;
            if (State == GameServicesState.Offline) return MilestoneSyncState.Offline;
            if (delivery.InFlight) return MilestoneSyncState.Sending;
            if (delivery.Attempts >= MaxSendAttempts) return MilestoneSyncState.RetryRequired;
            return clock() < delivery.NextAttempt ? MilestoneSyncState.RetryWaiting : MilestoneSyncState.Pending;
        }

        bool HasEarned(AchievementCatalog.Rule rule) =>
            (rule.DistinctSpecies ? speciesCount() : Total) >= rule.Threshold;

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
                if (!allowAchievementSends || !online() || delivery.Sent || delivery.InFlight || !HasEarned(delivery.Rule) ||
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
