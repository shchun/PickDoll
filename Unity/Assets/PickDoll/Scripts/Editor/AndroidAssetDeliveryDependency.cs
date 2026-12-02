using System.IO;
using UnityEditor.Android;

namespace PickDoll.Editor
{
    // Unity 6000.5's startup wrapper probes AssetPackManager even in standalone APKs.
    // Supply the official modular library (GMS Task API); do not add the old Play Core monolith.
    public sealed class AndroidAssetDeliveryDependency : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 50;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            const string dependency = "implementation 'com.google.android.play:asset-delivery:2.3.0'";
            string file = Path.Combine(path, "build.gradle"); string text = File.ReadAllText(file);
            if (text.Contains(dependency)) return;
            const string marker = "dependencies {";
            if (!text.Contains(marker)) throw new System.InvalidOperationException("Missing Android dependencies block");
            File.WriteAllText(file, text.Replace(marker, marker + "\n    " + dependency));
        }
    }
}
