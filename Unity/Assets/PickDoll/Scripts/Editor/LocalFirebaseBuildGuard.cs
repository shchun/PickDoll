using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PickDoll.Editor
{
    internal sealed class LocalFirebaseBuildGuard : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
    {
        internal const string Define = "PICKDOLL_LOCAL_FIREBASE";
        internal const string Payload = "Assets/Plugins/Android/PickDollLocalFirebase";
        internal static bool Requested { get; set; }
        public int callbackOrder => 100;

        public void OnPreprocessBuild(BuildReport report)
        {
            bool staged = Directory.Exists(Payload);
            bool allowed = Requested && report.summary.platform == BuildTarget.Android &&
                (report.summary.options & BuildOptions.Development) != 0 &&
                !EditorUserBuildSettings.buildAppBundle && !EditorUserBuildSettings.exportAsGoogleAndroidProject;
            if (staged != allowed)
                throw new BuildFailedException("Local Firebase payload is only valid for the explicit local Development APK.");
        }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (!Requested) return;
            // Versions come from the pinned Firebase Unity App and Analytics Dependencies XML.
            File.AppendAllText(Path.Combine(path, "build.gradle"),
                "\ndependencies {\n" +
                "    implementation 'com.google.firebase:firebase-common:23.0.0'\n" +
                "    implementation 'com.google.firebase:firebase-analytics:24.0.0'\n" +
                "    implementation 'com.google.android.gms:play-services-base:18.11.1'\n" +
                "}\n");
        }
    }
}
