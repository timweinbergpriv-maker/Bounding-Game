using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What comes after a mission: how it has ended, what is said, and who is missing from now on.</summary>
public partial class EndingScreen(Scenario mission, Platoon before, MissionEnding ending, Action close) : MenuPage(mission.Title, close)
{
    private const float TextShare = 0.56f;

    protected override void Fill()
    {
        var text = AddColumn(0, TextShare, separation: 14);
        text.AddChild(Paragraph(ending.Text, 21, MenuStyle.Light));
        text.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });
        text.AddChild(Paragraph(ending.Title, 18, MenuStyle.FaintLight));
        foreach (var line in ending.Scene)
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var speaker = MenuStyle.Text(line.Speaker, 19, MenuStyle.Light);
            speaker.LabelSettings.Font = MenuStyle.Bold;
            speaker.CustomMinimumSize = new Vector2(110, 0);
            speaker.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(speaker);
            row.AddChild(Paragraph(line.Text, 19, MenuStyle.Light));
            text.AddChild(row);
        }

        AddChild(new Conversation(ending.Scene.Select(line => (line.Speaker, line.Text))));

        var platoon = ending.Platoon!;
        var known = before.Members.ToDictionary(member => member.Name);
        var changed = platoon.Members.Where(member => known.TryGetValue(member.Name, out var old) && (old.Fate, old.Away) != (member.Fate, member.Away) && !member.IsReady).ToList();
        var list = AddColumn(TextShare, 1, separation: 3);
        foreach (var (title, isMeant) in new (string, Func<Fighter, bool>)[]
        {
            ("Gefallen", member => member.Fate == Fate.Fallen),
            ("Vermisst", member => member.Fate == Fate.Missing),
            ("Verwundet", member => member.Fate == Fate.Serving),
            ("Neu im Zug", member => !known.ContainsKey(member.Name)),
        })
        {
            var members = (title == "Neu im Zug" ? platoon.Members : changed).Where(isMeant).ToList();
            if (members.Count == 0) continue;
            list.AddChild(Paragraph(title, 18, MenuStyle.Light, isBold: true));
            list.AddChild(Rule());
            foreach (var member in members)
                list.AddChild(Paragraph(title == "Verwundet" && !platoon.IsHome ? Words.Of($"{member.Name}, {(member.Away == 1 ? "fehlt einen Einsatz" : Words.Of($"fehlt {member.Away} Einsätze"))}") : member.Name, 17, MenuStyle.Light));
            list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });
        }

        if (platoon.IsHome) AddMain("Weiter", "Zeigt das Tal nach dem Krieg.", () => Open(_ => new ValleyScreen(platoon, Close)));
        else AddMain("Weiter", "Zur Übersicht der Einsätze.", Close);
        AddAction("Zugliste", "Zeigt den ganzen Zug, wie er jetzt ist.", () => Open(back => new RosterScreen(platoon, back)));
    }
}
