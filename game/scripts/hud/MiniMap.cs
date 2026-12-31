using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Small map with the signs of the squads, the known enemies and what the large picture shows.</summary>
public partial class MiniMap(IGameSession session, ArmyView army, Situation situation, BattleViews views) : Control
{
    /// <summary>How wide and high it is on the screen.</summary>
    public const int Side = 190;

    private const float SignHeight = 8;

    /// <summary>Places that the players of the own side point out to each other, in a network match.</summary>
    public TeamPointers? Pointers { get; init; }

    private Image _picture = null!;
    private ImageTexture _ground = null!;
    private WreckState[] _wrecks = [];
    private SignPictures _pictures = null!;
    private readonly Node2D _frame = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        var map = session.Map;
        _picture = Image.CreateEmpty(map.Width, map.Depth, false, Image.Format.Rgba8);
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                _picture.SetPixel(x, z, new Color(1, 1, 1, Brightness(map[x, z])));
        _ground = ImageTexture.CreateFromImage(_picture);
        var signs = new Node2D();
        AddChild(signs);
        _pictures = new SignPictures(signs);
        AddChild(_frame);
        _frame.Draw += DrawFrame;
    }

    private const double SecondsBetweenPictures = 0.04;
    private double _untilRedraw;

    public override void _Process(double delta)
    {
        // It is so small that nobody sees more pictures than these, and with many squads it takes its time.
        _untilRedraw -= delta;
        if (_untilRedraw <= 0)
        {
            _untilRedraw = SecondsBetweenPictures;
            QueueRedraw();
        }
        if (session.Current.Wrecks.AsSpan().SequenceEqual(_wrecks)) return;
        _wrecks = session.Current.Wrecks;
        foreach (var wreck in _wrecks)
        {
            if (wreck.Kind == WreckKind.Cell)
            {
                // A hole in a wall does not change the picture of a house.
                if (session.Map.Buildings.Any(house => house.Contains(wreck.X, wreck.Z))) continue;
                Paint(wreck.X, wreck.Z, 1, 1);
            }
            else if (wreck.Kind == WreckKind.Bridge)
            {
                foreach (var bridge in session.Map.Bridges.Where(bridge => bridge.X == wreck.X && bridge.Z == wreck.Z)) PaintSpan(bridge, wreck.Damage >= 1);
            }
            else if (wreck.Damage >= 1 && session.Map.Buildings.Find(house => (house.X, house.Z) == (wreck.X, wreck.Z)) is { } ruin)
            {
                Paint(ruin.X, ruin.Z, ruin.Width, ruin.Depth);
            }
        }
        _ground.Update(_picture);

        void PaintSpan(Bridge bridge, bool isDown)
        {
            for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
                for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
                    if (GameMap.IsSpan(bridge, x, z)) _picture.SetPixel(x, z, new Color(1, 1, 1, Brightness(GameMap.SpanAt(bridge, x, z, isDown))));
        }

        void Paint(int x, int z, int width, int depth) =>
            _picture.FillRect(new Rect2I(x, z, width, depth), new Color(1, 1, 1, Brightness(Terrain.Rubble)));
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Night, 0.8f));
        DrawTextureRect(_ground, new Rect2(Vector2.Zero, Size), false);
        DrawRect(new Rect2(Vector2.Zero, Size).Grow(-0.5f), MenuStyle.Line, false, 1);

        // Not from the land itself: that would give away what the enemy has built unseen.
        var cell = Vector2.One * Mathf.Max(1.5f, Size.X / session.Map.Width);
        foreach (var work in session.Current.Works)
            DrawRect(new Rect2(Place(new(work.X + 0.5f, work.Z + 0.5f)) - cell / 2, cell), new Color(1, 1, 1, work.Progress < 1 ? 0.3f : 0.6f));

        foreach (var work in session.Current.Planned)
            DrawRect(new Rect2(Place(new(work.X + 0.5f, work.Z + 0.5f)) - cell / 2, cell), new Color(1, 1, 1, 0.18f));

        if (session.Current.Operation is { } operation)
        {
            foreach (var structure in operation.Structures)
                DrawRect(new Rect2(Place(OperationText.Middle(structure)) - Vector2.One * 2.5f, Vector2.One * 5),
                    structure.Player == session.Player ? MenuStyle.Light : TacticalSign.Enemy);
            foreach (var truck in operation.Trucks.Where(truck => !truck.IsWreck))
                OperationMarks.DrawLorry(this, Place(truck.Position), truck.Facing, 7,
                    truck.Player == session.Player ? truck.IsHeld ? MenuStyle.Alarm : MenuStyle.Light : TacticalSign.Enemy, new Color(MenuStyle.Night, 0.7f));
            foreach (var site in operation.Sites)
            {
                var foot = Place(site.Position);
                var cloth = site.Owner < 0 ? new Color(MenuStyle.FaintLight, 0.75f) : site.Owner == session.Player ? MenuStyle.Light : TacticalSign.Enemy;
                DrawLine(foot, foot + Vector2.Up * 9, cloth, 1, true);
                DrawColoredPolygon([foot + Vector2.Up * 9, foot + new Vector2(6, -6.5f), foot + Vector2.Up * 4], cloth);
            }
        }

        DroneView.DrawOn(this, session, army, Place, Size.X / session.Map.Width, 4);

        _pictures.Begin();
        var signs = situation.Signs();
        foreach (var sign in signs.Where(sign => sign.Uncertainty > 0))
            DrawArc(Place(sign.Place.ToSim()), Mathf.Max(3, sign.Uncertainty / session.Map.Width * Size.X), 0, Mathf.Tau, 20, new Color(TacticalSign.Enemy, 0.7f), 1, true);
        // Selected squads come last, so that they lie on top.
        foreach (var sign in signs.OrderBy(sign => sign.SquadId is { } squad && army.Selected.Contains(squad)))
        {
            var isSelected = sign.SquadId is { } id && army.Selected.Contains(id);
            _pictures.Show(new SignLook(sign.Sign with { Size = SignSize.None, Strength = null }, SignHeight, 1, isSelected ? MenuStyle.Light : null), Place(sign.Place.ToSim()));
        }

        _pictures.End();
        _frame.QueueRedraw();
    }

    /// <summary>What lies on top of the signs.</summary>
    private void DrawFrame()
    {
        Pointers?.DrawOn(_frame, Place);

        Vector2[] shown = [.. views.MapCorners().Select(corner => Place(new(corner.X, corner.Y)))];
        if (shown.Length > 0)
        {
            _frame.DrawPolyline([.. shown, shown[0]], new Color(MenuStyle.Light, 0.8f), 1.2f, true);
            return;
        }
        var view = GetViewportRect().Size;
        Vector2[] corners = [Corner(0, 1), Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 1)];
        _frame.DrawPolyline(corners, new Color(MenuStyle.Light, 0.8f), 1.2f, true);

        Vector2 Corner(float x, float y)
        {
            // Close to the ground the upper corners show the sky: go down until there is land.
            for (; y < 1; y += 0.1f)
                if (views.GroundAt(new Vector2(x, y) * view) is { } ground) return Place(ground.ToSim());
            return Place((views.GroundAt(new Vector2(x, 1) * view) ?? Vector3.Zero).ToSim());
        }
    }

    private Vector2 Place(System.Numerics.Vector2 p) =>
        (new Vector2(p.X / session.Map.Width, p.Y / session.Map.Depth) * Size).Clamp(Vector2.Zero, Size);

    private static float Brightness(Terrain terrain) => terrain switch
    {
        Terrain.Building or Terrain.Floor or Terrain.Door or Terrain.Window or Terrain.Breach or Terrain.Stairs => 0.75f,
        Terrain.Road or Terrain.LowWall or Terrain.Stump => 0.4f,
        Terrain.Hedge or Terrain.Tree or Terrain.Rubble or Terrain.FallenTree => 0.3f,
        Terrain.Water => 0.22f,
        Terrain.Shallows => 0.14f,
        Terrain.Field => 0.1f,
        _ => 0,
    };
}
