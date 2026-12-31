using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The end of the campaign: the valley with the places where people of the platoon stayed, and what came afterwards.</summary>
public partial class ValleyScreen(Platoon platoon, Action close) : MenuPage("Das Tal danach", close)
{
    private const float TextShare = 0.4f;

    protected override void Fill()
    {
        var text = AddColumn(0, TextShare, separation: 10);
        foreach (var line in Valley.Afterwards(platoon)) text.AddChild(Paragraph(line, 19, MenuStyle.Light));
        text.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        var losses = Valley.LossesOf(platoon).Where(place => place.Lost.Count > 0).ToList();
        if (losses.Count == 0) text.AddChild(Paragraph("Aus dem Zug ist niemand gefallen und niemand vermisst.", 19, MenuStyle.Light));
        // In the order of the year, as they stand on the roll of the dead.
        foreach (var day in losses.SelectMany(place => place.Lost).GroupBy(member => member.LastPlace!).OrderBy(day => Valley.OrderOf(day.Key)))
        {
            text.AddChild(Paragraph(day.Key, 17, MenuStyle.Light, isBold: true));
            text.AddChild(Rule());
            foreach (var member in day) text.AddChild(Paragraph(member.Fate == Fate.Missing ? Words.Of($"{member.Name}, vermisst") : member.Name, 17, MenuStyle.Light));
            text.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        }

        var map = new ValleyMap(platoon);
        AddChild(map);
        map.SetAnchorsPreset(LayoutPreset.FullRect);
        map.AnchorLeft = TextShare;
        map.OffsetLeft = 40;
        map.OffsetTop = Top;
        map.OffsetRight = -Right;
        map.OffsetBottom = -Bottom;

        AddMain("Weiter", "Zur Übersicht der Einsätze.", Close);
        AddAction("Zugliste", "Zeigt den ganzen Zug, wie er am Ende ist.", () => Open(back => new RosterScreen(platoon, back)));
    }
}
