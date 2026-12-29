using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The missions of the campaign. Every one that has been reached can be played, also once more.</summary>
/// <param name="reopen">Shows the page anew, after the campaign has begun again.</param>
public partial class CampaignScreen(Action close, Action reopen) : MenuPage("Zwölf Kilometer", close)
{
    /// <summary>They follow in the story but cannot be played yet.</summary>
    private static readonly (string Title, string Summary)[] Coming =
    [
        ("Kaltenried", "Das Dorf räumen, solange die Straße noch frei ist. Kommt später."),
        ("Brückmühl", "Die Brücke halten, bis alle drüben sind. Kommt später."),
    ];

    protected override void Fill()
    {
        var name = MenuStyle.Text("Zwölf Kilometer", 32, MenuStyle.Light);
        name.LabelSettings.Font = MenuStyle.Bold;
        AddChild(name);
        name.Position = new Vector2(Left, TopBar.Height + 24);
        AddIntro("Ein Reservistenzug, ein Tal, ein Jahr Krieg. Deine Leute haben Namen, und wer fällt, fehlt bis zum Ende.", below: 44);
        var rows = AddColumn(0, 1, Top + 88, separation: 4);
        var next = CampaignFile.Current?.Next ?? 0;
        for (var i = 0; i < Campaign.Missions.Count; i++)
        {
            var (number, mission) = (i, Campaign.Missions[i]);
            var isReached = i <= next;
            var entry = AddRow(rows, i + 1, mission.Title, mission.Summary, i < next ? "Gespielt" : "",
                isReached ? () => Open(back => new BriefingScreen(mission, CampaignFile.Before(number), back)) : null);
            if (i == Math.Min(next, Campaign.Missions.Count - 1)) entry.GrabFocus();
        }
        for (var i = 0; i < Coming.Length; i++) AddRow(rows, Campaign.Missions.Count + i + 1, Coming[i].Title, Coming[i].Summary, "", null);

        AddAction("Zugliste", "Zeigt, wer zu deinem Zug gehört und wie es allen geht.", () => Open(back => new RosterScreen((CampaignFile.Current ?? Campaign.Begin()).Stations[^1], back)));
        if (CampaignFile.Current is null) return;
        MenuEntry restart = null!;
        var ask = new SecondClick(() => restart, () => "Wirklich? Der bisherige Stand geht verloren.");
        restart = AddAction("Von vorn beginnen", "Beginnt die Kampagne mit dem vollzähligen Zug neu.", () => ask.Press(() =>
        {
            CampaignFile.Restart();
            reopen();
        }));
        ask.Watch();
    }

    private static RowEntry AddRow(Container rows, int number, string title, string summary, string state, Action? pressed)
    {
        var row = new RowEntry(Words.Of($"{number}. {title}"), pressed, titleWidth: 270, height: 62).With(summary).With(state, color: MenuStyle.Amber, width: 70)
            .Explain(pressed is null ? "Diesen Einsatz kannst du noch nicht spielen." : "Öffnet die Lagebesprechung.");
        rows.AddChild(row);
        return row;
    }
}
