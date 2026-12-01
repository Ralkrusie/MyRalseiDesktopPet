"""Build desktop-scale crops and draw layers used in the second scene review."""
from pathlib import Path
import json
from PIL import Image, ImageDraw

SPRITES = Path(__file__).resolve().parents[1] / "assets/sprites"

def save(name, images, origin, **source):
    folder = SPRITES / name
    folder.mkdir(exist_ok=True)
    for i, image in enumerate(images):
        image.save(folder / f"{i:02}.png")
    w, h = images[0].size
    metadata = dict(width=w, height=h, origin=origin, **source)
    (folder / "metadata.json").write_text(json.dumps(metadata, indent=2), encoding="utf8")

def main():
    table = "spr_tea_party_table"
    box = (40, 0, 73, 17)
    with Image.open(SPRITES / table / "00.png") as image:
        save("spr_tea_table_corner", [image.crop(box)], [0, 0], original=table, crop=box)
    for sprite in ["spr_gameshow_drowningRalsei_ralsei_origin_edit", "spr_dokiheart", "spr_susiezilla_houseexplosion"]:
        meta = json.loads((SPRITES / sprite / "metadata.json").read_text("utf8"))
        images = []
        for path in sorted((SPRITES / sprite).glob("*.png")):
            with Image.open(path) as image:
                size = ((image.width + 1)//2, (image.height + 1)//2)
                images.append(image.convert("RGBA").resize(size, Image.Resampling.NEAREST))
        save(sprite + "_battle_half", images, [round(v/2) for v in meta["origin"]], original=sprite, scale=0.5)
    # At 2x in-game scale the 3px maroon tether attaches at (35,25)/2.
    # Its upper end follows the previous x of Susie, lagging on rightward swings.
    lines = []
    for drift in range(-8, 9):
        image = Image.new("RGBA", (26, 68))
        ImageDraw.Draw(image).line((10-drift, 0, 16, 67), fill=(128,0,0,255), width=2)
        lines.append(image)
    save("spr_susiezilla_tether", lines, [16,67], source="chapter3/obj_ch3_GSC05_susiezilla_tutorial_Draw_0:696")

if __name__ == "__main__":
    main()
