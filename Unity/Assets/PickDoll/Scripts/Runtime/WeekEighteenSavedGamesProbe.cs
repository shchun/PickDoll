using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace PickDoll
{
    // Opt-in synthetic-only probe. Slot and nonce are bound together so each probe gets
    // a fresh slot; normal automatic account sync never invokes this entry point.
    public static class WeekEighteenSavedGamesProbe
    {
        const string ArgumentPrefix = "--pickdoll-week18-savedgames-probe=";
        const string SlotPrefix = "pickdoll_week18_test_";
        static readonly string[] args = Environment.GetCommandLineArgs();
        static readonly bool requested = args.Any(a => a.StartsWith(ArgumentPrefix, StringComparison.Ordinal));
        public static bool Requested => requested;
        public static string ProbeNonce { get { Parse(out _, out _, out var nonce); return nonce; } }

        public static bool TryGetRequest(out string operation, out string slot, out string nonce) => Parse(out operation, out slot, out nonce);

        static bool Parse(out string operation, out string slot, out string nonce)
        {
            operation = slot = nonce = "";
            if (!Application.isEditor && !Debug.isDebugBuild) return false;
            var matches = args.Where(a => a.StartsWith(ArgumentPrefix, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) return false;
            var arg = matches[0];
            var parts = arg.Substring(ArgumentPrefix.Length).Split('|');
            if (parts.Length != 3 || (parts[0] != "write" && parts[0] != "read") || !Guid.TryParseExact(parts[2], "N", out _)) return false;
            operation = parts[0]; nonce = parts[2].ToLowerInvariant(); slot = parts[1];
            return slot == SlotPrefix + nonce;
        }

        public static string ReportPath(string nonce, string operation) => Path.Combine(Application.temporaryCachePath, "pickdoll-week18-probe-" + nonce + "-" + operation + ".txt");

        public static bool ClaimWriteNonce(string nonce)
        {
            try
            {
                Directory.CreateDirectory(Application.temporaryCachePath);
                using (new FileStream(Path.Combine(Application.temporaryCachePath, "pickdoll-week18-probe-" + nonce + ".used"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void WriteRejectedReport()
        {
            var path = Path.Combine(Application.temporaryCachePath, "pickdoll-week18-probe-rejected.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "status=failed\nerror=Probe arguments or build mode rejected\n");
            Debug.Log("PICKDOLL_WEEK18_PROBE_REPORT " + path);
        }

        public static void WriteReport(string operation, string slot, string nonce, SavedGamesSyncResult result)
        {
            string path = ReportPath(nonce, operation);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var text = new StringBuilder();
            text.AppendLine("operation=" + operation);
            text.AppendLine("slot=" + slot);
            text.AppendLine("nonce=" + nonce);
            text.AppendLine("status=" + (result == null ? "failed" : result.Status.ToString()));
            text.AppendLine("verified_payload=" + (result != null && result.Status == SavedGamesSyncStatus.Success && operation == "read" && CollectionStore.ProbeCloudSnapshotMatches(Encoding.UTF8.GetBytes(result.SnapshotJson ?? ""), nonce)));
            text.AppendLine("server_read_confirmed=false");
            if (result != null && !string.IsNullOrEmpty(result.Error)) text.AppendLine("error=" + result.Error.Replace('\r', ' ').Replace('\n', ' '));
            File.WriteAllText(path, text.ToString());
            Debug.Log("PICKDOLL_WEEK18_PROBE_REPORT " + path);
        }
    }
}
