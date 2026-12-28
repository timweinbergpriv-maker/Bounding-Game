using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Shows what the squads are up to beyond the single man: the way round the enemy that a
/// leader has chosen, smoke, and what the men call out to each other.
/// </summary>
public partial class TacticsView(IGameSession session) : Node3D
{
    private const float CallSeconds = 2.4f;
    private const float DashSpacing = 2.5f;
    private const int PuffsPerCloud = 24;
    private const int MostCalls = 14;

    private static readonly Color SmokeColor = new("dedbd0");

    private readonly List<Shout> _calls = [];
    private readonly List<Label3D> _labels = [];
    private MultiMesh _puffs = null!;
    private MultiMesh _dashes = null!;

    private sealed record Shout(int SoldierId, string Text)
    {
        public float Age { get; set; }
    }

    /// <summary>What a squad does as a whole, in a word for its sign. Nothing while it simply follows its order.</summary>
    public static string? DrillName(Drill drill) => drill switch
    {
        Drill.Bounding => "Sprungweise",
        Drill.Support => "Feuerschutz",
        Drill.Flank => "Umgeht",
        Drill.Assault => "Sturm",
        Drill.BreakAway => "Löst sich",
        Drill.Regroup => "Sammelt",
        _ => null,
    };

    public override void _Ready()
    {
        _puffs = AddMany(new QuadMesh { Size = Vector2.One * 2, Material = WorldMaterials.Smoke() }, 1024, hasColours: true);
        _dashes = AddMany(new BoxMesh { Size = new Vector3(0.22f, 0.04f, 1.2f), Material = WorldSpace.OutlinedMarker(Colors.White) }, 512);
        for (var i = 0; i < MostCalls; i++)
        {
            var label = WorldSpace.Sign(17);
            label.Visible = false;
            _labels.Add(label);
            AddChild(label);
        }
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        ShowSmoke();
        ShowRoutes();
        ShowCalls((float)delta);
    }

    private void Collect(Snapshot snapshot)
    {
        foreach (var call in snapshot.Events.OfType<CallEvent>())
        {
            // A man says one thing at a time.
            _calls.RemoveAll(other => other.SoldierId == call.SoldierId);
            if (_calls.Count == MostCalls) _calls.RemoveAt(0);
            _calls.Add(new Shout(call.SoldierId, call.Text));
        }
    }

    /// <summary>Every cloud is a heap of soft puffs, wide at the ground and darker there.</summary>
    private void ShowSmoke()
    {
        var count = 0;
        foreach (var cloud in session.Current.Smoke)
        {
            var centre = new Vector3(cloud.Centre.X, cloud.Centre.Y, cloud.Centre.Z);
            for (var puff = 0; puff < PuffsPerCloud && count < _puffs.InstanceCount; puff++)
            {
                // The same cloud always gets the same shape: its place decides it.
                var share = (puff + 0.5f) / PuffsPerCloud;
                var turn = puff * 2.4f + centre.X * 0.7f + centre.Z * 1.3f;
                var height = Mathf.PosMod(puff * 0.618f, 1);
                var away = cloud.Radius * 0.72f * Mathf.Sqrt(share) * (1 - 0.45f * height);
                var size = cloud.Radius * (0.4f + 0.08f * Mathf.Sin(puff * 3.1f));
                var offset = new Vector3(Mathf.Cos(turn) * away, cloud.Radius * (0.6f * height - 0.1f), Mathf.Sin(turn) * away);
                _puffs.SetInstanceTransform(count, new Transform3D(Basis.FromScale(Vector3.One * size), centre + offset));
                _puffs.SetInstanceColor(count++, new Color(SmokeColor.Darkened(0.22f * (1 - height)), 0.62f * cloud.Strength));
            }
        }
        _puffs.VisibleInstanceCount = count;
    }

    /// <summary>The way a squad takes round the enemy, as a dashed line on the ground.</summary>
    private void ShowRoutes()
    {
        var count = 0;
        foreach (var squad in session.Current.Squads)
        {
            var left = DashSpacing / 2;
            for (var i = 1; i < squad.Route.Length; i++)
            {
                Vector3 from = session.Map.ToWorld(squad.Route[i - 1]), to = session.Map.ToWorld(squad.Route[i]);
                var length = from.DistanceTo(to);
                for (; left < length && count < _dashes.InstanceCount; left += DashSpacing)
                {
                    var place = from.Lerp(to, left / length);
                    place.Y = session.Map.HeightAt(place.ToSim()) + 0.15f;
                    _dashes.SetInstanceTransform(count++, new Transform3D(Basis.LookingAt(to - from, Vector3.Up), place));
                }
                left -= length;
            }
        }
        _dashes.VisibleInstanceCount = count;
    }

    private void ShowCalls(float seconds)
    {
        foreach (var call in _calls) call.Age += seconds;
        _calls.RemoveAll(call => call.Age > CallSeconds);
        for (var i = 0; i < _labels.Count; i++)
        {
            var label = _labels[i];
            label.Visible = false;
            if (i >= _calls.Count) continue;
            var call = _calls[i];
            var speaker = session.Current.Soldiers.FirstOrDefault(soldier => soldier.Id == call.SoldierId);
            if (speaker.Id != call.SoldierId) continue;

            var fade = Mathf.Clamp((CallSeconds - call.Age) / 0.6f, 0, 1);
            label.Visible = true;
            label.Text = $"„{call.Text}“";
            label.Position = session.Map.ToWorld(speaker.Position) + Vector3.Up * (speaker.Height + 0.9f + 0.4f * call.Age);
            label.Modulate = new Color(WorldSpace.Bright(MenuStyle.Light), fade);
            label.OutlineModulate = new Color(MenuStyle.Night, 0.85f * fade);
        }
    }

    private MultiMesh AddMany(Mesh mesh, int count, bool hasColours = false)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = hasColours,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-50, -50, -50), new Vector3(session.Map.Width + 100, 200, session.Map.Depth + 100)),
        });
        return many;
    }
}
