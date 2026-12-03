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
        static readonly bool requested = Environment.GetCommandLineArgs().Contains(Argument);
        static readonly string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PickDoll-Week17-" + Guid.NewGuid().ToString("N"));
        public static bool Requested => requested;
        public static string Root => root;
        public static string DiagnosticsDirectory => System.IO.Path.Combine(root, "diagnostics");
        public static string PerformanceDirectory => System.IO.Path.Combine(root, "performance");
        public static bool IsIsolatedPath(string path)
        {
            if (!requested || string.IsNullOrWhiteSpace(path)) return false;
            string full = System.IO.Path.GetFullPath(path);
            string temp = System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
            return full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) &&
                full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        public static void RequireIsolatedPath(string path, string kind)
        {
            if (requested && !IsIsolatedPath(path))
                throw new InvalidOperationException("Week17 check refused non-temporary " + kind + " path");
        }
    }
}
