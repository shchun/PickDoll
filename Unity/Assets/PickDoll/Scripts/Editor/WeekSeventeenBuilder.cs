using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PickDoll.Editor
{
    public static class WeekSeventeenBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week17.unity";
        public const string ConfigurationPath = "Assets/PickDoll/Resources/GameServicesConfiguration.asset";
        static string Geometry() => string.Join("\n", UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Select(c => c.name + "|" + c.bounds.center.ToString("F5") + "|" + c.bounds.size.ToString("F5") + "|" + c.enabled).OrderBy(x => x));

        [MenuItem("PickDoll/Week 17/Generate Scene")]
        public static void Generate()
        {
#if UNITY_ANDROID
            // Batch executeMethod can run before the SDK's delayed migration callback.
            GooglePlayGames.Editor.GPGSUpgrader.EnsureMigrated();
#endif
            var scene = EditorSceneManager.OpenScene(WeekSixteenBuilder.ScenePath);
            Physics.SyncTransforms(); string geometry = Geometry();
            var configuration = AssetDatabase.LoadAssetAtPath<GameServicesConfiguration>(ConfigurationPath);
            if (!configuration)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigurationPath));
                AssetDatabase.Refresh();
                configuration = ScriptableObject.CreateInstance<GameServicesConfiguration>();
                AssetDatabase.CreateAsset(configuration, ConfigurationPath);
            }
            if (configuration.IsConfigured)
            {
                if (configuration.applicationId != PlayGamesIds.app_id ||
                    configuration.achievement10 != PlayGamesIds.achievement ||
                    configuration.achievement20 != PlayGamesIds.achievement_2 ||
                    configuration.achievement50 != PlayGamesIds.achievement_3 ||
                    PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != PlayGamesIds.package_name)
                    throw new BuildFailedException("Play Console export, milestone mapping or package mismatch");
#if UNITY_ANDROID
                var existingSdk = GooglePlayGames.PlayGamesSettings.LoadInstance();
                if (!existingSdk || existingSdk.AppId != configuration.applicationId.Trim() ||
                    !GooglePlayGames.Editor.GPGSUtil.IsSetupDone())
                {
                    // Official setup writes SDK settings and manifest. No OAuth secret is needed
                    // for authentication/achievements without a server token request.
                    if (!GooglePlayGames.Editor.GPGSAndroidSetupUI.PerformSetup(null, configuration.applicationId.Trim(), null))
                        throw new BuildFailedException("Official Play Games Android setup failed");
                }
#endif
                var sdk = GooglePlayGames.PlayGamesSettings.LoadInstance();
                if (!sdk || !string.Equals(sdk.AppId, configuration.applicationId.Trim(), StringComparison.Ordinal))
                    throw new BuildFailedException("Play Games application IDs differ. Complete official Android Setup before configured builds.");
            }
            else Debug.LogWarning("PICKDOLL_WEEK17_SETUP_PENDING: guest build; authentication and server achievements are unverified.");
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var services = cycle.gameObject.AddComponent<GameServicesController>(); services.configuration = configuration;
            cycle.gameObject.AddComponent<GameServicesPanel>().services = services;
            cycle.GetComponent<AudioSettingsPanel>().includeGameServices = true;
            Physics.SyncTransforms();
            if (geometry != Geometry()) throw new Exception("Week17 changed collision geometry");
            PlayerSettings.bundleVersion = "0.17.0"; PlayerSettings.Android.bundleVersionCode = 23;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets(); Debug.Log("PICKDOLL_WEEK17_SCENE_READY");
        }
        public static void Check() { Generate(); Checks.WeekSeventeenServiceChecks.Run(); }
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Week17/Windows/PickDoll.exe");
        public static void BuildAndroid()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Week17/Android/PickDoll-week17.apk");
        }
        public static void BuildAll() { BuildWindows(); BuildAndroid(); }
        static void Build(BuildTarget target, string path)
        {
            Generate(); Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, target, BuildOptions.Development);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Week17 build failed");
            Debug.Log(target == BuildTarget.Android ? "PICKDOLL_WEEK17_ANDROID_READY" : "PICKDOLL_WEEK17_WINDOWS_READY");
        }
    }
}
