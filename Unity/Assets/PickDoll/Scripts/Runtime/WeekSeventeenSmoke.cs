using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PickDoll
{
    // An explicit Windows-only opt-in check, with collection data isolated by DefaultPath.
    public sealed class WeekSeventeenSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Activate()
        {
            if (!WeekSeventeenCheckIsolation.Requested) return;
            Application.runInBackground = true; new GameObject("Week17 UI check").AddComponent<WeekSeventeenSmoke>();
        }
        readonly List<string> results = new List<string>();
        bool finished;
        double deadline;
        string output => Path.Combine(WeekSeventeenCheckIsolation.Root, "game-services-ui.txt");
        void Start() { deadline = Time.realtimeSinceStartupAsDouble + 45; Application.logMessageReceived += Log; StartCoroutine(Run()); }
        void Verify(bool condition, string name) { if (!condition) throw new Exception(name); results.Add("PASS " + name); }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1);
            // Startup fade can outlast one second on a slow first frame. Capture
            // and verify the actual settings UI only after its overlay is gone.
            while (GameObject.Find("PickDoll welcome")) yield return null;
            yield return new WaitForEndOfFrame();
            var cycle = FindAnyObjectByType<ClawCycle>(); var receiver = cycle.receiver;
            var controller = cycle.GetComponent<GameServicesController>();
            var panel = cycle.GetComponent<GameServicesPanel>(); var machine = cycle.machine;
            Verify(controller && controller.Session != null && panel, "services_component_ready");
            string path = receiver.Store.Path;
            Verify(WeekSeventeenCheckIsolation.IsIsolatedPath(path), "isolated_test_collection");
            Verify(WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath), "isolated_diagnostics_before_first_write");
            Verify(WeekSeventeenCheckIsolation.IsIsolatedPath(cycle.GetComponent<PerformanceDiagnostics>().OutputDirectory), "isolated_performance_before_first_write");
            Verify(GameServicesController.DiagnosticsPathIsIsolated, "isolated_game_services_diagnostics");
            Verify(AudioSettingsPanel.PreferencesAreIsolated && AcquisitionFeedback.PreferencesAreIsolated, "user_preferences_not_accessed");
            Verify(WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath), "isolated_diagnostics_before_first_write");
            Verify(WeekSeventeenCheckIsolation.IsIsolatedPath(cycle.GetComponent<PerformanceDiagnostics>().OutputDirectory), "isolated_performance_before_first_write");
            Verify(GameServicesController.DiagnosticsPathIsIsolated, "isolated_game_services_diagnostics");
            Verify(AudioSettingsPanel.PreferencesAreIsolated && AcquisitionFeedback.PreferencesAreIsolated, "user_preferences_not_accessed");
            Verify(!controller.Session.IsAuthenticated && !controller.Session.CanSignIn, "empty_configuration_never_claims_online_success");
            for (int i = 0; i < 9; i++) Verify(receiver.Store.Commit("week17-ui-" + i, "rabbit", out _), "seed_test_receipt_" + i);
            var settings = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(b => b.name == "Audio settings");
            settings.onClick.Invoke(); yield return null;
            var entry = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(b => b.name == "Play Games settings");
            Verify(entry.gameObject.activeInHierarchy, "play_games_entry_visible_in_settings");
            entry.onClick.Invoke(); yield return null;
            Verify(panel.IsOpen && !panel.CanPressSignIn && panel.StatusText.Length > 0, "unconfigured_or_unsupported_panel_keeps_guest_path");
            Verify(receiver.Store.Commit("week17-ui-9", "rabbit", out _), "guest_collection_can_reach_ten");
            yield return null;
            Verify(controller.Session.Total == 10 && controller.Session.MilestoneState(10) == MilestoneSyncState.WaitingForSetup, "local_milestone_is_ready_not_falsely_sent");
            controller.SignInOrRetry(); yield return null;
            Verify(!controller.Session.IsAuthenticated && receiver.Count == 10, "unavailable_signin_preserves_collection");
            var audio = cycle.GetComponent<AudioSettingsPanel>(); var feedback = cycle.GetComponent<AcquisitionFeedback>();
            audio.SetMusicVolume(.17f); audio.SetEffectsVolume(.23f); feedback.SetSound(false); feedback.SetHaptics(false);
            audio.SetMusicVolume(.35f); audio.SetEffectsVolume(.8f); feedback.SetSound(true); feedback.SetHaptics(true);
            Verify(AudioSettingsPanel.PreferencesAreIsolated && AcquisitionFeedback.PreferencesAreIsolated, "settings_changes_remain_memory_only");
            var audio = cycle.GetComponent<AudioSettingsPanel>(); var feedback = cycle.GetComponent<AcquisitionFeedback>();
            audio.SetMusicVolume(.17f); audio.SetEffectsVolume(.23f); feedback.SetSound(false); feedback.SetHaptics(false);
            audio.SetMusicVolume(.35f); audio.SetEffectsVolume(.8f); feedback.SetSound(true); feedback.SetHaptics(true);
            Verify(AudioSettingsPanel.PreferencesAreIsolated && AcquisitionFeedback.PreferencesAreIsolated, "settings_changes_remain_memory_only");
            var rect = FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(r => r.name == "Play Games panel");
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Verify(corners.All(c => c.x >= Screen.safeArea.xMin-1 && c.x <= Screen.safeArea.xMax+1 && c.y >= Screen.safeArea.yMin-1 && c.y <= Screen.safeArea.yMax+1), "play_games_panel_inside_safe_area");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            ScreenCapture.CaptureScreenshot(Path.Combine(WeekSeventeenCheckIsolation.Root, "game-services-ui.png"));
            yield return new WaitForSecondsRealtime(.3f);
            panel.SetOpen(false); yield return null;
            Verify(!panel.IsOpen && machine.enabled && Time.timeScale > 0, "closing_panel_preserves_gameplay");
            machine.ResetPosition("week17_ui_check"); yield return null;
            Verify(receiver.Count == 10, "new_round_retains_guest_receipts");
            Finish(true);
        }
        void Update() { if (!finished && Time.realtimeSinceStartupAsDouble > deadline) { results.Add("FAIL timeout"); Finish(false); } }
        void Log(string message, string stack, LogType type) { if (type == LogType.Exception) { results.Add("FAIL " + message); Finish(false); } }
        void Finish(bool success)
        {
            if (finished) return; finished = true; Application.logMessageReceived -= Log;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, (success ? "PASS\n" : "FAIL\n") + string.Join("\n", results) + "\n");
            Debug.Log("PICKDOLL_WEEK17_GUEST_UI_" + (success ? "PASS" : "FAIL")); Application.Quit(success ? 0 : 1);
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
    }
}
