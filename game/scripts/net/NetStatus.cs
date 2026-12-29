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
    private ChoiceEntry _copy = null!;
    private string? _toCopy;
    private string? _copied;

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
        _copy = new ChoiceEntry("Adresse kopieren", 20, Copy, isLight: true, isAction: true) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, Visible = false }
            .Explain("Legt die Adresse in die Zwischenablage. So kannst du sie deinem Mitspieler in eine Nachricht einfügen.");
        _box.AddChild(_copy);

        AddChild(_line);
        // Below the clock: the corners belong to the battle display.
        _line.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _line.GrowHorizontal = Control.GrowDirection.Both;
        _line.HorizontalAlignment = HorizontalAlignment.Center;
        _line.OffsetTop = 48;
    }

    /// <summary>The large line in the middle, with what to do about it below. An empty text takes both away.</summary>
    /// <param name="toCopy">An address the player passes on, offered for the clipboard.</param>
    public void Say(string text, string details = "", string? toCopy = null)
    {
        _notice.Text = text;
        _details.Text = details;
        _details.Visible = details.Length > 0;
        _shade.Visible = text.Length > 0;
        _toCopy = toCopy;
        _copy.Visible = toCopy is not null;
        _copy.Text = toCopy is not null && toCopy == _copied ? "Adresse kopiert" : "Adresse kopieren";
    }

    public void Report(string role, int roundTripMs, Traffic received, Traffic sent) => _line.Text =
        Words.Of($"{role}   {(roundTripMs < 0 ? "–" : roundTripMs.ToString())} ms   ↓ {received.BytesPerSecond / 1000:0.0}  ↑ {sent.BytesPerSecond / 1000:0.0} kB/s");

    public static string Explain(ClientProblem problem) => problem switch
    {
        ClientProblem.Unreachable => "Unter dieser Adresse antwortet kein Spiel.",
        ClientProblem.OtherVersion => "Dein Mitspieler hat eine andere Fassung des Spiels.",
        ClientProblem.Full => "Dieses Spiel ist schon voll besetzt.",
        _ => "Die Verbindung ist abgebrochen.",
    };

    /// <summary>What the player can do about a problem.</summary>
    public static string Advise(ClientProblem problem) => problem switch
    {
        ClientProblem.Unreachable => Words.Of(
            $"Stimmt die Adresse? Hat dein Mitspieler das Spiel schon eröffnet? Über das Internet muss sein Router dich durchlassen (UDP-Port {Protocol.DefaultPort})."),
        ClientProblem.OtherVersion => "Ihr braucht beide dieselbe Fassung. Holt euch beide die neueste.",
        ClientProblem.Full => "Dort spielen schon zwei.",
        _ => "Dein Mitspieler hat das Spiel beendet, oder die Leitung ist weg.",
    };

    /// <summary>What a host who waits has to know: which address to pass on, and whether the router lets the other player in.</summary>
    public static (string Details, string? ToCopy) ExplainHost(RouterPort? router, int port)
    {
        var home = Addresses.InHomeNetwork();
        var here = home is null ? "diesen Rechner" : Words.Of($"diesen Rechner ({home})");
        var nearby = home is null ? "" : Words.Of($"Im selben Netzwerk: {Addresses.ToShare(home, port)}");
        var byHand = Words.Of($"Richte im Router eine Portfreigabe ein: UDP-Port {port} an {here}.");
        var state = router?.State ?? RouterState.NotFound;
        var address = router?.Address;
        var isShared = state == RouterState.SharedAddress || (address is not null && Addresses.ReachOf(address) != Reach.Internet);
        if (isShared)
        {
            var other = Addresses.OnInternetV6();
            return (Lines("Dein Anschluss hat keine eigene Adresse im Internet. Von außen kommt hier niemand an. Lass deinen Mitspieler das Spiel eröffnen.",
                other is null ? "" : Words.Of($"Oder versucht es über IPv6, wenn dein Router {here} dafür freigibt: {Addresses.ToShare(other, port)}"),
                nearby), other is null ? null : Addresses.ToShare(other, port));
        }
        var shared = address is null ? null : Addresses.ToShare(address, state == RouterState.Open ? router!.PublicPort : port);
        var forPlayer = shared is null ? "Deine Adresse im Internet steht in der Übersicht deines Routers." : Words.Of($"Adresse für deinen Mitspieler: {shared}");
        return state switch
        {
            RouterState.Searching => (Lines("Frage den Router, ob er deinen Mitspieler durchlässt …", nearby), null),
            RouterState.Open => (Lines(forPlayer, "Dein Router lässt ihn durch.", nearby), shared),
            RouterState.Refused => (Lines(forPlayer, Words.Of($"Dein Router lässt ihn noch nicht durch. {byHand}"), nearby), shared),
            _ => (Lines(Words.Of($"Kein Router hat geantwortet. Über das Internet braucht dein Mitspieler eine Portfreigabe bei dir. {byHand}"), forPlayer, nearby), shared),
        };
    }

    private static string Lines(params string[] lines) => string.Join('\n', lines.Where(line => line.Length > 0).Select(Words.Of));

    private void Copy()
    {
        if (_toCopy is null) return;
        DisplayServer.ClipboardSet(_toCopy);
        _copied = _toCopy;
        _copy.Text = "Adresse kopiert";
    }
}
