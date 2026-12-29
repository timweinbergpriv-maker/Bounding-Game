using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A whole map as a drawing, with both armies and the points to take, and a line that sums it up.</summary>
public partial class MapSheet : Control
{
    private const float LineHeight = 40;

    private readonly Label _summary = MenuStyle.Text("", 16, MenuStyle.FaintLight);
    private readonly Control _frame = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    private (string Code, bool IsDefence, bool IsShared) _wanted = ("", false, false);
    private (string Code, bool IsDefence, bool IsShared) _making = ("", false, false);
    private Task<(GameMap Map, Vector2? Position, bool IsShared)>? _task;
    private GameMap? _map;
    private MapLand? _land;
    private Marks? _marks;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_frame);
        AddChild(_summary);
        Resized += Place;
    }

    /// <summary>Draws the map with this code as soon as it is made.</summary>
    /// <param name="isDefence">Shows the position to hold instead of where the armies start.</param>
    /// <param name="isShared">Two people lead the own side, so the drawing speaks to both.</param>
    public void Show(string code, bool isDefence = false, bool isShared = false) => _wanted = (code, isDefence, isShared);

    public override void _Process(double delta)
    {
        // Making a map takes a moment, so it happens beside the menu, and only the latest wish counts.
        if (_task is { IsCompleted: true } done)
        {
            _task = null;
            if (_making == _wanted) Present(done.Result);
        }
        if (_task is not null || _making == _wanted) return;
        var (code, isDefence, isShared) = _making = _wanted;
        _task = Task.Run(() => (MatchSetup.CreateMap(code), isDefence ? PositionOn(code) : (Vector2?)null, isShared));
    }

    /// <summary>Where the base of the defender will stand.</summary>
    private static Vector2 PositionOn(string code)
    {
        // The base changes the ground it stands on, so this takes a map of its own.
        var match = new MatchSetup(code, 1, GameMode.Defence).CreateSimulation();
        var place = OperationText.Middle(match.TakeSnapshot(0).Operation!.Structures.First(structure => structure.Kind == StructureKind.Base));
        return new Vector2(place.X, place.Y);
    }

    private void Present((GameMap Map, Vector2? Position, bool IsShared) made)
    {
        var map = made.Map;
        _land?.QueueFree();
        _marks?.QueueFree();
        _map = map;
        _land = new MapLand(map) { Ink = MenuStyle.Light };
        _marks = new Marks(map, made.Position, made.IsShared);
        _frame.AddChild(_land);
        _frame.AddChild(_marks);
        _summary.Text = string.Join(", ", Facts(map));
        Place();
    }

    private static IEnumerable<string> Facts(GameMap map)
    {
        yield return $"{map.Width} × {map.Depth} m";
        yield return Words.Of($"{map.Buildings.Count} Häuser");
        if (map.Bridges.Count > 0) yield return map.Bridges.Count == 1 ? "1 Brücke" : Words.Of($"{map.Bridges.Count} Brücken");
        yield return Words.Of($"{map.CapturePoints.Count} Punkte zum Einnehmen");
    }

    private void Place()
    {
        if (_map is null) return;
        var side = Mathf.Min(Size.X, Size.Y - LineHeight);
        if (side <= 0) return;
        _frame.Position = Vector2.Zero;
        _frame.Size = new Vector2(side, side);
        _summary.Position = _frame.Position + new Vector2(0, side + 12);
        _land!.Show(Transform2D.Identity.Scaled(Vector2.One * side / _map.Width));
        _marks!.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _marks.QueueRedraw();
    }

    /// <summary>What matters for the match, on top of the land.</summary>
    private partial class Marks(GameMap map, Vector2? position, bool isShared) : Control
    {
        private const int TextSize = 18;

        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var scale = Size.X / map.Width;
            DrawRect(new Rect2(Vector2.Zero, Size), MenuStyle.Line, filled: false, width: 2);
            foreach (var place in map.CapturePoints.Select(point => new Vector2(point.X, point.Y) * scale))
            {
                DrawCircle(place, 9, MenuStyle.Night);
                DrawArc(place, 9, 0, Mathf.Tau, 32, MenuStyle.Amber, 2.5f, true);
                DrawCircle(place, 3.5f, MenuStyle.Amber);
            }
            if (position is { } held)
            {
                DrawArc(held * scale, 16, 0, Mathf.Tau, 40, MenuStyle.Light, 3, true);
                Name(isShared ? Words.Of("Eure Stellung") : Words.Of("Deine Stellung"), held + new Vector2(0, -32 / scale));
                return;
            }
            Name(isShared ? Words.Of("Ihr") : Words.Of("Du"), At(0));
            Name(Words.Of("Gegner"), At(1));

            Vector2 At(int player) => Armies.Start(map, player) is var start ? new Vector2(start.X, start.Y) : default;

            void Name(string text, Vector2 start)
            {
                var width = MenuStyle.Bold.GetStringSize(text, fontSize: TextSize).X;
                var place = start * scale;
                place.X = Mathf.Clamp(place.X - width / 2, 10, Size.X - width - 10);
                DrawRect(new Rect2(place + new Vector2(-7, -TextSize), new Vector2(width + 14, TextSize + 10)), new Color(MenuStyle.Night, 0.92f));
                DrawString(MenuStyle.Bold, place, text, fontSize: TextSize, modulate: MenuStyle.Light);
            }
        }
    }
}
