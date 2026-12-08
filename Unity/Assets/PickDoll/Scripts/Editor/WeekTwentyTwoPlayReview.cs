using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PickDoll.Editor
{
    // Runs real PhysX callbacks in the Editor PlayerLoop with an isolated scene copy.
    public static class WeekTwentyTwoPlayReview
    {
        const string SessionKey = "PickDoll.Week22PlayReview";
        const string Fixture = "Assets/__PickDollWeek22PlayReview.unity";
        const float Dt = .01f;
        static readonly string[] Species = {
            "bear", "rabbit", "penguin", "hoodie_otter", "carrot_bunny", "cream_cushion", "patch_cat",
            "mandarin_octopus", "blueberry_whale", "cherry_mushroom", "mocha_hedgehog", "pistachio_turtle"
        };

        public static void Run() => Begin(false);
        public static void RunSettling() => Begin(true);

        static void Begin(bool settling)
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                Environment.GetCommandLineArgs().Any(arg => arg.StartsWith("--pickdoll-", StringComparison.Ordinal)) ||
                File.Exists(Fixture) || File.Exists(Fixture + ".meta") || AssetDatabase.LoadAssetAtPath<SceneAsset>(Fixture))
                throw new InvalidOperationException("Expected batch Edit Mode and an unused fixture path.");
            string root = Path.Combine(Path.GetTempPath(), "PickDoll-Week22-PlayReview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var scene = EditorSceneManager.OpenScene(WeekTwentyOneBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            if (!settling)
            {
                CheckStockAndSave(cycle, root);
                BearStatic(cycle.GetComponent<CollectionBook>(), root);
            }
            cycle.receiver.persistentProgress = false;
            cycle.stock = null;
            cycle.gripVariationEnabled = false;
            var gameAssembly = typeof(ClawCycle).Assembly;
            var keep = new HashSet<Type> {
                typeof(ClawCycle), typeof(ClawContactProbe), typeof(PickupFloorContact), typeof(PrizeReceiver),
                typeof(PrizeIdentity), typeof(MachineController), typeof(PlushResponse), typeof(PrizeDeliveryPresentation),
                typeof(WeekSixHud), typeof(CollectionBook), typeof(OrbitView), typeof(ComboTracker)
            };
            foreach (var component in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if (component.GetType().Assembly == gameAssembly && !keep.Contains(component.GetType()))
                    UnityEngine.Object.DestroyImmediate(component);
            if (!EditorSceneManager.SaveScene(scene, Fixture))
                throw new InvalidOperationException("Could not save the local fixture.");
            SessionState.SetString(SessionKey, root);
            SessionState.SetBool(SessionKey + ".settling", settling);
            SessionState.SetBool(SessionKey + ".reloadEnabled", EditorSettings.enterPlayModeOptionsEnabled);
            SessionState.SetInt(SessionKey + ".reloadFlags", (int)EditorSettings.enterPlayModeOptions);
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            Register();
            Debug.Log("PICKDOLL_WEEK22_PLAY_ROOT " + root);
            EditorApplication.delayCall += () =>
            {
                Debug.Log("PICKDOLL_WEEK22_ENTER_PLAY");
                EditorApplication.EnterPlaymode();
                EditorApplication.QueuePlayerLoopUpdate();
            };
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            if (!Application.isBatchMode || string.IsNullOrEmpty(SessionState.GetString(SessionKey, ""))) return;
            EditorApplication.playModeStateChanged -= OnMode;
            EditorApplication.playModeStateChanged += OnMode;
            EditorApplication.update -= AwaitPlay;
            EditorApplication.update += AwaitPlay;
        }

        static void AwaitPlay()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.update -= AwaitPlay;
            Debug.Log("PICKDOLL_WEEK22_PLAY_UPDATE");
            Verify();
        }

        static int result;
        static void OnMode(PlayModeStateChange mode)
        {
            if (mode != PlayModeStateChange.EnteredEditMode) return;
            SessionState.EraseString(SessionKey);
            EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(SessionKey + ".reloadFlags", 0);
            EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(SessionKey + ".reloadEnabled", false);
            EditorSceneManager.OpenScene(WeekTwentyOneBuilder.ScenePath);
            AssetDatabase.DeleteAsset(Fixture);
            EditorApplication.Exit(SessionState.GetInt(SessionKey + ".exit", 1));
        }

        static void Verify()
        {
            string root = SessionState.GetString(SessionKey, "");
            result = 1;
            var old = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                if (SessionState.GetBool(SessionKey + ".settling", false))
                {
                    WeekTwentyTwoSettlingReview.Run(Load(), root);
                    result = 0;
                    Debug.Log("PICKDOLL_WEEK22_SETTLING_COMPLETE " + root);
                    return;
                }
                string csv = Path.Combine(root, "trials.csv");
                File.WriteAllText(csv, "species,pose,x,y,z,start_roll,aim_x,aim_z,lowering_roll,grip,descent,peak_rise,carried,opened,chute,receipt,ticket\n");
                File.WriteAllText(Path.Combine(root, "contacts.csv"), "species,pose,phase,kind,claw_part,other,x,y,z\n");
                foreach (string id in Species.Skip(7))
                {
                    Trial(csv, id, "upright", .16f, .08f, 0);
                    Trial(csv, id, "side", .16f, .08f, 90);
                    Trial(csv, id, "corner", .32f, .32f, 0);
                }
                if (!Trial(csv, "pistachio_turtle", "side_aim_shell", .16f, .08f, 90, -.050f))
                    throw new InvalidOperationException("The shell-aligned turtle replay did not deliver exactly once.");
                foreach (string id in Species.Skip(7))
                    RequireDelivery(csv, id, "corner_aim_inside", .32f, .32f, 0, -.035f, -.035f);
                RequireDelivery(csv, "cherry_mushroom", "side_aim_cap", .16f, .08f, 90, -.035f, 0);
                Bear(root);
                result = 0;
                Debug.Log("PICKDOLL_WEEK22_PLAY_COMPLETE " + root);
            }
            catch (Exception exception) { Debug.LogException(exception); }
            finally
            {
                Physics.simulationMode = old;
                SessionState.SetInt(SessionKey + ".exit", result);
                EditorApplication.ExitPlaymode();
            }
        }

        static ClawCycle Load()
        {
            return UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
        }

        static void CheckStockAndSave(ClawCycle cycle, string root)
        {
            string Id(Rigidbody body) => body.GetComponent<PrizeIdentity>().SpeciesId;
            if (!cycle.GetComponent<CollectionBook>().models.Select(Id).SequenceEqual(Species) ||
                !cycle.prizes.Select(Id).SequenceEqual(Species.Take(7)))
                throw new InvalidOperationException("Catalog IDs or original stock slots changed.");
            var eligible = new HashSet<string>();
            for (int seed = 0; seed < 2048; seed++)
            {
                var round = cycle.stock.SelectRoundPrizes(seed);
                if (round.Length != 7 || round.Distinct().Count() != 7 || cycle.stock.NaturalLayout(seed).Length != 7)
                    throw new InvalidOperationException("Incorrect stock at seed " + seed);
                eligible.UnionWith(round.Select(Id));
            }
            if (!eligible.SetEquals(Species)) throw new InvalidOperationException("Candidate pool changed.");
            string dir = Directory.CreateDirectory(Path.Combine(root, "save-regression")).FullName;
            string v1 = Path.Combine(dir, "collection-v1.json");
            string v2 = Path.Combine(dir, "collection-v2.json");
            string original = "{\"version\":1,\"receipts\":[" + string.Join(",", Species.Take(7)
                .Select(id => "{\"ticket\":\"legacy-" + id + "\",\"species\":\"" + id + "\"}")) + "]}";
            File.WriteAllText(v1, original);
            var store = new CollectionStore(v2);
            if (store.Total != 7 || !Species.Take(7).All(id => store.CountFor(id) == 1))
                throw new InvalidOperationException("Legacy migration failed.");
            foreach (var id in Species.Skip(7))
                if (!store.Commit("new-" + id, id, out bool added) || !added)
                    throw new InvalidOperationException("Could not register " + id);
            store = new CollectionStore(v2);
            if (store.Total != 12 || !Species.All(id => store.CountFor(id) == 1) || File.ReadAllText(v1) != original)
                throw new InvalidOperationException("Reopened save did not preserve the twelve separate receipts.");
            File.WriteAllText(Path.Combine(root, "stock-and-save.txt"),
                "PASS: original seven IDs and slots; 2048 layouts of seven; 12 eligible; isolated v1 migration and v2 reload.\n");
        }

        static void RequireDelivery(string csv, string id, string pose, float x, float z, float roll, float dx, float dz)
        {
            if (!Trial(csv, id, pose, x, z, roll, dx, dz))
                throw new InvalidOperationException($"The alternate aim {id}/{pose} did not deliver exactly once.");
        }

        static bool Trial(string output, string id, string pose, float x, float z, float roll,
            float aimOffset = 0, float aimZOffset = 0)
        {
            var cycle = Load();
            var receiver = cycle.receiver;
            if (!receiver.pickupFloor || receiver.pickupFloor.GetComponent<PickupFloorContact>()?.receiver != receiver)
                throw new InvalidOperationException("Expected the actual tray floor callback.");
            var bodies = cycle.GetComponent<CollectionBook>().models;
            var body = bodies.Single(candidate => candidate.GetComponent<PrizeIdentity>().SpeciesId == id);
            var identity = body.GetComponent<PrizeIdentity>();
            foreach (var candidate in bodies) candidate.gameObject.SetActive(candidate == body);
            receiver.prizes = cycle.prizes = new[] { body };
            body.isKinematic = false;
            var aim = cycle.machine.carriage.localPosition;
            var target = new Vector2(x + aimOffset, z + aimZOffset);
            if (Mathf.Abs(target.x) > cycle.machine.travelLimit || Mathf.Abs(target.y) > cycle.machine.travelLimit ||
                receiver.OverHole(target))
                throw new InvalidOperationException("A trial aim is outside normal playable movement.");
            cycle.machine.carriage.localPosition = new Vector3(target.x, aim.y, target.y);
            cycle.ResetCycle();
            CheckAimTravel(cycle.machine, target, aim.y);
            var rotation = Quaternion.Euler(0, 0, roll);
            float y = .637f - PrizeStock.BoundsAt(body, Vector3.zero, rotation).min.y;
            body.position = new Vector3(x, y, z);
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            float startRoll = Mathf.DeltaAngle(0, body.rotation.eulerAngles.z);

            // The specified pose is present at the instant Grab is invoked.
            int receipts = 0;
            string ticket = identity.Ticket;
            void Acquired(PrizeIdentity acquired) { if (acquired == identity && acquired.Ticket == ticket) receipts++; }
            receiver.Acquired += Acquired;
            var fingerBodies = cycle.fingers.Select(finger => finger.GetComponent<Rigidbody>()).ToHashSet();
            var contacts = new Dictionary<(ClawCycle.Stage, string), string>();
            void RecordContacts(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
            {
                if (cycle.Phase != ClawCycle.Stage.Lowering && cycle.Phase != ClawCycle.Stage.Closing &&
                    cycle.Phase != ClawCycle.Stage.Raising && cycle.Phase != ClawCycle.Stage.Returning) return;
                foreach (var header in headers)
                for (int pairIndex = 0; pairIndex < header.pairCount; pairIndex++)
                {
                    var pair = header.GetContactPair(pairIndex);
                    if (pair.contactCount == 0 || !pair.collider || !pair.otherCollider) continue;
                    var first = pair.collider;
                    var second = pair.otherCollider;
                    if (!fingerBodies.Contains(first.attachedRigidbody)) (first, second) = (second, first);
                    if (!fingerBodies.Contains(first.attachedRigidbody) || fingerBodies.Contains(second.attachedRigidbody))
                        continue;
                    string kind = second.attachedRigidbody == body ? "prize" : "structure";
                    var key = (cycle.Phase, kind);
                    if (contacts.ContainsKey(key)) continue;
                    var p = pair.GetContactPoint(0).position;
                    contacts.Add(key, FormattableString.Invariant(
                        $"{id},{pose},{cycle.Phase},{kind},{first.name},{second.name},{p.x:F4},{p.y:F4},{p.z:F4}"));
                }
            }
            Physics.ContactEvent += RecordContacts;
            cycle.Press();
            float peak = 0;
            bool carried = false, opened = false;
            float? loweringRoll = null;
            for (int i = 0; i < 2300; i++)
            {
                cycle.Step(Dt);
                Physics.Simulate(Dt);
                receiver.Probe();
                if (cycle.Phase == ClawCycle.Stage.Lowering && !loweringRoll.HasValue)
                    loweringRoll = Mathf.DeltaAngle(0, body.rotation.eulerAngles.z);
                if (cycle.Phase == ClawCycle.Stage.Raising || cycle.Phase == ClawCycle.Stage.Returning)
                    peak = Mathf.Max(peak, body.position.y - y);
                carried |= cycle.Phase == ClawCycle.Stage.Returning && body.position.y > y + .045f &&
                    Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(x, z)) > .05f;
                opened |= cycle.Phase == ClawCycle.Stage.Opening;
                if (cycle.Phase == ClawCycle.Stage.Ready && receipts > 0) break;
            }
            Physics.ContactEvent -= RecordContacts;
            File.AppendAllLines(Path.Combine(Path.GetDirectoryName(output), "contacts.csv"), contacts.Values);
            File.AppendAllText(output, FormattableString.Invariant(
                $"{id},{pose},{x:F3},{y:F3},{z:F3},{startRoll:F2},{target.x:F3},{target.y:F3},{loweringRoll:F2},{cycle.CurrentGripScale:F2},{cycle.DescentStop},{peak:F4},{carried},{opened},{identity.EnteredChute},{receipts},{ticket}\n"));
            receiver.Acquired -= Acquired;
            return peak > .045f && carried && opened && identity.EnteredChute && identity.Delivered && receipts == 1 &&
                cycle.Phase == ClawCycle.Stage.Ready;
        }

        static void CheckAimTravel(MachineController machine, Vector2 target, float height)
        {
            var home = machine.homePosition;
            machine.carriage.localPosition = new Vector3(home.x, height, home.y);
            for (int step = 0; step < 400 && Vector2.Distance(machine.Aim, target) > .001f; step++)
                machine.Move(Vector2.ClampMagnitude((target - machine.Aim) / .025f, 1), Dt, false);
            if (Vector2.Distance(machine.Aim, target) > .001f)
                throw new InvalidOperationException("Normal movement cannot reach aim " + target.ToString("F3"));
            // Preserve the exact comparison target and initial suspended pose for the grip fixture.
            machine.carriage.localPosition = new Vector3(target.x, height, target.y);
            machine.ReleaseControls();
        }

        static void Bear(string root)
        {
            var cycle = Load();
            var book = cycle.GetComponent<CollectionBook>();
            var bear = book.models[0];
            bear.gameObject.SetActive(true);
            if (!bear.GetComponent<PrizeIdentity>() || bear.GetComponent<PrizeIdentity>().SpeciesId != "bear")
                throw new InvalidOperationException("Expected Mint Bear in the first catalog row.");
            var store = new CollectionStore(Path.Combine(root, "collection-v2.json"));
            if (store.CountFor("bear") == 0 && !store.Commit("fixture-bear", "bear", out _))
                throw new InvalidOperationException("Could not seed isolated Mint Bear.");
            typeof(PrizeReceiver).GetProperty(nameof(PrizeReceiver.Store)).SetValue(cycle.receiver, store);
            var previewField = typeof(CollectionBook).GetField("preview", BindingFlags.Instance | BindingFlags.NonPublic);
            var cameraField = typeof(CollectionBook).GetField("previewCamera", BindingFlags.Instance | BindingFlags.NonPublic);
            var save = typeof(WeekTwentyCatalogCapture).GetMethod("SaveFrame", BindingFlags.Static | BindingFlags.NonPublic);
            var results = new List<string>();
            void Capture(string label)
            {
                book.SetOpen(true);
                var model = (Transform)previewField.GetValue(book);
                var camera = (Camera)cameraField.GetValue(book);
                // Exercise the real rotation control and return to the same comparison yaw.
                book.Rotate(100);
                book.Rotate(-100);
                var renderers = model.GetComponentsInChildren<MeshRenderer>();
                var belly = renderers.First(renderer => renderer.name == "Belly" && renderer.sharedMaterial.name.Contains("Cream"));
                var source = bear.GetComponentsInChildren<MeshRenderer>(true).First(renderer => renderer.name == belly.name &&
                    renderer.sharedMaterial == belly.sharedMaterial &&
                    renderer.GetComponent<MeshFilter>().sharedMesh == belly.GetComponent<MeshFilter>().sharedMesh);
                float error = Quaternion.Angle(belly.transform.localRotation,
                    Quaternion.Inverse(bear.transform.rotation) * source.transform.rotation);
                results.Add($"{label} id=bear selected={book.SelectedIndex} count={store.CountFor("bear")} " +
                    $"yaw={model.localEulerAngles.y:F3} body_transform_delta={Quaternion.Angle(bear.rotation, bear.transform.rotation):F3} " +
                    $"belly_rotation_error={error:F3} material={belly.sharedMaterial.name} same_material={belly.sharedMaterial == source.sharedMaterial} " +
                    $"camera={camera.orthographicSize:F3}/{camera.nearClipPlane:F3}/{camera.farClipPlane:F3}");
                var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = camera.targetTexture };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                if (!(bool)save.Invoke(null, new object[] { camera, camera.targetTexture, Path.Combine(root, "bear-" + label + ".png") }))
                    throw new InvalidOperationException("Empty bear preview.");
                book.SetOpen(false);
                model.gameObject.SetActive(false);
                if (error > .1f) throw new InvalidOperationException("The preview mixed physics and displayed rotations: " + label);
            }
            Capture("initial");
            var old = Physics.autoSyncTransforms;
            try
            {
                Physics.autoSyncTransforms = false;
                Physics.SyncTransforms();
                // Reproduce a render/physics pose split without changing the saved book, material, or camera.
                bear.transform.rotation = Quaternion.Euler(75, 0, 0) * bear.transform.rotation;
                if (Quaternion.Angle(bear.rotation, bear.transform.rotation) < 60f)
                    throw new InvalidOperationException("The rig did not establish the test pose split.");
                Capture("pose-split");
                Capture("reopen");
            }
            finally { Physics.autoSyncTransforms = old; }
            File.WriteAllLines(Path.Combine(root, "bear-state.txt"), results);
        }

        static void BearStatic(CollectionBook book, string root)
        {
            var body = book.models[0];
            var original = body.transform.rotation;
            var save = typeof(WeekTwentyCatalogCapture).GetMethod("SaveFrame", BindingFlags.Static | BindingFlags.NonPublic);
            var notes = new List<string>();
            void Capture(string state)
            {
                book.CaptureCatalogPreviewInEditMode((id, model, camera) =>
                {
                    if (id != "bear") return;
                    var belly = model.GetComponentsInChildren<MeshRenderer>().First(renderer => renderer.name == "Belly" && renderer.sharedMaterial.name.Contains("Cream"));
                    var source = body.GetComponentsInChildren<MeshRenderer>(true).First(renderer => renderer.name == belly.name &&
                        renderer.sharedMaterial == belly.sharedMaterial &&
                        renderer.GetComponent<MeshFilter>().sharedMesh == belly.GetComponent<MeshFilter>().sharedMesh);
                    notes.Add($"{state} pose_delta={Quaternion.Angle(body.rotation, body.transform.rotation):F3} " +
                        $"belly_error={Quaternion.Angle(belly.transform.localRotation, Quaternion.Inverse(body.transform.rotation) * source.transform.rotation):F3} " +
                        $"yaw={model.localEulerAngles.y:F3} same_material={belly.sharedMaterial == source.sharedMaterial}");
                    var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = camera.targetTexture };
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                    save.Invoke(null, new object[] { camera, camera.targetTexture, Path.Combine(root, "static-bear-" + state + ".png") });
                });
            }
            Capture("initial");
            try
            {
                Physics.SyncTransforms();
                body.transform.rotation = Quaternion.Euler(75, 0, 0) * original;
                Capture("pose-split");
            }
            finally
            {
                body.transform.rotation = original;
                Physics.SyncTransforms();
            }
            File.WriteAllLines(Path.Combine(root, "static-bear.txt"), notes);
        }
    }
}
