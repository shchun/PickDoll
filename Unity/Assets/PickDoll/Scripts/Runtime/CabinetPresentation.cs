using UnityEngine;

namespace PickDoll
{
    // Cosmetic transforms only. Physics and input remain owned by the machine.
    [DefaultExecutionOrder(150)]
    public sealed class CabinetPresentation : MonoBehaviour
    {
        public MachineController machine;
        public ClawCycle cycle;
        public AcquisitionFeedback feedback;
        public Transform stick, cap, button;
        public Renderer[] diffusers;
        public LineRenderer aimRing;
        Vector3 stickHome, capHome, buttonHome;
        Quaternion stickRotation;
        Vector2 previousAim, motion;
        MaterialPropertyBlock properties;
        void Awake()
        {
            stickHome = stick.localPosition; capHome = cap.localPosition;
            buttonHome = button.localPosition; stickRotation = stick.localRotation;
            previousAim = machine.Aim;
            properties = new MaterialPropertyBlock();
        }
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            var delta = machine.Aim - previousAim; previousAim = machine.Aim;
            var target = cycle.CanMove && dt > 0 ? Vector2.ClampMagnitude(delta / dt / Mathf.Max(.01f, machine.speed), 1) : Vector2.zero;
            motion = Vector2.Lerp(motion, target, 1 - Mathf.Exp(-18 * dt));
            stick.localRotation = stickRotation * Quaternion.Euler(motion.y * 17, 0, -motion.x * 17);
            var offset = new Vector3(motion.x, 0, motion.y) * .012f;
            cap.localPosition = capHome + offset;
            button.localPosition = Vector3.Lerp(button.localPosition, buttonHome - Vector3.up * (cycle.Busy ? .006f : 0), 1 - Mathf.Exp(-24 * dt));
            float wave = .5f + .5f * Mathf.Sin(Time.time * .65f);
            var color = Color.Lerp(new Color(.75f,.30f,.43f), new Color(.40f,.55f,.72f), wave);
            float accent = 0;
            if (feedback) color = feedback.TintCabinetLed(color, out accent);
            float brightness = Mathf.Lerp(feedback && feedback.Visible ? .85f : .48f, 1.10f, accent);
            float diffuseWhite = Mathf.Lerp(.55f, .22f, accent);
            foreach (var strip in diffusers)
            {
                strip.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", Color.Lerp(color, Color.white, diffuseWhite));
                properties.SetColor("_EmissionColor", color * brightness);
                strip.SetPropertyBlock(properties);
            }
            if (aimRing)
            {
                var tint = cycle.CanMove ? new Color(.32f,.90f,.74f,.8f) : new Color(1,.65f,.72f,.65f);
                aimRing.startColor = aimRing.endColor = tint;
            }
        }
        void OnDisable()
        {
            if (!stick) return;
            stick.localPosition=stickHome; stick.localRotation=stickRotation;
            cap.localPosition=capHome; button.localPosition=buttonHome;
            motion=Vector2.zero;
        }
    }
}
