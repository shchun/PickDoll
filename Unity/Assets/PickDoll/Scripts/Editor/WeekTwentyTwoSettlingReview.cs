using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;

namespace PickDoll.Editor
{
    // All bodies stay dynamic. Only the opening pose is prescribed, before normal movement.
    internal static class WeekTwentyTwoSettlingReview
    {
        const float Dt = .01f;
        const float Floor = .637f;
        static readonly Quaternion Side = Quaternion.Euler(0, 0, 90);

        internal static void Run(ClawCycle cycle, string root)
        {
            var catalog = cycle.GetComponent<CollectionBook>().models;
            Rigidbody Body(string id) => catalog.Single(b => b.GetComponent<PrizeIdentity>().SpeciesId == id);
            var turtle = Body("pistachio_turtle");
            var mushroom = Body("cherry_mushroom");
            var guards = UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude)
                .Where(item => item.name == "Transparent Chute Guard").ToArray();
            if (guards.Length == 0 || !cycle.receiver.pickupFloor.GetComponent<PickupFloorContact>())
                throw new InvalidOperationException("The regular guards and tray callback are required.");
            File.WriteAllLines(Path.Combine(root, "guards.txt"),
                guards.Select(guard => "min=" + guard.bounds.min.ToString("F4") + " max=" + guard.bounds.max.ToString("F4")));
            string trajectories = Path.Combine(root, "trajectory.csv");
            string contacts = Path.Combine(root, "support-contacts.csv");
            string outcomes = Path.Combine(root, "settling-outcomes.csv");
            File.WriteAllText(trajectories, "fixture,time,x,y,z,qx,qy,qz,qw,angle_to_side,guard_distance,velocity,angular_speed,aim_x,aim_z\n");
            File.WriteAllText(contacts, "fixture,time,phase,subject,other,capsule_center,point_x,point_y,point_z\n");
            File.WriteAllText(outcomes, "fixture,settled_at,grab_time,angle,aim_x,aim_z,descent,rise,carried,opened,chute,receipt,ticket\n");

            var cushion = Body("cream_cushion");
            if (WeekTwentyTwoPoseFixture.Resolve(true, true, WeekTwentyTwoPoseFixture.SupportedTurtleCase, false,
                    out string selected, out bool side) != WeekTwentyTwoPoseFixture.Request.Selected ||
                selected != "pistachio_turtle" || !side)
                throw new InvalidOperationException("The supported turtle intent is not available.");
            var supported = WeekTwentyTwoPoseFixture.SupportedTurtlePoses(turtle, cushion);
            File.WriteAllText(Path.Combine(root, "supported-pose.txt"),
                $"turtle={supported.turtle.position.ToString("F5")} rotation={supported.turtle.rotation.ToString("F5")}\n" +
                $"cushion={supported.cushion.position.ToString("F5")} rotation={supported.cushion.rotation.ToString("F5")}\n");
            Trial("original-turtle", turtle, .16f, .08f, null, true);
            Trial("original-mushroom", mushroom, .16f, .08f, null, false);
            Trial("translated-free", turtle, .27f, .23f, null, true);
            Trial("supported-center", turtle, .27f, .23f, cushion, false, tolerance: .15f);
            if (!Trial("supported-shell", turtle, .27f, .23f, cushion, false,
                new Vector2(0, -.02f), .15f))
                throw new InvalidOperationException("The supported side pose did not reach the tray at the shell aim.");

