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
        public const string Argument = "--pickdoll-week17-check";
        static readonly bool requested = Environment.GetCommandLineArgs().Contains(Argument) || WeekEighteenSavedGamesProbe.Requested;
        static readonly string root = CreateRoot();
        static string CreateRoot()
        {
            const string prefix = "--pickdoll-week17-run=";
            string option = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
            Guid run = Guid.Empty;
            if (option != null && !Guid.TryParseExact(option.Substring(prefix.Length), "N", out run))
                throw new ArgumentException("Invalid Week17 check run ID");
            if (option == null) run = Guid.NewGuid();
            return Path.GetFullPath(Path.Combine(Path.GetTempPath(), "PickDoll-Week17-" + run.ToString("N")));
        }
        public static bool Requested => requested;
        public static string RunId => requested ? Path.GetFileName(root).Substring("PickDoll-Week17-".Length) : "";
        public static string Root => root;
        public static string DiagnosticsDirectory => System.IO.Path.Combine(root, "diagnostics");
        public static string PerformanceDirectory => System.IO.Path.Combine(root, "performance");
        public static bool IsIsolatedPath(string path)
        {
            if (!requested || string.IsNullOrWhiteSpace(path)) return false;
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
