using System;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>One message on the radio: time, call sign and text. Several squads that say the same share it.</summary>
public partial class RadioLine : HBoxContainer
{
    private readonly RadioEntry _entry;
    private readonly Action<int> _pick;
    private readonly Label _sender;
    private readonly Label _times;
    private int _shown;
    private int _next;

    public RadioLine(RadioEntry entry, string text, Action<int> pick)
    {
        (_entry, _pick) = (entry, pick);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeConstantOverride("separation", 8);
        var seconds = (int)entry.Time;
        Add($"{seconds / 60}:{seconds % 60:00}", 14, MenuStyle.FaintLight, width: 34);
        _sender = Add("", 15, MenuStyle.Light, width: 78, bold: true);
        // A long message goes on in a second line instead of reaching far into the picture.
        var words = Add(text, 15, MenuStyle.Light);
        words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _times = Add("", 14, MenuStyle.FaintLight);
        Update();
    }

    /// <summary>Shows who has joined in since.</summary>
    public void Update()
    {
        if (_shown == _entry.Times) return;
        _shown = _entry.Times;
        var senders = _entry.Senders;
        _sender.Text = senders.Count == 1 ? senders[0].Name : $"{senders[0].Name} +{senders.Count - 1}";
        // Two men lost by one squad are two reports, and must not look like one.
        _times.Text = _entry.Times > senders.Count ? $"{_entry.Times}×" : "";
        _times.Visible = _times.Text.Length > 0;
        TooltipText = Hints.Compose(senders.Count == 1 ? "Klicken wählt den Trupp aus, der sich gemeldet hat."
            : Words.Of($"Das melden: {string.Join(", ", senders.Select(sender => Words.Of(sender.Name)))}. Jeder Klick wählt den nächsten dieser Trupps aus."));
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        AcceptEvent();
        if (_entry.Senders[_next++ % _entry.Senders.Count].Squad is { } squad) _pick(squad);
    }

    private Label Add(string text, int size, Color color, float width = 0, bool bold = false)
    {
        var label = MenuStyle.Text(text, size, color);
        if (bold) label.LabelSettings.Font = MenuStyle.Bold;
        label.VerticalAlignment = VerticalAlignment.Top;
        label.SizeFlagsVertical = SizeFlags.Fill;
        label.CustomMinimumSize = new Vector2(width, 0);
        AddChild(label);
        return label;
    }
}
