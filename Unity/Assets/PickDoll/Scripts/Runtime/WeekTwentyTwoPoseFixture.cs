using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;

namespace PickDoll
{
    // Explicit Development Android fixture. Normal startup never selects a case.
    public sealed class WeekTwentyTwoPoseFixture : MonoBehaviour
    {
        public const string IntentExtra = "pickdoll.week22.pose";
        public enum Request { None, Reject, Selected }
        static Request request;
        static string caseName, species;
        static bool side;
        internal static bool Requested => request != Request.None;
        internal static bool Valid => request == Request.Selected;

        public static Request Resolve(bool development, bool present, string value, bool conflict,
            out string speciesId, out bool sideways)
        {
            speciesId = null;
            sideways = false;
            if (!development || !present) return Request.None;
            if (conflict || value == null) return Request.Reject;
            switch (value)
            {
                case "octopus-corner": speciesId = "mandarin_octopus"; break;
                case "whale-corner": speciesId = "blueberry_whale"; break;
                case "mushroom-corner": speciesId = "cherry_mushroom"; break;
                case "hedgehog-corner": speciesId = "mocha_hedgehog"; break;
                case "turtle-corner": speciesId = "pistachio_turtle"; break;
                case "mushroom-side": speciesId = "cherry_mushroom"; sideways = true; break;
                case "turtle-side": speciesId = "pistachio_turtle"; sideways = true; break;
                default: return Request.Reject;
            }
            return Request.Selected;
        }

        internal static void InspectIntent(bool present, string value, bool conflictingIntent)
        {
            bool conflict = conflictingIntent || Environment.GetCommandLineArgs()
                .Any(arg => arg.StartsWith("--pickdoll-", StringComparison.Ordinal));
            request = Resolve(Debug.isDebugBuild, present, value, conflict, out species, out side);
            caseName = value;
        }

        public static PrizeStock.Pose StartingPose(Rigidbody body, bool sideways)
        {
            var rotation = sideways ? Quaternion.Euler(0, 0, 90f) : Quaternion.identity;
            float y = .637f - PrizeStock.BoundsAt(body, Vector3.zero, rotation).min.y;
            return new PrizeStock.Pose {
                position = new Vector3(sideways ? .160f : .320f, y, sideways ? .080f : .320f),
                rotation = rotation
            };
        }

        internal static bool TryRestock(PrizeStock stock)
        {
            if (!WeekSeventeenCheckIsolation.PoseFixtureActive) return false;
            var cycle = stock.GetComponent<ClawCycle>();
            var fixture = cycle.GetComponent<WeekTwentyTwoPoseFixture>();
            if (!fixture) fixture = cycle.gameObject.AddComponent<WeekTwentyTwoPoseFixture>();
            fixture.Arrange(cycle);
            return true;
        }

        ClawCycle cycle;
        Rigidbody body;
        PrizeIdentity identity;
        HashSet<Rigidbody> fingers;
        readonly HashSet<(ClawCycle.Stage, string)> contactSamples = new HashSet<(ClawCycle.Stage, string)>();
        ClawCycle.Stage lastPhase;
        int round, attempt, stableTicks;
        bool settled;

        void Arrange(ClawCycle machine)
        {
            if (!cycle)
            {
                cycle = machine;
                fingers = cycle.fingers.Select(finger => finger.GetComponent<Rigidbody>()).ToHashSet();
                cycle.receiver.Acquired += Acquired;
                Physics.ContactEvent += Contacts;
                var automatic = cycle.GetComponent<AutomaticRestock>();
                if (automatic) automatic.enabled = false;
            }
            var catalog = cycle.GetComponent<CollectionBook>().models;
            body = catalog.Single(candidate => candidate.GetComponent<PrizeIdentity>().SpeciesId == species);
            identity = body.GetComponent<PrizeIdentity>();
            var pose = StartingPose(body, side);
            foreach (var candidate in catalog)
                if (candidate != body) candidate.gameObject.SetActive(false);
            body.gameObject.SetActive(true);
            body.isKinematic = false;
            body.position = pose.position;
            body.rotation = pose.rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            identity.Rearm();
            cycle.receiver.prizes = cycle.prizes = new[] { body };
            cycle.gripVariationEnabled = false;
            Physics.SyncTransforms();
            body.WakeUp();
            round++;
            attempt = stableTicks = 0;
            settled = false;
            contactSamples.Clear();
            lastPhase = cycle.Phase;
            Write("placed", "neighbors=0 nominal_grip=1 " + Snapshot());
        }

        internal void RecordGrab()
        {
            if (!identity || identity.Delivered) return;
            attempt++;
            contactSamples.Clear();
            Write("grab", Snapshot());
        }

        void FixedUpdate()
        {
            if (!body) return;
            if (!settled && attempt == 0)
            {
                stableTicks = body.linearVelocity.sqrMagnitude < .0004f && body.angularVelocity.sqrMagnitude < .01f
                    ? stableTicks + 1 : 0;
                if (stableTicks >= 15)
                {
                    settled = true;
                    Write("settled", Snapshot());
                }
            }
            if (attempt == 0 || cycle.Phase == lastPhase) return;
            lastPhase = cycle.Phase;
            Write("phase", Snapshot());
        }

        void Contacts(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
        {
            if (attempt == 0 || cycle.Phase == ClawCycle.Stage.Ready) return;
            foreach (var header in headers)
            for (int i = 0; i < header.pairCount; i++)
            {
                var pair = header.GetContactPair(i);
                if (pair.contactCount == 0 || !pair.collider || !pair.otherCollider) continue;
                var finger = pair.collider;
                var other = pair.otherCollider;
                if (!fingers.Contains(finger.attachedRigidbody)) (finger, other) = (other, finger);
                if (!fingers.Contains(finger.attachedRigidbody) || fingers.Contains(other.attachedRigidbody)) continue;
                string kind = other.attachedRigidbody == body ? "prize" : "structure";
                if (!contactSamples.Add((cycle.Phase, kind))) continue;
                var point = pair.GetContactPoint(0).position;
                Write("contact", FormattableString.Invariant(
                    $"phase={cycle.Phase} kind={kind} finger={finger.name} other={other.name} point=({point.x:F4},{point.y:F4},{point.z:F4})"));
            }
        }

        void Acquired(PrizeIdentity prize)
        {
            if (prize == identity) Write("receipt", "count=" + cycle.receiver.Count + " " + Snapshot());
        }

        string Snapshot()
        {
            var p = body.position;
            var q = body.rotation;
            var aim = cycle.machine.Aim;
            return FormattableString.Invariant(
                $"phase={cycle.Phase} pos=({p.x:F4},{p.y:F4},{p.z:F4}) quat=({q.x:F5},{q.y:F5},{q.z:F5},{q.w:F5}) aim=({aim.x:F4},{aim.y:F4}) grip={cycle.CurrentGripScale:F2} descent={cycle.DescentStop}");
        }

        void Write(string action, string details)
        {
            string line = $"case={caseName} species={species} round={round} attempt={attempt} ticket={identity.Ticket} {details}";
            LocalDiagnostics.Write("week22_pose_" + action, line);
            Debug.Log("PICKDOLL_WEEK22_POSE " + action + " " + line);
        }

        void OnDestroy()
        {
            Physics.ContactEvent -= Contacts;
            if (cycle && cycle.receiver) cycle.receiver.Acquired -= Acquired;
        }
    }
}
