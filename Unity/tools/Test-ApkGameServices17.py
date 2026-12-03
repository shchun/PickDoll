"""Inspect the packaged APK; this does not authenticate or install it."""
import argparse
import re
import subprocess
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('apk', type=Path)
parser.add_argument('--aapt', required=True, type=Path)
parser.add_argument('--allow-unconfigured', action='store_true')
args = parser.parse_args()
badging = subprocess.check_output([str(args.aapt), 'dump', 'badging', str(args.apk)], text=True, encoding='utf-8')
if not badging.startswith("package: name='com.precipi.pickdoll'"):
    raise SystemExit('FAIL APK_PACKAGE_MISMATCH')
print('PASS APK_PACKAGE_COM_PRECIPI_PICKDOLL')
project = Path(__file__).resolve().parents[1]
configuration = (project / 'Assets/PickDoll/Resources/GameServicesConfiguration.asset').read_text(encoding='utf-8')
expected = re.search(r'^  applicationId:\s*(\d+)\s*$', configuration, re.M)
if not expected:
    if args.allow_unconfigured:
        print('SETUP_PENDING: unconfigured guest APK; services are not verified')
        raise SystemExit(0)
    raise SystemExit('SETUP_PENDING: APK cannot verify configured Google Play Games')
manifest = subprocess.check_output([str(args.aapt), 'dump', 'xmltree', str(args.apk), 'AndroidManifest.xml'], text=True, encoding='utf-8')
manifest = re.sub(r'\\u([0-9a-fA-F]{4})', lambda m: chr(int(m[1], 16)), manifest)
metadata = re.search(r'android:name[^\n]*="com\.google\.android\.gms\.games\.APP_ID"[^\n]*\n\s*A: android:value[^\n]*="([^"\n]+)"', manifest)
if not metadata or metadata[1] != expected[1]:
    raise SystemExit('FAIL APK_PGS_APP_ID_MISSING_OR_MISMATCH')
if 'com.google.games.bridge.NativeBridgeActivity' not in manifest:
    raise SystemExit('FAIL APK_PGS_NATIVE_BRIDGE_ACTIVITY_MISSING')
print('PASS APK_PGS_APP_ID_MATCHES_CONFIGURATION')
print('PASS APK_PGS_NATIVE_BRIDGE_ACTIVITY_DECLARED')
print('PACKAGING_ONLY: real authentication and server achievements are unverified')
