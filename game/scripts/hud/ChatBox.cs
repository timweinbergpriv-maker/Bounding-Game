using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>
/// What the players of a network match write to each other: a few lines that fade, and the line to
/// write one. It also says who has come and gone.
/// </summary>
public partial class ChatBox(ITeamTalk talk) : VBoxContainer
{
    private const float Width = 440;
    private const int MostLines = 8;
    private const double SecondsShown = 14;
    private const double SecondsFading = 2;
    private const double SecondsBetweenLooks = 0.5;

    /// <summary>Someone who has just come is named once his game has said what he is called, or after this long.</summary>
    private const double SecondsUntilNamed = 1.5;

    private readonly List<(Label Line, double Age)> _lines = [];
    private readonly VBoxContainer _shown = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HBoxContainer _entry = new() { Visible = false };
    private readonly Label _scope = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Label _hint = MenuStyle.BattleText("", 13, MenuStyle.FaintLight);
    private readonly LineEdit _field = new()
    {
        MaxLength = Talk.LongestText,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        ContextMenuEnabled = false,
        CaretBlink = true,
    };

    /// <summary>Who was in the match at the last look, by side and seat, with how long he has been seen and whether he was named.</summary>
    private readonly Dictionary<(int Side, int Seat), (Member Member, double Seen, bool IsNamed)> _known = [];
    private bool _hasLooked;
    private double _untilLook;
    private bool _isToAll;

    /// <summary>True while the player writes a line.</summary>
    public bool IsWriting => _entry.Visible;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeConstantOverride("separation", 6);
        _shown.AddThemeConstantOverride("separation", 1);
        AddChild(_shown);

