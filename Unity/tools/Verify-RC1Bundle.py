"""Verify an approved signed bundle offline using an explicit bundletool JAR."""

import argparse
import hashlib
from pathlib import Path
import re
import struct
import subprocess
import xml.etree.ElementTree as ET
from zipfile import ZipFile

ANDROID = "{http://schemas.android.com/apk/res/android}"
PAGE = 16384


def require(condition, message):
    if not condition:
        raise ValueError(message)


def check_elf(data, name):
    require(len(data) >= 64 and data[:7] == b"\x7fELF\x02\x01\x01", f"{name}: expected little-endian ELF64")
    require(struct.unpack_from("<H", data, 18)[0] == 183, f"{name}: expected AArch64")
    header_offset = struct.unpack_from("<Q", data, 32)[0]
    entry_size, entry_count = struct.unpack_from("<HH", data, 54)
    require(entry_size >= 56 and header_offset + entry_size * entry_count <= len(data),
            f"{name}: invalid ELF program header table")
    loads = 0
    for index in range(entry_count):
        kind, _, offset, address, _, _, _, alignment = struct.unpack_from(
            "<IIQQQQQQ", data, header_offset + entry_size * index
        )
        if kind != 1:
            continue
        require(alignment >= PAGE and alignment & (alignment - 1) == 0 and (offset - address) % PAGE == 0,
                f"{name}: PT_LOAD segment is not 16 KiB aligned")
        loads += 1
    require(loads > 0, f"{name}: missing loadable segments")


def run(*command):
    return subprocess.run(command, check=True, text=True, stdout=subprocess.PIPE).stdout


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--bundletool", type=Path, required=True)
    parser.add_argument("--version-name", required=True)
    parser.add_argument("--version-code", type=int, required=True)
    parser.add_argument("--upload-sha256", required=True)
    parser.add_argument("--java", default="java")
    args = parser.parse_args()
    fingerprint = args.upload_sha256.replace(":", "").upper()
    require(re.fullmatch(r"[A-F0-9]{64}", fingerprint), "Use the approved upload certificate SHA-256.")
    require(args.bundle.is_file() and args.bundle.suffix == ".aab" and args.bundletool.is_file(),
            "Expected an AAB and a local bundletool JAR.")

    bundle = str(args.bundle.resolve())
    tool = [args.java, "-jar", str(args.bundletool.resolve())]
    run(*tool, "validate", f"--bundle={bundle}")
    manifest = ET.fromstring(run(*tool, "dump", "manifest", f"--bundle={bundle}", "--module=base"))
    require(manifest.attrib.get("package") == "com.precipi.pickdoll", "Unexpected package ID")
    require(manifest.get(ANDROID + "versionName") == args.version_name and
            manifest.get(ANDROID + "versionCode") == str(args.version_code), "Unexpected version")
    sdk = manifest.find("uses-sdk")
    require(sdk is not None and sdk.get(ANDROID + "minSdkVersion") == "26" and
            int(sdk.get(ANDROID + "targetSdkVersion", "0")) >= 36, "Unexpected SDK levels")
    app = manifest.find("application")
    require(app is not None and app.get(ANDROID + "debuggable", "false") == "false", "Expected a Release manifest")
    config = run(*tool, "dump", "config", f"--bundle={bundle}")
    require("PAGE_ALIGNMENT_16K" in config, "Bundle does not request 16 KiB APK page alignment")

    with ZipFile(bundle) as archive:
        names = archive.namelist()
        require(len(names) == len(set(names)), "Bundle has duplicate entries")
        libs = [name for name in names if re.fullmatch(r"[^/]+/lib/[^/]+/[^/]+\.so", name)]
        require(libs and all(name.split("/")[2] == "arm64-v8a" for name in libs), "Expected ARM64 native libraries")
        for name in libs:
            check_elf(archive.read(name), name)
    signer = Path(__file__).with_name("Verify-RC1Signer.java")
    print(run(args.java, str(signer), bundle, fingerprint).strip())
    print(f"PASS package=com.precipi.pickdoll version={args.version_name} code={args.version_code} "
          f"native_libraries={len(libs)} upload_sha256={fingerprint}")
    with args.bundle.open("rb") as stream:
        print("AAB_SHA256=" + hashlib.file_digest(stream, "sha256").hexdigest())


if __name__ == "__main__":
    main()
