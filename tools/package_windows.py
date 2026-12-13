"""Package the WinForms build and notices without including local saves or exports."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile


ROOT = Path(__file__).resolve().parents[1]
FOLDER = "Ralsei-DesktopPet"
ARCHIVE = ROOT / (FOLDER + "-Windows.zip")


def package():
    profile = json.loads((ROOT / "pet.config.json").read_text(encoding="utf-8-sig"))
    profile.update(obsEnabled=False, showObsMenu=False)
    with TemporaryDirectory(dir=ROOT) as stage:
        target = Path(stage) / ARCHIVE.name
        with ZipFile(target, "w", ZIP_DEFLATED) as bundle:
            for name in ("Ralsei.exe", "Ralsei.exe.config", "LICENSE",
                         "ASSETS_NOTICE.md", "THIRD_PARTY_NOTICES.md"):
                bundle.write(ROOT / name, f"{FOLDER}/{name}")
            bundle.write(ROOT / "docs/guide.md", f"{FOLDER}/使用说明.txt")
            bundle.writestr(f"{FOLDER}/pet.config.json",
                            json.dumps(profile, ensure_ascii=False, indent=2) + "\n")
            for pattern in ("scenes/*.json", "sounds/*.wav", "sprites/**/*.png",
                            "sprites/**/metadata.json"):
                files = sorted((ROOT / "assets").glob(pattern))
                if not files:
                    raise FileNotFoundError(f"No runtime assets matching {pattern}")
                for path in files:
                    bundle.write(path, f"{FOLDER}/{path.relative_to(ROOT).as_posix()}")
        target.replace(ARCHIVE)
    print(ARCHIVE)


if __name__ == "__main__":
    package()
