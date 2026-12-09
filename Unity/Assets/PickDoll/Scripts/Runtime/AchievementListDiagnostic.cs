using System;
using System.Linq;
using UnityEngine;

namespace PickDoll
{
#if UNITY_EDITOR || (UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC)
    internal sealed class AchievementListDiagnostic
    {
        internal const string IntentExtra = "pickdoll.achievementListDiagnostic";
        internal static readonly int[] Thresholds = { 10, 3, 6 };
        static readonly string[] Keys = { "total-10", "species-3", "species-6" };
        const double Timeout = 15;
        readonly Func<bool> isCurrent;
        readonly Func<double> clock;
        readonly Action<bool, Action<int?, bool?, bool?[]>> load;
        readonly Action<string> log;
        int phase;
        double started;

        internal AchievementListDiagnostic(Func<bool> isCurrent, Func<double> clock,
            Action<bool, Action<int?, bool?, bool?[]>> load, Action<string> log)
        {
            this.isCurrent = isCurrent;
            this.clock = clock;
            this.load = load;
            this.log = log;
        }

        internal void Tick()
        {
            if (phase == 3) return;
            if (!isCurrent()) { Abort("owner_changed"); return; }
            if (phase == 0) Begin(false);
            else if (clock() - started >= Timeout) Abort("timeout");
        }

        void Begin(bool force)
        {
            int request = force ? 2 : 1;
            phase = request;
            started = clock();
            load(force, (code, stale, states) =>
            {
                if (phase != request) return;
                if (!isCurrent()) { Abort("owner_changed"); return; }
                if (clock() - started >= Timeout) { Abort("timeout"); return; }
                string match = states == null ? "unknown" : string.Join(",", Keys.Select((key, index) =>
                    key + ":" + (states[index] == null ? "missing" : states[index] == true ? "unlocked" : "locked")));
                log($"force={(force ? 1 : 0)} elapsed_ms={(long)((clock() - started) * 1000)} " +
                    $"task_code={code?.ToString() ?? "unknown"} stale={stale?.ToString() ?? "unknown"} state={match}");
                if (force) phase = 3;
                else Begin(true);
            });
        }

        void Abort(string reason)
        {
            log($"phase={phase} elapsed_ms={(phase == 0 ? 0 : (long)((clock() - started) * 1000))} discarded={reason}");
            phase = 3;
        }
    }
#endif

#if UNITY_EDITOR || (UNITY_ANDROID && PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC)
    internal static class AndroidAchievementListDiagnostic
    {
        internal static bool IsRequested()
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity.Call<AndroidJavaObject>("getIntent");
                return intent.Call<string>("getStringExtra", AchievementListDiagnostic.IntentExtra) == "compare";
            }
            catch (Exception) { return false; }
        }

        internal static void Load(string[] ids, bool force, Action<int?, bool?, bool?[]> result)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var games = new AndroidJavaClass("com.google.android.gms.games.PlayGames");
                using var client = games.CallStatic<AndroidJavaObject>("getAchievementsClient", activity);
                using var task = client.Call<AndroidJavaObject>("load", force);
                using var registration = task.Call<AndroidJavaObject>("addOnCompleteListener", new Listener(ids, result));
            }
            catch (Exception) { result(null, null, null); }
        }

        sealed class Listener : AndroidJavaProxy
        {
            readonly string[] ids;
            readonly Action<int?, bool?, bool?[]> callback;
            internal Listener(string[] ids, Action<int?, bool?, bool?[]> callback)
                : base("com.google.android.gms.tasks.OnCompleteListener")
            {
                this.ids = ids;
                this.callback = callback;
            }

            public void onComplete(AndroidJavaObject task)
            {
                int? code = null;
                bool? stale = null;
                bool?[] states = null;
                try
                {
                    using (task)
                    {
                        if (task.Call<bool>("isSuccessful"))
                        {
                            code = 0;
                            using var data = task.Call<AndroidJavaObject>("getResult");
                            stale = data.Call<bool>("isStale");
                            using var buffer = data.Call<AndroidJavaObject>("get");
                            if (buffer != null)
                            {
                                try
                                {
                                    var read = new bool?[ids.Length];
                                    int count = buffer.Call<int>("getCount");
                                    for (int index = 0; index < count; index++)
                                    {
                                        using var item = buffer.Call<AndroidJavaObject>("get", index);
                                        int match = Array.IndexOf(ids, item.Call<string>("getAchievementId"));
                                        if (match >= 0) read[match] = item.Call<int>("getState") == 0;
                                    }
                                    states = read;
                                }
                                finally { buffer.Call("release"); }
                            }
                        }
                        else if (!task.Call<bool>("isCanceled"))
                        {
                            using var error = task.Call<AndroidJavaObject>("getException");
                            code = error?.Call<int>("getStatusCode");
                        }
                        else code = 16; // CommonStatusCodes.CANCELED.
                    }
                }
                catch (Exception) { states = null; }
                // JNI Tasks listeners can finish on Android's UI thread.
#if UNITY_ANDROID
                GooglePlayGames.OurUtils.PlayGamesHelperObject.RunOnGameThread(() => callback(code, stale, states));
#else
                callback(code, stale, states);
#endif
            }
        }
    }
#endif
}
