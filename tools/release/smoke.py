"""
Starts a built game a few times without a window and tells whether each start went well:

    python3 tools/release/smoke.py build/Bounding-Windows/Bounding.exe
    python3 tools/release/smoke.py path/to/godot --path game        (the same with the editor, before exporting)

It runs the picture check, the way into the main menu and the first seconds of an operation against the computer.
A start counts as failed if the program ends with an error, does not end in time, or its log names a failure of
the game's own code or a crash.
"""
import os
import subprocess
import sys
import tempfile

# The engine reports this for every window call when there is no window. It says nothing about the game.
HARMLESS = ("Not supported by this display server",)
BAD = ("SCRIPT ERROR", "Exception", "handle_crash", "FEHLER:")
# The picture check breaks things on purpose and says itself what went wrong.
BAD_IN_CHECK = ("handle_crash", "FEHLER:")

STARTS = [
    ("Bildprüfung", ["res://scenes/PictureCheck.tscn"], 600, BAD_IN_CHECK),
    ("Weg ins Hauptmenü", ["--quit-after", "600"], 300, BAD),
    ("Operation gegen den Computer", ["--quit-after", "900", "res://scenes/Main.tscn", "--", "--mode=operation", "--demo"], 400, BAD),
]


def main():
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    program, before = sys.argv[1], sys.argv[2:]
    failed = 0
    with tempfile.TemporaryDirectory() as folder:
        for number, (name, arguments, seconds, bad) in enumerate(STARTS):
            log = os.path.join(folder, f"start-{number}.log")
            call = [program, "--headless", "--log-file", log, *before, *arguments]
            try:
                code = subprocess.run(call, timeout=seconds, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode
            except subprocess.TimeoutExpired:
                code = None
            lines = open(log, encoding="utf-8", errors="replace").read().splitlines() if os.path.exists(log) else []
            wrong = [line for line in lines if any(word in line for word in bad) and not any(word in line for word in HARMLESS)]
            if code == 0 and lines and not wrong:
                print(f"In Ordnung: {name} ({len(lines)} Zeilen im Protokoll)")
                continue
            failed += 1
            reason = "endete nicht rechtzeitig" if code is None else f"endete mit {code}" if code else "schrieb kein Protokoll" if not lines else "meldet Fehler"
            print(f"FEHLER: {name} {reason}")
            for line in (wrong or lines[-40:])[:40]:
                print("    " + line)
    raise SystemExit(1 if failed else 0)


if __name__ == "__main__":
    main()
