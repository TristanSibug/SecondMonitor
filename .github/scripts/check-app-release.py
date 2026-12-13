"""Check app version agreement and (for distribution) Android update identity."""
from pathlib import Path
import argparse
import re
import subprocess
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
package = "com.example.secondmonitor"
# Public signing certificate of the v1.1 APK bundled with Windows v1.5.3.
certificate = "3e8d15883266c7a41c19fc7c31c29fe4f1c2fc616fab1c1b9e7db93c82b1607e"


def require(ok, message):
    if not ok:
        raise SystemExit(message)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("apk", type=Path)
    parser.add_argument("--tools", required=True, type=Path)
    parser.add_argument("--bundled", action="store_true",
                        help="Check the existing pinned v1.1 distribution")
    parser.add_argument("--development", action="store_true",
                        help="Allow a local debug certificate for build tests only")
    args = parser.parse_args()
    require(not (args.bundled and args.development), "Bundled APK must have the original signer")
    windows = ET.parse(root / "pc/SecondMonitorServer.csproj").findtext(".//Version")
    installer = (root / "installer/SecondMonitor.iss").read_text(encoding="utf-8-sig")
    require(f'#define MyAppVersion "{windows}"' in installer, "EXE and installer versions differ")
    gradle = (root / "android/app/build.gradle.kts").read_text()
    version = re.search(r'versionName = "([^"]+)"', gradle)[1]
    code = int(re.search(r'versionCode = (\d+)', gradle)[1])
    require(code > 2, "Updates must advance the released version code")
    if args.bundled:
        version, code = "1.1", 2
    manifest = subprocess.check_output([args.tools/"aapt", "dump", "badging", args.apk], text=True)
    require(f"name='{package}' versionCode='{code}' versionName='{version}'" in manifest,
            "Unexpected package or version")
    signature = subprocess.check_output([args.tools/"apksigner", "verify", "--print-certs", args.apk], text=True)
    if not args.development:
        require("Signer #1 certificate SHA-256 digest: "+certificate in signature,
                "Signing mismatch. This APK cannot update the published tablet app.")
        require("application-debuggable" not in manifest or args.bundled,
                "Development APK cannot be distributed")
    print(f"Verified Windows {windows}, APK {version} ({code})",
          "development only" if args.development else "with matching release signer")


if __name__ == "__main__":
    main()
