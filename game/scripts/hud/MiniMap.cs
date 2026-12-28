using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Small map with the own men, the known enemies and what the camera shows.</summary>
public partial class MiniMap(IGameSession session, CameraRig camera) : Control
{
    private Texture2D _ground = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var map = session.Map;
        var image = Image.CreateEmpty(map.Width, map.Depth, false, Image.Format.Rgba8);
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                image.SetPixel(x, z, new Color(1, 1, 1, Brightness(map[x, z])));
        _ground = ImageTexture.CreateFromImage(image);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Night, 0.6f));
        DrawTextureRect(_ground, new Rect2(Vector2.Zero, Size), false);

        foreach (var suspicion in session.Current.Suspicions)
            DrawArc(Place(suspicion.Position), 4, 0, Mathf.Tau, 16, new Color(MenuStyle.Alarm, 0.8f), 1.2f, true);
        foreach (var man in session.Current.Soldiers.Where(man => man.Wound < Wound.Critical))
        {
            var place = Place(man.Position);
            if (man.Player == session.Player) DrawCircle(place, 1.8f, MenuStyle.Light);
            else DrawColoredPolygon([place + new Vector2(0, -4), place + new Vector2(4, 0), place + new Vector2(0, 4), place + new Vector2(-4, 0)], MenuStyle.Alarm);
        }

        var view = GetViewportRect().Size;
        Vector2[] corners = [Corner(0, 1), Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 1)];
        DrawPolyline(corners, new Color(MenuStyle.Light, 0.8f), 1.2f, true);

        Vector2 Corner(float x, float y)
        {
            // Close to the ground the upper corners show the sky: go down until there is land.
            for (; y < 1; y += 0.1f)
                if (camera.GroundAt(new Vector2(x, y) * view) is { } ground) return Place(ground.ToSim());
            return Place((camera.GroundAt(new Vector2(x, 1) * view) ?? Vector3.Zero).ToSim());
        }
    }

    private Vector2 Place(System.Numerics.Vector2 p) =>
        (new Vector2(p.X / session.Map.Width, p.Y / session.Map.Depth) * Size).Clamp(Vector2.Zero, Size);

    private static float Brightness(Terrain terrain) => terrain switch
    {
        Terrain.Building or Terrain.Floor or Terrain.Door or Terrain.Window or Terrain.Breach => 0.75f,
        Terrain.Road or Terrain.LowWall or Terrain.Sandbags or Terrain.Stump => 0.4f,
        Terrain.Hedge or Terrain.Tree or Terrain.Rubble or Terrain.FallenTree => 0.3f,
        Terrain.Water => 0.22f,
        Terrain.Shallows => 0.14f,
        Terrain.Field => 0.1f,
        _ => 0,
    };
}
