"""Builds what is said in the campaign, in game/audio/campaign, from the recordings next to this script.

    pip install numpy scipy soundfile
    python tools/audio/build_campaign.py tools/audio/kampagne

kampagne/texte.json lists every line with its speaker. "funk" comes over the radio and gets its sound here, "gespraech" is
said face to face. The original of a line is kampagne/de/<kind>/<speaker>/<name>.mp3 with the name from name_of. Short lines
may share one original, kampagne/de/<kind>/<speaker>/<group>.mp3, with a pause between them. The script names what is missing.
"""

import json
import re
from pathlib import Path

import numpy as np
import soundfile
from scipy.signal import resample_poly

from build_radio import MOODS, RADIO_RATE, receive, transmit, waver
from build_sounds import RATE, SOURCES as HERE, TARGET, fade, gain, level, mono
from build_voices import split

MISSIONS = Path(__file__).parents[2] / "src/Sim/Campaign"
FACE_TO_FACE = -13.5
READABLE_LENGTH = 48

# In hundredths of a second. A word as short as this is never followed by such a break, not even before a hard consonant.
LONGEST_SCRAP = 10
SHORTEST_BREAK = 7


def name_of(text):
    """Has to match FileOf in game/scripts/sound/MissionVoices.cs."""
    value = 2166136261
    for part in text.encode():
        value = (value ^ part) * 16777619 & 0xFFFFFFFF
    plain = text.lower()
    for sign, letters in [("ä", "ae"), ("ö", "oe"), ("ü", "ue"), ("ß", "ss")]:
        plain = plain.replace(sign, letters)
    return f"{re.sub('[^a-z0-9]+', '_', plain).strip('_')[:READABLE_LENGTH].strip('_')}_{value:08x}"


def read(path):
    sound, rate = soundfile.read(path, always_2d=True)
    step = np.gcd(rate, RATE)
    return resample_poly(mono(sound), RATE // step, rate // step)


def without_false_start(line, sound):
    """The voice sometimes begins a word, breaks off and says it again: a scrap, silence and only then the sentence."""
    size = RATE // 100
    loudness = np.sqrt(np.mean(sound[: len(sound) // size * size].reshape(-1, size) ** 2, axis=1))
    is_loud = loudness > 0.03 * np.percentile(loudness, 95)
    begin = int(np.argmax(is_loud))
    end = begin + int(np.argmin(is_loud[begin:]))
    again = end + int(np.argmax(is_loud[end:]))
    if end - begin > LONGEST_SCRAP or again - end < SHORTEST_BREAK:
        return sound
    print(f"Ansatz weggeschnitten ({again - begin}0 ms): {line['speaker']}: {line['text']}")
    return sound[max(0, again - 2) * size:]


def save(line, sound):
    """Breath and room before the first and after the last word are gone by now."""
    sound = without_false_start(line, sound)
    if line["kind"] == "funk":
        push, loudness = MOODS["angespannt"]
        sound, rate = fade(receive(waver(transmit(sound, push))), 0.004, 0.03), RADIO_RATE
    else:
        sound, loudness, rate = fade(sound, 0.004, 0.08), FACE_TO_FACE, 32000
    sound = sound * gain(loudness) / level(sound, 0.2)
    step = np.gcd(rate, RATE)
    sound = resample_poly(sound, rate // step, RATE // step)
    path = TARGET / "campaign/de" / line["kind"] / line["speaker"] / f"{name_of(line['text'])}.ogg"
    path.parent.mkdir(parents=True, exist_ok=True)
    soundfile.write(path, sound * min(1, 0.9 / np.abs(sound).max()), rate, format="OGG", subtype="VORBIS")


def main():
    code = re.sub(r'"\s*\+\s*"', "", "\n".join(file.read_text("utf-8") for file in sorted(MISSIONS.rglob("*.cs"))))
    groups = {}
    for line in json.loads((HERE / "texte.json").read_text("utf-8")):
        folder = HERE / "de" / line["kind"] / line["speaker"]
        if "group" in line:
            groups.setdefault(folder / f"{line['group']}.mp3", []).append(line)
            continue
        if line["text"] not in code:
            print(f"Text im Spiel geändert, neu aufnehmen: {line['speaker']}: {line['text']}")
        original = folder / f"{name_of(line['text'])}.mp3"
        if not original.exists():
            print(f"Aufnahme fehlt: {original.relative_to(HERE)}")
            continue
        # However long the speaker rests inside a line, it stays one piece.
        save(line, split(read(original), pause=60)[0])
    for original, lines in groups.items():
        if not original.exists():
            print(f"Aufnahme fehlt: {original.relative_to(HERE)}")
            continue
        pieces = split(read(original))
        if len(pieces) < len(lines):
            raise SystemExit(f"{original}: {len(pieces)} Sätze gefunden, {len(lines)} erwartet")
        # The speaker tries the first ones several times before she reads the list in one go. That comes last.
        for line, piece in zip(lines, pieces[-len(lines):]):
            save(line, piece)
    print(f"{len(list((TARGET / 'campaign').rglob('*.ogg')))} Aufnahmen in {TARGET / 'campaign'}")


if __name__ == "__main__":
    main()
