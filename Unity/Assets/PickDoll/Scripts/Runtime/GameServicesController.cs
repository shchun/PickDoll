using UnityEngine;

namespace PickDoll
{
    [DefaultExecutionOrder(275)]
    public sealed class GameServicesController : MonoBehaviour
    {
        public static bool DiagnosticsPathIsIsolated => !WeekSeventeenCheckIsolation.Requested ||
            WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath);
        public GameServicesConfiguration configuration;
        public GameServicesSession Session { get; private set; }
        PrizeReceiver receiver;
        bool appPaused, focused = true, initiallyAttempted;
        GameServicesState lastState;

        void Start()
        {
            receiver = GetComponent<ClawCycle>().receiver;
            receiver.Initialize();
            if (!configuration) configuration = Resources.Load<GameServicesConfiguration>("GameServicesConfiguration");
            Session = new GameServicesSession(new GooglePlayGamesBackend(configuration),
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
            if (!appPaused && focused && !initiallyAttempted)
            { initiallyAttempted = true; Session.SignIn(false); }
            Session.Tick();
            if (lastState != Session.State)
            {
                lastState = Session.State;
                LocalDiagnostics.Write("game_services", "state=" + lastState); // No player ID or credentials.
            }
        }
        void Acquired(PrizeIdentity prize) => Session?.Tick();
        public void SignInOrRetry()
        {
            if (Session == null) return;
            if (Session.IsAuthenticated) Session.RetryAchievements(); else Session.SignIn(true);
        }
        void UpdatePause() => Session?.SetPaused(appPaused || !focused);
        void OnApplicationPause(bool value) { appPaused = value; UpdatePause(); }
        void OnApplicationFocus(bool value) { focused = value; UpdatePause(); }
        void OnDestroy()
        {
            if (receiver) receiver.Acquired -= Acquired;
            Session?.Dispose();
        }
    }
}
