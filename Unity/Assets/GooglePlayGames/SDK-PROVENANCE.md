# Official Google Play Games SDK

- Release: [v2.3.0](https://github.com/playgameservices/play-games-plugin-for-unity/releases/tag/v2.3.0).
- Download: `GooglePlayGamesPlugin-2.3.0.unitypackage` from that official release.
- SHA-256: `1b0ecc5e2fd5437e1c26863f63367f5c983452afc4eeae8a1e5dcaa07b9e7518`.
- Import: `Unity/tools/Install-PlayGamesSdk17.py` preserves original asset bytes and metadata and refuses conflicting local assets. The obsolete nested `current-build` installer is excluded. No runtime SDK source was rewritten.
- The package declares `2.3.0`, but its upstream `PluginVersion.cs` still reports `2.1.0`. These are recorded separately; the imported artifact is identified by its SHA-256 above.
- Declared Android dependencies: Games v2 `22.1.0`, Nearby `18.5.0`; bundled External Dependency Manager `1.2.182`.
- Google copyright/license headers and the upstream `LICENSE` are retained. External Dependency Manager has its own included license.

Project integration calls the official batch migration/setup methods. `GameServicesAndroidManifest.cs` adapts only Unity's generated Gradle module with the legacy SDK manifest namespace for AGP 8+, removing the obsolete package attribute from that generated copy. The upstream SDK template/source remains unchanged. [Android documents this namespace requirement](https://developer.android.com/build/releases/agp-8-0-0-release-notes#namespace-dsl).

Importing the SDK does not configure Play Console, grant account permissions or verify authentication. Public application/achievement resource IDs are supplied through the official setup and the project configuration asset. No OAuth secrets, signing keys, tokens or tester email addresses belong here. Google Play Games is separate from the existing Play Asset Delivery dependency.
