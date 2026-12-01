"""Mix the overlapping digging strokes from obj_dw_fcastle_sandtrap_Other_12."""
import json
from pathlib import Path
import wave

import numpy as np


def prepare(root):
    pack = json.loads((root / "assets/scenes/chapter5.json").read_text("utf-8"))
    stages = pack["actions"]["e5DigTogether"]
    ticks = 0
    for key in stages:
        if key == "e5DigTogetherTogether":
            yellow_start = ticks
        if key == "e5DigTogetherStop":
            break
        ticks += int(sum(pack["animations"][key]["frameTicks"]))

    folder = root / "assets/sounds"
    with wave.open(str(folder / "snd_wing.wav"), "rb") as source:
        assert source.getsampwidth() == 2 and source.getnchannels() == 1
        rate = source.getframerate()
        wing = np.frombuffer(source.readframes(source.getnframes()), dtype="<i2")
    mix = np.zeros(round(ticks * rate / 30) + len(wing))
    # Original 16-tick clock. Ralsei swings half a beat after Susie and Yellow
    # joins at (clock + round(16 / 3)) % 16 == 0. All three use volume 0.3.
    for phase, pitch, first_tick in [(0, 1.4, 0), (8, 1.2, 0), (11, 1.0, yellow_start)]:
        stroke = .3 * np.interp(np.arange(0, len(wing), pitch), np.arange(len(wing)), wing)
        for tick in range(phase, ticks, 16):
            if tick >= first_tick:
                start = round(tick * rate / 30)
                mix[start:start + len(stroke)] += stroke
    with wave.open(str(folder / "snd_sandtrap_dig.wav"), "wb") as output:
        output.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        output.writeframes(np.rint(mix).clip(-32768, 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    prepare(Path(__file__).resolve().parents[1])
