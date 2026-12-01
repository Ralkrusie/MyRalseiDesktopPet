"""Render the localized onsen caption using the translation patch's text and bitmap font settings."""
import argparse
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

def prepare(workspace):
    fonts = workspace / "global/font"
    settings = next(f for f in json.loads((fonts / "fonts.cfg").read_text("utf-8-sig")) if f["name"] == "fnt_dotumche")
    key = "obj_ch5_DWC_Onsen_slash_Step_0_gml_1005_0"
    text = json.loads((workspace / "result/ch5/lang_en.json").read_text("utf-8-sig"))[key]
    # The game draws actors at 2x and this caption at 1x. Keep the patch's
    # advances (including its two-pixel tracking), halved on the pet grid.
    font = ImageFont.truetype(str(fonts / settings["path"]), settings["char_size"])
    # Hand-hinted 7px glyphs keep the water radical, the opening inside 香
    # and the detached punctuation dot visible at the reduced resolution.
    glyphs = {
        "洗": ["#..#.#.", "..#####", "#.#..#.", "...####", ".#..##.", ".#.#.#.", "#.#..##"],
        "香": ["..####.", "...#...", "#######", ".#####.", "#.###.#", "..#.#..", "..###.."],
        "！": ["#", "#", "#", "#", "#", ".", "#"],
    }
    height = settings["char_size"] // 2
    pen = 0
    points = []
    for ch in text:
        rows = glyphs[ch]
        assert len(rows) == height
        ink_left = font.getmask(ch, mode="1").getbbox()[0]
        left = (pen + ink_left + 1) // 2
        points.extend((left + x, y) for y, row in enumerate(rows)
                      for x, pixel in enumerate(row) if pixel == "#")
        pen += round(font.getlength(ch)) + 2
    mask = Image.new("L", (max(x for x, y in points) + 1, height))
    ImageDraw.Draw(mask).point(points, fill=255)
    image = Image.new("RGBA", mask.size, "white")
    image.putalpha(mask)
    folder = Path(__file__).resolve().parents[1] / "assets/sprites/spr_onsen_clean_caption"
    folder.mkdir(exist_ok=True)
    image.save(folder / "00.png")
    meta = dict(width=image.width, height=image.height, origin=[image.width//2,0], text=text,
                font=settings["path"], source=key)
    (folder / "metadata.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2),encoding="utf8")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("patch_workspace", type=Path)
    prepare(parser.parse_args().patch_workspace)
