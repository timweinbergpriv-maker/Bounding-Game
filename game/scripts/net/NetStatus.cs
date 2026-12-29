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
    /// <summary>The small line about the connection, for the battle display to put beside its clock.</summary>
    public HBoxContainer Beside { get; } = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    private readonly HBoxContainer _offers = new() { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
    private ChoiceEntry _copy = null!;
    private ChoiceEntry _paste = null!;
    private ChoiceEntry _alone = null!;
    private ChoiceEntry _side = null!;
    private ChoiceEntry _invite = null!;
    private Offer? _toCopy;
    private Action? _toPaste;
    private Action? _toGoOn;
    private Action? _toChangeSide;
    private Action? _toInvite;
    private string? _copied;

    /// <summary>A text for the player to pass on, with the name of the button that copies it and what the button says afterwards.</summary>
    public sealed record Offer(string Label, string Done, string Text);

    /// <summary>The longest invitation that is shown in full: four groups of four signs with their dashes.</summary>
    private const int MostToReadOut = 19;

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
            .Explain("Legt den Text in die Zwischenablage. So kannst du ihn deinem Mitspieler in eine Nachricht einfügen. Er nennt die Adresse deines Anschlusses und bleibt darum gleich, solange die sich nicht ändert.");
        _offers.AddChild(_copy);
        _paste = new ChoiceEntry("", 20, () => _toPaste?.Invoke(), isLight: true, isAction: true) { Visible = false }
            .Explain("Nimmt den Text, den du zuletzt kopiert hast, aus der Zwischenablage.");
        _offers.AddChild(_paste);
        _alone = new ChoiceEntry("", 20, () => _toGoOn?.Invoke(), isLight: true, isAction: true) { Visible = false }
            .Explain("Die Partie läuft ohne die Mitspieler, die noch fehlen. Sie können später mit deiner Einladung dazukommen.");
        _offers.AddChild(_alone);
        _side = new ChoiceEntry("Seite wechseln", 20, () => _toChangeSide?.Invoke(), isLight: true, isAction: true) { Visible = false }
            .Explain("Du wechselst auf die andere Seite. Das geht, solange die Partie nicht begonnen hat und dort ein Platz frei ist.");
        _offers.AddChild(_side);

        // In the line of the clock: the corners belong to the battle display, and below the clock it tells its news.
        Beside.AddThemeConstantOverride("separation", 26);
        _line.VerticalAlignment = VerticalAlignment.Center;
        _line.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        Beside.AddChild(_line);
        _invite = new ChoiceEntry("Mitspieler einladen", 15, () => _toInvite?.Invoke(), isLight: true, isAction: true) { Visible = false, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }
            .Explain("Hält die Partie an und zeigt die Einladung für deinen Mitspieler.");
        Beside.AddChild(_invite);
    }

    public override void _ExitTree()
    {
        // Without a match there was no clock to stand beside.
        if (Beside.GetParent() is null) Beside.QueueFree();
    }

    /// <summary>The large line in the middle, with what to do about it below. An empty text takes both away.</summary>
    /// <param name="copy">A text the player passes on, offered for the clipboard.</param>
    /// <param name="paste">A button that takes what the other player sent back.</param>
    /// <param name="alone">A button that lets the match go on without the other player.</param>
    /// <param name="changeSide">What the button does that takes someone who joined over to the other side.</param>
    public void Say(string text, string details = "", Offer? copy = null, (string Label, Action Pressed)? paste = null, (string Label, Action Pressed)? alone = null, Action? changeSide = null)
    {
        _toChangeSide = changeSide;
        _side.Visible = changeSide is not null;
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
        _toGoOn = alone?.Pressed;
        _alone.Visible = alone is not null;
        if (alone is not null) _alone.Text = alone.Value.Label;
    }

    /// <summary>A small entry below the clock for someone who plays on alone and would like the other player back. Null takes it away.</summary>
    public void OfferInvite(Action? invite)
    {
        _toInvite = invite;
        _invite.Visible = invite is not null;
    }

    /// <summary>Whether the line about the connection also says how much data goes each way. Only developers have a use for that.</summary>
    public bool ShowsTraffic { get; set; }

    public void Report(string role, int roundTripMs, Traffic received, Traffic sent) => _line.Text = ShowsTraffic
        ? Words.Of($"{role}   {(roundTripMs < 0 ? "–" : roundTripMs.ToString())} ms   ↓ {received.BytesPerSecond / 1000:0.0}  ↑ {sent.BytesPerSecond / 1000:0.0} kB/s")
        : Words.Of($"{role}   {(roundTripMs < 0 ? "–" : roundTripMs.ToString())} ms");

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
        ClientProblem.Full => "Dort ist kein Platz mehr frei.",
        ClientProblem.HostLeft => "",
        _ when byInvite => "Das Spiel kam nicht von allein wieder hinein. Hat dein Mitspieler das Spiel noch offen, tritt mit seiner Einladung neu bei.",
        _ => "Das Spiel kam nicht von allein wieder hinein. Hat dein Mitspieler das Spiel noch offen, tritt neu bei.",
    };

    /// <summary>What the button is called that lets a match against the computer go on without the other player.</summary>
    public static string GoOnAlone(bool hasBegun) => hasBegun ? "Allein weiterspielen" : "Allein beginnen";

    /// <summary>What the button is called that lets a match of two against two begin or go on with whoever is there.</summary>
    public static string GoOn(bool hasBegun) => hasBegun ? "Weiterspielen" : "Jetzt beginnen";

    /// <summary>Who is there in a match of two against two, for the one who looks at it from a side.</summary>
    public static string Tell(Places places, int side) => Lines(
        Words.Of($"Auf deiner Seite: {PlayerNames.OnSide(places.Members, side)} ({places.People[side]} von {places.Room[side]})."),
        places.People[1 - side] == 0
            ? Words.Of($"Auf der anderen Seite ist noch niemand (0 von {places.Room[1 - side]}).")
            : Words.Of($"Auf der anderen Seite: {PlayerNames.OnSide(places.Members, 1 - side)} ({places.People[1 - side]} von {places.Room[1 - side]})."),
        places.Free > 0 ? "Bleibt ein Platz frei, führt der andere seine Seite allein. Eine Seite ohne Spieler führt der Computer." : "");

    /// <summary>The few words beside the clock on who plays whom, among more than two.</summary>
    public static string Role(string role, Places places, int side) => places.People[1 - side] == 0
        ? Words.Of($"{role}, {places.People[side]} gegen den Computer")
        : Words.Of($"{role}, {places.People[side]} gegen {places.People[1 - side]}");

    /// <summary>What a host is told in large letters while a place in his match is empty.</summary>
    public static string Waiting(Absence missing) => missing switch
    {
        Absence.Left => "Dein Mitspieler hat das Spiel verlassen.",
        Absence.LineBroke => "Die Verbindung zu deinem Mitspieler ist abgebrochen.",
        _ => "Warte auf Mitspieler …",
    };

    /// <summary>What someone who joins by invitation is told while the host does not answer yet.</summary>
    public static (string Details, Offer? Answer) ExplainJoining(UdpTransport line, Invite invite)
    {
        if (line.Search == AddressSearch.Asking) return ("", null);
        var answer = line.Describe(answerTo: invite);
        if (answer.IsEmpty) return ("Dieser Rechner hängt an keinem Netzwerk.", null);
        // A short invitation leaves out the way that would get around a router like this one.
        var hard = !line.KeepsPort && invite.Global is null
            ? "Dein Anschluss macht es schwer, bei anderen hereinzukommen. Klappt es nicht, eröffne besser du das Spiel und lade ihn ein."
            : "";
        return (Lines("Dein Mitspieler muss dich noch hereinlassen. Schick ihm diese Antwort, er fügt sie in seinem Spiel ein.", hard),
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
        if (isOpen) invite = invite with { Public = new IPEndPoint(router!.Address!, router.PublicPort), Global = null };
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
            // Short enough to read out to someone who is on the phone anyway.
            _ when invite.Code.Length <= MostToReadOut => Words.Of($"Schick deinem Mitspieler die Einladung {invite.Code} oder sag sie ihm an. Er trägt sie unter „Mehrspieler“ ein und tritt bei."),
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
