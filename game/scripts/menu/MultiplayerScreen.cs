using System;
using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>Two players, one match: open one for somebody else or join one by its invitation.</summary>
public partial class MultiplayerScreen(Action close) : MenuPage("Mehrspieler", close)
{
    private const int RowHeight = 76;
    private const int LongestAddress = 200;

    private readonly Label _problem = MenuStyle.Text("", 18, MenuStyle.Missing);
    private LineEdit _address = null!;

    protected override void Fill()
    {
        AddChild(new Label
        {
            Text = "Zu zweit, über das Internet oder im selben Netzwerk. Einer eröffnet das Spiel, der andere tritt bei.",
            Position = new Vector2(Left, 190),
            LabelSettings = new LabelSettings { Font = MenuStyle.Regular, FontSize = 18, FontColor = MenuStyle.FaintInk },
        });
        var rows = AddColumn(0, 1, top: 250);

        var (host, open) = AddRow(rows, "Spiel eröffnen", "Öffnet die Auswahl der Karte. Danach wartet das Spiel auf deinen Mitspieler.", OpenHost);
        host.AddChild(Summary("Du wählst, ob ihr gegeneinander spielt oder zusammen gegen den Computer, und suchst die Karte aus. Dann zeigt dir das Spiel eine Einladung für deinen Mitspieler."));
        rows.AddChild(Rule());

        var (join, _) = AddRow(rows, "Beitreten", "Verbindet dich mit dem Spiel, zu dem die Einladung rechts gehört.", Join);
        _address = new LineEdit
        {
            Text = GameSettings.HostAddress,
            PlaceholderText = "Einladung deines Mitspielers",
            MaxLength = LongestAddress,
            CustomMinimumSize = new Vector2(420, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            SelectAllOnFocus = true,
            ContextMenuEnabled = false,
        }.Explain("Die Einladung schickt dir, wer das Spiel eröffnet hat. Kopiere sie und füge sie hier ein. Eine Adresse wie 84.12.34.56 geht auch.");
        var line = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = MenuStyle.Ink, BorderWidthBottom = 1, ContentMarginBottom = 4 };
        foreach (var state in new[] { "normal", "focus", "read_only" }) _address.AddThemeStyleboxOverride(state, line);
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) _address.AddThemeColorOverride(part, MenuStyle.Ink);
        _address.AddThemeColorOverride("selection_color", new Color(MenuStyle.Ink, 0.18f));
        _address.AddThemeColorOverride("font_placeholder_color", new Color(MenuStyle.Ink, 0.5f));
        _address.AddThemeFontOverride("font", MenuStyle.Regular);
        _address.AddThemeFontSizeOverride("font_size", 20);
        _address.TextSubmitted += _ => Join();
        _address.TextChanged += _ => _problem.Text = "";
        join.AddChild(_address);
        join.AddChild(new Control { CustomMinimumSize = new Vector2(20, 0) });
        join.AddChild(new ChoiceEntry("Einfügen", 18, Paste, isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain("Setzt ein, was du zuletzt kopiert hast, also die Einladung aus der Nachricht deines Mitspielers."));
        join.AddChild(new Control { CustomMinimumSize = new Vector2(28, 0) });
        _problem.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        join.AddChild(_problem);
        rows.AddChild(Rule());

        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });
        rows.AddChild(Paragraph(
            "Am Router müsst ihr dafür meistens nichts einstellen. Kommt dein Mitspieler nicht von allein herein, sagt dir das Spiel, was zu tun ist. "
            + "Fragt Windows beim ersten Mal, ob das Spiel ins Netzwerk darf, erlaube es. Ihr braucht beide dieselbe Fassung des Spiels.",
            18, MenuStyle.FaintInk));

        AddAction("Zurück", "Zurück zum Hauptmenü.", Close);
        open.GrabFocus();
    }

    private static (HBoxContainer Row, ChoiceEntry Entry) AddRow(Container rows, string title, string help, Action pressed)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        var entry = new ChoiceEntry(title, 24, pressed, isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkCenter }.Explain(help);
        // As wide as the longer title, so that what follows lines up.
        var first = new HBoxContainer { CustomMinimumSize = new Vector2(240, 0) };
        first.AddChild(entry);
        row.AddChild(first);
        rows.AddChild(row);
        return (row, entry);
    }

    private static Label Summary(string text)
    {
        var label = MenuStyle.Text(text, 18, MenuStyle.FaintInk);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void OpenHost()
    {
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
        var typed = _address.Text.Trim();
        var invite = Invite.Parse(typed);
        if (typed.Length == 0) Complain("Füge zuerst die Einladung deines Mitspielers ein.");
        else if (invite is { IsAnswer: true }) Complain("Das ist eine Antwort, keine Einladung. Die Einladung bekommst du von dem, der das Spiel eröffnet hat.");
        else if (invite is null && Addresses.Parse(typed) is null) Complain("Das ist keine Einladung. Kopiere sie am besten ganz und füge sie hier ein.");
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