            bool Trial(string name, Rigidbody item, float x, float z, Rigidbody neighbor,
                bool tryWhenTipped, Vector2 aimOffset = default, float tolerance = 5f)
            {
                var receiver = cycle.receiver;
                var machine = cycle.machine;
                var targets = neighbor ? new[] { item, neighbor } : new[] { item };
                foreach (var b in catalog) b.gameObject.SetActive(targets.Contains(b));
                foreach (var b in targets) b.isKinematic = false;
                cycle.prizes = receiver.prizes = targets;
                machine.ResetPosition();
                if (neighbor)
                {
                    Place(item, supported.turtle.position, supported.turtle.rotation);
                    Place(neighbor, supported.cushion.position, supported.cushion.rotation);
                }
                else Place(item, new Vector3(x, Floor - PrizeStock.BoundsAt(item, Vector3.zero, Side).min.y, z), Side);
                Physics.SyncTransforms();
                var identity = item.GetComponent<PrizeIdentity>();
                var fingers = cycle.fingers.Select(finger => finger.GetComponent<Rigidbody>()).ToHashSet();
                var contactKeys = new HashSet<(ClawCycle.Stage, string, Collider)>();
                var contactRows = new List<string>();
                float t = 0;
                void Observe(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
                {
                    foreach (var header in headers)
                    for (int i = 0; i < header.pairCount; i++)
                    {
                        var pair = header.GetContactPair(i);
                        if (pair.contactCount == 0 || !pair.collider || !pair.otherCollider) continue;
                        var first = pair.collider;
                        var second = pair.otherCollider;
                        bool relevant(Collider c) => c.attachedRigidbody == item ||
                            (cycle.Phase != ClawCycle.Stage.Ready && fingers.Contains(c.attachedRigidbody));
                        if (!relevant(first)) (first, second) = (second, first);
                        if (!relevant(first)) continue;
                        var key = (cycle.Phase, second.name, first);
                        if (!contactKeys.Add(key)) continue;
                        var point = pair.GetContactPoint(0).position;
                        string part = first is CapsuleCollider capsule ? capsule.center.ToString("F4").Replace(',', '/') : first.name;
                        string subject = first.attachedRigidbody == item ? "body" : part;
                        contactRows.Add(FormattableString.Invariant(
                            $"{name},{t:F2},{cycle.Phase},{subject},{second.name},{part},{point.x:F4},{point.y:F4},{point.z:F4}"));
                    }
                }
                Physics.ContactEvent += Observe;
                var rows = new List<string>();
                void Sample()
                {
                    var p = item.position;
                    var q = item.rotation;
                    float guard = guards.Min(g => Vector3.Distance(p, g.ClosestPoint(p)));
                    rows.Add(FormattableString.Invariant(
                        $"{name},{t:F2},{p.x:F4},{p.y:F4},{p.z:F4},{q.x:F5},{q.y:F5},{q.z:F5},{q.w:F5},{Quaternion.Angle(Side,q):F2},{guard:F4},{item.linearVelocity.magnitude:F4},{item.angularVelocity.magnitude:F4},{machine.Aim.x:F4},{machine.Aim.y:F4}"));
                }
                float? settled = null;
                int quiet = 0;
                var target = new Vector2(x - .05f, z) + aimOffset;
                try
                {
                    Sample();
                    for (int i = 1; i <= 300; i++)
                    {
                        t = i * Dt;
                        machine.Move(Vector2.ClampMagnitude((target - machine.Aim) / .025f, 1), Dt, false);
                        Tick();
                        quiet = item.linearVelocity.sqrMagnitude < .0004f && item.angularVelocity.sqrMagnitude < .01f
                            ? quiet + 1 : 0;
                        if (!settled.HasValue && quiet >= 15) settled = t;
                        if (i is 1 or 5 or 10 or 20 or 35 or 50 or 75 or 100 or 150 or 200 or 250 or 300) Sample();
                    }
                    float angle = Quaternion.Angle(Side, item.rotation);
                    if (tryWhenTipped)
                    {
                        // Follow the live shell after settling without repositioning either rigidbody.
                        var shell = item.GetComponents<CapsuleCollider>().First(part => part.height > .15f);
                        Vector3 center = item.position + item.rotation * shell.center;
                        target = new Vector2(center.x, center.z);
                        for (int i = 0; i < 250 && Vector2.Distance(machine.Aim, target) > .003f; i++)
                        {
                            t += Dt;
                            machine.Move(Vector2.ClampMagnitude((target - machine.Aim) / .025f, 1), Dt, false);
                            Tick();
                        }
                        angle = Quaternion.Angle(Side, item.rotation);
                    }
                    machine.ReleaseControls();
                    Sample();

                    string ticket = identity.Ticket;
                    int receipt = 0;
                    bool carried = false, opened = false;
                    float rise = 0, grab = t;
                    if ((angle <= tolerance || tryWhenTipped) && Vector2.Distance(machine.Aim, target) <= .003f &&
                        cycle.CanPress)
                    {
                        float y = item.position.y;
                        Vector3 grabbedAt = item.position;
                        void Acquired(PrizeIdentity prize) { if (prize == identity && prize.Ticket == ticket) receipt++; }
                        receiver.Acquired += Acquired;
                        try
                        {
                            cycle.Press();
                            for (int i = 0; i < 2300; i++)
                            {
                                t += Dt;
                                Tick();
                                if (cycle.Phase == ClawCycle.Stage.Raising || cycle.Phase == ClawCycle.Stage.Returning)
                                    rise = Mathf.Max(rise, item.position.y - y);
                                carried |= cycle.Phase == ClawCycle.Stage.Returning && item.position.y > y + .045f &&
                                    Vector2.Distance(new Vector2(grabbedAt.x, grabbedAt.z), new Vector2(item.position.x, item.position.z)) > .05f;
                                opened |= cycle.Phase == ClawCycle.Stage.Opening;
                                if (cycle.Phase == ClawCycle.Stage.Ready && receipt > 0) break;
                            }
                        }
                        finally { receiver.Acquired -= Acquired; }
                    }
                    else grab = -1;
                    File.AppendAllText(outcomes, FormattableString.Invariant(
                        $"{name},{settled:F2},{grab:F2},{angle:F2},{target.x:F4},{target.y:F4},{cycle.DescentStop},{rise:F4},{carried},{opened},{identity.EnteredChute},{receipt},{ticket}\n"));
                    return angle <= tolerance && carried && opened && identity.EnteredChute && receipt == 1;
                }
                finally
                {
                    Physics.ContactEvent -= Observe;
                    File.AppendAllLines(contacts, contactRows);
                    File.AppendAllLines(trajectories, rows);
                }

                void Tick()
                {
                    cycle.Step(Dt);
                    Physics.Simulate(Dt);
                    receiver.Probe();
                }
            }
        }

        static void Place(Rigidbody body, Vector3 position, Quaternion rotation)
        {
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }
    }
}
