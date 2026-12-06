using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PickDoll
{
    // Resolved before any scene component's Awake/Start can read user preferences
    // or write persistent diagnostics. The UI check deliberately uses memory-only
    // preferences and one fresh isolated directory for every run; Android Development
    // runs use the application's private cache directory.
    public static class WeekSeventeenCheckIsolation
    {
        static readonly string[] args = Environment.GetCommandLineArgs();
        public const string Argument = "--pickdoll-week17-check";
        static bool requested, probeRequested;
        static string root, rootBase, rootPathCategory = "os_temp", rootFailureType = "";
        static bool rootSelectionFailed;
#if UNITY_ANDROID && !UNITY_EDITOR
        static bool authSceneBlocked;
#endif
        static WeekSeventeenCheckIsolation()
        {
            WeekEighteenSavedGamesProbe.InitializeDirectIntentRequest();
            requested = args.Contains(Argument) || WeekEighteenSavedGamesProbe.IsolationRequested;
            probeRequested = WeekEighteenSavedGamesProbe.IsolationRequested;
            try { root = CreateRoot(); }
            catch (Exception e)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (requested && Debug.isDebugBuild)
                {
                    rootSelectionFailed = true;
                    rootFailureType = e.GetType().Name;
                    root = "";
                }
                else throw;
#else
                throw;
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InitializeBeforeSceneAwake()
        {
            if (!WeekEighteenSavedGamesProbe.PrepareDirectIntentRequest()) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (WeekEighteenSavedGamesProbe.ResolvedIntentDecision == WeekEighteenSavedGamesProbe.DirectIntentDecision.AuthDiagnostic)
            {
                BlockAuthStartupScene();
                return;
            }
#endif
            Application.Quit();
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        static void BlockAuthStartupScene()
        {
            string stage = "root_discovery";
            try
            {
                // First-scene objects are considered inactive in this hook.
                // Discover them directly without requiring an active Scene.
                var roots = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include)
                    .Where(obj => obj.scene.IsValid() && obj.scene.buildIndex == 0 && obj.transform.parent == null)
                    .ToArray();
                if (roots.Length == 0) { FailAuthStartup(stage); return; }

                stage = "root_deactivation";
                foreach (var sceneRoot in roots) sceneRoot.SetActive(false);
                if (roots.Any(obj => obj.activeSelf)) { FailAuthStartup(stage); return; }
                authSceneBlocked = true;
            }
            catch { FailAuthStartup(stage); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartAuthDiagnostic()
        {
            if (!authSceneBlocked) return;
            authSceneBlocked = false;
            try
            {
                var host = new GameObject("Week18 auth diagnostic");
                if (!host.AddComponent<WeekEighteenAuthDiagnostic>())
                    FailAuthStartup("bootstrap");
            }
            catch { FailAuthStartup("bootstrap"); }
        }

        static void FailAuthStartup(string stage)
        {
            Debug.LogWarning("PICKDOLL_WEEK18_AUTH_DIAGNOSTIC status=scene_block_failed stage=" + stage);
            Application.Quit(1);
        }
#endif
        static string CreateRoot()
        {
            const string prefix = "--pickdoll-week17-run=";
#if UNITY_ANDROID && !UNITY_EDITOR
            bool useAndroidCache = requested && Debug.isDebugBuild;
            if (useAndroidCache) rootPathCategory = "app_cache";
#endif
            string option = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            Guid run = Guid.Empty;
            if (!probeRequested && option != null && !Guid.TryParseExact(option.Substring(prefix.Length), "N", out run))
                throw new ArgumentException("Invalid Week17 check run ID");
            if (probeRequested || option == null) run = Guid.NewGuid();
            string basePath;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (useAndroidCache)
            {
                basePath = GetCanonicalAndroidCacheDirectory();
            }
            else
#endif
            {
                rootPathCategory = "os_temp";
                basePath = Path.GetFullPath(Path.GetTempPath());
            }
            rootBase = NormalizeDirectory(basePath);
            return NormalizeDirectory(Path.Combine(rootBase, "PickDoll-Week17-" + run.ToString("N")));
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        static string GetCanonicalAndroidCacheDirectory()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var cache = activity.Call<AndroidJavaObject>("getCacheDir"))
            {
                if (cache == null) throw new InvalidOperationException("Android cache directory unavailable");
                string path = cache.Call<string>("getCanonicalPath");
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("Android cache path unavailable");
                return path;
            }
        }
#endif
        static string NormalizeDirectory(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        public static string RootBase => rootBase;
        public static string RootPathCategory => rootPathCategory;
        public static bool RootSelectionFailed => rootSelectionFailed;
        public static string RootFailureType => rootFailureType;
        public static bool Requested => requested;
        public static bool SuppressSceneStartup => WeekEighteenSavedGamesProbe.SuppressSceneStartup;
        public static string RunId => requested && !string.IsNullOrEmpty(root) ? Path.GetFileName(root).Substring("PickDoll-Week17-".Length) : "";
        public static string Root => root;
        public static string DiagnosticsDirectory => System.IO.Path.Combine(root, "diagnostics");
        public static string PerformanceDirectory => System.IO.Path.Combine(root, "performance");
        public static bool IsIsolatedPath(string path)
        {
            return requested && IsWithinRunRoot(path);
        }
        public static bool IsWithinRunRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full;
            try { full = CanonicalizeIsolatedPath(path); }
            catch { return false; }
            if (string.IsNullOrEmpty(root)) return false;
            string boundary;
            string canonicalRoot;
            try { canonicalRoot = CanonicalizeIsolatedPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch { return false; }
            boundary = canonicalRoot + Path.DirectorySeparatorChar;
            return string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), canonicalRoot, PathComparison) ||
                full.StartsWith(boundary, PathComparison);
        }
        public static bool IsPathWithinBase(string path, string basePath)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(basePath)) return false;
            try
            {
                string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string parent = Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return string.Equals(full, parent, PathComparison) ||
                    full.StartsWith(parent + Path.DirectorySeparatorChar, PathComparison);
            }
            catch { return false; }
        }
        static StringComparison PathComparison
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return StringComparison.Ordinal;
#else
                return StringComparison.OrdinalIgnoreCase;
#endif
            }
        }
        public static string CanonicalizeIsolatedPath(string path)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var file = new AndroidJavaObject("java.io.File", path))
                return file.Call<string>("getCanonicalPath");
#else
            return Path.GetFullPath(path);
#endif
        }
        public static bool IsReparsePointIfPresent(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            FileSystemInfo info = Directory.Exists(path) ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
            return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        public static void RequireIsolatedPath(string path, string kind)
        {
            if (requested && !IsIsolatedPath(path))
                throw new InvalidOperationException("Week17 check refused outside isolated run root: " + kind);
        }
    }
}
