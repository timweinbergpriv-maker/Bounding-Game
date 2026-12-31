"""
Unpacks Godot for Windows and the export templates the Windows version needs, for the workflow on GitHub:

    python tools/release/unpack_godot.py godot.zip templates.zip

Godot goes into the runner's temporary folder, the templates to where Godot looks for them. The path of the
program is handed to the following steps as GODOT.
"""
import os
import sys
import zipfile

godot, templates = sys.argv[1], sys.argv[2]
temp = os.environ["RUNNER_TEMP"]

with zipfile.ZipFile(godot) as packed:
    packed.extractall(temp)
    programs = [name for name in packed.namelist() if name.endswith("_console.exe")]
if len(programs) != 1:
    raise SystemExit(f"Erwartet war ein Programm für die Befehlszeile, gefunden: {programs}")

with zipfile.ZipFile(templates) as packed:
    version = packed.read("templates/version.txt").decode().strip()
    folder = os.path.join(os.environ["APPDATA"], "Godot", "export_templates", version)
    os.makedirs(folder, exist_ok=True)
    wanted = [name for name in packed.namelist() if os.path.basename(name).startswith("windows_") and "x86_64" in name] + ["templates/version.txt"]
    for name in wanted:
        with open(os.path.join(folder, os.path.basename(name)), "wb") as target:
            target.write(packed.read(name))
    print(f"Vorlagen {version}: {', '.join(os.path.basename(name) for name in wanted)}")

with open(os.environ["GITHUB_ENV"], "a", encoding="utf-8") as env:
    env.write(f"GODOT={os.path.join(temp, programs[0])}\n")
