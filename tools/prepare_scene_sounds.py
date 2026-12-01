"""Copy named embedded PCM assets from an installed chapter's GameMaker sound bank."""
import argparse
import mmap
import struct
from pathlib import Path


def uint(data, offset):
    return struct.unpack_from("<I", data, offset)[0]


def chunks(data):
    if data[:4] != b"FORM":
        raise ValueError("Expected a GameMaker FORM container")
    offset = 8
    result = {}
    while offset + 8 <= len(data):
        size = uint(data, offset + 4)
        result[data[offset:offset + 4]] = offset + 8
        offset += size + 8
    return result


def embedded_wave(data, audio, index, name):
    if index >= uint(data, audio):
        raise ValueError(f"Missing audio bank entry for {name}")
    entry = uint(data, audio + 4 + 4 * index)
    wav = data[entry + 4:entry + 4 + uint(data, entry)]
    if wav[:4] != b"RIFF" or wav[8:12] != b"WAVE":
        raise ValueError(f"{name} needs audio decoding")
    return wav


def extract(data, bank_dir, names, destination):
    sections = chunks(data)
    sounds = sections[b"SOND"]
    pending = set(names)
    for index in range(uint(data, sounds)):
        sound = uint(data, sounds + 4 + 4 * index)
        start = uint(data, sound)
        name = data[start:data.find(b"\0", start)].decode("utf-8")
        if name not in pending:
            continue
        group, audio_index = struct.unpack_from("<II", data, sound + 28)
        if group == 0:
            wav = embedded_wave(data, sections[b"AUDO"], audio_index, name)
        else:
            audio_file = bank_dir / f"audiogroup{group}.dat"
            with audio_file.open("rb") as file, mmap.mmap(file.fileno(), 0, access=mmap.ACCESS_READ) as bank:
                wav = embedded_wave(bank, chunks(bank)[b"AUDO"], audio_index, name)
        destination.mkdir(parents=True, exist_ok=True)
        (destination / (name + ".wav")).write_bytes(wav)
        pending.remove(name)
    if pending:
        raise ValueError(f"Missing sound names: {sorted(pending)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bank", type=Path)
    parser.add_argument("sounds", nargs="+")
    parser.add_argument("--output", type=Path,
                        default=Path(__file__).resolve().parents[1] / "assets" / "sounds")
    args = parser.parse_args()
    with args.bank.open("rb") as handle, mmap.mmap(handle.fileno(), 0, access=mmap.ACCESS_READ) as data:
        extract(data, args.bank.parent, args.sounds, args.output)
