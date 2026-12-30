extends Node3D
# Turns the clips into poses as BodyPose has them: see game/scripts/world/BodyPose.cs.
const FPS = 20.0
const LONGEST = 19.0
func bone(sk, n):
	for b in range(sk.get_bone_count()):
		if sk.get_bone_name(b).ends_with(n): return b
	push_error("no bone " + n); return -1
func frame(along, aside):
	var y = along.normalized(); var x = (aside - y * aside.dot(y)).normalized()
	return Basis(x, y, x.cross(y))
func v(a): return [snappedf(a.x, 0.0005), snappedf(a.y, 0.0005), snappedf(a.z, 0.0005)]
func q(b): var a = b.orthonormalized().get_rotation_quaternion(); return [snappedf(a.x, 0.0002), snappedf(a.y, 0.0002), snappedf(a.z, 0.0002), snappedf(a.w, 0.0002)]
func _ready():
	var dir = OS.get_cmdline_user_args()[0]
	var out = {}
	for c in [["clips/clip2", "FallBack"], ["clips/clip3", "FallForward"], ["clips/clip4", "Charge"], ["clips2/clip0", "BlownAway"], ["clips2/clip1", "Hit"], ["clips2/clip2", "HitLow"], ["clips2/clip3", "ShotInBack"], ["clips2/clip4", "RiseFromBack"], ["clips2/clip5", "RiseFromFace"], ["clips2/clip6", "RiseFromKnee"], ["clips2/clip7", "Creep"], ["clips2/clip8", "CreepAside"], ["clips2/clip9", "BackAway"], ["clips3/clip0", "Patrol"], ["clips3/clip2", "SlideLeft"], ["clips3/clip3", "Duck"]]:
		var doc = GLTFDocument.new(); var st = GLTFState.new()
		doc.append_from_file(dir + "/" + c[0] + ".glb", st)
		var n = doc.generate_scene(st); add_child(n)
		var sk = n.find_children("*", "Skeleton3D", true, false)[0]
		var a = n.find_children("*", "AnimationPlayer", true, false)[0]
		var name = a.get_animation_list()[0]; var length = min(a.get_animation(name).length, LONGEST)
		a.play(name)
		var frames = []; var size = 1.003 / sk.get_bone_global_rest(bone(sk, "Hips")).origin.y
		var count = int(ceil(length * FPS)) + 1
		var scale = (sk.global_transform.basis.get_scale()).x
		if c[1] == "FallBack": print("scale ", scale, " skeleton ", sk.global_transform, " hips rest ", sk.get_bone_global_rest(bone(sk, "Hips")))
		for i in range(count):
			a.seek(length * i / (count - 1), true); sk.force_update_all_bone_transforms()
			var turn = func(b): return (sk.get_bone_global_pose(b).basis.orthonormalized() * sk.get_bone_global_rest(b).basis.orthonormalized().inverse())
			var at = func(b): return sk.get_bone_global_pose(b).origin * size
			var chest = bone(sk, "Spine"); var ct = turn.call(chest); var co = at.call(chest)
			var f = [v(at.call(bone(sk, "Hips"))), q(turn.call(bone(sk, "Hips"))), q(ct), q(turn.call(bone(sk, "Head")))]
			for side in ["Left", "Right"]:
				var hip = at.call(bone(sk, side + "UpLeg")); var knee = at.call(bone(sk, side + "Leg")); var foot = at.call(bone(sk, side + "Foot"))
				var pole = knee - (hip + foot) / 2
				f.append(v(foot)); f.append(q(turn.call(bone(sk, side + "Foot")))); f.append(v(pole.normalized()))
			for side in ["Left", "Right"]:
				var shoulder = at.call(bone(sk, side + "Arm")); var elbow = at.call(bone(sk, side + "ForeArm")); var h = bone(sk, side + "Hand"); var wrist = at.call(h)
				var tip = bone(sk, side + "Hand_End")
				var rest = frame(sk.get_bone_global_rest(tip).origin - sk.get_bone_global_rest(h).origin, Vector3(0, 0, 1))
				var hold = turn.call(h) * rest
				f.append(v(ct.inverse() * (wrist - co))); f.append(v(ct.inverse() * hold.y)); f.append(v(ct.inverse() * hold.x)); f.append(v((elbow - (shoulder + wrist) / 2).normalized()))
			frames.append(f)
		out[c[1]] = {"seconds": length, "frames": frames}
		print(c[1], " ", count, " hips first ", frames[0][0], " last ", frames[-1][0], " feet ", frames[0][4], frames[0][7], " last ", frames[-1][4], frames[-1][7])
		n.queue_free()
	var file = FileAccess.open(dir + "/moves.json", FileAccess.WRITE); file.store_string(JSON.stringify(out)); file.close()
	get_tree().quit()
