#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;

namespace PickDoll
{
    // Poll Java Tasks on the Unity thread. No listener can run after timeout or exit.
    public sealed class WeekEighteenAuthDiagnostic : MonoBehaviour
    {
        const double TimeoutSeconds = 20;
        const double InteractiveTimeoutSeconds = 60;
        AndroidJavaObject task;
        double deadline;
        bool interactive, checkingPlayer, finished;

        void Start()
        {
            Application.runInBackground = true;
            var decision = WeekEighteenSavedGamesProbe.ResolvedIntentDecision;
            if (!WeekEighteenSavedGamesProbe.IsAuthDiagnostic(decision))
            {
                Finish("auth_error", 1);
                return;
            }
            interactive = decision == WeekEighteenSavedGamesProbe.DirectIntentDecision.AuthInteractive;
            deadline = Time.realtimeSinceStartupAsDouble + (interactive ? InteractiveTimeoutSeconds : TimeoutSeconds);
            try
            {
                using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var sdk = new AndroidJavaClass("com.google.android.gms.games.PlayGamesSdk"))
                    sdk.CallStatic("initialize", activity);
                task = StartTask("getGamesSignInClient", interactive ? "signIn" : "isAuthenticated");
            }
            catch { Finish("auth_error", 1); }
        }

        static AndroidJavaObject StartTask(string clientMethod, string taskMethod)
        {
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var games = new AndroidJavaClass("com.google.android.gms.games.PlayGames"))
            using (var client = games.CallStatic<AndroidJavaObject>(clientMethod, activity))
                return client.Call<AndroidJavaObject>(taskMethod);
        }

        void Update()
        {
            if (finished) return;
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Finish(checkingPlayer ? "player_timeout" : "auth_timeout", 1);
                return;
            }
            try
            {
                if (task == null) { Fail(); return; }
                if (!task.Call<bool>("isComplete")) return;
                if (task.Call<bool>("isCanceled"))
                    Finish(checkingPlayer ? "player_canceled" : "auth_canceled", 1);
                else if (!task.Call<bool>("isSuccessful")) Fail();
                else if (checkingPlayer) Finish("player_success", 0);
                else
                {
                    bool authenticated;
                    using (var result = task.Call<AndroidJavaObject>("getResult"))
                        authenticated = result.Call<bool>("isAuthenticated");
                    if (!authenticated) { Finish("auth_false", 0); return; }
                    if (interactive) { Finish("auth_true", 0); return; }
                    Report("auth_true");
                    DisposeTask();
                    checkingPlayer = true;
                    task = StartTask("getPlayersClient", "getCurrentPlayer");
                }
            }
            catch { Fail(); }
        }

        void Fail() => Finish(checkingPlayer ? "player_error" : "auth_error", 1);

        static void Report(string status) =>
            Debug.Log("PICKDOLL_WEEK18_AUTH_DIAGNOSTIC status=" + status);

        void Finish(string status, int exitCode)
        {
            if (finished) return;
            finished = true;
            Report(status);
            try { DisposeTask(); }
            finally { Application.Quit(exitCode); }
        }

        void DisposeTask()
        {
            var previous = task;
            task = null;
            previous?.Dispose();
        }

        void OnDestroy() => DisposeTask();
    }
}
#endif
