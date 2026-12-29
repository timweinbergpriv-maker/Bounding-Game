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

    private readonly Label _summary = MenuStyle.Text("", 18, MenuStyle.FaintInk);
    private readonly Control _frame = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    private string _wanted = "";
    private string _making = "";
    private Task<GameMap>? _task;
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
    public void Show(string code) => _wanted = code;

    public override void _Process(double delta)
    {
        // Making a map takes a moment, so it happens beside the menu, and only the latest wish counts.
        if (_task is { IsCompleted: true } done)
        {
            _task = null;
            if (_making == _wanted) Present(done.Result);
        }
        if (_task is not null || _making == _wanted) return;
        var code = _making = _wanted;
        _task = Task.Run(() => MatchSetup.CreateMap(code));
    }

    private void Present(GameMap map)
    {
        _land?.QueueFree();
        _marks?.QueueFree();
        _map = map;
        _land = new MapLand(map);
        _marks = new Marks(map);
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
        _frame.Position = new Vector2(Size.X - side, 0);
        _frame.Size = new Vector2(side, side);
        _summary.Position = _frame.Position + new Vector2(0, side + 12);
        _land!.Show(Transform2D.Identity.Scaled(Vector2.One * side / _map.Width));
        _marks!.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _marks.QueueRedraw();
    }

    /// <summary>What matters for the match, on top of the land.</summary>
    private partial class Marks(GameMap map) : Control
    {
        private const int TextSize = 18;

        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var scale = Size.X / map.Width;
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Ink, 0.6f), filled: false, width: 2);
            foreach (var place in map.CapturePoints.Select(point => new Vector2(point.X, point.Y) * scale))
            {
                DrawCircle(place, 9, MenuStyle.Paper);
                DrawArc(place, 9, 0, Mathf.Tau, 32, MenuStyle.Ink, 2.5f, true);
                DrawCircle(place, 3.5f, MenuStyle.Ink);
            }
            Name(Words.Of("Du"), 0);
            Name(Words.Of("Gegner"), 1);

            void Name(string text, int player)
            {
                var start = Armies.Start(map, player);
                var width = MenuStyle.Bold.GetStringSize(text, fontSize: TextSize).X;
                var place = new Vector2(start.X, start.Y) * scale;
                place.X = Mathf.Clamp(place.X - width / 2, 10, Size.X - width - 10);
                DrawRect(new Rect2(place + new Vector2(-7, -TextSize), new Vector2(width + 14, TextSize + 10)), new Color(MenuStyle.Paper, 0.92f));
                DrawString(MenuStyle.Bold, place, text, fontSize: TextSize, modulate: MenuStyle.Ink);
            }
        }
    }
}
