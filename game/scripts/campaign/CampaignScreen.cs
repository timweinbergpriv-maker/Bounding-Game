using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The missions of the campaign. Every one that has been reached can be played, also once more.</summary>
public partial class CampaignScreen(Action close) : MenuPage("Zwölf Kilometer", close)
{
    private const int RowHeight = 62;

    /// <summary>They follow in the story but cannot be played yet.</summary>
    private static readonly (string Title, string Summary)[] Coming =
    [
        ("Kaltenried", "Das Dorf räumen, solange die Straße noch frei ist. Kommt später."),
        ("Brückmühl", "Die Brücke halten, bis alle drüben sind. Kommt später."),
    ];

    protected override void Fill()
    {
        AddChild(new Label
        {
            Text = "Ein Reservistenzug, ein Tal, ein Jahr Krieg. Deine Leute haben Namen, und wer fällt, fehlt bis zum Ende.",
            Position = new Vector2(Left, 190),
            LabelSettings = new LabelSettings { Font = MenuStyle.Regular, FontSize = 18, FontColor = MenuStyle.FaintInk },
        });
        var rows = AddColumn(0, 1, top: 250);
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

        AddAction("Zurück", "Zurück zum Hauptmenü.", Close);
        AddAction("Zugliste", "Zeigt, wer zu deinem Zug gehört und wie es allen geht.", () => Open(back => new RosterScreen((CampaignFile.Current ?? Campaign.Begin()).Stations[^1], back)));
        if (CampaignFile.Current is null) return;
        ChoiceEntry restart = null!;
        var ask = new SecondClick(() => restart, () => "Wirklich? Der bisherige Stand geht verloren.");
        restart = AddAction("Von vorn beginnen", "Beginnt die Kampagne mit dem vollzähligen Zug neu.", () => ask.Press(() =>
        {
            CampaignFile.Restart();
            Close();
        }));
        ask.Watch();
    }

    private static ChoiceEntry AddRow(Container rows, int number, string title, string summary, string state, Action? pressed)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        var count = MenuStyle.Text(number.ToString(), 22, MenuStyle.FaintInk);
        count.CustomMinimumSize = new Vector2(44, 0);
        row.AddChild(count);
        var entry = new ChoiceEntry(title, 22, pressed ?? (() => { }), isAction: pressed is not null) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain(pressed is null ? "Diesen Einsatz kannst du noch nicht spielen." : "Öffnet die Lagebesprechung.");
        if (pressed is null) (entry.Disabled, entry.FocusMode, entry.MouseDefaultCursorShape) = (true, FocusModeEnum.None, CursorShape.Arrow);
        // As wide as the longest title, so that the second column lines up.
        var first = new HBoxContainer { CustomMinimumSize = new Vector2(260, 0) };
        first.AddChild(entry);
        row.AddChild(first);
        var text = MenuStyle.Text(summary, 18, MenuStyle.FaintInk);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(text);
        row.AddChild(MenuStyle.Text(state, 18, MenuStyle.Ink));
        rows.AddChild(row);
        rows.AddChild(Rule());
        return entry;
    }
}
