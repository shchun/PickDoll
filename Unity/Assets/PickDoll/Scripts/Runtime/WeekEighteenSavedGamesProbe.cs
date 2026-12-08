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
        public enum DirectIntentDecision { None, Observe, LiveWrite, LiveRead, Reject, AuthDiagnostic, AuthInteractive }
        public enum IntentExtraValueType { Missing, Boolean, String, Other }
        const string ArgumentPrefix = "--pickdoll-week18-savedgames-probe=";
        const string SlotPrefix = "pickdoll_week18_test_";
        static readonly string[] args = Environment.GetCommandLineArgs();
        public const string IntentMarkerExtra = "pickdoll.week18.probe.request";
        public const string IntentPayloadExtra = "pickdoll.week18.probe.data";
        public const string IntentLiveExtra = "pickdoll.week18.probe.live";
        static readonly bool commandLineRequested = args.Any(a => a.StartsWith(ArgumentPrefix, StringComparison.Ordinal));
        static bool intentInitialized;
        static bool intentDecisionResolved;
        static DirectIntentDecision candidateDecision, intentDecision;
        static bool intentMarkerPresent;
        static bool intentMarkerValue;
        static bool intentPayloadPresent;
        static bool intentLivePresent;
        static bool intentLiveValue;
        static bool intentInputObserved;
        static bool intentInspectionFailed;
        static bool intentExtraTypesValid = true;
        static string intentOperation = "", intentSlot = "";
        static DirectIntentDecision CurrentDecision => intentDecisionResolved ? intentDecision : candidateDecision;
        public static bool IsolationRequested => commandLineRequested || CurrentDecision != DirectIntentDecision.None;
        public static bool Requested => IsolationRequested;
        public static bool SuppressSceneStartup => SuppressesSceneFor(CurrentDecision);
        public static bool DirectIntentRequest => intentInputObserved || intentInspectionFailed;
        public static DirectIntentDecision ResolvedIntentDecision => CurrentDecision;
        public static string ProbeDirectory => Path.Combine(WeekSeventeenCheckIsolation.Root, "savedgames-probe");

        public static bool TryGetRequest(out string operation, out string slot, out string nonce)
        {
            if (DirectIntentRequest)
            {
                if (!intentDecisionResolved || (CurrentDecision != DirectIntentDecision.LiveWrite && CurrentDecision != DirectIntentDecision.LiveRead))
                { operation = slot = nonce = ""; return false; }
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
                using (var extras = intent.Call<AndroidJavaObject>("getExtras"))
                {
                    bool hasMarker, hasPayload, hasLive;
                    IntentExtraValueType markerType, payloadType, liveType;
                    using (var markerBox = ReadBundleValue(extras, IntentMarkerExtra, out hasMarker, out markerType))
                    using (var payloadBox = ReadBundleValue(extras, IntentPayloadExtra, out hasPayload, out payloadType))
                    using (var liveBox = ReadBundleValue(extras, IntentLiveExtra, out hasLive, out liveType))
                    {
                        intentMarkerPresent = hasMarker;
                        intentPayloadPresent = hasPayload;
                        intentLivePresent = hasLive;
                        intentInputObserved = hasMarker || hasPayload || hasLive;
                        bool marker = markerType == IntentExtraValueType.Boolean && markerBox.Call<bool>("booleanValue");
                        intentMarkerValue = marker;
                        bool live = liveType == IntentExtraValueType.Boolean && liveBox.Call<bool>("booleanValue");
                        intentLiveValue = live;
                        string payload = payloadType == IntentExtraValueType.String ? payloadBox.Call<string>("toString") : null;
                        intentExtraTypesValid = AreDirectIntentExtraTypesValid(markerType, payloadType, liveType);
#if DEVELOPMENT_BUILD
                        using (var guest = ReadBundleValue(extras, WeekSeventeenCheckIsolation.GuestPlayExtra, out bool hasGuest, out var guestType))
                        using (var pose = ReadBundleValue(extras, WeekTwentyTwoPoseFixture.IntentExtra, out bool hasPose, out var poseType))
                        {
                            if (hasGuest)
                            {
                                bool guestConflict = hasPose || intentInputObserved ||
                                    intent.Call<bool>("hasExtra", "pickdoll.soak") ||
                                    intent.Call<bool>("hasExtra", "pickdoll.soak.seconds");
                                WeekSeventeenCheckIsolation.InspectGuestPlayIntent(
                                    guestType == IntentExtraValueType.Boolean && guest.Call<bool>("booleanValue"), guestConflict);
                            }
                            WeekTwentyTwoPoseFixture.InspectIntent(hasPose,
                                poseType == IntentExtraValueType.String ? pose.Call<string>("toString") : null, intentInputObserved || hasGuest);
                        }
#endif
                        candidateDecision = ResolveDirectIntentRequest(hasMarker, marker, hasPayload, payload,
                            hasLive, live, true, commandLineRequested, intentExtraTypesValid, out intentOperation, out intentSlot);
                    }
                }
            }
            catch
            {
                // If a Development Android launch cannot be inspected safely, fail closed.
                intentInspectionFailed = true;
                candidateDecision = DirectIntentDecision.Reject;
            }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject ReadBundleValue(AndroidJavaObject extras, string key,
            out bool present, out IntentExtraValueType valueType)
        {
            present = extras != null && extras.Call<bool>("containsKey", key);
            valueType = IntentExtraValueType.Missing;
            if (!present) return null;
            var boxed = extras.Call<AndroidJavaObject>("get", key);
            if (boxed == null) { valueType = IntentExtraValueType.Other; return null; }
            try
            {
                using (var boxedClass = boxed.Call<AndroidJavaObject>("getClass"))
                {
                    string className = boxedClass.Call<string>("getName");
                    valueType = ClassifyIntentExtraValueType(className);
                }
                return boxed;
            }
            catch
            {
                boxed.Dispose();
                throw;
            }
        }
#endif

        public static IntentExtraValueType ClassifyIntentExtraValueType(string className)
        {
            if (className == "java.lang.Boolean") return IntentExtraValueType.Boolean;
            if (className == "java.lang.String") return IntentExtraValueType.String;
            return IntentExtraValueType.Other;
        }

        public static bool AreDirectIntentExtraTypesValid(IntentExtraValueType marker,
            IntentExtraValueType payload, IntentExtraValueType live)
        {
            return (marker == IntentExtraValueType.Missing || marker == IntentExtraValueType.Boolean) &&
                (payload == IntentExtraValueType.Missing || payload == IntentExtraValueType.String) &&
                (live == IntentExtraValueType.Missing || live == IntentExtraValueType.Boolean);
        }

        public static DirectIntentDecision ResolveDirectIntentRequest(bool hasMarker, bool markerValue,
            bool hasPayload, string payload, bool hasLive, bool liveValue, bool developmentBuild,
            bool commandLineProbePresent, bool valueTypesValid, out string operation, out string slot)
        {
            operation = slot = "";
            if (!developmentBuild) return DirectIntentDecision.None;
            if (!hasMarker && !hasPayload && !hasLive) return DirectIntentDecision.None;
            if (payload == "auth" || payload == "auth-interactive")
                return valueTypesValid && !commandLineProbePresent && hasMarker && markerValue && hasPayload && !hasLive
                    ? (payload == "auth" ? DirectIntentDecision.AuthDiagnostic : DirectIntentDecision.AuthInteractive)
                    : DirectIntentDecision.Reject;
            if (!valueTypesValid || commandLineProbePresent || !hasMarker || !markerValue || !hasPayload ||
                !TryParsePayload(payload, true, out operation, out slot))
                return DirectIntentDecision.Reject;
            if (operation == "observe")
                return liveValue ? DirectIntentDecision.Reject : DirectIntentDecision.Observe;
            if (!hasLive || !liveValue) return DirectIntentDecision.Reject;
            if (operation == "write") return DirectIntentDecision.LiveWrite;
            if (operation == "read") return DirectIntentDecision.LiveRead;
            return DirectIntentDecision.Reject;
        }

        public static DirectIntentDecision ApplyPreflightResult(DirectIntentDecision candidate, bool succeeded)
        {
            if (candidate == DirectIntentDecision.None || succeeded) return candidate;
            return DirectIntentDecision.Reject;
        }

        public static bool SuppressesSceneFor(DirectIntentDecision decision) =>
            decision == DirectIntentDecision.Observe || decision == DirectIntentDecision.Reject ||
            IsAuthDiagnostic(decision);

        public static bool IsAuthDiagnostic(DirectIntentDecision decision) =>
            decision == DirectIntentDecision.AuthDiagnostic || decision == DirectIntentDecision.AuthInteractive;

        // Runs once before scene Awake/Start. Valid live requests continue only after
        // a fresh isolated root and create-new report have proved local write access.
        public static bool PrepareDirectIntentRequest()
        {
            InitializeDirectIntentRequest();
            if (intentDecisionResolved) return SuppressSceneStartup;
            if (WeekSeventeenCheckIsolation.RootSelectionFailed)
            {
                intentDecision = DirectIntentDecision.Reject;
                intentDecisionResolved = true;
                Debug.LogWarning("PICKDOLL_WEEK18_PROBE_PREFLIGHT_FAILED " + FormatPreflightFailureMarker(
                    "root_select", WeekSeventeenCheckIsolation.RootPathCategory, WeekSeventeenCheckIsolation.RootFailureType));
                return true;
            }
            var candidate = CurrentDecision;
            if (candidate == DirectIntentDecision.None)
            {
                intentDecision = DirectIntentDecision.None;
                intentDecisionResolved = true;
                return false;
            }
            bool preflightSucceeded = false;
            string pendingPath = "";
            string stage = "boundary";
            string pathCategory = WeekSeventeenCheckIsolation.RootPathCategory;
            try
            {
                string root = WeekSeventeenCheckIsolation.CanonicalizeIsolatedPath(WeekSeventeenCheckIsolation.Root);
                string rootBase = WeekSeventeenCheckIsolation.RootBase;
                if (string.IsNullOrEmpty(rootBase) || !WeekSeventeenCheckIsolation.IsPathWithinBase(root, rootBase))
                    throw new InvalidOperationException("Isolation root escaped its selected base directory.");
                if (WeekSeventeenCheckIsolation.IsReparsePointIfPresent(root))
                    throw new InvalidOperationException("Isolation root is a reparse point.");
                stage = "create";
                Directory.CreateDirectory(root);
                string createdRoot = WeekSeventeenCheckIsolation.CanonicalizeIsolatedPath(root);
                if (!WeekSeventeenCheckIsolation.IsPathWithinBase(createdRoot, rootBase) ||
                    WeekSeventeenCheckIsolation.IsReparsePointIfPresent(root))
                    throw new InvalidOperationException("Created isolation root failed its canonical boundary check.");
                string reportId = Guid.NewGuid().ToString("N");
                pendingPath = Path.Combine(root, "week18-probe-preflight-" + reportId + ".pending");
                string markerPath = Path.Combine(root, "week18-probe-preflight-" + reportId + ".txt");
                stage = "pending_write";
                using (var stream = new FileStream(pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.WriteLine("path_category=" + pathCategory);
                    writer.WriteLine("status=" + PreflightStatus(candidate));
                    writer.WriteLine("request_received=" + BoolOrUnknown(intentInputObserved));
                    writer.WriteLine("request_marker_present=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentMarkerPresent)));
                    writer.WriteLine("request_marker_value=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentMarkerValue)));
                    writer.WriteLine("request_payload_present=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentPayloadPresent)));
                    writer.WriteLine("request_live_present=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentLivePresent)));
                    writer.WriteLine("request_live_value=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentLiveValue)));
                    writer.WriteLine("request_extra_types_valid=" + (intentInspectionFailed ? "unknown" : BoolOrUnknown(intentExtraTypesValid)));
                    writer.WriteLine("intent_inspection_succeeded=" + (!intentInspectionFailed ? "true" : "false"));
                    writer.WriteLine("request_accepted=" + (candidate == DirectIntentDecision.Observe || candidate == DirectIntentDecision.LiveWrite || candidate == DirectIntentDecision.LiveRead || IsAuthDiagnostic(candidate) ? "true" : "false"));
                    if (candidate == DirectIntentDecision.Observe || candidate == DirectIntentDecision.LiveWrite || candidate == DirectIntentDecision.LiveRead)
                    {
                        writer.WriteLine("operation=" + intentOperation);
                        writer.WriteLine("slot=" + intentSlot);
                    }
                    writer.WriteLine("isolated_root_created=true");
                    writer.WriteLine("preflight_write_succeeded=true");
                    writer.WriteLine("auth_started_at_preflight=false");
                    writer.WriteLine("sdk_called_at_preflight=false");
                    writer.Flush();
                    stream.Flush();
                }
                stage = "commit";
                File.Move(pendingPath, markerPath);
                pendingPath = "";
                preflightSucceeded = true;
                Debug.Log("PICKDOLL_WEEK18_PROBE_PREFLIGHT_REPORT " + markerPath);
            }
            catch (Exception e)
            {
                // The warning is a type-only failure marker; never log an exception dump or payload.
                if (!string.IsNullOrEmpty(pendingPath))
                {
                    try { if (File.Exists(pendingPath)) File.Delete(pendingPath); }
                    catch { }
                }
                Debug.LogWarning("PICKDOLL_WEEK18_PROBE_PREFLIGHT_FAILED " +
                    FormatPreflightFailureMarker(stage, pathCategory, e.GetType().Name));
            }
            intentDecision = ApplyPreflightResult(candidate, preflightSucceeded);
            intentDecisionResolved = true;
            return SuppressSceneStartup;
        }

        static string PreflightStatus(DirectIntentDecision decision)
        {
            if (decision == DirectIntentDecision.AuthInteractive) return "auth_interactive_preflight_ready";
            if (decision == DirectIntentDecision.AuthDiagnostic) return "auth_diagnostic_preflight_ready";
            if (decision == DirectIntentDecision.Observe) return "observe_ready_to_exit";
            if (decision == DirectIntentDecision.LiveWrite) return "live_write_preflight_ready";
            if (decision == DirectIntentDecision.LiveRead) return "live_read_preflight_ready";
            return intentInspectionFailed ? "rejected_intent_inspection_failed" : "rejected_request";
        }

        public static string FormatPreflightFailureMarker(string stage, string pathCategory, string exceptionType)
        {
            bool knownStage = stage == "root_select" || stage == "boundary" || stage == "create" ||
                stage == "pending_write" || stage == "commit";
            string safeStage = knownStage ? stage : "unknown";
            string safeCategory = pathCategory == "app_cache" || pathCategory == "os_temp" ? pathCategory : "unknown";
            var safeException = new string((exceptionType ?? "").Where(char.IsLetterOrDigit).Take(64).ToArray());
            if (safeException.Length == 0) safeException = "unknown";
            return "stage=" + safeStage + " path_category=" + safeCategory + " exception=" + safeException;
        }

        static string BoolOrUnknown(bool value) => intentInspectionFailed ? "unknown" : value ? "true" : "false";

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
            bool liveIntent = CurrentDecision == DirectIntentDecision.LiveWrite || CurrentDecision == DirectIntentDecision.LiveRead;
            if (!WeekEighteenSavedGamesProbe.Requested || !WeekSeventeenCheckIsolation.Requested ||
                !intentDecisionResolved || WeekEighteenSavedGamesProbe.SuppressSceneStartup ||
                (WeekEighteenSavedGamesProbe.DirectIntentRequest && !liveIntent))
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
