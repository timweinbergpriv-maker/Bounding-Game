"""
Packs an exported Windows version into one folder and one zip that can be passed on:

    python3 tools/release/pack.py [--build build/Bounding-Windows] [--out build] [--note "mit Flugabwehr"]

The folder gets the game, "LIES MICH.txt" and the .bat files from tools/release/windows. The zip is named after the
version in game/project.godot and the change it was built from. Nothing here uploads anything.
"""
import argparse
import datetime
import os
import re
import shutil
import subprocess
import zipfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))


def version():
    settings = open(os.path.join(ROOT, "game", "project.godot"), encoding="utf-8").read()
    return re.search(r'config/version="([^"]+)"', settings).group(1)


def change():
    try:
        return subprocess.run(["git", "-C", ROOT, "rev-parse", "--short=7", "HEAD"], capture_output=True, text=True, check=True).stdout.strip()
    except (OSError, subprocess.CalledProcessError):
        return ""


def windows_text(text, with_mark):
    # Notepad and cmd.exe want their line ends, and the mark tells old programs that umlauts are UTF-8.
    data = text.replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8")
    return (b"\xef\xbb\xbf" if with_mark else b"") + data


def main():
    wishes = argparse.ArgumentParser()
    wishes.add_argument("--build", default=os.path.join(ROOT, "build", "Bounding-Windows"))
    wishes.add_argument("--out", default=os.path.join(ROOT, "build"))
    wishes.add_argument("--note", default="")
    args = wishes.parse_args()

    for needed in ("Bounding.exe", "Bounding.pck"):
        if not os.path.isfile(os.path.join(args.build, needed)):
            raise SystemExit(f"{needed} fehlt in {args.build}. Erst exportieren, siehe README, Abschnitt „Fassung bauen“.")

    name = f"Bounding-{version()}" + (f"-{change()}" if change() else "") + "-Windows"
    folder = os.path.join(args.out, name, "Bounding")
    shutil.rmtree(os.path.join(args.out, name), ignore_errors=True)
    shutil.copytree(args.build, folder)

    today = datetime.date.today().strftime("%d.%m.%Y")
    title = f"Bounding {version()}" + (f" ({change()})" if change() else "") + f", Fassung vom {today}" + (f" ({args.note})" if args.note else "")
    source = os.path.join(ROOT, "tools", "release", "windows")
    for file in sorted(os.listdir(source)):
        text = open(os.path.join(source, file), encoding="utf-8").read()
        if file.endswith(".txt"):
            text = text.replace("{TITEL}", title).replace("{STRICH}", "=" * len(title))
        with open(os.path.join(folder, file), "wb") as target:
            target.write(windows_text(text, with_mark=file.endswith(".txt")))

    archive = os.path.join(args.out, name + ".zip")
    if os.path.exists(archive):
        os.remove(archive)
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as packed:
        for path, _, files in os.walk(folder):
            for file in sorted(files):
                whole = os.path.join(path, file)
                packed.write(whole, os.path.relpath(whole, os.path.join(args.out, name)))
    with zipfile.ZipFile(archive) as packed:
        broken = packed.testzip()
        if broken:
            raise SystemExit(f"Die Zip-Datei ist beschädigt: {broken}")
    print(archive)


if __name__ == "__main__":
    main()
