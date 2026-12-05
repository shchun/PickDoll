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
        public enum DirectIntentDecision { None, Observe, Reject }
        const string ArgumentPrefix = "--pickdoll-week18-savedgames-probe=";
        const string SlotPrefix = "pickdoll_week18_test_";
        static readonly string[] args = Environment.GetCommandLineArgs();
        public const string IntentMarkerExtra = "pickdoll.week18.probe.request";
        public const string IntentPayloadExtra = "pickdoll.week18.probe.data";
        static readonly bool commandLineRequested = args.Any(a => a.StartsWith(ArgumentPrefix, StringComparison.Ordinal));
        static bool intentInitialized;
        static bool intentMarkerPresent;
        static bool intentMarkerValue;
        static bool intentPayloadPresent;
        static bool intentInputObserved;
        static bool intentInspectionFailed;
        static bool intentRequestAccepted;
        static bool suppressSceneStartup;
        static string intentOperation = "", intentSlot = "";
        public static bool Requested => commandLineRequested || suppressSceneStartup;
        public static bool SuppressSceneStartup => suppressSceneStartup;
        public static bool DirectIntentRequest => suppressSceneStartup;
        public static string ProbeDirectory => Path.Combine(WeekSeventeenCheckIsolation.Root, "savedgames-probe");

        public static bool TryGetRequest(out string operation, out string slot, out string nonce)
        {
            if (intentRequestAccepted)
            {
                operation = intentOperation; slot = intentSlot; nonce = "";
                return true;
            }
            return Parse(out operation, out slot, out nonce);
        }

        // Called by WeekSeventeenCheckIsolation's BeforeSceneLoad hook, before any
        // scene Awake/Start can touch preferences, collection data, diagnostics, or auth.
        public static void InitializeDirectIntentRequest()
        {
            if (intentInitialized) return;
            intentInitialized = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Debug.isDebugBuild) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    bool hasMarker = intent.Call<bool>("hasExtra", IntentMarkerExtra);
                    bool hasPayload = intent.Call<bool>("hasExtra", IntentPayloadExtra);
                    intentMarkerPresent = hasMarker;
                    intentPayloadPresent = hasPayload;
                    intentInputObserved = hasMarker || hasPayload;
                    bool marker = hasMarker && intent.Call<bool>("getBooleanExtra", IntentMarkerExtra, false);
                    intentMarkerValue = marker;
                    string payload = hasPayload ? intent.Call<string>("getStringExtra", IntentPayloadExtra) : null;
                    var decision = ResolveDirectIntentRequest(hasMarker, marker, hasPayload, payload, true, out intentOperation, out intentSlot);
                    suppressSceneStartup = decision != DirectIntentDecision.None;
                    intentRequestAccepted = decision == DirectIntentDecision.Observe;
                }
            }
            catch
            {
                // If a Development Android launch cannot be inspected safely, fail closed.
                intentInspectionFailed = true;
                suppressSceneStartup = true;
            }
#endif
        }

        public static DirectIntentDecision ResolveDirectIntentRequest(bool hasMarker, bool markerValue,
            bool hasPayload, string payload, bool developmentBuild, out string operation, out string slot)
        {
            operation = slot = "";
            if (!developmentBuild) return DirectIntentDecision.None;
            if (!hasMarker && !hasPayload) return DirectIntentDecision.None;
            if (!hasMarker || !markerValue || !hasPayload || !TryParsePayload(payload, true, out operation, out slot) || operation != "observe")
                return DirectIntentDecision.Reject;
            return DirectIntentDecision.Observe;
        }

        public static bool ProcessDirectIntentObserver()
        {
            if (!intentMarkerPresent) return false;
            bool success = false;
            try
            {
                string root = Path.GetFullPath(WeekSeventeenCheckIsolation.Root);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!root.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Isolation root escaped temporary storage.");
                Directory.CreateDirectory(root);
                string markerPath = Path.Combine(root, "week18-probe-observer-" + Guid.NewGuid().ToString("N") + ".txt");
                using (var stream = new FileStream(markerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    success = intentRequestAccepted;
                    writer.WriteLine("status=" + (success ? "observed" : "rejected"));
                    writer.WriteLine("request_received=" + (intentInputObserved ? "true" : "false"));
                    writer.WriteLine("request_marker_present=" + (intentMarkerPresent ? "true" : "false"));
                    writer.WriteLine("request_marker_value=" + (intentMarkerValue ? "true" : "false"));
                    writer.WriteLine("request_payload_present=" + (intentPayloadPresent ? "true" : "false"));
                    writer.WriteLine("intent_inspection_succeeded=" + (!intentInspectionFailed ? "true" : "false"));
                    writer.WriteLine("request_accepted=" + (intentRequestAccepted ? "true" : "false"));
                    if (intentRequestAccepted)
                    {
                        writer.WriteLine("operation=" + intentOperation);
                        writer.WriteLine("slot=" + intentSlot);
                    }
                    writer.WriteLine("isolated_root_created=true");
                    writer.WriteLine("isolated_write_succeeded=true");
                    writer.WriteLine("auth_started=false");
                    writer.WriteLine("sdk_called=false");
                }
                Debug.Log("PICKDOLL_WEEK18_PROBE_OBSERVER_REPORT " + markerPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("PICKDOLL_WEEK18_PROBE_OBSERVER_FAILED " + e.GetType().Name);
                success = false;
            }
            suppressSceneStartup = true;
            return success;
        }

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
            if (!TryParsePayload(arg.Substring(ArgumentPrefix.Length), false, out operation, out slot)) return false;
            return true;
        }

        public static bool TryParsePayload(string payload, bool allowObserver, out string operation, out string slot)
        {
            operation = slot = "";
            if (string.IsNullOrEmpty(payload)) return false;
            var parts = payload.Split('|');
            if (parts.Length != 2 || (parts[0] != "write" && parts[0] != "read" && !(allowObserver && parts[0] == "observe"))) return false;
            if (!parts[1].StartsWith(SlotPrefix, StringComparison.Ordinal) || !Guid.TryParseExact(parts[1].Substring(SlotPrefix.Length), "N", out _)) return false;
            operation = parts[0]; slot = parts[1];
            return true;
        }

        static string EnsureProbeDirectory()
        {
            if (!WeekEighteenSavedGamesProbe.Requested || !WeekSeventeenCheckIsolation.Requested || WeekEighteenSavedGamesProbe.SuppressSceneStartup)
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
