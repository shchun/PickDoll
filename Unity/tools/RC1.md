# PickDoll Android RC1

Use the reviewed commit and a dedicated OS temporary log. Run the read-only batch check with `-batchmode -quit -projectPath <Unity project> -executeMethod PickDoll.Editor.WeekTwentyFourRelease.Preflight -logFile <temporary log>`. This checks the committed scene, Android package, ABI, minimum API and Play Games SDK configuration without building.

If the SDK resource check fails, confirm Unity can resolve the `PlayGamesSettings` script and load the settings resource before exporting. The export checks the serialized SDK App ID as well, since Unity can report success even after dropping the settings script fields.

## Release bundle

The Console owner supplies the approved version name, approved version code, and maximum used version code across all Play tracks. Provide these as `PICKDOLL_RC_VERSION`, `PICKDOLL_RC_VERSION_CODE` and `PICKDOLL_RC_PLAY_MAX_VERSION_CODE`. The export rejects a code that does not exceed both the Console maximum and the checked-in code.

Run Unity with `-batchmode -quit -buildTarget Android -projectPath <Unity project> -executeMethod PickDoll.Editor.WeekTwentyFourRelease.ExportGradle -logFile <temporary log>`. Record the candidate SHA and the export path from `PICKDOLL_RC1_EXPORT_READY`. The entry point exports the committed Week21 scene as non-Development, ARM64, minimum API 26 and target API 36, and restores the temporary Unity overrides. Use Unity's Android SDK, NDK, JDK and Gradle for the exported project. Set `JAVA_HOME` to Unity's Android OpenJDK for this shell if it differs from the shell default.

```powershell
& $gradle -p $exportedProject --offline --no-daemon --init-script (Resolve-Path Unity/tools/RC1-Unsigned.gradle).Path :launcher:bundleRelease
```

The init script clears Release signing. The unsigned output is under `launcher/build/outputs/bundle/release` in the exported project. Confirm exactly one bundle was produced and that it has no `META-INF/*.SF`, `*.RSA`, `*.DSA` or `*.EC` signature entries. If Gradle dependencies are unavailable offline, obtain them under the build owner's approved dependency configuration before retrying.

## Signing and verification

The signing owner provides the approved upload keystore, alias and public upload certificate SHA-256 through the approved channels. Use the keystore interactively after the version is confirmed. Keep the unsigned output and write a new signed output. Let jarsigner prompt for passwords.

```powershell
jarsigner -keystore $uploadKeystore -signedjar $signedBundle $unsignedBundle $uploadAlias
python Unity/tools/Verify-RC1Bundle.py $signedBundle --bundletool $bundletoolJar --version-name $env:PICKDOLL_RC_VERSION --version-code $env:PICKDOLL_RC_VERSION_CODE --upload-sha256 $approvedUploadFingerprint
```

Use JDK 17 or newer for verification. The verifier checks the bundle structure, manifest, upload signer on each payload entry, 16 KiB packaging request, and every AArch64 native library's load segment alignment. Record its output and the AAB SHA-256. For representative APKs obtained from the Play test build, independently run `zipalign -c -P 16 -v 4 <apk>` and `apksigner verify --print-certs <apk>`. Compare the APK certificate with the Console's **app signing** certificate and the AAB certificate with the **upload** certificate. [Android app signing](https://developer.android.com/studio/publish/app-signing.html) · [16 KiB checks](https://developer.android.com/guide/practices/page-sizes)
