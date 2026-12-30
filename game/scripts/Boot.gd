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


## A program started as host or to join a host goes straight into the match.
func _first_scene() -> String:
	for argument in OS.get_cmdline_args() + OS.get_cmdline_user_args():
		if argument.begins_with("--host") or argument.begins_with("--join"):
			return "res://scenes/Main.tscn"
	return "res://scenes/Intro.tscn"
