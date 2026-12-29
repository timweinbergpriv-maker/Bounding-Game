using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The briefing before a mission: what is said, beside the map on which it is drawn.</summary>
public partial class BriefingScreen(Scenario mission, Platoon platoon, Action close) : MenuPage(mission.Title, close)
{
    private const float TextShare = 0.46f;

    protected override void Fill()
    {
        var briefing = mission.Mission!;
        var text = AddColumn(0, TextShare, separation: 18);
        text.AddChild(Paragraph(briefing.Date, 18, MenuStyle.FaintInk));
        text.AddChild(Paragraph(briefing.BriefedBy, 18, MenuStyle.Ink, isBold: true));
        foreach (var paragraph in briefing.Briefing) text.AddChild(Paragraph(paragraph, 21, MenuStyle.Ink));

        AddChild(new Conversation(briefing.Briefing.Select(paragraph => (briefing.BriefedBy, paragraph))));

        var map = new BriefingMap(mission.CreateMap(), briefing.Notes);
        AddChild(map);
        map.SetAnchorsPreset(LayoutPreset.FullRect);
        map.AnchorLeft = TextShare;
        map.OffsetLeft = 60;
        map.OffsetTop = 96;
        map.OffsetRight = -Right;
        map.OffsetBottom = -Bottom + 20;

        AddMain("Einsatz beginnen", "Bringt dich und deinen Zug auf die Karte.", Start);
        AddAction("Zugliste", "Zeigt, wer mitkommt und wie es allen geht.", () => Open(back => new RosterScreen(platoon, back, briefing.Squads)));
        AddAction("Zurück", "Zurück zur Übersicht der Einsätze.", Close);
    }

    private void Start()
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Scenario = mission, Platoon = platoon, Loaded = null };
        GetTree().ChangeSceneToFile(Main.Scene);
    }
}
