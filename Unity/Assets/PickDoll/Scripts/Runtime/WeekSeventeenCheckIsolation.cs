using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PickDoll
{
    // Resolved before any scene component's Awake/Start can read user preferences
    // or write persistent diagnostics. The UI check deliberately uses memory-only
    // preferences and one fresh OS temporary directory for every run.
    public static class WeekSeventeenCheckIsolation
    {
        static readonly string[] args = Environment.GetCommandLineArgs();
        public const string Argument = "--pickdoll-week17-check";
        static bool requested, probeRequested;
        static string root;
        static WeekSeventeenCheckIsolation()
        {
            WeekEighteenSavedGamesProbe.InitializeDirectIntentRequest();
            requested = args.Contains(Argument) || WeekEighteenSavedGamesProbe.Requested;
            probeRequested = WeekEighteenSavedGamesProbe.Requested;
            root = CreateRoot();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InitializeBeforeSceneAwake()
        {
            bool hasDirectRequest = WeekEighteenSavedGamesProbe.DirectIntentRequest;
            if (!hasDirectRequest) return;
            WeekEighteenSavedGamesProbe.ProcessDirectIntentObserver();
            Application.Quit();
        }
        static string CreateRoot()
        {
            const string prefix = "--pickdoll-week17-run=";
            string option = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            Guid run = Guid.Empty;
            if (!probeRequested && option != null && !Guid.TryParseExact(option.Substring(prefix.Length), "N", out run))
                throw new ArgumentException("Invalid Week17 check run ID");
            if (probeRequested || option == null) run = Guid.NewGuid();
            return Path.GetFullPath(Path.Combine(Path.GetTempPath(), "PickDoll-Week17-" + run.ToString("N")));
        }
        public static bool Requested => requested;
        public static bool SuppressSceneStartup => WeekEighteenSavedGamesProbe.SuppressSceneStartup;
        public static string RunId => requested ? Path.GetFileName(root).Substring("PickDoll-Week17-".Length) : "";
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
            try { full = Path.GetFullPath(path); }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
            string boundary = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(boundary, StringComparison.OrdinalIgnoreCase);
        }
        public static void RequireIsolatedPath(string path, string kind)
        {
            if (requested && !IsIsolatedPath(path))
                throw new InvalidOperationException("Week17 check refused non-temporary " + kind + " path");
        }
    }
}
