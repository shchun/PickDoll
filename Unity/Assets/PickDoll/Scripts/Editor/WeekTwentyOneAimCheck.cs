using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PickDoll.Editor
{
    public static class WeekTwentyOneAimCheck
    {
        const float StepSeconds = .01f;
        const int HoldSteps = 100;

        // Run explicitly in batch Edit Mode with --pickdoll-week17-check.
        public static void Run()
        {
            var options = Environment.GetCommandLineArgs()
                .Where(arg => arg.StartsWith("--pickdoll-", StringComparison.Ordinal)).ToArray();
            Require(Application.isBatchMode && !Application.isPlaying &&
                options.SequenceEqual(new[] { WeekSeventeenCheckIsolation.Argument }),
                "Use batch Edit Mode with only the fresh --pickdoll-week17-check isolation flag.");
            string root = WeekSeventeenCheckIsolation.Root;
            Require(WeekSeventeenCheckIsolation.Requested && !WeekSeventeenCheckIsolation.SuppressSceneStartup &&
                WeekSeventeenCheckIsolation.IsWithinRunRoot(root) && !Directory.Exists(root) && !File.Exists(root),
                "A fresh isolated run root is required.");
            Directory.CreateDirectory(root);
            string output = Path.Combine(root, "week21-sustained-aim.txt");
            var report = new StringBuilder();
            float previousStep = Time.fixedDeltaTime;
            int previousFrameRate = Application.targetFrameRate;
            try
            {
                Time.fixedDeltaTime = StepSeconds;
                Check(report);
                report.AppendLine("PASS");
                Debug.Log("PICKDOLL_WEEK21_AIM_PASS report=" + output);
            }
            catch (Exception exception)
            {
                report.AppendLine("FAIL " + exception);
                throw;
            }
            finally
            {
                Time.fixedDeltaTime = previousStep;
                Application.targetFrameRate = previousFrameRate;
                File.WriteAllText(output, report.ToString());
            }
        }

        static void Check(StringBuilder report)
        {
            var scene = EditorSceneManager.OpenScene(WeekTwentyOneBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var hud = UnityEngine.Object.FindAnyObjectByType<WeekSixHud>();
            Require(cycle && hud && cycle.PassiveSuspension && hud.machine == cycle.machine, "Week21 input scene");
            var machine = cycle.machine;
            cycle.receiver.persistentProgress = false;
            var carriage = machine.carriage.localPosition;
            machine.carriage.localPosition = new Vector3(machine.homePosition.x, carriage.y, machine.homePosition.y);
            cycle.ResetCycle();
            Require(cycle.receiver.Store == null && cycle.receiver.Count == 0, "An empty in-memory receiver is required.");

            // Run the regular HUD and movement callbacks under a deterministic fixed-step clock.
            Callback(hud, "Awake")();
            var refreshHud = Callback(hud, "Update");
            var updateInput = Callback(machine, "Update");
            var fixedMovement = Callback(machine, "FixedUpdate");
            Canvas.ForceUpdateCanvases();
            var joystick = UnityEngine.Object.FindAnyObjectByType<AnalogJoystick>();
            var events = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            var grab = GameObject.Find("GRAB!").GetComponent<Button>();
            var label = grab.GetComponentInChildren<Text>();
            bool english = Application.systemLanguage == SystemLanguage.English;
            var pointer = new PointerEventData(events) { pointerId = 21, button = PointerEventData.InputButton.Left };
            refreshHud();
            Vector2 start = machine.Aim;
            report.AppendLine(FormattableString.Invariant($"scene={scene.path} dt={StepSeconds:F2} start={start.ToString("F4")} label={label.text}"));
            Require(cycle.Phase == ClawCycle.Stage.Ready && !cycle.CanPress && !grab.interactable &&
                label.text == (english ? "Aim first" : KoreanUi.MoveToAim), "Grab must start disabled over the chute.");
            ExecuteEvents.Execute(grab.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Require(cycle.Phase == ClawCycle.Stage.Ready, "Disabled Grab started a cycle.");

            var rect = (RectTransform)joystick.transform;
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(Vector3.zero));
            Require(ExecuteEvents.Execute(joystick.gameObject, pointer, ExecuteEvents.pointerDownHandler), "Joystick pointer-down");
            pointer.position = RectTransformUtility.WorldToScreenPoint(null,
                rect.TransformPoint(Vector3.right * joystick.radius));
            Require(ExecuteEvents.Execute(joystick.gameObject, pointer, ExecuteEvents.dragHandler), "Joystick drag");
            Require(Vector2.Distance(machine.Analog, Vector2.right) < .001f, "Expected full cardinal analog input.");
            int enabledStep = 0;
            for (int step = 1; step <= HoldSteps; step++)
            {
                updateInput();
                fixedMovement();
                refreshHud();
                Require(cycle.Phase == ClawCycle.Stage.Ready, "Aim moved out of Ready.");
                if (enabledStep == 0 && grab.interactable) enabledStep = step;
            }
            Vector2 end = machine.Aim;
            report.AppendLine(FormattableString.Invariant(
                $"held={HoldSteps * StepSeconds:F2}s threshold_step={enabledStep} end={end.ToString("F4")} delta_x={end.x - start.x:F4} delta_z={end.y - start.y:F4} label={label.text}"));
            Require(enabledStep > 0 && cycle.CanPress && grab.interactable && label.text == (english ? "Grab!" : KoreanUi.Grab) &&
                end.x > start.x && Mathf.Abs(end.y - start.y) < .001f, "Sustained aim must enable Grab across the chute boundary.");

            ExecuteEvents.Execute(joystick.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            updateInput();
            fixedMovement();
            Require(machine.Analog == Vector2.zero && Vector2.Distance(machine.Aim, end) < .0001f,
                "Pointer-up must stop movement.");

            ExecuteEvents.Execute(grab.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            refreshHud();
            report.AppendLine($"grab_click_phase={cycle.Phase} label={label.text} receipts={cycle.receiver.Count}");
            Require(cycle.Phase == ClawCycle.Stage.Preparing && !grab.interactable && label.text == (english ? "Working…" : KoreanUi.Busy) &&
                cycle.receiver.Store == null && cycle.receiver.Count == 0, "Grab click must start the normal automatic cycle.");
        }

        static Action Callback(MonoBehaviour component, string method)
        {
            var callback = component.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            if (callback == null) throw new MissingMethodException(component.GetType().Name, method);
            return (Action)callback.CreateDelegate(typeof(Action), component);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
