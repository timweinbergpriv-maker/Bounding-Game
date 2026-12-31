using System;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Tells before the click what a right click would do: a few words beside the mouse and a frame
/// around the thing that is meant. Over bare ground it shows nothing.
/// </summary>
public partial class TargetHint(IGameSession session, BattleViews views) : CanvasLayer
{
    private const int FontSize = 16;
    private const float RingMetres = 1.6f;
    private const float LeastRing = 13;

    private Sheet _sheet = null!;

    /// <summary>What is under the mouse, as long as an order to it would mean something special.</summary>
    public OrderTarget? Target { get; set; }

    /// <summary>What would be done for the wounded man under the mouse.</summary>
    public Help Help { get; set; }

    public static string NameOf(in OrderTarget target, int player, Help help = Help.Rescue) => target.Kind switch
    {
        TargetKind.Enemy => "Angreifen",
        TargetKind.Wounded => help switch
        {
            Help.Treat => "Verwundeten behandeln",
            Help.Bring => "Zum Sanitätszelt bringen",
            _ => "Verwundeten bergen",
        },
        TargetKind.Construction => "Weiterbauen",
        TargetKind.Base => target.Owner == player ? "Stützpunkt halten" : "Stützpunkt einnehmen",
        TargetKind.Site => target.Owner == player ? "Halten" : "Einnehmen",
        TargetKind.House => "Haus besetzen",
        TargetKind.Works => "Stellung beziehen",
        TargetKind.Obstacle => "Hindernis räumen",
        TargetKind.WorkSite => "Mitbauen",
        TargetKind.Vehicle => "Aufsitzen",
        TargetKind.Mission => "Auftrag übernehmen",
        TargetKind.Bridge => "Brücke reparieren",
        _ => "In Deckung gehen",
    };

    public override void _Ready()
    {
        // Above both pictures of the battle, below the overlay.
        Layer = 0;
        _sheet = new Sheet(this) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => _sheet.QueueRedraw();

    private sealed partial class Sheet(TargetHint hint) : Control
    {
        private bool IsMap => hint.OnMap;

        public override void _Draw()
        {
            if (hint.Target is not { } target) return;
            var isEnemy = target.Kind == TargetKind.Enemy;
            var color = IsMap ? isEnemy ? SideColors.EnemyInk : MenuStyle.Ink : isEnemy ? SideColors.Enemy : MenuStyle.Light;
            var edge = IsMap ? new Color(MenuStyle.Paper, 0.85f) : new Color(MenuStyle.Night, 0.7f);
            if (hint.FrameOf(target) is { } corners) Line([.. corners, corners[0]], color, edge);
            else if (hint.Project(target.Place) is { } middle)
            {
                var side = hint.Project(target.Place + new SimVector(RingMetres, 0)) ?? middle;
                var radius = Mathf.Max(LeastRing, middle.DistanceTo(side));
                Line([.. Enumerable.Range(0, 41).Select(i => middle + Vector2.FromAngle(Mathf.Tau * i / 40) * radius)], color, edge);
            }

            var name = Words.Of(NameOf(target, hint.Player, hint.Help));
            var text = Planning.IsQueueing ? Words.Of($"Danach: {name}") : name;
            var size = MenuStyle.Bold.GetStringSize(text, fontSize: FontSize);
            var window = GetViewportRect().Size;
            // Beside the pointer, on the other side of it at the right edge of the window.
            var mouse = GetViewport().GetMousePosition();
            var place = new Vector2(mouse.X + 20 + size.X > window.X - 8 ? mouse.X - 14 - size.X : mouse.X + 20, Mathf.Min(mouse.Y + 30, window.Y - 10));
            DrawStringOutline(MenuStyle.Bold, place, text, fontSize: FontSize, size: 7, modulate: edge);
            DrawString(MenuStyle.Bold, place, text, fontSize: FontSize, modulate: color);
        }

        private void Line(Vector2[] points, Color color, Color edge)
        {
            DrawPolyline(points, edge, 4.5f, true);
            DrawPolyline(points, color, 2, true);
        }
    }

    private int Player => session.Player;
    private bool OnMap => views.Share >= 0.5f;

    private Vector2? Project(SimVector place)
    {
        var point = session.Map.ToWorld(place) + Vector3.Up * 0.15f;
        return views.IsBehind(point) ? null : views.ToScreen(point);
    }

    /// <summary>The outline of a building on the ground, or null for everything else.</summary>
    private Vector2[]? FrameOf(in OrderTarget target)
    {
        (int X, int Z, int Width, int Depth) area;
        if (target.Kind == TargetKind.House && session.Map.HouseAt(target.Place) is { } house)
            area = (house.X, house.Z, house.Width, house.Depth);
        else if (target.Kind is TargetKind.Base or TargetKind.Construction)
        {
            var place = target.Place;
            var structure = Array.Find(session.Current.Operation?.Structures ?? [], structure => OperationText.Middle(structure) == place);
            if (structure.Width == 0) return null;
            area = (structure.X, structure.Z, structure.Width, structure.Depth);
        }
        else return null;
        const float beside = 0.4f;
        var corners = new[]
        {
            Project(new(area.X - beside, area.Z - beside)), Project(new(area.X + area.Width + beside, area.Z - beside)),
            Project(new(area.X + area.Width + beside, area.Z + area.Depth + beside)), Project(new(area.X - beside, area.Z + area.Depth + beside)),
        };
        return corners.All(corner => corner is not null) ? [.. corners.Select(corner => corner!.Value)] : null;
    }
}
