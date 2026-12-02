"""Refresh the static downloads page using GitHub's latest release metadata."""

import json
from pathlib import Path
import re
import sys


PAGE = Path(__file__).resolve().parents[2] / "website/public/downloads/index.html"
DOWNLOAD_ROOT = "https://github.com/TristanSibug/SecondMonitor/releases/download/"
WINDOWS_VERSION = r"\d+\.\d+\.\d+"
VERSION_LABEL = re.compile(rf'(<p class="eyebrow">Version )({WINDOWS_VERSION})(</p>)')
APK_NAME = re.compile(r"SecondMonitor-(\d+(?:\.\d+){1,3})\.apk")
# These three cards each place the file details directly after their download link.
DOWNLOAD_CARD = re.compile(
    r'(?P<start><a\b[^>]*\bhref=")'
    rf"{re.escape(DOWNLOAD_ROOT)}v{WINDOWS_VERSION}/(?P<file>SecondMonitor[^\"/]+)"
    r'(?P<middle>"[^>]*>(?:(?!</a>).)*</a>\s*<p class="file-info">)'
    r"[^<]*(?P<end></p>)",
    re.DOTALL,
)


def file_size(size):
    if size >= 1024 * 1024:
        return f"{size / (1024 * 1024):.2f} MB"
    return f"{size / 1024:.0f} KB"


def release_downloads(release, tag):
    version = tag[1:]
    matches = {"installer": [], "portable": [], "android": []}
    for asset in release["assets"]:
        name = asset["name"]
        size = asset["size"]
        url = asset["browser_download_url"]
        if asset["state"] != "uploaded" or size <= 0 or url != f"{DOWNLOAD_ROOT}{tag}/{name}":
            continue
        apk = APK_NAME.fullmatch(name)
        if name == f"SecondMonitorSetup-{version}.exe":
            matches["installer"].append((url, f"EXE · {file_size(size)}"))
        elif name in (f"SecondMonitor-{version}.exe", "SecondMonitor.exe"):
            matches["portable"].append((url, f"EXE · {file_size(size)}"))
        elif apk:
            matches["android"].append((url, f"APK · Version {apk[1]} · {file_size(size)}"))
        elif name == "SecondMonitor.apk":
            matches["android"].append((url, f"APK · {file_size(size)}"))
    if any(len(assets) != 1 for assets in matches.values()):
        return None
    return {kind: assets[0] for kind, assets in matches.items()}


def sync_page(page, release):
    tag = release["tag_name"]
    if release["draft"] or release["prerelease"] or not re.fullmatch(rf"v{WINDOWS_VERSION}", tag):
        return page, "The release is outside the supported stable Windows versions."

    labels = list(VERSION_LABEL.finditer(page))
    if len(labels) != 1:
        raise ValueError("Expected one Windows version label on the Downloads page.")
    current = labels[0][2]
    version = tag[1:]
    if tuple(map(int, version.split("."))) < tuple(map(int, current.split("."))):
        return page, f"{tag} is older than the website's v{current}."
    downloads = release_downloads(release, tag)
    if downloads is None:
        return page, f"{tag} needs one uploaded installer, portable EXE, and APK."

    updated_kinds = set()

    def replace_card(card):
        name = card["file"]
        if name.startswith("SecondMonitorSetup-"):
            kind = "installer"
        elif name.endswith(".apk"):
            kind = "android"
        else:
            kind = "portable"
        if kind in updated_kinds:
            raise ValueError(f"Found more than one {kind} card on the Downloads page.")
        updated_kinds.add(kind)
        url, info = downloads[kind]
        return f'{card["start"]}{url}{card["middle"]}{info}{card["end"]}'

    updated = DOWNLOAD_CARD.sub(replace_card, page)
    if updated_kinds != downloads.keys():
        raise ValueError("Expected all three download cards on the Downloads page.")
    updated = VERSION_LABEL.sub(lambda label: f"{label[1]}{version}{label[3]}", updated)
    return updated, f"Website downloads checked against {tag}."


if __name__ == "__main__":
    release = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
    page = PAGE.read_text(encoding="utf-8")
    updated, message = sync_page(page, release)
    if updated != page:
        PAGE.write_text(updated, encoding="utf-8")
    print(message)
