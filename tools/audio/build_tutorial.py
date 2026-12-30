"""Builds the spoken texts in game/audio/guide from the recordings next to this script. Needs ffmpeg.

    python tools/audio/build_tutorial.py

tutorial/texte.json lists every recording with the text on the screen and what is said instead. They
differ where a key is named, because the player can change the keys. When a text in the game has
changed since, the script names it and takes the voice out of the game: then the recording has to be made anew. An entry with same_as
has no recording of its own: the first steps take their texts from the full lessons.
"""

import json
import re
import shutil
import subprocess
from pathlib import Path

HERE = Path(__file__).parent / "tutorial"
ROOT = Path(__file__).parents[2]
SCRIPTS = ROOT / "src/Sim/Script"
TARGET = ROOT / "game/audio/guide"
LOUDNESS = -18
# The same words end every lesson that is lost.
LOST = "lost"

# Breath and room before the first and after the last word go, a short rest stays.
TRIM = "silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.05"


# Without bitexact every run gives other files, though they sound the same.
def ffmpeg(*arguments):
    return subprocess.run(["ffmpeg", "-hide_banner", "-y", *map(str, arguments)], check=True, capture_output=True, text=True).stderr


def build(source, target):
    trim = f"{TRIM},areverse,{TRIM.replace('0.05', '0.15')},areverse"
    report = ffmpeg("-i", source, "-af", f"{trim},ebur128", "-f", "null", "-")
    loudness = float(re.findall(r"I:\s+(-[\d.]+) LUFS", report)[-1])
    target.parent.mkdir(parents=True, exist_ok=True)
    ffmpeg("-i", source, "-af", f"{trim},volume={LOUDNESS - loudness}dB,alimiter=limit=0.8:level=false",
           "-ac", 1, "-ar", 44100, "-c:a", "libvorbis", "-q:a", 4, "-fflags", "+bitexact", target)


def shown_now():
    """All texts of the scripts, with the pieces of a long one put together."""
    code = "\n".join(file.read_text("utf-8") for file in sorted(SCRIPTS.rglob("*.cs")))
    return re.sub(r'"\s*\+\s*"', "", code)


def steps_now():
    """The names of all recordings the tutorial can play."""
    for file in sorted((SCRIPTS / "Tutorial").glob("*.cs")):
        code = file.read_text("utf-8")
        lesson = re.search(r'(?:Lesson\("|new\("tutorial_)(\w+)"', code)
        if lesson:
            for step in [*re.findall(r'new Step\("(\w+)"', code), "won"]:
                yield f"tutorial_{lesson[1]}/{step}"


def main():
    code = shown_now()
    lessons = set()
    texts = json.loads((HERE / "texte.json").read_text("utf-8"))
    for name in sorted(set(steps_now()) - {text["name"] for text in texts}):
        print(f"Text fehlt in texte.json: {name}")
    for text in texts:
        name = text["name"]
        if "same_as" in text:
            continue
        # With its quotes, or a sentence added at the end would go unnoticed.
        if f'"{text["shown"]}"' not in code:
            print(f"Text im Spiel geändert, neu aufnehmen: {name}")
            # Better no voice than one that says something else than the screen.
            for old in (TARGET / "de" / f"{name}.ogg", TARGET / "de" / f"{name}.ogg.import"):
                old.unlink(missing_ok=True)
            continue
        source = HERE / "de" / f"{name}.mp3"
        if not source.exists():
            print(f"Aufnahme fehlt: {name}")
            continue
        if name == LOST:
            continue
        lessons.add(name.split("/")[0])
        build(source, TARGET / "de" / f"{name}.ogg")
    # The recordings they share exist by now.
    for text in texts:
        if "same_as" in text:
            lessons.add(text["name"].split("/")[0])
            copy = TARGET / "de" / f"{text['name']}.ogg"
            copy.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(TARGET / "de" / f"{text['same_as']}.ogg", copy)
    lost = HERE / "de" / f"{LOST}.mp3"
    first, *others = [TARGET / "de" / lesson / f"{LOST}.ogg" for lesson in sorted(lessons)]
    build(lost, first)
    for other in others:
        shutil.copy(first, other)
    print(f"{len(list(TARGET.rglob('*.ogg')))} Aufnahmen in {TARGET}")


if __name__ == "__main__":
    main()
