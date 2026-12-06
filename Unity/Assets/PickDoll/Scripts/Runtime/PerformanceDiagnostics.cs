using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace PickDoll
{
    // Bounded, local-only foreground measurements. Never sends device or player data.
    [DefaultExecutionOrder(300)]
    public sealed class PerformanceDiagnostics : MonoBehaviour
    {
        [Serializable] public sealed class Summary
        {
            public string version, platform, device;
            public int frames, pauses, resumes, exceptions, missingJoints, thermalStatus = -1;
            public float activeSeconds, meanFps, p50Ms, p95Ms, maxMs, allocatedMb, peakAllocatedMb, maxAnchorErrorMm, batteryC = -1;
        }
        public Summary Measurements { get; } = new Summary();
        readonly int[] histogram = new int[512];
        ClawCycle cycle;
        double nextFlush, warmup;
        bool paused, focused = true, disabled, started;
        public string OutputDirectory => WeekSeventeenCheckIsolation.Requested
            ? WeekSeventeenCheckIsolation.PerformanceDirectory : Path.Combine(Application.persistentDataPath, "performance");
        public string CsvPath => Path.Combine(OutputDirectory, "current.csv");
        void Start()
        {
            if (WeekSeventeenCheckIsolation.SuppressSceneStartup) return;
            WeekSeventeenCheckIsolation.RequireIsolatedPath(OutputDirectory, "performance diagnostics");
            cycle = GetComponent<ClawCycle>(); warmup = Time.realtimeSinceStartupAsDouble + 10; nextFlush = warmup + 10;
            Measurements.version = Application.version; Measurements.platform = Application.platform.ToString();
            Measurements.device = SystemInfo.deviceModel;
            try
            {
                Directory.CreateDirectory(OutputDirectory);
                if (File.Exists(CsvPath)) File.Copy(CsvPath, Path.Combine(OutputDirectory, "previous.csv"), true);
                File.WriteAllText(CsvPath, "utc,active_seconds,frames,mean_fps,p50_ms,p95_ms,max_ms,unity_allocated_mb,thermal_status,battery_c,max_anchor_error_mm\n");
            }
            catch (Exception e) { Disable(e); }
            Application.logMessageReceived += Log;
            started = true;
        }
        void Log(string message, string stack, LogType type)
        { if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error) Measurements.exceptions++; }
        void LateUpdate()
        {
            if (!started || WeekSeventeenCheckIsolation.SuppressSceneStartup || disabled || paused || !focused || Time.realtimeSinceStartupAsDouble < warmup) return;
            float dt = Time.unscaledDeltaTime; if (dt <= 0) return;
            var m = Measurements; m.frames++; m.activeSeconds += dt; m.maxMs = Mathf.Max(m.maxMs, dt * 1000);
            histogram[Mathf.Clamp((int)(dt * 1000), 0, histogram.Length - 1)]++;
            foreach (var finger in cycle.ActiveFingers)
            {
                if (!finger || !finger.connectedBody) { m.missingJoints++; continue; }
                m.maxAnchorErrorMm = Mathf.Max(m.maxAnchorErrorMm, ClawDiagnostics.AnchorError(finger) * 1000);
            }
            if (Time.realtimeSinceStartupAsDouble >= nextFlush) { nextFlush = Time.realtimeSinceStartupAsDouble + 10; Flush(); }
        }
        float Percentile(float fraction)
        {
            if (Measurements.frames == 0) return 0;
            int count = 0, target = Mathf.CeilToInt(Measurements.frames * fraction);
            for (int i = 0; i < histogram.Length; i++) { count += histogram[i]; if (count >= target) return i + 1; }
            return 0;
        }
        public void Flush()
        {
            if (!started || WeekSeventeenCheckIsolation.SuppressSceneStartup || disabled) return;
            try
            {
                var m = Measurements; m.meanFps = m.activeSeconds > 0 ? m.frames / m.activeSeconds : 0;
                m.p50Ms = Percentile(.5f); m.p95Ms = Percentile(.95f);
                m.allocatedMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f); m.peakAllocatedMb = Mathf.Max(m.peakAllocatedMb, m.allocatedMb);
                DeviceReadings(m);
                Directory.CreateDirectory(OutputDirectory);
                if (File.Exists(CsvPath) && new FileInfo(CsvPath).Length > 64 * 1024)
                { File.Copy(CsvPath, Path.Combine(OutputDirectory, "previous.csv"), true); File.WriteAllText(CsvPath, "utc,active_seconds,frames,mean_fps,p50_ms,p95_ms,max_ms,unity_allocated_mb,thermal_status,battery_c,max_anchor_error_mm\n"); }
                File.AppendAllText(CsvPath, string.Format(CultureInfo.InvariantCulture,
                    "{0},{1:F1},{2},{3:F2},{4:F1},{5:F1},{6:F1},{7:F1},{8},{9:F1},{10:F3}\n",
                    DateTimeOffset.UtcNow.ToString("O"), m.activeSeconds, m.frames, m.meanFps, m.p50Ms, m.p95Ms, m.maxMs, m.allocatedMb, m.thermalStatus, m.batteryC, m.maxAnchorErrorMm));
                File.WriteAllText(Path.Combine(OutputDirectory, "summary.json"), JsonUtility.ToJson(m, true));
            }
            catch (Exception e) { Disable(e); }
        }
        static void DeviceReadings(Summary m)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    using (var power = activity.Call<AndroidJavaObject>("getSystemService", "power"))
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        if (version.GetStatic<int>("SDK_INT") >= 29) m.thermalStatus = power.Call<int>("getCurrentThermalStatus");
                    using (var filter = new AndroidJavaObject("android.content.IntentFilter", "android.intent.action.BATTERY_CHANGED"))
                    using (var battery = activity.Call<AndroidJavaObject>("registerReceiver", null, filter))
                    { int temperature = battery.Call<int>("getIntExtra", "temperature", -1); m.batteryC = temperature >= 0 ? temperature / 10f : -1; }
                }
            }
            catch (AndroidJavaException) { /* Unsupported readings remain -1. */ }
#endif
        }
        void Disable(Exception e) { disabled = true; Debug.LogWarning("Performance diagnostics unavailable: " + e.GetType().Name); }
        void OnApplicationPause(bool value)
        {
            if (!started || WeekSeventeenCheckIsolation.SuppressSceneStartup) return;
            paused = value;
            if (value) { Measurements.pauses++; Flush(); }
            else { Measurements.resumes++; warmup = Time.realtimeSinceStartupAsDouble + 1; }
        }
        void OnApplicationFocus(bool value) { if (!started || WeekSeventeenCheckIsolation.SuppressSceneStartup) return; focused = value; if (value) warmup = Time.realtimeSinceStartupAsDouble + 1; }
        void OnApplicationQuit() { if (started && !WeekSeventeenCheckIsolation.SuppressSceneStartup) Flush(); }
        void OnDestroy() { if (started) Application.logMessageReceived -= Log; }
    }
}
