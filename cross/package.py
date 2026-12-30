"""Build a self-contained Ralsei package for one desktop runtime or all five."""
import argparse
import hashlib
import json
import plistlib
from pathlib import Path
import stat
import struct
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile


HERE = Path(__file__).resolve().parent
PROJECT = HERE / "Desktop" / "Ralsei.Desktop.csproj"
OUTPUT = HERE / "out"
RUNTIMES = ("win-x64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64")
APPHOST = "Ralsei.Desktop"
UPDATES = HERE.parent / "docs" / "updates.txt"
NOTICES = ("LICENSE", "ASSETS_NOTICE.md", "THIRD_PARTY_NOTICES.md")


def prepare_profile(publish: Path) -> None:
    # The published copy may be hard-linked to the checkout. Replace only the
    # staged directory entry, never rewrite the source profile through a link.
    profile = publish / "pet.config.json"
    config = json.loads(profile.read_text(encoding="utf-8-sig"))
    defaults = {
        "obsEnabled": False, "showObsMenu": False, "multiplayerEnabled": False,
        "sceneSoundsEnabled": False, "sceneVolumePercent": 100, "desktopOnly": False,
        "defaultScale": 5, "defaultWindowSnapEnabled": True, "defaultWindowPinEnabled": True,
        "scarfSecondsPerStep": 60, "scarfGradient": "length",
    }
    for name, value in defaults.items():
        for key in list(config):
            if key.casefold() == name.casefold():
                del config[key]
        config[name] = value
    staged = publish / "pet.config.json.new"
    staged.write_bytes((json.dumps(config, indent=2, ensure_ascii=False) + "\n").encode("utf-8"))
    staged.replace(profile)


def zip_windows(app: Path, archive: Path) -> None:
    # Keep notices outside the single-file executable so they are readable offline.
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, strict_timestamps=False) as bundle:
        bundle.write(app / (APPHOST + ".exe"), "Ralsei/Ralsei.exe")
        notes = UPDATES.read_text(encoding="utf-8-sig")
        bundle.writestr("Ralsei/更新说明.txt", notes.replace("\n", "\r\n").encode("utf-8-sig"))
        for name in ("pet.config.json", *NOTICES):
            bundle.write(app / name, f"Ralsei/{name}")
        for folder in ("assets", "licenses"):
            for path in sorted((app / folder).rglob("*")):
                if path.is_file():
                    bundle.write(path, path.relative_to(app.parent).as_posix())


def bundle_icon() -> bytes:
    # The repository ICO already contains PNGs. Wrap those same bytes in ICNS
    # records so cross-publishing doesn't require iconutil, Xcode or Pillow.
    ico = (HERE.parent / "assets" / "ralsei.ico").read_bytes()
    count = struct.unpack_from("<H", ico, 4)[0]
    images = {}
    for index in range(count):
        width, height, length, offset = struct.unpack_from("<BB6xII", ico, 6 + index * 16)
        image = ico[offset:offset + length]
        if width == height and image.startswith(b"\x89PNG\r\n\x1a\n"):
            images[width or 256] = image

    def record(tag, payload):
        return struct.pack(">4sI", tag, 8 + len(payload)) + payload

    sizes = {b"icp4": 16, b"icp5": 32, b"icp6": 64, b"ic07": 128, b"ic08": 256,
             b"ic11": 32, b"ic12": 64, b"ic13": 256}
    return record(b"icns", b"".join(record(tag, images[size]) for tag, size in sizes.items()))


def prepare_mac_bundle(app: Path) -> None:
    # macOS uses a numeric short version. The .NET product version also carries the RC suffix.
    version = ET.parse(HERE / "Directory.Build.props").findtext("PropertyGroup/VersionPrefix")
    if not version:
        raise ValueError("Missing VersionPrefix for macOS bundle")
    contents = app / "Contents"
    resources = contents / "Resources"
    resources.mkdir()
    for name in (*NOTICES, "licenses"):
        (contents / "MacOS" / name).rename(resources / name)
    (resources / "Ralsei.icns").write_bytes(bundle_icon())
    (contents / "Info.plist").write_bytes(plistlib.dumps({
        "CFBundleExecutable": APPHOST,
        "CFBundleIconFile": "Ralsei.icns",
        "CFBundleIdentifier": "io.github.ralkrusie.ralseidesktoppet",
        "CFBundleInfoDictionaryVersion": "6.0",
        "CFBundleName": "Ralsei",
        "CFBundlePackageType": "APPL",
        "CFBundleShortVersionString": version,
        "CFBundleVersion": "3",
        "NSHighResolutionCapable": True,
    }))
    if sys.platform != "darwin":
        print("Cross-published macOS bundle. Build on macOS for ad-hoc code signing.", flush=True)
        return

    binaries = contents / "MacOS"
    (binaries / APPHOST).chmod(0o755)
    for binary in sorted(binaries.iterdir()):
        if binary.suffix == ".dylib" or binary.name == "createdump":
            binary.chmod(0o755)
            subprocess.run(["codesign", "--force", "--sign", "-", binary], check=True)
    subprocess.run(["codesign", "--force", "--sign", "-", app], check=True)
    subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)


