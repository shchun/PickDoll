using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PickDoll.Editor
{
    public static class WeekTwentyBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week20.unity";
        const string AssetFolder = "Assets/PickDoll/Prizes/Week20";
        const string FabricPath = "Assets/PickDoll/Materials/Week10 Fabric weave.asset";

        [MenuItem("PickDoll/Week 20/Generate Scene")]
        public static void Generate()
        {
            var scene = EditorSceneManager.OpenScene(WeekSeventeenBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            if (!AssetDatabase.IsValidFolder(AssetFolder))
                AssetDatabase.CreateFolder("Assets/PickDoll/Prizes", "Week20");

            var cream = Fabric("Vanilla fabric", new Color(.97f, .83f, .65f));
            var thread = Fabric("Cocoa eye thread", new Color(.13f, .065f, .055f));
            var orange = Fabric("Mandarin fabric", new Color(1f, .49f, .23f));
            var blueberry = Fabric("Blueberry fabric", new Color(.45f, .39f, .65f));
            var octopus = CreateBody(cycle, "mandarin_octopus", "Mandarin Octopus", .087f, .052f);
            var whale = CreateBody(cycle, "blueberry_whale", "Blueberry Whale", .089f, .046f);
            var octopusThread = Fabric("Mandarin octopus eye thread", new Color(.065f, .029f, .023f), matteThread: true);
            BuildOctopus(octopus, orange, cream, octopusThread);
            BuildWhale(whale, blueberry, cream, thread);

            var friction = cycle.prizes[0].GetComponent<Collider>().sharedMaterial;
            foreach (var body in new[] { octopus, whale })
            {
                foreach (var collider in body.GetComponents<Collider>())
                {
                    collider.sharedMaterial = friction;
                    collider.contactOffset = .0015f;
                }
                body.ResetInertiaTensor();
                body.gameObject.SetActive(false);
            }
            var alternates = new[] { octopus, whale };
            cycle.stock.SetAlternatePrizes(alternates);
            var book = cycle.GetComponent<CollectionBook>();
            book.models = book.models.Concat(alternates).ToArray();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save the Week20 scene.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Check();
        }

        // Packages the committed scene without running Generate or changing PlayerSettings.
        public static void BuildManualWindows() =>
            BuildIsolatedManualWindows(ScenePath, "20", "PICKDOLL_WEEK20_MANUAL_PLAYER");

        internal static void BuildIsolatedManualWindows(string scenePath, string week, string playerDefine, string kind = "Manual")
        {
            if (!Application.isBatchMode || EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                throw new BuildFailedException("Use Unity batch mode with -buildTarget Win64.");
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath))
                throw new BuildFailedException($"The committed Week{week} scene is missing.");
            string output = Path.Combine(Path.GetTempPath(), $"PickDoll-Week{week}-{kind}Build-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(output);
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = Path.Combine(output, $"PickDoll-Week{week}{(kind == "Manual" ? "" : "-" + kind)}.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
                extraScriptingDefines = new[] { playerDefine }
            });
            if (result.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Week{week} {kind} Windows build failed: " + result.summary.result);
            Debug.Log($"PICKDOLL_WEEK{week}_{kind.ToUpperInvariant()}_BUILD path=" + result.summary.outputPath);
        }

        public static void Check()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var original = cycle.prizes;
            var book = cycle.GetComponent<CollectionBook>();
            var catalog = book.models;
            var ids = catalog.Select(Species).ToArray();
            if (original.Length != 7 || ids.Length != 9 || ids.Distinct().Count() != 9 ||
                !original.SequenceEqual(catalog.Take(7)) ||
                ids[7] != "mandarin_octopus" || ids[8] != "blueberry_whale")
                throw new InvalidOperationException("Unexpected Week20 catalog.");
            foreach (var body in catalog.Skip(7))
            {
                var renderers = body.GetComponentsInChildren<MeshRenderer>(true);
                if (body.gameObject.activeSelf || body.GetComponents<Collider>().Length < 2 ||
                    !renderers.Any() || renderers.Any(renderer => !renderer.GetComponent<MeshFilter>().sharedMesh) ||
                    body.GetComponent<PrizeDeliveryPresentation>().receiver != cycle.receiver)
                    throw new InvalidOperationException("Incomplete prize: " + Species(body));
            }

            var seen = new HashSet<string>();
            for (int seed = 0; seed < 256; seed++)
            {
                var round = cycle.stock.SelectRoundPrizes(seed);
                if (round.Length != 7 || round.Distinct().Count() != 7 || round.Any(body => !catalog.Contains(body)) ||
                    cycle.stock.NaturalLayout(seed).Length != 7)
                    throw new InvalidOperationException("Invalid round seed " + seed);
                seen.UnionWith(round.Select(Species));
            }
            if (!seen.SetEquals(ids)) throw new InvalidOperationException("Some species never appear.");

            cycle.receiver.persistentProgress = false;
            cycle.stock.ApplyNatural(3);
            if (catalog.Count(body => body.gameObject.activeSelf) != 7 ||
                cycle.prizes.Any(body => !body.gameObject.activeSelf) ||
                !cycle.prizes.SequenceEqual(cycle.receiver.prizes))
                throw new InvalidOperationException("Active bodies and receiver roster disagree.");

            Debug.Log("PICKDOLL_WEEK20_PASS catalog=9 round=7 layouts=256 active_roster=pass");
            EditorSceneManager.OpenScene(ScenePath);
        }

        static string Species(Rigidbody body) => body.GetComponent<PrizeIdentity>().SpeciesId;

        static Rigidbody CreateBody(ClawCycle cycle, string id, string name, float mass, float centerY)
        {
            string path = AssetFolder + "/" + id + ".asset";
            var definition = AssetDatabase.LoadAssetAtPath<PrizeDefinition>(path);
            if (!definition)
            {
                definition = ScriptableObject.CreateInstance<PrizeDefinition>();
                AssetDatabase.CreateAsset(definition, path);
            }
            definition.speciesId = id;
            definition.displayName = name;
            definition.mass = mass;
            definition.centerOfMass = new Vector3(0, centerY, 0);
            definition.placementRadius = .115f;
            EditorUtility.SetDirty(definition);

            var obj = new GameObject(name, typeof(Rigidbody), typeof(PrizeIdentity), typeof(PlushResponse),
                typeof(PrizeDeliveryPresentation));
            var body = obj.GetComponent<Rigidbody>();
            body.mass = mass;
            body.centerOfMass = definition.centerOfMass;
            body.linearDamping = .3f;
            body.angularDamping = 1.2f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.solverIterations = 40;
            body.solverVelocityIterations = 20;
            var identity = obj.GetComponent<PrizeIdentity>();
            identity.definition = definition;
            identity.displayName = name;
            var skin = new GameObject("Plush skin").transform;
            skin.SetParent(obj.transform, false);
            obj.GetComponent<PlushResponse>().visual = skin;
            var presentation = obj.GetComponent<PrizeDeliveryPresentation>();
            presentation.receiver = cycle.receiver;
            presentation.skin = skin;
            return body;
        }

        static void BuildOctopus(Rigidbody body, Material orange, Material cream, Material eyes)
        {
            var skin = body.GetComponent<PlushResponse>().visual;
            AddMesh(skin, "Tangerine dome", Surface("Octopus dome", 14, v =>
                new Vector3(v.x * .081f, .087f + v.y * .077f, v.z * .076f)), orange);
            Capsule(body, new Vector3(0, .086f, 0), .071f, .153f, 1);
            var arm = Surface("Octopus arm", 10, v => new Vector3(v.x * .032f, v.y * .027f, v.z * .039f));
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + .5f) * 45f;
                var rotation = Quaternion.Euler(0, angle, 0);
                var part = AddMesh(skin, "Short arm " + (i + 1), arm, orange, cream);
                part.localPosition = rotation * new Vector3(0, .028f, .061f);
                part.localRotation = rotation;
                var pad = body.gameObject.AddComponent<SphereCollider>();
                pad.center = part.localPosition;
                pad.radius = .027f;
            }
            AddEyes(skin, eyes, .033f, .093f, -.070f);
        }

        static void BuildWhale(Rigidbody body, Material blueberry, Material cream, Material eyes)
        {
            var skin = body.GetComponent<PlushResponse>().visual;
            AddMesh(skin, "Low rounded body", Surface("Whale body", 10, v =>
            {
                float tail = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, 1, v.z));
                return new Vector3(v.x * .083f * (1 - .49f * tail),
                    .057f + v.y * .056f * (1 - .54f * tail) + .032f * tail,
                    v.z * .109f);
            }), blueberry, cream);
            Capsule(body, new Vector3(0, .056f, -.013f), .056f, .198f, 2);
            Capsule(body, new Vector3(0, .071f, .074f), .028f, .092f, 2);

            var fin = Surface("Whale fin", 14, v => new Vector3(v.x * .029f, v.y * .012f, v.z * .036f));
            var fluke = Surface("Whale tail lobe", 14, v => new Vector3(v.x * .035f, v.y * .013f, v.z * .031f));
            foreach (float side in new[] { -1f, 1f })
            {
                var flipper = AddMesh(skin, "Short flipper", fin, blueberry);
                flipper.localPosition = new Vector3(side * .070f, .038f, -.017f);
                flipper.localRotation = Quaternion.Euler(0, side * 26f, -side * 21f);
                var tail = AddMesh(skin, "Tail fluke", fluke, blueberry);
                tail.localPosition = new Vector3(side * .024f, .084f, .102f);
                tail.localRotation = Quaternion.Euler(-22, side * 23f, side * 12f);
            }
            Capsule(body, new Vector3(0, .083f, .107f), .019f, .095f, 0);
            AddEyes(skin, eyes, .035f, .062f, -.099f);
        }

        static void AddEyes(Transform skin, Material material, float x, float y, float z)
        {
            var mesh = Surface("Stitched oval eye", 14, v => new Vector3(v.x * .006f, v.y * .008f, v.z * .0035f));
            foreach (float side in new[] { -1f, 1f })
            {
                var eye = AddMesh(skin, "Stitched eye", mesh, material);
                eye.localPosition = new Vector3(side * x, y, z);
                eye.localRotation = Quaternion.Euler(0, -side * 24f, 0);
            }
        }

        static void Capsule(Rigidbody body, Vector3 center, float radius, float height, int direction)
        {
            var collider = body.gameObject.AddComponent<CapsuleCollider>();
            collider.center = center;
            collider.radius = radius;
            collider.height = height;
            collider.direction = direction;
        }

        static Transform AddMesh(Transform parent, string name, Mesh mesh, params Material[] materials)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterials = materials;
            return obj.transform;
        }

        static Material Fabric(string name, Color color, bool matteThread = false)
        {
            string path = AssetFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            material.SetFloat("_Smoothness", matteThread ? 0f : .09f);
            material.SetTexture("_BaseMap", matteThread ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(FabricPath));
            material.SetTextureScale("_BaseMap", matteThread ? Vector2.one : new Vector2(4f, 3f));
            if (matteThread)
            {
                material.SetFloat("_SpecularHighlights", 0f);
                material.SetFloat("_EnvironmentReflections", 0f);
                material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // Closed plush surface with welded surface normals across the texture seam.
        static Mesh Surface(string name, int split, Func<Vector3, Vector3> shape)
        {
            const int bands = 14, sides = 24;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var top = new List<int>();
            var bottom = new List<int>();
            for (int row = 0; row <= bands; row++)
            {
                float theta = Mathf.PI * row / bands;
                for (int side = 0; side <= sides; side++)
                {
                    float phi = 2 * Mathf.PI * (side % sides) / sides;
                    float ring = row == 0 || row == bands ? 0 : Mathf.Sin(theta);
                    vertices.Add(shape(new Vector3(ring * Mathf.Cos(phi), Mathf.Cos(theta), ring * Mathf.Sin(phi))));
                    uv.Add(new Vector2((float)side / sides, 1f - (float)row / bands));
                    if (row == bands || side == sides) continue;
                    var triangles = row < split ? top : bottom;
                    int first = row * (sides + 1) + side;
                    int next = first + sides + 1;
                    if (row > 0) triangles.AddRange(new[] { first, first + 1, next });
                    if (row < bands - 1) triangles.AddRange(new[] { first + 1, next + 1, next });
                }
            }
            string path = AssetFolder + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = bottom.Count == 0 ? 1 : 2;
            mesh.SetTriangles(top, 0);
            if (bottom.Count > 0) mesh.SetTriangles(bottom, 1);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            for (int row = 0; row <= bands; row++)
            {
                int first = row * (sides + 1);
                if (row == 0 || row == bands)
                {
                    for (int side = 0; side <= sides; side++)
                        normals[first + side] = row == 0 ? Vector3.up : Vector3.down;
                }
                else normals[first] = normals[first + sides] = (normals[first] + normals[first + sides]).normalized;
            }
            mesh.normals = normals;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
