using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace PickDoll.Editor
{
    public static class WeekFifteenBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week15.unity";
        [MenuItem("PickDoll/Week 15/Generate Scene")]
        public static void Generate()
        {
            var scene = EditorSceneManager.OpenScene(WeekFourteenBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var presentation = cycle.GetComponent<CabinetPresentation>();
            if (presentation.aimRing) UnityEngine.Object.DestroyImmediate(presentation.aimRing.gameObject);
            presentation.aimRing = null;
            var audio = cycle.gameObject.AddComponent<AudioSettingsPanel>();
            audio.music = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/PickDoll/Audio/pickdoll-theme.wav");
            // One shared illustration keeps the front, sides, splash and icon consistent.
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (renderer.name.StartsWith("Mascot ")) renderer.enabled = false;
            var side = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).First(r => r.name == "Week14 side mascot");
            var front = new GameObject("Week15 front mascot", typeof(MeshFilter), typeof(MeshRenderer));
            front.GetComponent<MeshFilter>().sharedMesh = side.GetComponent<MeshFilter>().sharedMesh;
            front.GetComponent<Renderer>().sharedMaterial = side.sharedMaterial;
            front.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            front.transform.position = new Vector3(.26f, .34f, -.85f);
            front.transform.localScale = Vector3.one * .30f;
            foreach (var body in cycle.prizes.Where(p => p.GetComponent<PrizeIdentity>().SpeciesId == "rabbit"))
            {
                var skin = body.transform.Find("Plush skin");
                foreach (Transform t in skin)
                {
                    if (t.name == "Head") t.localScale = new Vector3(.153f, .149f, .146f);
                    if (t.name == "Eye patch") t.localScale = new Vector3(.052f, .055f, .032f);
                    if (t.name == "Eye highlight") t.localScale = new Vector3(.014f, .014f, .006f);
                    if (t.name == "Blush") t.localScale = new Vector3(.023f, .013f, .009f);
                    if (t.name == "Black ear" || t.name == "Inner ear")
                    {
                        var scale = t.localScale; scale.y *= .875f; t.localScale = scale;
                        var pos = t.localPosition; pos.y -= .0071875f; t.localPosition = pos;
                    }
                }
                foreach (var collider in body.GetComponents<CapsuleCollider>().Where(c => c.center.y > .20f))
                {
                    collider.height *= .875f;
                    var pos = collider.center; pos.y -= .0071875f; collider.center = pos;
                }
            }
            // Thin overlapping plush surfaces need no self-shadow. Retain their cast shadows.
            var fabrics = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (var renderer in cycle.prizes.SelectMany(p => p.GetComponentsInChildren<Renderer>()))
            {
                renderer.receiveShadows = false;
                renderer.sharedMaterials = renderer.sharedMaterials.Select(original => {
                    if (!fabrics.TryGetValue(original, out var material)) {
                        string path = "Assets/PickDoll/Materials/Week15 " + original.name + ".mat";
                        material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!material) { material = new Material(original); AssetDatabase.CreateAsset(material, path); }
                        material.SetFloat("_ReceiveShadows", 0); material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                        EditorUtility.SetDirty(material); fabrics.Add(original, material);
                    }
                    return material;
                }).ToArray();
            }
            PlayerSettings.bundleVersion = "0.15.1"; PlayerSettings.Android.bundleVersionCode = 20;
            Physics.SyncTransforms(); EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets(); Debug.Log("PICKDOLL_WEEK15_SCENE_READY");
        }
        public static void Check()
        {
            Generate();
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            if (cycle.machine.aimMarker.GetComponentsInChildren<LineRenderer>().Length != 0) throw new Exception("Extra aim circle remains");
            if (!cycle.GetComponent<AudioSettingsPanel>().music) throw new Exception("Missing music");
            if (GameObject.Find("Week15 front mascot").GetComponent<Renderer>().sharedMaterial != GameObject.Find("Week14 side mascot").GetComponent<Renderer>().sharedMaterial)
                throw new Exception("Front and side mascots differ");
            if (cycle.prizes.Length != 7) throw new Exception("Stock changed");
            foreach (var body in cycle.prizes.Where(p => p.GetComponent<PrizeIdentity>().SpeciesId == "rabbit"))
                if (body.GetComponents<CapsuleCollider>().Count(c => c.center.y > .20f && Mathf.Abs(c.height - .100625f) < .00001f) != 2)
                    throw new Exception("Rabbit ear collider mismatch");
            WeekFifteenDiagnostics.ValidateChute(); WeekFifteenDiagnostics.ValidateStability();
            Debug.Log("PICKDOLL_WEEK15_VALIDATION_PASS");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        public static void BuildAll() { BuildWindows(); BuildAndroid(); }
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Week15/Windows/PickDoll.exe");
        public static void BuildAndroid()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Week15/Android/PickDoll-week15.apk");
        }
        static void Build(BuildTarget target, string path)
        {
            Generate(); Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, target, BuildOptions.Development);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Week15 build failed");
            Debug.Log(target == BuildTarget.Android ? "PICKDOLL_WEEK15_ANDROID_READY" : "PICKDOLL_WEEK15_WINDOWS_READY");
        }
    }
}
