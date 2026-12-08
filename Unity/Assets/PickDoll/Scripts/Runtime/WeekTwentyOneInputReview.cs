#if PICKDOLL_WEEK21_INPUT_PLAYER && DEVELOPMENT_BUILD && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using Process = System.Diagnostics.Process;

namespace PickDoll
{
    sealed class WeekTwentyOneInputReview : MonoBehaviour
    {
        const string Option = "--pickdoll-week21-input-check=";
        const float ObservationSeconds = .6f;
        const float StopTolerance = .0001f;
        int physicsSteps;
        AnalogJoystick joystick;
        MachineController machine;
        Vector2 center, radius;
        RaycastResult hit;
        string output;
        float small, full;

        internal static Vector2Int ParseSize(string[] args)
        {
            var options = args.Where(a => a.StartsWith("--pickdoll-", StringComparison.Ordinal)).ToArray();
            if (options.Length != 1) return Vector2Int.zero;
            switch (options[0])
            {
                case Option + "540x960": return new Vector2Int(540, 960);
                case Option + "906x1088": return new Vector2Int(906, 1088);
                default: return Vector2Int.zero;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Activate()
        {
            if (WeekSeventeenCheckIsolation.WindowsInputReady)
                new GameObject("Week21 isolated input review").AddComponent<WeekTwentyOneInputReview>();
        }

        IEnumerator Start()
        {
            output = Path.Combine(WeekSeventeenCheckIsolation.Root, "input-check.txt");
            WeekSeventeenCheckIsolation.RequireIsolatedPath(output, "Windows input evidence");
            using (File.Open(output, FileMode.CreateNew)) { }
            Record($"product={Application.productName}; input=synthetic Unity pointer events");
            var expected = WeekSeventeenCheckIsolation.WindowsInputSize;
            Screen.SetResolution(expected.x, expected.y, FullScreenMode.Windowed);
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            bool sized;
            do
            {
                yield return null;
                sized = CheckWindow(expected, out _);
            } while (!sized && Time.realtimeSinceStartupAsDouble < deadline);

            yield return new WaitForSecondsRealtime(2.5f);
            sized = CheckWindow(expected, out string window);
            Record(window);
            joystick = FindAnyObjectByType<AnalogJoystick>();
            var cycle = FindAnyObjectByType<ClawCycle>();
            var events = EventSystem.current;
            if (!sized || !joystick || !cycle || !events || cycle.receiver.Store == null)
            {
                Record("Exact client dimensions or required scene components unavailable.");
                Finish(false);
                yield break;
            }

            machine = joystick.machine;
            var origin = (RectTransform)joystick.transform;
            var canvas = joystick.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            center = RectTransformUtility.WorldToScreenPoint(camera, origin.position);
            radius = RectTransformUtility.WorldToScreenPoint(camera, origin.TransformPoint(Vector3.right * joystick.radius)) - center;
            var results = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = center }, results);
            hit = results.Count == 0 ? default : results[0];
            bool route = hit.gameObject == joystick.gameObject;
            Record($"joystick_raycast={route} center={center} radius_px={radius} safe_area={Screen.safeArea}");
            var diagnostics = cycle.GetComponent<PerformanceDiagnostics>();
            bool isolated = cycle.receiver.Count == 0 &&
                WeekSeventeenCheckIsolation.IsIsolatedPath(cycle.receiver.Store.Path) &&
                WeekSeventeenCheckIsolation.IsIsolatedPath(LocalDiagnostics.DirectoryPath) &&
                diagnostics && WeekSeventeenCheckIsolation.IsIsolatedPath(diagnostics.OutputDirectory) &&
                AudioSettingsPanel.PreferencesAreIsolated && !cycle.GetComponent<AudioSettingsPanel>().includeGameServices;
            Record($"isolated_paths_preferences_and_no_account_menu={isolated}");
            if (!route || !isolated)
            {
                Finish(false);
                yield break;
            }

            var owner = new PointerEventData(events) { pointerId = 101, pointerPressRaycast = hit };
            yield return Observe(owner, .25f, value => small = value);
            joystick.OnPointerUp(owner);
            yield return new WaitForSeconds(.05f);
            Vector2 stopped = machine.Aim;
            yield return new WaitForSeconds(.15f);
            float releaseTravel = Vector2.Distance(stopped, machine.Aim);
            bool released = releaseTravel < StopTolerance && machine.Analog == Vector2.zero;

            yield return Observe(owner, 1f, value => full = value);
            var stranger = new PointerEventData(events) { pointerId = 102, position = center - radius, pointerPressRaycast = hit };
            joystick.OnPointerDown(stranger);
            joystick.OnDrag(stranger);
            joystick.OnPointerUp(stranger);
            bool ownership = machine.Analog.x > .9f;
            joystick.OnPointerUp(owner);
            bool ownerRelease = machine.Analog == Vector2.zero;
            bool dimensionsHeld = CheckWindow(expected, out window);
            Record(window);
            Record(FormattableString.Invariant($"small_m={small:F4} full_m={full:F4} release_drift_m={releaseTravel:F6} release={released} ownership={ownership} owner_release={ownerRelease}"));
            Finish(dimensionsHeld && small > 0 && small < full * .3f && full > .08f && released && ownership && ownerRelease);
        }