        _entry.AddThemeConstantOverride("separation", 10);
        _entry.AddChild(_scope);
        var line = new StyleBoxFlat { BgColor = new Color(MenuStyle.Night, 0.35f), BorderColor = MenuStyle.Light, BorderWidthBottom = 1, ContentMarginBottom = 3, ContentMarginLeft = 4, ContentMarginRight = 4 };
        foreach (var state in new[] { "normal", "focus", "read_only" }) _field.AddThemeStyleboxOverride(state, line);
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) _field.AddThemeColorOverride(part, MenuStyle.Light);
        _field.AddThemeColorOverride("selection_color", new Color(MenuStyle.Light, 0.25f));
        _field.AddThemeFontOverride("font", MenuStyle.Regular);
        _field.AddThemeFontSizeOverride("font_size", 16);
        _field.Explain("Schreib deine Nachricht und schick sie mit der Eingabetaste ab. Esc bricht ab.");
        _field.TextSubmitted += Send;
        _field.GuiInput += Hear;
        _field.FocusExited += Close;
        _entry.AddChild(_field);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _entry.AddChild(_hint);
        AddChild(_entry);

        // What was written before this view of the match was made, such as before another match began.
        foreach (var earlier in talk.Lines.TakeLast(MostLines)) Add(TextOf(earlier), PlayerNames.ColourOf(earlier.From, talk.Self), age: SecondsShown);
        talk.Said += Show;
    }

    public override void _ExitTree()
    {
        talk.Said -= Show;
        Controls.IsTyping = false;
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < _lines.Count; i++)
        {
            var (line, age) = _lines[i];
            age += delta;
            _lines[i] = (line, age);
            // While he writes he reads back what was said.
            line.Visible = IsWriting || age < SecondsShown;
            line.Modulate = new Color(1, 1, 1, IsWriting ? 1 : (float)Mathf.Clamp((SecondsShown - age) / SecondsFading, 0, 1));
        }
        _untilLook -= delta;
        if (_untilLook > 0) return;
        _untilLook = SecondsBetweenLooks;
        Look();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (IsWriting || !Controls.Chat.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        Open();
    }

    /// <summary>Adds a line that nobody wrote, such as why a key did nothing.</summary>
    public void Note(string text) => Add(text, MenuStyle.FaintLight);

    private void Open()
    {
        // Only among several is there a side of one's own with someone else on it and others to keep it from.
        var members = talk.Members;
        var self = talk.Self;
        var hasPartner = members.Any(member => member.Side == self.Side && member.Seat != self.Seat);
        var hasChoice = hasPartner && members.Any(member => member.Side != self.Side);
        _isToAll = !hasChoice;
        _hint.Text = hasChoice ? "Tab wechselt" : "";
        _hint.Visible = hasChoice;
        ShowScope();
        _field.Text = "";
        _entry.Visible = true;
        Controls.IsTyping = true;
        _field.GrabFocus();
    }

    private void Close()
    {
        if (!IsWriting) return;
        _entry.Visible = false;
        Controls.IsTyping = false;
        if (_field.HasFocus()) _field.ReleaseFocus();
    }

    private void ShowScope() => _scope.Text = _hint.Visible ? _isToAll ? "An alle:" : "An deine Seite:" : "Nachricht:";

    private void Send(string text)
    {
        talk.Say(text, _isToAll);
        Close();
    }

    private void Hear(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Keycode: Key.Escape or Key.Tab } key) return;
        // Neither may go on: Escape would open the menu, and Tab would take the writing away from the line.
        _field.AcceptEvent();
        if (key.Keycode == Key.Escape)
        {
            Close();
        }
        else if (_hint.Visible)
        {
            _isToAll = !_isToAll;
            ShowScope();
        }
    }

    private void Show(Talk said) => Add(TextOf(said), PlayerNames.ColourOf(said.From, talk.Self));

    private string TextOf(Talk said)
    {
        var name = PlayerNames.Of(said.From, talk.Members);
        return said.IsToAll ? Words.Of($"{name}: {said.Text}") : Words.Of($"{name} (Seite): {said.Text}");
    }

    private void Add(string text, Color colour, double age = 0)
    {
        var line = MenuStyle.BattleText(text, 16, colour);
        (line.LabelSettings.OutlineSize, line.LabelSettings.OutlineColor) = (6, new Color(MenuStyle.Night, 0.7f));
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.CustomMinimumSize = new Vector2(Width, 0);
        line.Visible = age < SecondsShown;
        _shown.AddChild(line);
        _lines.Add((line, age));
        if (_lines.Count <= MostLines) return;
        _lines[0].Line.QueueFree();
        _lines.RemoveAt(0);
    }

    /// <summary>Says who has come, gone or changed sides since the last look.</summary>
    private void Look()
    {
        var members = talk.Members;
        var self = talk.Self;
        var now = members.Where(member => (member.Side, member.Seat) != (self.Side, self.Seat)).ToDictionary(member => (member.Side, member.Seat));
        List<Member> gone = [];
        foreach (var place in _known.Keys.ToList())
        {
            if (now.ContainsKey(place)) continue;
            if (_known[place].IsNamed) gone.Add(_known[place].Member);
            _known.Remove(place);
        }
        foreach (var (place, member) in now)
        {
            var (_, seen, isNamed) = _known.TryGetValue(place, out var before) ? before : (member, 0, !_hasLooked);
            seen += SecondsBetweenLooks;
            if (!isNamed && (member.Name.Length > 0 || seen >= SecondsUntilNamed))
            {
                isNamed = true;
                var name = PlayerNames.Of(member, members);
                // Who has a name of his own and was on the other side a moment ago has not come anew.
                var moved = member.Name.Length == 0 ? null : gone.Find(other => other.Name == member.Name);
                if (moved is null) Note(Words.Of($"{name} ist dabei."));
                else
                {
                    gone.Remove(moved);
                    Note(member.Side == self.Side ? Words.Of($"{name} ist jetzt auf deiner Seite.") : Words.Of($"{name} ist jetzt auf der anderen Seite."));
                }
            }
            _known[place] = (member, seen, isNamed);
        }
        foreach (var member in gone) Note(Words.Of($"{PlayerNames.Of(member, [.. members, member])} ist nicht mehr dabei."));
        _hasLooked = true;
    }
}
