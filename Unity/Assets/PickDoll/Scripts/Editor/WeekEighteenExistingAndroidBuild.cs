using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PickDoll.Editor
{
    // Batch-only packaging entry point for the already committed game scene.
    // It validates inputs without generating or saving project assets.
    public static class WeekEighteenExistingAndroidBuild
    {
        const string ScenePath = WeekTwentyOneBuilder.ScenePath;
        const string ConfigurationPath = WeekSeventeenBuilder.ConfigurationPath;
        const string OutputArgument = "--pickdoll-week18-output=";
        const string OutputFileName = "PickDoll-week18.apk";
        const string ReportFileName = "build-report.txt";
        const string ClaimSuffix = ".pickdoll-week18-build.claim";

        public static void BuildExistingAndroid() => Build(false);

        public static void BuildLocalFirebaseAndroid() => Build(true);

        static void Build(bool firebase)
        {
            if (!Application.isBatchMode)
                throw new BuildFailedException("This entry point requires Unity batch mode.");

            string outputRoot = null;
            FileStream outputClaim = null;
            bool ownsOutputClaim = false;
            bool outputRootPrepared = false;
            int exitCode = 1;
            try
            {
                string outputPath = ResolveOutputPath();
                outputRoot = Path.GetDirectoryName(outputPath);
                outputClaim = ClaimAndCreateOutputRoot(outputRoot);
                ownsOutputClaim = true;
                outputRootPrepared = true;
                if (File.Exists(outputPath) || Directory.Exists(outputPath))
                    throw new BuildFailedException("Refusing to overwrite the requested Android APK.");
                string reportPath = Path.Combine(outputRoot, ReportFileName);
                if (File.Exists(reportPath) || Directory.Exists(reportPath))
                    throw new BuildFailedException("Refusing to overwrite the requested build report.");

                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                string validation = ValidateInputs(projectRoot);
                LocalFirebaseBuildGuard.Requested = firebase;
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outputPath,
                    target = BuildTarget.Android,
                    extraScriptingDefines = firebase ? new[] { LocalFirebaseBuildGuard.Define } : Array.Empty<string>(),
                    options = BuildOptions.Development
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report == null)
                    throw new BuildFailedException("Unity returned no BuildReport.");

                BuildSummary summary = report.summary;
                string reportText = FormatReport(validation, summary);
                WriteNewFile(reportPath, reportText);
                exitCode = summary.result == BuildResult.Succeeded ? 0 : 1;
                if (exitCode == 0) Debug.Log("PICKDOLL_WEEK18_EXISTING_ANDROID_BUILD_SUCCEEDED\n" + reportText);
                else Debug.LogError("PICKDOLL_WEEK18_EXISTING_ANDROID_BUILD_FAILED\n" + reportText);
            }
            catch (Exception exception)
            {
                exitCode = 1;
                Debug.LogException(exception);
                if (outputRootPrepared)
                {
                    try
                    {
                        string reportPath = Path.Combine(outputRoot, ReportFileName);
                        if (!File.Exists(reportPath) && !Directory.Exists(reportPath))
                            WriteNewFile(reportPath, "Outcome: FAILED\n" + exception);
                    }
                    catch (Exception reportException) { Debug.LogException(reportException); }
                }
            }
            finally
            {
                LocalFirebaseBuildGuard.Requested = false;
                if (ownsOutputClaim && outputClaim != null)
                {
                    try { outputClaim.Dispose(); }
                    catch (IOException exception) { Debug.LogException(exception); }
                    catch (UnauthorizedAccessException exception) { Debug.LogException(exception); }
                    ownsOutputClaim = false;
                }
            }

            EditorApplication.Exit(exitCode);
        }

        static string ResolveOutputPath()
        {
            string[] arguments = Environment.GetCommandLineArgs()
                .Where(argument => argument.StartsWith(OutputArgument, StringComparison.Ordinal)).ToArray();
            if (arguments.Length != 1) throw new BuildFailedException("Supply exactly one " + OutputArgument + "<absolute APK path> argument.");

            string requested = arguments[0].Substring(OutputArgument.Length);
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathRooted(requested))
                throw new BuildFailedException("The Android APK output path must be absolute.");
            string outputPath = Path.GetFullPath(requested);
            if (!string.Equals(Path.GetFileName(outputPath), OutputFileName, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("The output filename must be " + OutputFileName + ".");

            string outputRoot = Path.GetDirectoryName(outputPath);
            string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string canonicalRoot = Path.GetFullPath(outputRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            DirectoryInfo parent = Directory.GetParent(canonicalRoot);
            string rootName = Path.GetFileName(canonicalRoot);
            string guidText = rootName.StartsWith("PickDoll-Week18-Build-", StringComparison.Ordinal)
                ? rootName.Substring("PickDoll-Week18-Build-".Length) : "";
            if (parent == null || !string.Equals(Path.GetFullPath(parent.FullName).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), tempRoot, StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(guidText, "N", out _))
                throw new BuildFailedException("The APK must be directly inside a GUID-named PickDoll-Week18-Build folder under the OS temporary directory.");
            RejectReparsePoint(tempRoot);
            return outputPath;
        }

        static void RejectReparsePoint(string directory)
        {
            var info = new DirectoryInfo(directory);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new BuildFailedException("The output root must be a real directory, not a link or junction.");
        }

        static FileStream ClaimAndCreateOutputRoot(string outputRoot)
        {
            // CreateNew atomically reserves this GUID root among concurrent entry runs.
            // DeleteOnClose releases only the handle this invocation actually acquired.
            var claim = new FileStream(outputRoot + ClaimSuffix, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 4096, FileOptions.DeleteOnClose);
            try
            {
                if (Directory.Exists(outputRoot) || File.Exists(outputRoot))
                    throw new BuildFailedException("The GUID-named output root appeared before this build acquired it.");
                Directory.CreateDirectory(outputRoot);
                if (Directory.EnumerateFileSystemEntries(outputRoot).Any())
                    throw new BuildFailedException("The GUID-named output root was populated during acquisition.");
                RejectReparsePoint(outputRoot);
                return claim;
            }
            catch
            {
                claim.Dispose();
                throw;
            }
        }

        static string ValidateInputs(string projectRoot)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Select Android as the active build target before invoking this method.");
            if (PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                throw new BuildFailedException("Android scripting backend must already be IL2CPP.");
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
                throw new BuildFailedException("Android target architecture must already be ARM64 only.");
            if (PlayerSettings.Android.minSdkVersion != AndroidSdkVersions.AndroidApiLevel26)
                throw new BuildFailedException("Android minimum SDK must already be API 26.");
            if (PlayerSettings.Android.targetSdkVersion != AndroidSdkVersions.AndroidApiLevelAuto)
                throw new BuildFailedException("Android target SDK must remain automatic for this inspection build.");
            if (PlayerSettings.bundleVersion != "0.18.0" || PlayerSettings.Android.bundleVersionCode != 24)
                throw new BuildFailedException("Inspection build must retain version 0.18.0 and Android code 24.");
            if (PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android) != PlayGamesIds.package_name)
                throw new BuildFailedException("Android package name differs from the public Play Games configuration.");
            if (EditorUserBuildSettings.buildAppBundle)
                throw new BuildFailedException("This entry point builds a Development APK, not an Android App Bundle.");

            string sceneFile = Path.Combine(projectRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(sceneFile) || !AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
                throw new BuildFailedException("The existing Week17 scene asset is missing.");
            bool sceneEnabled = EditorBuildSettings.scenes.Any(scene => scene.enabled && string.Equals(scene.path, ScenePath, StringComparison.Ordinal));
            if (!sceneEnabled) throw new BuildFailedException("The existing Week17 scene is not enabled in Editor Build Settings.");

            var configuration = AssetDatabase.LoadAssetAtPath<GameServicesConfiguration>(ConfigurationPath);
            if (!configuration || !configuration.IsConfigured ||
                configuration.applicationId.Trim() != PlayGamesIds.app_id ||
                configuration.achievement10 != PlayGamesIds.achievement ||
                configuration.achievement20 != PlayGamesIds.achievement_2 ||
                configuration.achievement50 != PlayGamesIds.achievement_3)
                throw new BuildFailedException("The existing public Play Games configuration does not match PlayGamesIds.");

            string settingsPath = Path.Combine(projectRoot, "ProjectSettings/GooglePlayGameSettings.txt");
            if (!File.Exists(settingsPath)) throw new BuildFailedException("The existing Google Play Games SDK settings file is missing.");
            string[] sdkSettings = File.ReadAllLines(settingsPath);
            if (ReadUniqueSetting(sdkSettings, "proj.AppId") != configuration.applicationId.Trim() ||
                ReadUniqueSetting(sdkSettings, "android.SetupDone") != "true")
                throw new BuildFailedException("The existing Google Play Games SDK settings are incomplete or mismatched.");
            var sdkAsset = GooglePlayGames.PlayGamesSettings.LoadInstance();
            if (sdkAsset && !string.Equals((sdkAsset.AppId ?? "").Trim(), configuration.applicationId.Trim(), StringComparison.Ordinal))
                throw new BuildFailedException("The loaded Google Play Games settings asset has a different application ID.");

            return "Inputs: committed Week20 scene; Development APK; Android IL2CPP; ARM64; min SDK 26; target SDK automatic; version 0.18.0 (code 24); public Play Games IDs and SDK setup settings matched.";
        }

        static string ReadUniqueSetting(string[] lines, string key)
        {
            string prefix = key + "=";
            string[] matches = lines.Where(line => line.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) throw new BuildFailedException("Expected exactly one " + key + " entry in SDK settings.");
            return matches[0].Substring(prefix.Length).Trim();
        }

        static string FormatReport(string validation, BuildSummary summary)
        {
            return validation + Environment.NewLine +
                "Build result: " + summary.result + Environment.NewLine +
                "Build target: " + summary.platform + Environment.NewLine +
                "Build options: " + summary.options + Environment.NewLine +
                "Output: " + summary.outputPath + Environment.NewLine +
                "Size bytes: " + summary.totalSize + Environment.NewLine +
                "Errors: " + summary.totalErrors + Environment.NewLine +
                "Warnings: " + summary.totalWarnings + Environment.NewLine +
                "Unity target SDK is configured as automatic; inspect the produced APK manifest for its resolved API level." + Environment.NewLine;
        }

        static void WriteNewFile(string path, string content)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            { writer.Write(content); writer.Flush(); stream.Flush(true); }
        }
    }
}
