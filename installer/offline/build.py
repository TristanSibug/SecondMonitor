"""Assemble a personal, transferable Windows x64 offline folder from pinned inputs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[2]
HERE = ROOT / "installer" / "offline"
VDD = "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/"
# SHA-256 from the Windows workflow and upstream release asset metadata.
# For platform-tools, also checked against Google's repository2-3.xml before pinning.
SOURCES = {
    "SecondMonitor.apk": (
        "https://github.com/TristanSibug/SecondMonitor/releases/download/v1.5.3/SecondMonitor-1.1.apk",
        "bf286feade89a42f93c2d945ef6ba0c30159a546e5cc8120e0d09b859b38372d"),
    "ffmpeg.zip": (
        "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip",
        "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd"),
    "platform-tools.zip": (
        "https://dl.google.com/android/repository/platform-tools_r37.0.4-win.zip",
        "03970b47fa3fa4115287c1ed1a47226bbee4d7af467abf42b31ddcdbac02722a"),
    "driver.zip": (VDD + "VirtualDisplayDriver-x64.Driver.Only.zip",
                   "9238068c6288e05445381e7bfb111d71e1a554d44f5f9293d5156d181c83c066"),
    "VirtualDriverControl.exe": (VDD + "VirtualDriverControl-2.0.1-x64.exe",
                                 "875b905fdc1b4b589f99bf96cdfa31cb3b813e7755738645326cee80e275f1cc"),
}


def digest(stream):
    h = hashlib.sha256()
    for block in iter(lambda: stream.read(1024*1024), b""):
        h.update(block)
    return h.hexdigest()


def sha(path):
    with path.open("rb") as stream:
        return digest(stream)


def fetch(cache, download):
    cache.mkdir(parents=True, exist_ok=True)
    for name, (url, expected) in SOURCES.items():
        path = cache / name
        if not path.is_file():
            if not download:
                raise ValueError(f"Missing {path}. Run with --download on the connected build PC.")
            with tempfile.TemporaryDirectory(dir=cache) as temp:
                staged = Path(temp) / name
                subprocess.run(["curl", "-fSL", "--proto", "=https", "--retry", "2",
                                "-o", str(staged), url], check=True)
                if sha(staged) != expected:
                    raise ValueError(f"Download checksum mismatch for {name}")
                staged.replace(path)
        elif sha(path) != expected:
            raise ValueError(f"Cached checksum mismatch for {path}. Replace it with the pinned download.")


def runtime_notices(folder):
    config = json.loads((folder / "SecondMonitor.runtimeconfig.json").read_text())
    assets = json.loads((ROOT / "pc/obj/project.assets.json").read_text(encoding="utf-8-sig"))
    for framework in config["runtimeOptions"]["includedFrameworks"]:
        package = framework["name"].lower() + ".runtime.win-x64"
        for base in assets["packageFolders"]:
            path = Path(base) / package / framework["version"]
            if path.is_dir():
                break
        else:
            raise ValueError(f"Cannot locate runtime notices for {package}")
        for file in path.iterdir():
            if file.name.upper() in ("LICENSE", "LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
                dest = folder / "Notices" / package
                dest.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(file, dest / file.name)


def assemble(folder, cache):
    runtime_notices(folder)
    with zipfile.ZipFile(cache / "ffmpeg.zip") as archive:
        for name, target in (("bin/ffmpeg.exe", "ffmpeg.exe"), ("LICENSE", "Notices/FFmpeg-LICENSE.txt"),
                             ("README.txt", "Notices/FFmpeg-README.txt")):
            with archive.open("ffmpeg-9.1-essentials_build/" + name) as src, (folder / target).open("wb") as dst:
                shutil.copyfileobj(src, dst)
    # These archives are byte-for-byte verified before any extraction.
    with zipfile.ZipFile(cache / "platform-tools.zip") as archive:
        archive.extractall(folder)
    with zipfile.ZipFile(cache / "driver.zip") as archive:
        archive.extractall(folder / "Driver")
    shutil.copyfile(cache / "VirtualDriverControl.exe", folder / "Driver/VirtualDriverControl.exe")
    shutil.copyfile(cache / "SecondMonitor.apk", folder / "SecondMonitor.apk")
    shutil.copyfile(ROOT / "LICENSE", folder / "LICENSE.txt")
    shutil.copyfile(HERE / "START-HERE.txt", folder / "START-HERE.txt")
    shutil.copyfile(HERE / "Setup.cmd", folder / "Setup.cmd")
    (folder / "Notices/Sources.txt").write_text(
        "".join(f"{name}  {url}  SHA256 {checksum}\n" for name, (url, checksum) in SOURCES.items()),
        encoding="utf-8")
    manifest = "".join(f"{sha(f)}  {f.relative_to(folder).as_posix()}\n"
                       for f in sorted(folder.rglob("*")) if f.is_file())
    (folder / "SHA256SUMS.txt").write_text(manifest, encoding="utf-8")


def verify(path):
    required = {"SecondMonitor.exe", "SecondMonitor.dll", "coreclr.dll", "hostfxr.dll",
                "System.Windows.Forms.dll", "ffmpeg.exe", "platform-tools/adb.exe",
                "platform-tools/AdbWinApi.dll", "platform-tools/AdbWinUsbApi.dll",
                "platform-tools/NOTICE.txt", "Driver/VirtualDriverControl.exe",
                "Driver/MttVDD.inf", "Driver/MttVDD.cat", "Driver/MttVDD.dll", "Driver/vdd_settings.xml",
                "SecondMonitor.apk", "Setup.cmd", "START-HERE.txt", "Notices/FFmpeg-LICENSE.txt",
                "Notices/microsoft.netcore.app.runtime.win-x64/LICENSE.TXT",
                "Notices/microsoft.windowsdesktop.app.runtime.win-x64/LICENSE"}
    with zipfile.ZipFile(path) as archive:
        lines = archive.read("SHA256SUMS.txt").decode().splitlines()
        files = {name: h for h, name in (line.split("  ", 1) for line in lines)}
        if missing := required - files.keys():
            raise ValueError(f"Missing files: {sorted(missing)}")
        if set(archive.namelist()) != set(files) | {"SHA256SUMS.txt"} or len(archive.namelist()) != len(files)+1:
            raise ValueError("Manifest does not match archive")
        if files["SecondMonitor.apk"] != SOURCES["SecondMonitor.apk"][1]:
            raise ValueError("Incorrect tablet APK")
        for name, expected in files.items():
            with archive.open(name) as stream:
                if digest(stream) != expected:
                    raise ValueError(f"Corrupt file: {name}")
    print(f"Verified {len(files)} files in {path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--download", action="store_true", help="Fetch missing packages for personal use")
    parser.add_argument("--cache", type=Path, default=HERE / "cache")
    parser.add_argument("--output", type=Path, default=ROOT / "installer/output/SecondMonitor-Offline-win-x64.zip")
    parser.add_argument("--verify", type=Path, help="Validate an existing bundle without building")
    args = parser.parse_args()
    if args.verify:
        return verify(args.verify)
    fetch(args.cache, args.download)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=args.output.parent) as temp:
        folder = Path(temp).resolve() / "app"
        subprocess.run(["dotnet", "publish", "pc", "-c", "Release", "-r", "win-x64",
                        "--self-contained", "true", "-p:EnableWindowsTargeting=true",
                        "-p:DebugType=none", "-o", str(folder)], cwd=ROOT, check=True)
        assemble(folder, args.cache)
        archive = Path(temp) / "bundle.zip"
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=5) as out:
            for f in sorted(folder.rglob("*")):
                if f.is_file():
                    out.write(f, f.relative_to(folder).as_posix())
        verify(archive)
        archive.replace(args.output)
    checksum = sha(args.output)
    args.output.with_suffix(".zip.sha256").write_text(f"{checksum}  {args.output.name}\n", encoding="ascii")
    print(f"Created {args.output} ({args.output.stat().st_size / 1048576:.1f} MiB)\nSHA256 {checksum}")


if __name__ == "__main__":
    main()
