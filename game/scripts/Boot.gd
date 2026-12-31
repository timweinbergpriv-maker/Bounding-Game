extends Node
## Starts the game. This is the only script that also runs in a Godot without C#, so it can
## say what is wrong there instead of leaving the window grey.

const MESSAGE := """Diese Godot-Ausgabe kann kein C#.

Bounding braucht Godot 4.8 in der .NET-Ausgabe:
1. Auf godotengine.org/download die Ausgabe „Godot Engine – .NET“ laden.
2. Zusätzlich das .NET 10 SDK installieren.
3. Das Projekt mit dieser Ausgabe öffnen und erneut starten."""


func _ready() -> void:
	if ClassDB.class_exists("CSharpScript"):
		get_tree().change_scene_to_file.call_deferred(_first_scene())
		return
	var label := Label.new()
	label.text = MESSAGE
	label.add_theme_font_size_override("font_size", 26)
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.set_anchors_preset(Control.PRESET_FULL_RECT)
	add_child(label)


## What sends a program straight into a match: started as host, to join a host, or with a kind of
## match, a saved game or a replay to open.
const STRAIGHT := ["--host", "--join", "--mode=", "--load=", "--replay="]


## "--check" runs the picture check. A finished version cannot be asked for a scene by its path.
func _first_scene() -> String:
	for argument in OS.get_cmdline_args() + OS.get_cmdline_user_args():
		if argument == "--check":
			return "res://scenes/PictureCheck.tscn"
		for wish in STRAIGHT:
			if argument.begins_with(wish):
				return "res://scenes/Main.tscn"
	return "res://scenes/Intro.tscn"
