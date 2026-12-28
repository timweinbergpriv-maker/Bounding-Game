using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>Says what the connection is doing: a large line while the match cannot go on, a small one while it does.</summary>
public partial class NetStatus : CanvasLayer
{
    private readonly Label _notice = MenuStyle.BattleText("", 34, MenuStyle.Light, bold: true);
    private readonly Label _line = MenuStyle.BattleText("", 15, MenuStyle.FaintLight);

    public override void _Ready()
    {
        Layer = 5;
        ProcessMode = ProcessModeEnum.Always;
        _notice.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(_notice);
        _notice.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _notice.GrowHorizontal = Control.GrowDirection.Both;
        _notice.GrowVertical = Control.GrowDirection.Both;
        AddChild(_line);
        _line.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, margin: 24);
        _line.GrowHorizontal = Control.GrowDirection.Begin;
        _line.OffsetTop += 26;
    }

    /// <summary>The large line in the middle. An empty text takes it away.</summary>
    public void Say(string text) => _notice.Text = text;

    public void Report(string role, int roundTripMs, Traffic received, Traffic sent) => _line.Text =
        $"{role}   {(roundTripMs < 0 ? "–" : roundTripMs)} ms   ↓ {received.BytesPerSecond / 1000:0.0}  ↑ {sent.BytesPerSecond / 1000:0.0} kB/s";

    public static string Explain(ClientProblem problem) => problem switch
    {
        ClientProblem.Unreachable => "Unter dieser Adresse antwortet kein Host.",
        ClientProblem.OtherVersion => "Der Host hat eine andere Version des Spiels.",
        ClientProblem.Full => "Das Gefecht ist schon voll besetzt.",
        _ => "Die Verbindung zum Host ist abgebrochen.",
    };
}
