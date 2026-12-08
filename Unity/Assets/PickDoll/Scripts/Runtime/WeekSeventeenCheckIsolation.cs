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
#if (PICKDOLL_WEEK21_MANUAL_PLAYER || PICKDOLL_WEEK21_INPUT_PLAYER) && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const string ManualPlayWeek = "21";
#else
        const string ManualPlayWeek = "20";
#endif
        public const string ManualPlayArgument = "--pickdoll-week" + ManualPlayWeek + "-manual-play";
#if PICKDOLL_WEEK21_INPUT_PLAYER && DEVELOPMENT_BUILD && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const string ManualPlayRootPrefix = "PickDoll-Week21-Input-";
        const string ManualPlayLogPrefix = "PICKDOLL_WEEK21_INPUT_CHECK";
        internal static bool WindowsInputReady => manualPlayReady;
        internal static Vector2Int WindowsInputSize { get; private set; }
#else
        const string ManualPlayRootPrefix = "PickDoll-Week" + ManualPlayWeek + "-";
        const string ManualPlayLogPrefix = "PICKDOLL_WEEK" + ManualPlayWeek + "_MANUAL_PLAY";
#endif
#if (PICKDOLL_WEEK20_MANUAL_PLAYER || PICKDOLL_WEEK21_MANUAL_PLAYER || (PICKDOLL_WEEK21_INPUT_PLAYER && DEVELOPMENT_BUILD)) && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const bool WindowsManualPlayRequested = true;
#else
        const bool WindowsManualPlayRequested = false;
#endif
        public static bool ManualPlayRequested => WindowsManualPlayRequested || WeekTwentyTwoPoseFixture.Requested || GuestPlayRequested;
        internal const string GuestPlayExtra = "pickdoll.week23.guest";
        internal static bool GuestPlayRequested { get; private set; }
        static bool guestPlayValid, guestPlayReady;

        internal static bool IsValidGuestPlayRequest(bool enabled, bool conflict, string[] launchArgs) =>
            enabled && !conflict && !launchArgs.Any(a => a.StartsWith("--pickdoll-", StringComparison.Ordinal));

        // Called during intent inspection, before the isolated root is chosen.
        internal static void InspectGuestPlayIntent(bool enabled, bool conflict)
        {
            GuestPlayRequested = true;
            guestPlayValid = IsValidGuestPlayRequest(enabled, conflict, args);
        }
        static bool manualPlayReady, poseReady;
        internal static bool PoseFixtureActive => WeekTwentyTwoPoseFixture.Requested && poseReady;
        static bool requested, probeRequested;
        static string root, rootBase, rootPathCategory = "os_temp", rootFailureType = "";
        static bool rootSelectionFailed;
#if UNITY_ANDROID && !UNITY_EDITOR
        static bool authBootstrapPending;
#endif
        static WeekSeventeenCheckIsolation()
        {
            if (WindowsManualPlayRequested)
            {
                requested = true;
                PrepareManualPlay();
                return;
            }
            WeekEighteenSavedGamesProbe.InitializeDirectIntentRequest();
            requested = args.Contains(Argument) || WeekEighteenSavedGamesProbe.IsolationRequested || ManualPlayRequested;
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

        static void PrepareManualPlay()
        {
            // Keep every other PickDoll automation path out of this manual session.
#if PICKDOLL_WEEK21_INPUT_PLAYER && DEVELOPMENT_BUILD && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            WindowsInputSize = WeekTwentyOneInputReview.ParseSize(args);
            if (!Debug.isDebugBuild || WindowsInputSize == Vector2Int.zero) return;
#else
            if (!Debug.isDebugBuild || args.Count(a => a == ManualPlayArgument) != 1 ||
                args.Any(a => a.StartsWith("--pickdoll-", StringComparison.Ordinal) && a != ManualPlayArgument))
                return;
#endif
            try
            {
                rootBase = NormalizeDirectory(Path.GetTempPath());
                root = NormalizeDirectory(Path.Combine(rootBase, ManualPlayRootPrefix + Guid.NewGuid().ToString("N")));
                if (!IsPathWithinBase(root, rootBase) || Directory.Exists(root) || File.Exists(root))
                    return;
                Directory.CreateDirectory(root);
                manualPlayReady = !IsReparsePointIfPresent(root);
            }
            catch (Exception)
            {
                root = "";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InitializeBeforeSceneAwake()
        {
            if (WindowsManualPlayRequested)
            {
                if (manualPlayReady) Debug.Log(ManualPlayLogPrefix + " root=" + root);
                else
                {
                    Debug.LogError(ManualPlayLogPrefix + " rejected");
                    Application.Quit(1);
                }
                return;
            }
            if (GuestPlayRequested || WeekTwentyTwoPoseFixture.Requested)
            {
                string session = GuestPlayRequested ? "week23-guest" : "week22-pose";
                string logPrefix = GuestPlayRequested ? "PICKDOLL_WEEK23_GUEST" : "PICKDOLL_WEEK22_POSE";
                bool valid = GuestPlayRequested ? guestPlayValid : WeekTwentyTwoPoseFixture.Valid;
                try
                {
                    if (!valid || WeekEighteenSavedGamesProbe.IsolationRequested ||
                        rootSelectionFailed || rootPathCategory != "app_cache" || !IsIsolatedPath(root) ||
                        !IsPathWithinBase(root, rootBase) || Directory.Exists(root) || File.Exists(root))
                        throw new InvalidOperationException("Invalid or conflicting Android manual session request.");
                    Directory.CreateDirectory(root);
                    if (IsReparsePointIfPresent(root)) throw new InvalidOperationException("Invalid Android manual session directory.");
                    using (File.Open(Path.Combine(root, session + "-session"), FileMode.CreateNew)) { }
                    guestPlayReady = GuestPlayRequested;
                    poseReady = !GuestPlayRequested;
                    Debug.Log(logPrefix + "_READY root=" + root);
                }
                catch (Exception e)
                {
                    Debug.LogError(logPrefix + "_REJECTED " + e.GetType().Name);
                    Application.Quit(1);
                }
                return;
            }
            if (!WeekEighteenSavedGamesProbe.PrepareDirectIntentRequest()) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (WeekEighteenSavedGamesProbe.IsAuthDiagnostic(WeekEighteenSavedGamesProbe.ResolvedIntentDecision))
            {
                // Preflight has latched the decision that guards gameplay startup.
                authBootstrapPending = true;
                return;
            }
#endif
            Application.Quit();
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartAuthDiagnostic()
        {
            if (!authBootstrapPending) return;
            authBootstrapPending = false;
            try
            {
                var host = new GameObject("Week18 auth diagnostic");
                if (!host.AddComponent<WeekEighteenAuthDiagnostic>())
                    FailAuthStartup();
            }
            catch { FailAuthStartup(); }
        }

        static void FailAuthStartup()
        {
            Debug.LogWarning("PICKDOLL_WEEK18_AUTH_DIAGNOSTIC status=scene_block_failed stage=bootstrap");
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
        public static bool SuppressSceneStartup => WindowsManualPlayRequested ? !manualPlayReady :
            GuestPlayRequested ? !guestPlayReady :
            WeekTwentyTwoPoseFixture.Requested ? !poseReady : WeekEighteenSavedGamesProbe.SuppressSceneStartup;
        public static string RunId => requested && !string.IsNullOrEmpty(root) ? Path.GetFileName(root).Substring((WindowsManualPlayRequested ? ManualPlayRootPrefix : "PickDoll-Week17-").Length) : "";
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
                throw new InvalidOperationException("Isolated session refused path outside its run root: " + kind);
        }
    }
}
