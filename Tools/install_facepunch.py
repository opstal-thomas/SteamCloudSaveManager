#!/usr/bin/env python3
"""Install the pinned official Facepunch.Steamworks Unity release before opening Unity."""

import argparse
import hashlib
from pathlib import Path, PurePosixPath
import shutil
import sys
import tempfile
import urllib.request
import zipfile

VERSION = "2.5.2"
URL = f"https://github.com/Facepunch/Facepunch.Steamworks/releases/download/{VERSION}/Facepunch.Steamworks.{VERSION}.zip"
SHA256 = "83ef0b8b07bd5545c3732c65011f0baa9bf003cb53c2279c56397270368bca22"
PROJECT = Path(__file__).resolve().parents[1]
DESTINATION = PROJECT / "Assets" / "Facepunch.Steamworks"
REQUIRED = (
    "Facepunch.Steamworks.Win32.dll",
    "Facepunch.Steamworks.Win64.dll",
    "Facepunch.Steamworks.Posix.dll",
    "redistributable_bin/steam_api.dll",
    "redistributable_bin/win64/steam_api64.dll",
    "redistributable_bin/linux64/libsteam_api.so",
    "redistributable_bin/osx/libsteam_api.dylib",
)


def verify(archive):
    digest = hashlib.sha256()
    with archive.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    if digest.hexdigest() != SHA256:
        raise ValueError(f"SHA-256 mismatch: expected official Facepunch {VERSION} archive.")


def extract_unity(archive, target):
    with zipfile.ZipFile(archive) as source:
        entries = source.namelist()
        candidates = [
            name.removesuffix("Facepunch.Steamworks.Win64.dll")
            for name in entries
            if name.endswith("/Unity/Facepunch.Steamworks.Win64.dll")
            or name == "Unity/Facepunch.Steamworks.Win64.dll"
        ]
        # Release 2.5.2 may include both Debug/Unity and Release/Unity.
        candidates = [
            prefix for prefix in candidates
            if "debug" not in [part.lower() for part in PurePosixPath(prefix).parts]
        ]
        complete = [
            prefix for prefix in candidates
            if all(prefix + name in entries and prefix + name + ".meta" in entries
                   for name in REQUIRED)
        ]
        if len(complete) != 1:
            raise ValueError(f"Expected one complete release Unity directory, found {complete!r}.")
        prefix = complete[0]

        for entry in source.infolist():
            if not entry.filename.startswith(prefix) or entry.is_dir():
                continue
            relative = PurePosixPath(entry.filename[len(prefix):])
            if relative.is_absolute() or ".." in relative.parts or "\\" in str(relative):
                raise ValueError(f"Unsafe archive entry: {entry.filename}")
            destination = target.joinpath(*relative.parts)
            destination.parent.mkdir(parents=True, exist_ok=True)
            with source.open(entry) as inp, destination.open("wb") as out:
                shutil.copyfileobj(inp, out)

    # The upstream POSIX managed assembly metadata selects the macOS editor.
    # Linux needs the same managed assembly but its own editor OS selector.
    if sys.platform.startswith("linux"):
        metadata = target / "Facepunch.Steamworks.Posix.dll.meta"
        content = metadata.read_text(encoding="utf-8")
        metadata.write_text(content.replace("OS: OSX", "OS: Linux"), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", type=Path, help="Use a locally downloaded official release ZIP.")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="facepunch-") as directory:
        temporary = Path(directory)
        archive = args.archive if args.archive is not None else temporary / "facepunch.zip"
        if args.archive is None:
            print(f"Downloading Facepunch.Steamworks {VERSION}...")
            with urllib.request.urlopen(URL, timeout=120) as response, archive.open("wb") as out:
                shutil.copyfileobj(response, out)
        verify(archive)
        staged = temporary / "Unity"
        staged.mkdir()
        extract_unity(archive, staged)

        # Only replace the managed dependency after download and validation succeed.
        if DESTINATION.exists():
            shutil.rmtree(DESTINATION)
        shutil.copytree(staged, DESTINATION)
    print(f"Installed Facepunch.Steamworks {VERSION} to {DESTINATION}")


if __name__ == "__main__":
    main()
