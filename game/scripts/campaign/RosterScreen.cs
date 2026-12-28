using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Everyone who has ever belonged to the platoon, squad by squad, and what has become of them.</summary>
/// <param name="deployed">How many squads go into the next mission, or 0 when that does not matter here.</param>
public partial class RosterScreen(Platoon platoon, Action close, int deployed = 0) : MenuPage("Zugliste", close)
{
    private const float SquadWidth = 372;

    protected override void Fill()
    {
        var fallen = platoon.Members.Count(member => member.Fate == Fate.Fallen);
        var missing = platoon.Members.Count(member => member.Fate == Fate.Missing);
        var wounded = platoon.Members.Count(member => member is { Fate: Fate.Serving, Away: > 0 });
        string[] sums = [$"{platoon.Strength} einsatzbereit", $"{wounded} verwundet", $"{fallen} gefallen", $"{missing} vermisst"];
        AddChild(new Label
        {
            Text = string.Join(", ", sums.Where(sum => !sum.StartsWith("0 ", StringComparison.Ordinal))),
            Position = new Vector2(Left, 190),
            LabelSettings = new LabelSettings { Font = MenuStyle.Regular, FontSize = 18, FontColor = MenuStyle.FaintInk },
        });

        var page = AddColumn(0, 1, top: 240);
        var squads = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        squads.AddThemeConstantOverride("h_separation", 48);
        squads.AddThemeConstantOverride("v_separation", 30);
        page.AddChild(squads);
        for (var i = 0; i < platoon.Squads.Count; i++) squads.AddChild(Describe(platoon.Squads[i], i));
        AddAction("Zurück", "Schließt die Zugliste.", Close).GrabFocus();
    }

    private Control Describe(SquadRoll squad, int number)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(SquadWidth, 0) };
        column.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        var name = MenuStyle.Text(CallSigns.Names[number], 22, MenuStyle.Ink);
        name.LabelSettings.Font = MenuStyle.Bold;
        head.AddChild(name);
        head.AddChild(MenuStyle.Text($"  {NameOf(squad.Type)}{(deployed > number ? ", kommt mit" : "")}", 17, MenuStyle.FaintInk));
        column.AddChild(head);
        column.AddChild(Rule());
        foreach (var member in squad.Members)
        {
            var row = new HBoxContainer();
            var isGone = member.Fate != Fate.Serving;
            var label = MenuStyle.Text(member.Name, 17, isGone ? MenuStyle.FaintInk : MenuStyle.Ink);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            row.AddChild(MenuStyle.Text(StateOf(member), 15, member.IsReady ? MenuStyle.FaintInk : MenuStyle.Missing));
            column.AddChild(row);
        }
        return column;
    }

    public static string NameOf(SquadType type) => type switch
    {
        SquadType.Rifle => "Schützen",
        SquadType.MachineGun => "Maschinengewehr",
        SquadType.Engineer => "Pioniere",
        SquadType.AntiTank => "Panzerabwehr",
        SquadType.Drone => "Drohnen",
        SquadType.Jammer => "Störtrupp",
        SquadType.Mortar => "Mörser",
        SquadType.Marksman => "Scharfschützen",
        SquadType.Carrier => "Transportpanzer",
        SquadType.Tank => "Kampfpanzer",
        _ => "Sanitäter",
    };

    public static string StateOf(Fighter member) => member switch
    {
        { Fate: Fate.Fallen } => $"gefallen, {member.LastPlace}",
        { Fate: Fate.Missing } => $"vermisst, {member.LastPlace}",
        { Away: 1 } => "verwundet, fehlt einen Einsatz",
        { Away: > 1 } => $"verwundet, fehlt {member.Away} Einsätze",
        _ => member.Experience switch
        {
            Experience.New => "neu",
            Experience.Settled => "eingelebt",
            Experience.Seasoned => "erfahren",
            _ => "sehr erfahren",
        },
    };
}