def file_mode(name: str) -> int:
    if name in (APPHOST, "createdump") or name.endswith((".dylib", ".so")):
        return 0o755
    return 0o644


def zip_mac(app: Path, archive: Path) -> None:
    # Explicit Unix metadata preserves executable bits even on a Windows host.
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as bundle:
        # Keep the notes beside the app, outside its code signature.
        bundle.write(UPDATES, "更新说明.txt")
        for path in sorted(app.rglob("*")):
            if path.is_file():
                entry = zipfile.ZipInfo.from_file(path, path.relative_to(app.parent).as_posix(),
                                                  strict_timestamps=False)
                entry.create_system = 3
                entry.external_attr = (stat.S_IFREG | file_mode(path.name)) << 16
                bundle.writestr(entry, path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)


def tar_linux(app: Path, archive: Path) -> None:
    def metadata(entry):
        entry.uid = entry.gid = 0
        entry.uname = entry.gname = "root"
        entry.mode = 0o755 if entry.isdir() else file_mode(Path(entry.name).name)
        return entry

    with tarfile.open(archive, "w:gz", compresslevel=6) as bundle:
        bundle.add(app, arcname=app.name, filter=metadata)
        bundle.add(UPDATES, arcname=f"{app.name}/更新说明.txt", filter=metadata)


def package(runtime: str, no_restore: bool) -> None:
    apple = runtime.startswith("osx-")
    windows = runtime.startswith("win-")
    OUTPUT.mkdir(exist_ok=True)
    # A clean staging area per target prevents stale files from entering an
    # archive. Keep the previous package intact until the new one is ready.
    with tempfile.TemporaryDirectory(dir=OUTPUT, prefix=runtime + "-") as stage:
        app = Path(stage) / ("Ralsei.app" if apple else "Ralsei")
        publish = app / "Contents" / "MacOS" if apple else app
        command = ["dotnet", "publish", PROJECT, "-c", "Release", "-r", runtime,
                   "--self-contained", "true", "-o", publish, "-p:DebugType=None",
                   "-p:DebugSymbols=false", "-p:PublishSingleFile=" + ("true" if windows else "false")]
        if no_restore:
            command.append("--no-restore")
        subprocess.run(command, check=True)
        binaries = (APPHOST + ".exe",) if windows else (APPHOST, APPHOST + ".dll")
        notices = [*NOTICES, "licenses/dotnet/LICENSE.TXT", "licenses/dotnet/THIRD-PARTY-NOTICES.TXT",
                   "licenses/ui/README.md", "licenses/ui/Avalonia-LICENSE.txt", "licenses/ui/Avalonia-NOTICE.md",
                   "licenses/ui/MicroCom.Runtime-LICENSE.txt", "licenses/ui/Tmds.DBus.Protocol-COPYING.txt",
                   "licenses/graphics/LICENSE.txt", "licenses/graphics/THIRD-PARTY-NOTICES.txt"]
        if windows:
            notices.extend(["licenses/dotnet/WINDOWS-LICENSE.txt", "licenses/ui/ANGLE-LICENSE.txt",
                            "licenses/ui/ANGLE-Khronos-LICENSE.txt", "licenses/ui/ANGLE-astc-encoder-LICENSE.txt",
                            "licenses/ui/ANGLE-xxHash-LICENSE.txt", "licenses/ui/ANGLE-zlib-LICENSE.txt"])
        for required in (*binaries, *notices, "pet.config.json", "assets/scenes/chapter1.json",
                         "assets/sprites/spr_ralsei_hat/00.png", "assets/sounds/snd_bell.wav",
                         "assets/sprites/spr_plat_ralsei_hanging_long_1/04.png",
                         "assets/sprites/spr_plat_ralsei_splat/00.png", "assets/sounds/snd_your_long.wav"):
            if not (publish / required).is_file() or not (publish / required).stat().st_size:
                raise FileNotFoundError(f"Missing published file for {runtime}: {required}")
        prepare_profile(publish)
        archive = Path(stage) / (f"Ralsei-{runtime}" + (".zip" if apple or windows else ".tar.gz"))
        if windows:
            zip_windows(app, archive)
        elif apple:
            prepare_mac_bundle(app)
            zip_mac(app, archive)
        else:
            tar_linux(app, archive)

        digest = hashlib.sha256()
        with archive.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
        checksum = archive.with_name(archive.name + ".sha256")
        checksum.write_bytes(f"{digest.hexdigest()}  {archive.name}\n".encode("ascii"))
        archive.replace(OUTPUT / archive.name)
        checksum.replace(OUTPUT / checksum.name)
        print(f"{OUTPUT / archive.name}  SHA-256 {digest.hexdigest()}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runtime", choices=(*RUNTIMES, "all"))
    parser.add_argument("--no-restore", action="store_true", help="Use previously restored .NET packages")
    arguments = parser.parse_args()
    for target in RUNTIMES if arguments.runtime == "all" else (arguments.runtime,):
        package(target, arguments.no_restore)