        IEnumerator Observe(PointerEventData pointer, float magnitude, Action<float> displacement)
        {
            machine.ResetPosition("isolated_input_review");
            var startAim = machine.Aim;
            pointer.position = center;
            joystick.OnPointerDown(pointer);
            pointer.position = center + radius * magnitude;
            joystick.OnDrag(pointer);
            var analog = machine.Analog;
            int frame = Time.frameCount, step = physicsSteps;
            double wall = Time.realtimeSinceStartupAsDouble, game = Time.timeAsDouble;
            yield return new WaitForSeconds(ObservationSeconds);
            float travel = machine.Aim.x - startAim.x;
            displacement(travel);
            Record(FormattableString.Invariant($"fraction={magnitude:F2} analog_start_x={analog.x:F4} analog_end_x={machine.Analog.x:F4} dx_m={travel:F4} requested_game_s={ObservationSeconds:F3} game_s={Time.timeAsDouble - game:F4} wall_s={Time.realtimeSinceStartupAsDouble - wall:F4} frames={Time.frameCount - frame} physics_steps={physicsSteps - step} fixed_dt_s={Time.fixedDeltaTime:F4}"));
        }

        void FixedUpdate() => physicsSteps++;

        void Record(string line) => File.AppendAllText(output, line + Environment.NewLine);

        void Finish(bool pass)
        {
            if (joystick) joystick.CancelTouch();
            Record(pass ? "PASS" : "FAIL");
            Debug.Log($"PICKDOLL_WEEK21_INPUT_RESULT pass={pass} path={output}");
            Application.Quit(pass ? 0 : 1);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ClientRect { public int left, top, right, bottom; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetClientRect(IntPtr window, out ClientRect rect);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);

        static bool CheckWindow(Vector2Int expected, out string evidence)
        {
            using var process = Process.GetCurrentProcess();
            IntPtr window = process.MainWindowHandle;
            bool measured = GetClientRect(window, out var rect);
            int width = rect.right - rect.left, height = rect.bottom - rect.top;
            uint dpi = measured ? GetDpiForWindow(window) : 0;
            evidence = $"pid={process.Id} hwnd={window} requested={expected.x}x{expected.y} client={width}x{height} dpi={dpi} unity_screen={Screen.width}x{Screen.height} unity_dpi={Screen.dpi} focused={Application.isFocused}";
            return measured && dpi > 0 && !Screen.fullScreen && width == expected.x && height == expected.y &&
                Screen.width == expected.x && Screen.height == expected.y;
        }
    }
}
#endif
