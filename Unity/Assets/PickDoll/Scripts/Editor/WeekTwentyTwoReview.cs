using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PickDoll.Editor
{
    public static class WeekTwentyTwoReview
    {
        const float Delta = .01f;
        const float Floor = .635f;
        static readonly string[] Species = {
            "bear", "rabbit", "penguin", "hoodie_otter", "carrot_bunny", "cream_cushion", "patch_cat",
            "mandarin_octopus", "blueberry_whale", "cherry_mushroom", "mocha_hedgehog", "pistachio_turtle"
        };

        public static void Run()
        {
            var flags = Environment.GetCommandLineArgs().Where(arg => arg.StartsWith("--pickdoll-", StringComparison.Ordinal));
            Require(Application.isBatchMode && !Application.isPlaying &&
                flags.SequenceEqual(new[] { WeekSeventeenCheckIsolation.Argument }) &&
                !WeekSeventeenCheckIsolation.SuppressSceneStartup, "Run in batch Edit Mode with --pickdoll-week17-check.");
            string root = WeekSeventeenCheckIsolation.Root;
            Require(WeekSeventeenCheckIsolation.IsIsolatedPath(root) && !Directory.Exists(root) && !File.Exists(root),
                "Expected a fresh isolation directory.");
            Directory.CreateDirectory(root);
            string matrix = Path.Combine(root, "conditions.csv");
            File.WriteAllText(matrix, "species,condition,ready,approach,descent_stop,lifted,dropped_before_chute,carried,released,entered,tray,receipt,returned\n");
            var previous = Physics.simulationMode;
            int previousFrameRate = Application.targetFrameRate;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                CheckCatalog(root);
                foreach (var id in Species)
                {
                    Trial(matrix, id, "upright", new Vector2(.16f, .08f), Quaternion.identity);
                    if (Array.IndexOf(Species, id) < 7) continue;
                    Trial(matrix, id, "side", new Vector2(.16f, .08f), Quaternion.Euler(0, 0, 90f));
                    Trial(matrix, id, "corner", new Vector2(.32f, .32f), Quaternion.identity);
                }
                Trial(matrix, "pistachio_turtle", "side_aim_x+0.035", new Vector2(.16f, .08f),
                    Quaternion.Euler(0, 0, 90f), new Vector2(.035f, 0));
                Trial(matrix, "pistachio_turtle", "side_aim_z+0.035", new Vector2(.16f, .08f),
                    Quaternion.Euler(0, 0, 90f), new Vector2(0, .035f));
                CaptureCatalog(root);
                CaptureCabinet(root);
                Debug.Log("PICKDOLL_WEEK22_REVIEW_COMPLETE root=" + root);
            }
            finally
            {
                Physics.simulationMode = previous;
                Application.targetFrameRate = previousFrameRate;
            }
        }

        static ClawCycle Open()
        {
            EditorSceneManager.OpenScene(WeekTwentyOneBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            cycle.receiver.persistentProgress = false;
            return cycle;
        }

        static void CheckCatalog(string root)
        {
            var cycle = Open();
            var book = cycle.GetComponent<CollectionBook>();
            Require(book.models.Select(Id).SequenceEqual(Species) && cycle.prizes.SequenceEqual(book.models.Take(7)),
                "Catalog IDs or original slots changed.");
            var eligible = new HashSet<string>();
            for (int seed = 0; seed < 2048; seed++)
            {
                var round = cycle.stock.SelectRoundPrizes(seed);
                Require(round.Length == 7 && round.Distinct().Count() == 7 && cycle.stock.NaturalLayout(seed).Length == 7,
                    "Unexpected round at seed " + seed);
                eligible.UnionWith(round.Select(Id));
            }
            Require(eligible.SetEquals(Species), "Some species are missing from the candidate pool.");
            var legacy = "{\"version\":1,\"receipts\":[" + string.Join(",", Species.Take(7).Select(id =>
                "{\"ticket\":\"old-" + id + "\",\"species\":\"" + id + "\"}")) + "]}";
            string oldPath = Path.Combine(root, "collection-v1.json");
            string savePath = Path.Combine(root, "collection-v2.json");
            File.WriteAllText(oldPath, legacy);
            var store = new CollectionStore(savePath);
            Require(Species.Take(7).All(id => store.CountFor(id) == 1) && File.ReadAllText(oldPath) == legacy,
                "Legacy receipt migration failed.");
            InvokeAwake(cycle.GetComponent<WeekSixHud>());
            InvokeAwake(book);
            typeof(PrizeReceiver).GetProperty(nameof(PrizeReceiver.Store)).SetValue(cycle.receiver, store);
            book.Refresh();
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            var safe = canvas.transform.Find("Safe Area");
            var modal = safe.Find("Collection modal");
            var list = modal.GetComponentInChildren<ScrollRect>(true);
            var cards = list.content.Cast<Transform>().ToArray();
            Require(cards.Length == Species.Length && cards.All(card =>
                card.GetComponentsInChildren<Text>(true).Length == 0 &&
                card.GetComponentsInChildren<RawImage>(true).Length == 1 &&
                card.GetComponent<Button>()), "Expected image-only selectable catalog cards.");
            var caption = modal.Find("Selected plush name").GetComponentInChildren<Text>(true);
            var previewField = typeof(CollectionBook).GetField("preview", BindingFlags.Instance | BindingFlags.NonPublic);
            void CheckCard(int index, bool discovered)
            {
                if (previewField.GetValue(book) is Transform preview && preview)
                    UnityEngine.Object.DestroyImmediate(preview.gameObject);
                cards[index].GetComponent<Button>().onClick.Invoke();
                var identity = book.models[index].GetComponent<PrizeIdentity>();
                string expected = discovered
                    ? KoreanUi.PrizeName(identity.SpeciesId, identity.displayName) + "  /  1"
                    : "아직 이 인형을 뽑지 못했어요.";
                Require(book.SelectedIndex == index && caption.text == expected &&
                    ((Color32)cards[index].GetComponent<SoftPanel>().color).Equals((Color32)new Color(.99f,.72f,.43f)),
                    "Incorrect selected catalog detail or border for " + Species[index]);
            }
            var report = new List<string> { "catalog=12 round=7 eligible=12 layouts=2048 legacy=7", "image-only cards=12" };
            for (int i = 0; i < cards.Length; i++) CheckCard(i, i < 7);
            foreach (Transform panel in safe) panel.gameObject.SetActive(panel == modal);
            var camera = Camera.main;
            const int captureLayer = 30;
            foreach (var item in canvas.GetComponentsInChildren<Transform>(true))
                item.gameObject.layer = captureLayer;
            camera.cullingMask = 1 << captureLayer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .07f, .16f);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .1f;
            CaptureCamera(camera, Path.Combine(root, "catalog-rows.png"), () =>
            {
                typeof(CollectionBook).GetMethod("LayoutCards", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(book, null);
                list.verticalNormalizedPosition = 0;
            });
            foreach (var id in Species.Skip(7))
                Require(store.Commit("new-" + id, id, out bool added) && added, "Could not register " + id);
            book.Refresh();
            for (int i = 0; i < cards.Length; i++) CheckCard(i, true);
            var reopened = new CollectionStore(savePath);
            Require(reopened.Total == Species.Length && Species.All(id => reopened.CountFor(id) == 1) &&
                File.ReadAllText(oldPath) == legacy, "Reopened save lost receipts or changed the legacy save.");
            report.Add("All five locked species show the discovered name and quantity in the selected detail after receipt.");
            report.Add("Reopened save has one receipt per species and preserves the legacy file.");
            File.WriteAllLines(Path.Combine(root, "catalog.txt"), report);
        }

        static void InvokeAwake(MonoBehaviour component) =>
            component.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);

        static void Trial(string matrix, string id, string condition, Vector2 position, Quaternion rotation,
            Vector2 aimOffset = default)
        {
            Vector2 aim = position + aimOffset;
            var cycle = Open();
            var receiver = cycle.receiver;
            var catalog = cycle.GetComponent<CollectionBook>().models;
            cycle.stock = null;
            cycle.Initialize();
            cycle.gripVariationEnabled = false; // Common nominal grip for comparisons.
            var body = catalog.Single(candidate => Id(candidate) == id);
            var identity = body.GetComponent<PrizeIdentity>();
            foreach (var candidate in catalog) candidate.gameObject.SetActive(candidate == body);
            receiver.prizes = cycle.prizes = new[] { body };
            cycle.ResetCycle();
            var bounds = PrizeStock.BoundsAt(body, Vector3.zero, rotation);
            var start = new Vector3(position.x, Floor + .002f - bounds.min.y, position.y);
            body.position = start;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();

            // Drive the same carriage movement and claw state machine used by a normal grab.
            for (int i = 0; i < 400 && Vector2.Distance(cycle.machine.Aim, aim) > .005f; i++)
            {
                var remaining = aim - cycle.machine.Aim;
                cycle.machine.Move(Vector2.ClampMagnitude(remaining / .025f, 1), Delta, false);
                Step(cycle);
            }
            cycle.machine.ReleaseControls();
            for (int i = 0; i < 60; i++) Step(cycle);
            bool ready = cycle.CanPress && Vector2.Distance(cycle.machine.Aim, aim) < .012f;
            float baseline = body.position.y;
            cycle.Press();
            bool approached = false, lifted = false, dropped = false, carried = false, released = false, tray = false;
            Bounds floor = receiver.pickupFloor.bounds;
            var parts = body.GetComponentsInChildren<Collider>();
            for (int tick = 0; tick < 2300; tick++)
            {
                Step(cycle);
                receiver.Probe();
                approached |= cycle.Phase == ClawCycle.Stage.Lowering;
                bool raised = body.position.y > baseline + .045f;
                lifted |= raised && (cycle.Phase == ClawCycle.Stage.Raising || cycle.Phase == ClawCycle.Stage.Returning);
                carried |= raised && cycle.Phase == ClawCycle.Stage.Returning &&
                    Vector2.Distance(new Vector2(body.position.x, body.position.z), aim) > .05f;
                released |= raised && carried && cycle.Phase == ClawCycle.Stage.Opening;
                dropped |= lifted && !identity.EnteredChute && !raised &&
                    cycle.Phase != ClawCycle.Stage.Opening && cycle.Phase != ClawCycle.Stage.Repositioning;
                if (!tray && identity.EnteredChute && parts.Any(part => AtTray(part, floor)))
                {
                    tray = true;
                    // Edit Mode simulates contact geometry; deliver through the receiver endpoint.
                    receiver.TouchPickupFloor(identity);
                    receiver.TouchPickupFloor(identity);
                }
                if (identity.Delivered && cycle.Phase == ClawCycle.Stage.Ready) break;
            }
            File.AppendAllText(matrix, string.Join(",", id, condition, ready, approached, cycle.DescentStop, lifted,
                dropped, carried, released, identity.EnteredChute, tray, receiver.Count, cycle.Phase == ClawCycle.Stage.Ready) + "\n");
        }

        static void Step(ClawCycle cycle)
        {
            cycle.Step(Delta);
            Physics.Simulate(Delta);
        }

        static bool AtTray(Collider part, Bounds floor)
        {
            var center = part.bounds.center;
            var point = part.ClosestPoint(new Vector3(center.x, floor.max.y, center.z));
            return point.x > floor.min.x && point.x < floor.max.x && point.z > floor.min.z &&
                point.z < floor.max.z && Mathf.Abs(point.y - floor.max.y) < .008f;
        }

        static void CaptureCatalog(string root)
        {
            var book = Open().GetComponent<CollectionBook>();
            var saveFrame = typeof(WeekTwentyCatalogCapture).GetMethod("SaveFrame", BindingFlags.Static | BindingFlags.NonPublic);
            bool warmup = true;
            book.CaptureCatalogPreviewInEditMode((id, model, camera) =>
            {
                if (Array.IndexOf(Species, id) < 7) return;
                var target = camera.targetTexture;
                foreach (int yaw in new[] { 0, -40, 180 })
                {
                    model.localRotation = Quaternion.Euler(0, yaw, 0);
                    if (warmup)
                    {
                        RenderPipeline.SubmitRenderRequest(camera,
                            new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                        warmup = false;
                    }
                    string path = Path.Combine(root, $"{id}-{yaw}.png");
                    Require((bool)saveFrame.Invoke(null, new object[] { camera, target, path }), "Empty frame " + path);
                }
            });
        }

        static void CaptureCabinet(string root)
        {
            var cycle = Open();
            var models = cycle.GetComponent<CollectionBook>().models;
            foreach (var body in models) body.gameObject.SetActive(false);
            var poses = new[] { new Vector2(.04f, -.27f), new Vector2(.28f, -.21f), new Vector2(-.26f, .19f),
                new Vector2(-.02f, .12f), new Vector2(.25f, .10f) };
            for (int i = 0; i < poses.Length; i++)
            {
                var body = models[7 + i];
                var bounds = PrizeStock.BoundsAt(body, Vector3.zero, Quaternion.identity);
                body.transform.SetPositionAndRotation(new Vector3(poses[i].x, Floor - bounds.min.y, poses[i].y),
                    Quaternion.identity);
                body.gameObject.SetActive(true);
            }
            var camera = Camera.main;
            var orbit = camera.GetComponent<OrbitView>();
            camera.aspect = .75f;
            orbit.elevation = 25f;
            orbit.ZoomByRatio(2f);
            CaptureCamera(camera, Path.Combine(root, "cabinet-five.png"));
        }

        static void CaptureCamera(Camera camera, string path, Action afterCanvasLayout = null)
        {
            var target = new RenderTexture(900, 1200, 24);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                target.Create();
                camera.targetTexture = target;
                camera.rect = new Rect(0, 0, 1, 1);
                camera.aspect = (float)target.width / target.height;
                Canvas.ForceUpdateCanvases();
                afterCanvasLayout?.Invoke();
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                Require(pixels.Any(pixel => !pixel.Equals(pixels[0])), "Empty camera capture " + path);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        static string Id(Rigidbody body) => body.GetComponent<PrizeIdentity>().SpeciesId;

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
