# Local Firebase Analytics on Android

This optional path builds the committed Week21 scene with the existing local ARM64 Development APK wrapper. It is intended for a debug-signed test install. The standard project and release path have no Firebase dependency or configuration.

1. Download the pinned [Firebase Analytics Unity 14.2.0 package](https://dl.google.com/firebase/sdk/unity/dotnet4/FirebaseAnalytics_14.2.0.unitypackage). Use Python 3.11 or newer to stage it and the local Android Firebase configuration.

   ```powershell
   python Unity/tools/Stage-LocalFirebase.py <official-unitypackage> <local-google-services.json>
   ```

   The staging script validates the package digest, Firebase project, and Android package match. It copies only the Android Unity runtime payload and writes the Android resources into the ignored `Unity/Assets/Plugins/Android/PickDollLocalFirebase` directory. Keep that directory and APK private. Move the staged directory and its Unity folder meta out of the project before resuming regular builds.

2. Run Unity 6000.5.5f1 with the Android module and an unused GUID output folder.

   ```powershell
   $out = Join-Path $env:TEMP ("PickDoll-Week18-Build-" + [guid]::NewGuid().ToString('N'))
   & $unity -batchmode -nographics -projectPath <Unity-project-path> -buildTarget Android `
     -executeMethod PickDoll.Editor.WeekEighteenExistingAndroidBuild.BuildLocalFirebaseAndroid `
     "--pickdoll-week18-output=$out/PickDoll-week18.apk" -logFile <temporary-log-path>
   ```

   The Firebase Unity package ships EDM4U 1.2.190. This path leaves the already-installed 1.2.182 resolver and Play Games Games v2 22.1.0 / Nearby 18.5.0 entries in place. The local Gradle callback adds the official SDK's App/Analytics Maven dependencies and Unity imports the bundled Android AARs. The build guard rejects staged Firebase content for standard builds, exports, and non-Development builds. The local manifest defaults collection off before SDK initialization and opts out of advertising-ID collection and ad consent signals.

3. Use a compatible isolated local test installation. A Play-signed install cannot be updated by this debug-signed APK. Launch the Week23 isolated guest session with the Boolean Intent extra `pickdoll.week23.guest=true`. In an authorized DebugView session, verify the local readiness marker, start a round, make one accepted grab attempt, and collect a prize. Each app event carries its fixed name only. The SDK may add its standard session metadata. A rejected grab and a duplicate receipt should produce no additional event. Use `PICKDOLL_LOCAL_ANALYTICS_UNAVAILABLE` to distinguish initialization failure from gameplay behavior.

`round_started` follows a successful stock placement, including initial placement and automatic restock. `grab_attempted` follows the accepted Ready transition. `prize_collected` follows the receiver accepting a new receipt. The SDK initializes asynchronously and holds at most 32 events in memory until ready. A failed initialization drops the buffer and leaves gameplay running.
