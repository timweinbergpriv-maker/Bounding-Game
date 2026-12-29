using System;
using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>Two players, one match: open one for somebody else or join one by its invitation.</summary>
public partial class MultiplayerScreen(Action close) : MenuPage("Mehrspieler", close)
{
    private const int RowHeight = 76;
    private const int LongestAddress = 200;

    private readonly Label _problem = MenuStyle.Text("", 18, MenuStyle.Alarm);
    private LineEdit _address = null!;
    private LineEdit _name = null!;

    protected override void Fill()
    {
        AddIntro("Über das Internet oder im selben Netzwerk, zu zweit oder zwei gegen zwei. Einer eröffnet das Spiel, die anderen treten bei.");
        var rows = AddColumn(0, 1, Top + 44, separation: 6);

        var (called, _) = AddRow(rows, "Dein Name", "Setzt die Schreibmarke in das Feld für deinen Namen.", () => _name.GrabFocus());
        _name = Field(GameSettings.PlayerName, "Name für deine Mitspieler", Member.LongestName, 260)
            .Explain("So sehen dich deine Mitspieler: in der Liste, wenn du ihnen schreibst und wenn du ihnen eine Stelle zeigst. Du kannst ihn jederzeit ändern. Ohne Namen heißt du „Host“ oder „Spieler 2“.");
        _name.TextSubmitted += _ => KeepName();
        _name.FocusExited += KeepName;
        called.AddChild(_name);

        var (host, open) = AddRow(rows, "Spiel eröffnen", "Öffnet die Auswahl der Karte. Danach wartet das Spiel auf deinen Mitspieler.", OpenHost);
        host.AddChild(Summary("Du wählst, ob ihr gegeneinander spielt oder zusammen gegen den Computer, und suchst die Karte aus. Dann zeigt dir das Spiel eine Einladung für deinen Mitspieler."));

        var (join, _) = AddRow(rows, "Beitreten", "Verbindet dich mit dem Spiel, zu dem die Einladung rechts gehört.", Join);
        _address = Field(GameSettings.HostAddress, "Einladung deines Mitspielers", LongestAddress, 420)
            .Explain("Die Einladung schickt dir, wer das Spiel eröffnet hat. Kopiere sie und füge sie hier ein. Eine Adresse wie 84.12.34.56 geht auch.");
        _address.TextSubmitted += _ => Join();
        _address.TextChanged += _ => _problem.Text = "";
        join.AddChild(_address);
        join.AddChild(new ChoiceEntry("Einfügen", 18, Paste) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain("Setzt ein, was du zuletzt kopiert hast, also die Einladung aus der Nachricht deines Mitspielers."));
        _problem.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        join.AddChild(_problem);

        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });
        rows.AddChild(Paragraph(
            "Am Router müsst ihr dafür meistens nichts einstellen. Kommt dein Mitspieler nicht von allein herein, sagt dir das Spiel, was zu tun ist. "
            + "Fragt Windows beim ersten Mal, ob das Spiel ins Netzwerk darf, erlaube es. Ihr braucht beide dieselbe Fassung des Spiels.",
            18, MenuStyle.FaintLight));

        open.GrabFocus();
    }

    /// <summary>A line to write in.</summary>
    private static LineEdit Field(string text, string placeholder, int longest, float width)
    {
        var field = new LineEdit
        {
            Text = text,
            PlaceholderText = placeholder,
            MaxLength = longest,
            CustomMinimumSize = new Vector2(width, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            SelectAllOnFocus = true,
            ContextMenuEnabled = false,
        };
        MenuStyle.Dress(field, 18);
        return field;
    }

    /// <summary>Remembers the name as it will be shown: one short line.</summary>
    private void KeepName()
    {
        GameSettings.ChangePlayerName(_name.Text);
        if (_name.Text != GameSettings.PlayerName) _name.Text = GameSettings.PlayerName;
    }

    private static (HBoxContainer Row, MenuEntry Entry) AddRow(Container rows, string title, string help, Action pressed)
    {
        var plate = new PanelContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        plate.AddThemeStyleboxOverride("panel", MenuStyle.Plate(MenuStyle.Row, across: 14, down: 12));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        plate.AddChild(row);
        // As wide as the longest title, so that what follows lines up.
        var entry = new MenuEntry(title, pressed).Fitted(210).Explain(help);
        entry.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(entry);
        rows.AddChild(plate);
        return (row, entry);
    }

    private static Label Summary(string text)
    {
        var label = MenuStyle.Text(text, 18, MenuStyle.FaintLight);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void OpenHost()
    {
        KeepName();
        MatchScreen screen = null!;
        var focus = GetViewport().GuiGetFocusOwner();
        screen = new MatchScreen(() =>
        {
            screen.QueueFree();
            SetProcessUnhandledInput(true);
            if (IsInstanceValid(focus)) focus?.GrabFocus();
        }, hosts: true);
        SetProcessUnhandledInput(false);
        AddChild(screen);
    }

    private void Paste()
    {
        var text = DisplayServer.ClipboardGet().Trim();
        if (text.Length == 0)
        {
            Complain("Du hast noch nichts kopiert. Kopiere zuerst die Einladung aus der Nachricht deines Mitspielers.");
            return;
        }
        _address.Text = text.Length > LongestAddress ? text[..LongestAddress] : text;
        _problem.Text = "";
    }

    private void Join()
    {
        KeepName();
        var typed = _address.Text.Trim();
        var invite = Invite.Parse(typed);
        if (typed.Length == 0) Complain("Füge zuerst die Einladung deines Mitspielers ein.");
        else if (invite is { IsAnswer: true }) Complain("Das ist eine Antwort, keine Einladung. Die Einladung bekommst du von dem, der das Spiel eröffnet hat.");
        else if (invite is null && Addresses.Parse(typed) is null) Complain("Das ist keine Einladung, oder sie stammt aus einer anderen Fassung des Spiels. Kopiere sie am besten ganz und füge sie hier ein.");
        else
        {
            var (host, port) = invite is null ? Addresses.Parse(typed)!.Value : ("", Protocol.DefaultPort);
            GameSettings.ChangeHostAddress(typed);
            MatchLaunch.Next = MatchLaunch.Next with
            {
                Kind = MatchKind.Join, Address = host, Port = port, Invite = invite, Scenario = null, Platoon = null, Loaded = null,
            };
            GetTree().ChangeSceneToFile(Main.Scene);
        }
    }

    private void Complain(string problem)
    {
        _problem.Text = problem;
        _address.GrabFocus();
    }
}
