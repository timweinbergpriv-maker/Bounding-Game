using System;
using System.Linq;
using System.Net;
using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>Says what the connection is doing: a large line while the match cannot go on, a small one while it does.</summary>
public partial class NetStatus : CanvasLayer
{
    private const float Width = 900;

    private readonly TextureRect _shade = MenuStyle.Fade(MenuStyle.Night, [0, 0.55f, 1], [0.82f, 0.62f, 0], new Vector2(0.5f, 0.5f), new Vector2(1, 0.5f), radial: true);
    private readonly VBoxContainer _box = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _notice = MenuStyle.BattleText("", 34, MenuStyle.Light, bold: true);
    private readonly Label _details = MenuStyle.BattleText("", 19, MenuStyle.Light);
    private readonly Label _line = MenuStyle.BattleText("", 15, MenuStyle.FaintLight);
    private readonly HBoxContainer _offers = new() { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
    private ChoiceEntry _copy = null!;
    private ChoiceEntry _paste = null!;
    private Offer? _toCopy;
    private Action? _toPaste;
    private string? _copied;

    /// <summary>A text for the player to pass on, with the name of the button that copies it and what the button says afterwards.</summary>
    public sealed record Offer(string Label, string Done, string Text);

    public override void _Ready()
    {
        Layer = 5;
        ProcessMode = ProcessModeEnum.Always;

        // Keeps the lines readable on bright ground without putting a box around them.
        _shade.Visible = false;
        AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        (_shade.OffsetLeft, _shade.OffsetRight, _shade.OffsetTop, _shade.OffsetBottom) = (-Width * 0.8f, Width * 0.8f, -300, 300);

        _box.AddThemeConstantOverride("separation", 14);
        AddChild(_box);
        _box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        (_box.OffsetLeft, _box.OffsetRight) = (-Width / 2, Width / 2);
        _box.GrowVertical = Control.GrowDirection.Both;
        _notice.HorizontalAlignment = HorizontalAlignment.Center;
        _box.AddChild(_notice);
        _details.HorizontalAlignment = HorizontalAlignment.Center;
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _box.AddChild(_details);
        _offers.AddThemeConstantOverride("separation", 48);
        _box.AddChild(_offers);
        _copy = new ChoiceEntry("", 20, Copy, isLight: true, isAction: true) { Visible = false }
            .Explain("Legt den Text in die Zwischenablage. So kannst du ihn deinem Mitspieler in eine Nachricht einfügen.");
        _offers.AddChild(_copy);
        _paste = new ChoiceEntry("", 20, () => _toPaste?.Invoke(), isLight: true, isAction: true) { Visible = false }
            .Explain("Nimmt den Text, den du zuletzt kopiert hast, aus der Zwischenablage.");
        _offers.AddChild(_paste);

        AddChild(_line);
        // Below the clock: the corners belong to the battle display.
        _line.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _line.GrowHorizontal = Control.GrowDirection.Both;
        _line.HorizontalAlignment = HorizontalAlignment.Center;
        _line.OffsetTop = 48;
    }

    /// <summary>The large line in the middle, with what to do about it below. An empty text takes both away.</summary>
    /// <param name="copy">A text the player passes on, offered for the clipboard.</param>
    /// <param name="paste">A button that takes what the other player sent back.</param>
    public void Say(string text, string details = "", Offer? copy = null, (string Label, Action Pressed)? paste = null)
    {
        _notice.Text = text;
        _details.Text = details;
        _details.Visible = details.Length > 0;
        _shade.Visible = text.Length > 0;
        _toCopy = copy;
        _copy.Visible = copy is not null;
        if (copy is not null) _copy.Text = copy.Text == _copied ? copy.Done : copy.Label;
        _toPaste = paste?.Pressed;
        _paste.Visible = paste is not null;
        if (paste is not null) _paste.Text = paste.Value.Label;
    }

    public void Report(string role, int roundTripMs, Traffic received, Traffic sent) => _line.Text =
        Words.Of($"{role}   {(roundTripMs < 0 ? "–" : roundTripMs.ToString())} ms   ↓ {received.BytesPerSecond / 1000:0.0}  ↑ {sent.BytesPerSecond / 1000:0.0} kB/s");

    /// <param name="byInvite">True if he came with an invitation instead of a bare address.</param>
    public static string Explain(ClientProblem problem, bool byInvite = false) => problem switch
    {
        ClientProblem.Unreachable when byInvite => "Es kam keine Verbindung zustande.",
        ClientProblem.Unreachable => "Unter dieser Adresse antwortet kein Spiel.",
        ClientProblem.OtherVersion => "Dein Mitspieler hat eine andere Fassung des Spiels.",
        ClientProblem.Full => "Dieses Spiel ist schon voll besetzt.",
        ClientProblem.HostLeft => "Dein Mitspieler hat das Spiel beendet.",
        _ => "Die Verbindung ist abgebrochen.",
    };

    /// <summary>What the player can do about a problem.</summary>
    public static string Advise(ClientProblem problem, bool byInvite = false) => problem switch
    {
        ClientProblem.Unreachable when byInvite =>
            "Hat dein Mitspieler das Spiel noch offen, und hat er deine Antwort eingefügt? Klappt es so nicht, probiert es andersherum: Du eröffnest das Spiel und schickst ihm deine Einladung.",
        ClientProblem.Unreachable => Words.Of(
            $"Stimmt die Adresse? Hat dein Mitspieler das Spiel schon eröffnet? Über das Internet muss sein Router dich durchlassen (UDP-Port {Protocol.DefaultPort})."),
        ClientProblem.OtherVersion => "Ihr braucht beide dieselbe Fassung. Holt euch beide die neueste.",
        ClientProblem.Full => "Dort spielen schon zwei.",
        ClientProblem.HostLeft => "",
        _ when byInvite => "Das Spiel kam nicht von allein wieder hinein. Hat dein Mitspieler das Spiel noch offen, tritt mit seiner Einladung neu bei.",
        _ => "Das Spiel kam nicht von allein wieder hinein. Hat dein Mitspieler das Spiel noch offen, tritt neu bei.",
    };

    /// <summary>What a host is told in large letters while a place in his match is empty.</summary>
    public static string Waiting(Absence missing) => missing switch
    {
        Absence.Left => "Dein Mitspieler hat das Spiel verlassen.",
        Absence.LineBroke => "Die Verbindung zu deinem Mitspieler ist abgebrochen.",
        _ => "Warte auf Mitspieler …",
    };

    /// <summary>What someone who joins by invitation is told while the host does not answer yet.</summary>
    public static (string Details, Offer? Answer) ExplainJoining(UdpTransport line)
    {
        if (line.Search == AddressSearch.Asking) return ("", null);
        var answer = line.Describe(isAnswer: true);
        if (answer.IsEmpty) return ("Dieser Rechner hängt an keinem Netzwerk.", null);
        return ("Dein Mitspieler muss dich noch hereinlassen. Schick ihm diese Antwort, er fügt sie in seinem Spiel ein.",
            new Offer("Antwort kopieren", "Antwort kopiert", answer.Code));
    }

    /// <summary>
    /// What a host who waits has to know: the invitation to pass on, and whether the other player
    /// gets in by himself or has to send an answer back.
    /// </summary>
    /// <param name="missing">Why the place is empty: someone who was in the match before is told other things than a newcomer.</param>
    public static (string Details, Offer? Invite, bool TakesAnswer) ExplainHost(RouterPort? router, UdpTransport line, Absence missing = Absence.NotYetThere)
    {
        if (line.Search == AddressSearch.Asking) return ("Suche den Weg ins Internet …", null, false);
        var invite = line.Describe();
        var isOpen = router is { State: RouterState.Open, Address: not null };
        // What the router has promised beats what a server has seen.
        if (isOpen) invite = invite with { Public = new IPEndPoint(router!.Address!, router.PublicPort) };
        if (invite.IsEmpty)
        {
            return (missing == Absence.NotYetThere
                ? "Dieser Rechner hängt an keinem Netzwerk. So kann niemand beitreten."
                : "Dieser Rechner hängt gerade an keinem Netzwerk. Die Partie hält an, bis dein Mitspieler wieder hereinkommt.", null, false);
        }

        var offer = new Offer("Einladung kopieren", "Einladung kopiert", invite.Code);
        var passOn = missing switch
        {
            Absence.Left => "Die Partie hält an. Mit deiner Einladung kann er wieder beitreten.",
            Absence.LineBroke when line.IsKnocking => "Die Partie hält an. Das Spiel versucht, ihn wieder hereinzuholen. Deine Einladung gilt weiter.",
            Absence.LineBroke => "Die Partie hält an. Er kam nicht von allein zurück. Mit deiner Einladung kann er wieder beitreten.",
            _ => "Schick deinem Mitspieler die Einladung. Er fügt sie unter „Mehrspieler“ ein und tritt bei.",
        };
        if (isOpen) return (Lines(passOn, "Dein Router lässt ihn durch."), offer, false);
        if (invite.Public is null && invite.Global is null)
            return (Lines("Das Spiel findet keinen Weg ins Internet. Im selben Netzwerk klappt es trotzdem.", passOn), offer, false);
        var hard = !line.KeepsPort && invite.Global is null
            ? "Dein Anschluss macht es Mitspielern schwer hereinzukommen. Klappt es nicht, eröffnet besser er das Spiel."
            : "";
        return (Lines(passOn, "Kommt er nicht von allein herein, zeigt ihm sein Spiel eine Antwort für dich. Die fügst du hier ein.", hard), offer, true);
    }

    /// <summary>What to try when both games called each other and still did not meet.</summary>
    public static string AdviseHost(int port)
    {
        var home = Addresses.InHomeNetwork();
        return home is null
            ? Words.Of($"Es kam keine Verbindung zustande. Probiert es andersherum: Dein Mitspieler eröffnet, und du trittst bei. Hilft auch das nicht, braucht einer von euch eine Portfreigabe im Router: UDP-Port {port} an den Rechner, der eröffnet.")
            : Words.Of($"Es kam keine Verbindung zustande. Probiert es andersherum: Dein Mitspieler eröffnet, und du trittst bei. Hilft auch das nicht, braucht einer von euch eine Portfreigabe im Router: UDP-Port {port} an diesen Rechner ({home}).");
    }

    private static string Lines(params string[] lines) => string.Join('\n', lines.Where(line => line.Length > 0).Select(Words.Of));

    private void Copy()
    {
        if (_toCopy is null) return;
        DisplayServer.ClipboardSet(_toCopy.Text);
        _copied = _toCopy.Text;
        _copy.Text = _toCopy.Done;
    }
}
