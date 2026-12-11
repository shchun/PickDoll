"""Stage the pinned, Android-only Firebase Unity SDK for the local APK into an ignored directory."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import tarfile
import xml.etree.ElementTree as ET

URL = "https://dl.google.com/firebase/sdk/unity/dotnet4/FirebaseAnalytics_14.2.0.unitypackage"
SHA256 = "8824402286ad51c6263bf531c69ab3fdbd7cb2737ec0f7606660d442be2990fe"
PROJECT = "pickdoll"
PACKAGE = "com.precipi.pickdoll"
ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "Assets/Plugins/Android/PickDollLocalFirebase"

MANIFEST = """<manifest xmlns:android="http://schemas.android.com/apk/res/android"
    xmlns:tools="http://schemas.android.com/tools" package="com.precipi.pickdoll.localfirebase">
    <uses-permission android:name="com.google.android.gms.permission.AD_ID" tools:node="remove" />
    <application>
        <meta-data android:name="firebase_analytics_collection_enabled" android:value="false" />
        <meta-data android:name="google_analytics_adid_collection_enabled" android:value="false" />
        <meta-data android:name="google_analytics_default_allow_ad_personalization_signals" android:value="false" />
        <meta-data android:name="google_analytics_default_allow_ad_user_data" android:value="false" />
        <meta-data android:name="google_analytics_default_allow_ad_storage" android:value="false" />
    </application>
</manifest>
"""


def config_values(path):
    config = json.loads(path.read_bytes())
    project = config["project_info"]
    clients = [client for client in config["client"]
               if client["client_info"].get("android_client_info", {}).get("package_name") == PACKAGE]
    if project["project_id"] != PROJECT or len(clients) != 1:
        raise ValueError("Unexpected Firebase project or Android application")
    client = clients[0]
    values = {
        "google_app_id": client["client_info"]["mobilesdk_app_id"],
        "google_api_key": client["api_key"][0]["current_key"],
        "project_id": project["project_id"],
        "gcm_defaultSenderId": project["project_number"],
    }
    if not all(isinstance(value, str) and value for value in values.values()):
        raise ValueError("Incomplete Firebase Android resources")
    return values


def sdk_files(path):
    with path.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != SHA256:
            raise ValueError("Firebase Unity SDK digest mismatch")
    dlls = {"Firebase.App.dll", "Firebase.Analytics.dll", "Firebase.Platform.dll",
            "Firebase.TaskExtension.dll", "Google.MiniJson.dll"}
    aars = {"firebase-app-unity-14.2.0.srcaar", "firebase-analytics-unity-14.2.0.srcaar"}
    result = {}
    with tarfile.open(path, "r:gz") as archive:
        for member in archive.getmembers():
            if not member.isfile() or not member.name.endswith("/pathname"):
                continue
            name = archive.extractfile(member).read().decode().strip()
            filename = Path(name).name
            if ((name.startswith("Assets/Firebase/Plugins/") and name.count("/") == 3 and filename in dlls)
                    or (name.startswith("Assets/Firebase/m2repository/") and filename in aars)):
                prefix = member.name.rsplit("/", 1)[0]
                result[filename] = archive.extractfile(prefix + "/asset").read()
                if filename in dlls:
                    # Strip Version Handler labels so the existing EDM4U leaves these local files alone.
                    meta = archive.extractfile(prefix + "/asset.meta").read().decode()
                    result[filename + ".meta"] = (meta.split("labels:")[0] + "PluginImporter:" +
                                                  meta.split("PluginImporter:", 1)[1]).encode()
    if not (dlls | aars) <= result.keys():
        raise ValueError("Firebase Unity SDK payload is incomplete")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help=f"Official Firebase Unity package from {URL}")
    parser.add_argument("config", type=Path, help="Firebase Android configuration file")
    args = parser.parse_args()
    try:
        values = config_values(args.config)
        files = sdk_files(args.archive)
        OUTPUT.mkdir(exist_ok=False)
        try:
            library = OUTPUT / "LocalFirebaseManifest.androidlib"
            resources = library / "res/values"
            resources.mkdir(parents=True)
            (library / "AndroidManifest.xml").write_text(MANIFEST, encoding="utf-8")
            (library / "project.properties").write_text("android.library=true\n", encoding="utf-8")
            xml = ET.Element("resources")
            for key, value in values.items():
                ET.SubElement(xml, "string", {"name": key, "translatable": "false"}).text = value
            ET.ElementTree(xml).write(resources / "local-firebase.xml", encoding="utf-8")
            for name, data in files.items():
                (OUTPUT / name.replace(".srcaar", ".aar")).write_bytes(data)
        except OSError:
            shutil.rmtree(OUTPUT)
            raise
    except (ValueError, OSError, KeyError, IndexError, TypeError, tarfile.TarError):
        parser.exit(1, "Local Firebase staging failed. Check the SDK hash, config match and empty staging path.\n")
    print("Pinned Firebase Unity 14.2.0 staged for the isolated local Development APK.")


if __name__ == "__main__":
    main()
