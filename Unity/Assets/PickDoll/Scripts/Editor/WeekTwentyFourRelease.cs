using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PickDoll.Editor
{
    public static class WeekTwentyFourRelease
    {
        const string Scene = WeekTwentyOneBuilder.ScenePath;
        const string SdkSettingsPath = "Assets/GooglePlayGames/Resources/PlayGamesSettings.asset";
        const string AchievementDiagnosticDefine = "PICKDOLL_ACHIEVEMENT_LIST_DIAGNOSTIC";
        const int TargetApi = 36;
        const int MaxVersionCode = 2100000000;

        public static void Preflight()
        {
            Require(Application.isBatchMode, "Run the release preflight in batch mode.");
            Require(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) == PlayGamesIds.package_name,
                "Android package differs from the Play Games configuration.");
            Require(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP &&
                PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64 &&
                PlayerSettings.Android.minSdkVersion == AndroidSdkVersions.AndroidApiLevel26,
                "Expected Android IL2CPP, ARM64 and minimum API 26.");
            Require(EditorBuildSettings.scenes.Where(item => item.enabled).Select(item => item.path).SequenceEqual(new[] { Scene }) &&
                AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene), "Expected the committed Week21 scene.");
            var config = AssetDatabase.LoadAssetAtPath<GameServicesConfiguration>(WeekSeventeenBuilder.ConfigurationPath);
            Require(config && config.IsConfigured && config.applicationId.Trim() == PlayGamesIds.app_id &&
                config.achievement10 == PlayGamesIds.achievement && config.achievement20 == PlayGamesIds.achievement_2 &&
                config.achievement50 == PlayGamesIds.achievement_3, "Play Games resources differ from the committed configuration.");
            var sdk = GooglePlayGames.PlayGamesSettings.LoadInstance();
            Require(sdk && AssetDatabase.GetAssetPath(sdk) == SdkSettingsPath &&
                MonoScript.FromScriptableObject(sdk)?.GetClass() == typeof(GooglePlayGames.PlayGamesSettings) &&
                sdk.AppId == config.applicationId.Trim(), "Play Games SDK resource is missing, has no script, or has the wrong App ID.");
            string settingsPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                "ProjectSettings", "GooglePlayGameSettings.txt");
            var settings = File.ReadAllLines(settingsPath);
            Require(settings.Where(line => line.StartsWith("proj.AppId=", StringComparison.Ordinal))
                .SequenceEqual(new[] { "proj.AppId=" + config.applicationId.Trim() }) &&
                settings.Where(line => line.StartsWith("android.SetupDone=", StringComparison.Ordinal))
                .SequenceEqual(new[] { "android.SetupDone=true" }), "Play Games SDK setup is incomplete or mismatched.");
            Debug.Log($"PICKDOLL_RC1_PREFLIGHT_PASS scene={Scene} min_sdk=26 target_sdk={TargetApi} abi=arm64-v8a");
        }

        public static void ExportGradle() => ExportGradle(false);

        public static void ExportAchievementDiagnosticGradle() => ExportGradle(true);

        static void ExportGradle(bool diagnostic)
        {
            Preflight();
            Require(!PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';')
                .Any(symbol => symbol.Trim() == AchievementDiagnosticDefine),
                "Remove the achievement diagnostic define from persistent Android settings.");
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
                "Select the Android build target for export.");
            string version = Environment.GetEnvironmentVariable("PICKDOLL_RC_VERSION");
            Require(version != null && Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?\z"),
                "Supply the approved version name in PICKDOLL_RC_VERSION.");
            int code = ReadCode("PICKDOLL_RC_VERSION_CODE");
            int consoleMax = ReadCode("PICKDOLL_RC_PLAY_MAX_VERSION_CODE");
            Require(code > consoleMax && code > PlayerSettings.Android.bundleVersionCode,
                "The approved version code must exceed both the Console maximum and the repository code.");

            string root = Path.Combine(Path.GetTempPath(), "PickDoll-RC1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string project = Path.Combine(root, "gradle");
            string oldVersion = PlayerSettings.bundleVersion;
            int oldCode = PlayerSettings.Android.bundleVersionCode;
            var oldTargetSdk = PlayerSettings.Android.targetSdkVersion;
            bool oldCustomSigning = PlayerSettings.Android.useCustomKeystore;
            bool oldExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool oldBundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                PlayerSettings.bundleVersion = version;
                PlayerSettings.Android.bundleVersionCode = code;
                PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetApi;
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
                EditorUserBuildSettings.buildAppBundle = false;
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { Scene },
                    locationPathName = project,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                    extraScriptingDefines = diagnostic ? new[] { AchievementDiagnosticDefine } : Array.Empty<string>()
                });
                Require(report != null && report.summary.result == BuildResult.Succeeded,
                    "Release Gradle export failed.");
                CheckExportedSdkSettings(project);
                CheckAchievementDiagnostic(project, diagnostic);
                string ready = diagnostic ? "PICKDOLL_RC1_ACHIEVEMENT_DIAGNOSTIC_EXPORT_READY" : "PICKDOLL_RC1_EXPORT_READY";
                Debug.Log($"{ready} project={project} version={version} code={code} target_sdk={TargetApi}");
            }
            finally
            {
                PlayerSettings.bundleVersion = oldVersion;
                PlayerSettings.Android.bundleVersionCode = oldCode;
                PlayerSettings.Android.targetSdkVersion = oldTargetSdk;
                PlayerSettings.Android.useCustomKeystore = oldCustomSigning;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = oldExport;
                EditorUserBuildSettings.buildAppBundle = oldBundle;
            }
        }

        static void CheckExportedSdkSettings(string project)
        {
            // In this Unity Android export the individual Resources asset is stored by GUID.
            // Unity can report a successful build even when it serialized the asset without its script fields.
            string settings = Path.Combine(project, "unityLibrary", "src", "main", "assets", "bin", "Data",
                AssetDatabase.AssetPathToGUID(SdkSettingsPath));
            Require(File.Exists(settings) && Encoding.ASCII.GetString(File.ReadAllBytes(settings))
                .Contains(PlayGamesIds.app_id), "Exported Play Games SDK settings do not contain the App ID.");
        }

        static void CheckAchievementDiagnostic(string project, bool expected)
        {
            string metadata = Path.Combine(project, "unityLibrary", "src", "main", "assets", "bin", "Data",
                "Managed", "Metadata", "global-metadata.dat");
            Require(File.Exists(metadata), "Exported IL2CPP metadata is missing.");
            string data = Encoding.ASCII.GetString(File.ReadAllBytes(metadata));
            Require(data.Contains("pickdoll.achievementListDiagnostic") == expected &&
                data.Contains(AchievementDiagnosticDefine + " ") == expected,
                "Exported achievement diagnostic intent or log does not match the selected build.");
            Debug.Log($"PICKDOLL_RC1_ACHIEVEMENT_DIAGNOSTIC_INCLUDED {expected}");
        }

        static int ReadCode(string name)
        {
            Require(int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.None,
                CultureInfo.InvariantCulture, out int code) && code >= 0 && code <= MaxVersionCode,
                "Supply a valid version code in " + name + ".");
            return code;
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new BuildFailedException(message);
        }
    }
}
