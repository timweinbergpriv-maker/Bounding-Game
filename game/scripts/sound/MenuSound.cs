using Godot;

namespace Bounding.Game;

/// <summary>
/// Gives every button of the game its sound. It lives beside the scenes, so a click is heard to
/// its end even when it leads to another scene.
/// </summary>
public partial class MenuSound : Node
{
    /// <summary>A screen that opens or closes moves the focus by itself, which shall stay silent.</summary>
    private const ulong QuietMilliseconds = 120;

    private static MenuSound? _instance;

    private readonly AudioStreamPlayer _move = Player(Sounds.MenuMove);
    private readonly AudioStreamPlayer _press = Player(Sounds.MenuPress);
    private ulong _quietUntil;

    public static void Start(SceneTree tree)
    {
        if (IsInstanceValid(_instance)) return;
        _instance = new MenuSound { ProcessMode = ProcessModeEnum.Always };
        tree.NodeAdded += _instance.Connect;
        // The root is still busy adding the first scene.
        tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
    }

    public override void _Ready()
    {
        AddChild(_move);
        AddChild(_press);
    }

    private void Connect(Node node)
    {
        if (node is not Button button) return;
        var added = Time.GetTicksMsec();
        _quietUntil = added + QuietMilliseconds;
        button.Pressed += () =>
        {
            // The settings open by pressing their first tab themselves.
            if (Time.GetTicksMsec() >= added + QuietMilliseconds) Press();
        };
        button.FocusEntered += Move;
    }

    private void Press()
    {
        _quietUntil = Time.GetTicksMsec() + QuietMilliseconds;
        _press.Play();
    }

    private void Move()
    {
        if (_move.IsInsideTree() && Time.GetTicksMsec() >= _quietUntil) _move.Play();
    }

    private static AudioStreamPlayer Player(Sound sound) =>
        new() { Stream = sound.Stream, VolumeDb = sound.Volume, Bus = "Interface" };
}
