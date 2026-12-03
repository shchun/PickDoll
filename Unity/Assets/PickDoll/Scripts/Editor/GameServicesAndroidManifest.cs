using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEditor;

namespace PickDoll.Editor
{
    // Keep automatic profile-creation UI optional. The player's explicit sign-in button
    // can invoke the SDK's manual flow once Console setup is actually complete.
    public sealed class GameServicesAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 60;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // AGP 8+ requires a Gradle namespace; the official SDK still ships
            // a legacy androidlib. Adapt only Unity's generated Gradle copy.
            string module = Path.Combine(path, "GooglePlayGamesManifest.androidlib");
            string gradlePath = Path.Combine(module, "build.gradle");
            string gradle = File.ReadAllText(gradlePath);
            if (!Regex.IsMatch(gradle, @"\bnamespace\s"))
            {
                var block = new Regex(@"android\s*\{");
                if (!block.IsMatch(gradle)) throw new System.InvalidOperationException("Missing SDK Android Gradle block");
                File.WriteAllText(gradlePath, block.Replace(gradle, "android {\n    namespace 'com.google.example.games.mainlibproj'", 1));
            }
            string libraryManifest = Path.Combine(module, "src/main/AndroidManifest.xml");
            if (!File.Exists(libraryManifest)) libraryManifest = Path.Combine(module, "AndroidManifest.xml");
            var library = XDocument.Load(libraryManifest);
            library.Root.Attribute("package")?.Remove();
            XNamespace libraryAndroid = "http://schemas.android.com/apk/res/android";
            var configuration = AssetDatabase.LoadAssetAtPath<GameServicesConfiguration>(WeekSeventeenBuilder.ConfigurationPath);
            if (!configuration || !configuration.HasApplicationId)
                library.Root.Element("application")?.Elements("meta-data")
                    .Where(e => (string)e.Attribute(libraryAndroid + "name") == "com.google.android.gms.games.APP_ID").Remove();
            library.Save(libraryManifest);
            // Unity can retain an androidlib Gradle template generated before
            // the SDK's first manifest import. Its commented source path silently
            // omits APP_ID and NativeBridgeActivity even when packaging succeeds.
            const string manifestMarker = "// PickDoll explicit SDK manifest";
            gradle = File.ReadAllText(gradlePath);
            if (!gradle.Contains(manifestMarker))
            {
                string relativeManifest = libraryManifest.Substring(module.Length + 1).Replace('\\', '/');
                File.AppendAllText(gradlePath, "\n" + manifestMarker + "\nandroid { sourceSets { main { manifest.srcFile '" + relativeManifest + "' } } }\n");
            }
            string manifest = Path.Combine(path, "src/main/AndroidManifest.xml");
            var document = XDocument.Load(manifest);
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var application = document.Root.Element("application");
            if (application == null) throw new System.InvalidOperationException("Missing Android application element");
            const string key = "com.google.android.gms.games.SUPPRESS_GAME_PROFILE_CREATION";
            var metadata = application.Elements("meta-data").FirstOrDefault(e => (string)e.Attribute(android + "name") == key);
            if (metadata == null)
            { metadata = new XElement("meta-data", new XAttribute(android + "name", key)); application.Add(metadata); }
            metadata.SetAttributeValue(android + "value", "true");
            document.Save(manifest);
        }
    }
}
