using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Shows in the moment of the click that an order was taken: a ring closes on the place it is for, and another opens
/// around every squad that got it. What the squad then does its plan shows, a little later. An order without a place
/// has its name written at the squads.
/// </summary>
public partial class OrderEchoes(IGameSession session, BattleViews views, ArmyView army, Planning planning) : CanvasLayer
{
    private const float Seconds = 0.8f;
    private const float SecondsWithText = 1.4f;
    private const float Largest = 30;
    private const float Smallest = 9;

    private readonly List<Echo> _echoes = [];
    private Sheet _sheet = null!;

    /// <param name="SquadId">The squad it goes with, or null for one that stays at its place.</param>
    private sealed record Echo(int? SquadId, SimVector Place, string Text)
    {
        public float Age { get; set; }
        public float Lasts => Text.Length > 0 ? SecondsWithText : Seconds;
    }

    public override void _Ready()
    {
        // Above both pictures of the battle, below the overlay.
        Layer = 0;
        _sheet = new Sheet(_echoes, session.Map, views, army) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        planning.Ordered += Show;
    }

    public override void _ExitTree() => planning.Ordered -= Show;

    public override void _Process(double delta)
    {
        if (_echoes.Count == 0) return;
        foreach (var echo in _echoes) echo.Age += BattleSpeed.Real(delta);
        _echoes.RemoveAll(echo => echo.Age >= echo.Lasts);
        _sheet.QueueRedraw();
    }

    private void Show(Command command)
    {
        var order = QueueCommand.Plain(command);
        SimVector[] places = order switch
        {
            MoveCommand move => [move.Order.Target],
            AttackCommand attack => [attack.Order.Target],
            BuildCommand build => [build.Position],
            FortifyCommand works => [(works.From + works.To) / 2],
            FireSupportCommand fire => [fire.Target],
            ActCommand act when act.Target != default => [act.Target],
            _ => [],
        };
        if (places.Length == 0 && order is not (StopCommand or ActCommand)) return;
        // Clicking again starts them anew instead of drawing them on top of each other.
        _echoes.RemoveAll(echo => echo.SquadId is { } squad ? order.SquadIds.Contains(squad) : places.Any(place => SimVector.Distance(place, echo.Place) < 3));
        _echoes.AddRange(places.Select(place => new Echo(null, place, "")));
        var name = places.Length == 0 ? Planning.NameOf(order) : "";
        _echoes.AddRange(order.SquadIds.Select(squad => new Echo(squad, default, name)));
        _sheet.QueueRedraw();
    }

    private sealed partial class Sheet(List<Echo> echoes, GameMap map, BattleViews views, ArmyView army) : Control
    {
        private const int TextSize = 13;

        public override void _Draw()
        {
            foreach (var echo in echoes)
            {
                var place = echo.SquadId is { } squad ? army.PlaceOf(squad) : echo.Place;
                var world = map.ToWorld(place) + Vector3.Up * 0.2f;
                if (views.IsBehind(world)) continue;
                var middle = views.ToScreen(world);
                var share = Mathf.Clamp(echo.Age / Seconds, 0, 1);
                var way = 1 - (1 - share) * (1 - share);
                var radius = echo.SquadId is null ? Mathf.Lerp(Largest, Smallest, way) : Mathf.Lerp(Smallest, Largest, way);
                var alpha = 1 - share * share;
                DrawArc(middle, radius, 0, Mathf.Tau, 40, new Color(MenuStyle.Night, 0.6f * alpha), 5, true);
                DrawArc(middle, radius, 0, Mathf.Tau, 40, new Color(MenuStyle.Light, alpha), 2.2f, true);
                if (echo.Text.Length == 0) continue;
                var text = Words.Of(echo.Text);
                var fade = Mathf.Clamp((echo.Lasts - echo.Age) / 0.4f, 0, 1);
                var corner = middle + new Vector2(-MenuStyle.Bold.GetStringSize(text, fontSize: TextSize).X / 2, Largest + TextSize);
                DrawStringOutline(MenuStyle.Bold, corner, text, fontSize: TextSize, size: 6, modulate: new Color(MenuStyle.Night, 0.8f * fade));
                DrawString(MenuStyle.Bold, corner, text, fontSize: TextSize, modulate: new Color(MenuStyle.Light, fade));
            }
        }
    }
}
