using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PickDoll
{
    // Opt-in real-time exercise. The normal app never starts this driver.
    public sealed class WeekSixteenSoak : MonoBehaviour
    {
        static bool? requested;
        public static bool Requested => requested ?? (requested = ReadRequest()).Value;
        static bool ReadRequest()
        {
            if (Environment.GetCommandLineArgs().Contains("--pickdoll-week16-soak")) return true;
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                return intent.Call<bool>("getBooleanExtra", "pickdoll.soak", false);
#else
            return false;
#endif
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Activate() { if (!WeekSeventeenCheckIsolation.ManualPlayRequested && !WeekEighteenSavedGamesProbe.DirectIntentRequest && Requested) { Application.runInBackground = true; new GameObject("Week16 Soak").AddComponent<WeekSixteenSoak>(); } }
        ClawCycle cycle;
        PerformanceDiagnostics performance;
        Rigidbody target;
        double began, nextRound, cycleBegan, nextAim;
        int attempts, completed, timeouts;
        bool inCycle, finished;
        float duration = 1800;
        int previousSleepTimeout;
        string Output => Path.Combine(Application.persistentDataPath, "performance", "soak.json");
        [Serializable] sealed class Result
        {
            public string status, version, testStore;
            public float elapsedSeconds;
            public int attempts, completedCycles, timeouts, collected;
            public PerformanceDiagnostics.Summary performance;
        }
        void Start()
        {
            previousSleepTimeout = Screen.sleepTimeout; Screen.sleepTimeout = SleepTimeout.NeverSleep;
            cycle = FindAnyObjectByType<ClawCycle>(); performance = cycle.GetComponent<PerformanceDiagnostics>();
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                duration = Mathf.Clamp(intent.Call<int>("getIntExtra", "pickdoll.soak.seconds", 1800), 30, 3600);
#endif
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith("--soak-seconds=") && float.TryParse(arg.Substring(15), out float seconds)) duration = Mathf.Clamp(seconds, 30, 3600);
            began = Time.realtimeSinceStartupAsDouble; nextRound = began + 60; nextAim = began + 3;
            LocalDiagnostics.Write("soak_start", "isolated_store=" + CollectionStore.DefaultPath + " duration=" + duration);
            if (!performance) { Debug.LogError("Soak needs performance diagnostics"); Application.Quit(1); }
        }
        void Update()
        {
            if (finished || !performance) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - began >= duration) { Finish(); return; }
            if (inCycle)
            {
                if (cycle.Phase == ClawCycle.Stage.Ready) { completed++; inCycle = false; nextAim = now + 1; }
                else if (now - cycleBegan > 25) { timeouts++; cycle.machine.ResetPosition("soak_timeout"); inCycle = false; }
                return;
            }
            if (cycle.Busy || now < nextAim) return;
            if (now >= nextRound) { cycle.machine.ResetPosition("soak_round"); target = null; nextRound = now + 60; nextAim = now + 2; return; }
            if (!target || target.GetComponent<PrizeIdentity>().Delivered || target.position.y < .60f)
                target = cycle.prizes.Where(p => !p.GetComponent<PrizeIdentity>().Delivered && p.position.y > .60f && Mathf.Abs(p.position.x) < .46f && Mathf.Abs(p.position.z) < .46f).OrderBy(_ => UnityEngine.Random.value).FirstOrDefault();
            if (!target) { nextRound = now; return; }
            var goal = new Vector2(Mathf.Clamp(target.position.x, -cycle.machine.travelLimit, cycle.machine.travelLimit), Mathf.Clamp(target.position.z, -cycle.machine.travelLimit, cycle.machine.travelLimit));
            var delta = goal - cycle.machine.Aim;
            if (delta.magnitude > .012f) cycle.machine.SetAnalog(Vector2.ClampMagnitude(delta * 10, 1));
            else
            {
                cycle.machine.ReleaseControls();
                if (!cycle.CanPress) { target = null; nextRound = now; return; }
                cycle.Press(); attempts++; inCycle = true; cycleBegan = now; target = null;
            }
        }
        void Finish()
        {
            finished = true; Screen.sleepTimeout = previousSleepTimeout; cycle.machine.ReleaseControls(); performance.Flush();
            var m = performance.Measurements;
            bool ok = completed >= (duration >= 1800 ? 30 : 1) && m.activeSeconds >= duration * .85f && timeouts == 0 && m.missingJoints == 0 && m.maxAnchorErrorMm <= 15 && m.exceptions == 0;
            var result = new Result { status = ok ? "PASS" : "FAIL", version = Application.version, testStore = CollectionStore.DefaultPath,
                elapsedSeconds = (float)(Time.realtimeSinceStartupAsDouble - began), attempts = attempts, completedCycles = completed, timeouts = timeouts, collected = cycle.receiver.Count, performance = m };
            Directory.CreateDirectory(Path.GetDirectoryName(Output)); File.WriteAllText(Output, JsonUtility.ToJson(result, true));
            Debug.Log("PICKDOLL_WEEK16_SOAK_" + result.status); Application.Quit(ok ? 0 : 1);
        }
        void OnDestroy() { if (!finished) Screen.sleepTimeout = previousSleepTimeout; }
    }
}
