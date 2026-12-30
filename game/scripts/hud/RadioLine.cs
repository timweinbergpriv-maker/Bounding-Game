using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One message on the radio: time, call sign and text. Several squads that say the same share it.</summary>
public partial class RadioLine : HBoxContainer
{
    private readonly RadioEntry _entry;
    private readonly Action<int> _pick;
    private readonly Action<NewsEvent> _show;
    private readonly Label _time;
    private readonly Label _sender;
    private readonly Label _times;
    private int _shown;
    private int _next;

    public RadioLine(RadioEntry entry, string text, Action<int> pick, Action<NewsEvent> show)
    {
        (_entry, _pick, _show) = (entry, pick, show);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeConstantOverride("separation", 8);
        _time = Add("", 12, MenuStyle.FaintLight, width: 30);
        _sender = Add("", 13, MenuStyle.Light, width: 68, bold: true);
        // A long message goes on in a second line instead of reaching far into the picture.
        // What matters stands out from what is only good to know.
        var words = Add(text, 13, entry.Weight switch { RadioWeight.Urgent => MenuStyle.Alarm, RadioWeight.Routine => MenuStyle.FaintLight, _ => MenuStyle.Light },
            bold: entry.Weight is RadioWeight.Grave or RadioWeight.Urgent);
        words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _times = Add("", 12, MenuStyle.FaintLight);
        Update();
    }

    /// <summary>Shows who has joined in since.</summary>
    public void Update()
    {
        if (_shown == _entry.Times) return;
        _shown = _entry.Times;
        var senders = _entry.Senders;
        var seconds = (int)_entry.Time;
        _time.Text = $"{seconds / 60}:{seconds % 60:00}";
        _sender.Text = senders.Count == 1 ? senders[0].Name : $"{senders[0].Name} +{senders.Count - 1}";
        // Two men lost by one squad are two reports, and must not look like one.
        _times.Text = _entry.Times > senders.Count ? $"{_entry.Times}×" : "";
        _times.Visible = _times.Text.Length > 0;
        TooltipText = Hints.Compose(_entry.News is not null ? "Klicken zeigt dir die Stelle." : senders.Count == 1 ? "Klicken wählt den Trupp aus, der sich gemeldet hat."
            : Words.Of($"Das melden: {string.Join(", ", senders.Select(sender => Words.Of(sender.Name)))}. Jeder Klick wählt den nächsten dieser Trupps aus."));
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        AcceptEvent();
        if (_entry.News is { } news) _show(news);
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
