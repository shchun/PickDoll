using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PickDoll.Editor
{
    public static class WeekSixteenBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week16.unity";
        static string Geometry() => string.Join("\n", UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Select(c => c.name + "|" + c.bounds.center.ToString("F5") + "|" + c.bounds.size.ToString("F5") + "|" + c.enabled).OrderBy(x => x));
        [MenuItem("PickDoll/Week 16/Generate Scene")]
        public static void Generate()
        {
            var scene = EditorSceneManager.OpenScene(WeekFifteenBuilder.ScenePath);
            Physics.SyncTransforms(); string geometry = Geometry();
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            cycle.gameObject.AddComponent<PerformanceDiagnostics>();
            var sound = cycle.GetComponent<ArcadeSound>();
            sound.comboSteps = Enumerable.Range(2, 11).Select(chain =>
                AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/PickDoll/Audio/combo-{chain:00}.wav")).ToArray();
            if (sound.comboSteps.Any(clip => !clip)) throw new Exception("Generate Week16 combo audio first");
            Physics.SyncTransforms(); if (geometry != Geometry()) throw new Exception("Week16 visuals changed collision geometry");
            PlayerSettings.bundleVersion = "0.16.1"; PlayerSettings.Android.bundleVersionCode = 22;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets(); Debug.Log("PICKDOLL_WEEK16_SCENE_READY");
        }
        public static void Check()
        {
            Generate();
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            if (!cycle.GetComponent<PerformanceDiagnostics>() || cycle.prizes.Length != 7) throw new Exception("Week16 setup invalid");
            WeekSixteenDiagnostics.ValidateChute(); WeekSixteenDiagnostics.ValidateStability();
            Debug.Log("PICKDOLL_WEEK16_VALIDATION_PASS"); if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Week16/Windows/PickDoll.exe");
        public static void BuildAndroid()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.buildAppBundle = false; Build(BuildTarget.Android, "Builds/Week16/Android/PickDoll-week16.apk");
        }
        public static void BuildAll() { BuildWindows(); BuildAndroid(); }
        static void Build(BuildTarget target, string path)
        {
            Generate(); Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, target, BuildOptions.Development);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Week16 build failed");
            Debug.Log(target == BuildTarget.Android ? "PICKDOLL_WEEK16_ANDROID_READY" : "PICKDOLL_WEEK16_WINDOWS_READY");
        }
    }
}
