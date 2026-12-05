using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        public static string ProbeDirectory => Path.Combine(WeekSeventeenCheckIsolation.Root, "savedgames-probe");

        public static bool TryGetRequest(out string operation, out string slot, out string nonce) => Parse(out operation, out slot, out nonce);

        static bool Parse(out string operation, out string slot, out string nonce)
        {
            return TryParse(args, Application.isEditor || Debug.isDebugBuild, out operation, out slot, out nonce);
        }

        public static bool TryParse(string[] commandLine, bool debugAllowed, out string operation, out string slot, out string nonce)
        {
            operation = slot = nonce = "";
            if (!debugAllowed || commandLine == null) return false;
            var matches = commandLine.Where(a => a != null && a.StartsWith(ArgumentPrefix, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) return false;
            var arg = matches[0];
            var parts = arg.Substring(ArgumentPrefix.Length).Split('|');
            if (parts.Length != 2 || (parts[0] != "write" && parts[0] != "read")) return false;
            if (!parts[1].StartsWith(SlotPrefix, StringComparison.Ordinal) || !Guid.TryParseExact(parts[1].Substring(SlotPrefix.Length), "N", out _)) return false;
            operation = parts[0]; slot = parts[1];
            return true;
        }

        static string EnsureProbeDirectory()
        {
            if (!WeekEighteenSavedGamesProbe.Requested || !WeekSeventeenCheckIsolation.Requested)
                throw new InvalidOperationException("Saved Games probe output is only available in an isolated opt-in run.");
            Directory.CreateDirectory(ProbeDirectory);
            WeekSeventeenCheckIsolation.RequireIsolatedPath(ProbeDirectory, "Saved Games probe output");
            return ProbeDirectory;
        }

        static string OutputId(string slot)
        {
            if (string.IsNullOrEmpty(slot) || !slot.StartsWith(SlotPrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(slot.Substring(SlotPrefix.Length), "N", out _)) throw new ArgumentException("Invalid probe slot.");
            return slot;
        }
        public static string ReportPath(string slot, string operation) => Path.Combine(EnsureProbeDirectory(), operation + "-" + OutputId(slot) + ".txt");
        static string PayloadPath(string slot, string operation) => Path.Combine(EnsureProbeDirectory(), operation + "-" + OutputId(slot) + ".payload.bin");

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        public static bool ClaimWriteNonce(string nonce)
        {
            try
            {
                if (!Guid.TryParseExact(nonce, "N", out _)) return false;
                var directory = EnsureProbeDirectory();
                using (new FileStream(Path.Combine(directory, "write-" + nonce + ".used"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void WriteRejectedReport()
        {
            var path = Path.Combine(EnsureProbeDirectory(), "rejected-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(path, "status=failed\nerror=Probe arguments or build mode rejected\n");
            Debug.Log("PICKDOLL_WEEK18_PROBE_REPORT " + path);
        }

        public static void WriteReport(string operation, string slot, SavedGamesSyncResult result)
        {
            string path = ReportPath(slot, operation);
            var text = new StringBuilder();
            text.AppendLine("operation=" + operation);
            text.AppendLine("slot=" + slot);
            text.AppendLine("challenge=" + (result != null && !string.IsNullOrEmpty(result.ProbeChallenge) ? result.ProbeChallenge : "not supplied to this run"));
            text.AppendLine("status=" + (result == null ? "failed" : result.Status.ToString()));
            text.AppendLine("server_read_confirmed=false");
            if (result != null && !string.IsNullOrEmpty(result.SnapshotJson))
            {
                var payload = result.ObservedPayload ?? Encoding.UTF8.GetBytes(result.SnapshotJson);
                var payloadPath = PayloadPath(slot, operation);
                File.WriteAllBytes(payloadPath, payload);
                text.AppendLine("payload_file=" + payloadPath);
                text.AppendLine("payload_bytes=" + payload.Length);
                text.AppendLine("payload_sha256=" + Hash(payload));
            }
            if (result != null && !string.IsNullOrEmpty(result.Error)) text.AppendLine("error=" + result.Error.Replace('\r', ' ').Replace('\n', ' '));
            File.WriteAllText(path, text.ToString());
            Debug.Log("PICKDOLL_WEEK18_PROBE_REPORT " + path);
        }
    }
}
