using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Shows the own men, the enemies in view and the places where enemies are suspected, smoothly
/// between two simulation ticks.
/// </summary>
public partial class ArmyView(IGameSession session) : Node3D
{
    /// <summary>So much of a man in a hole stays above the ground, in metres, or he could not be found.</summary>
    private const float LeastToSee = 0.35f;
    private const float DeepAsATrench = 1;
    private const float CrouchedHeight = 1.1f;

    private readonly IReadOnlyDictionary<int, string> _callSigns = CallSigns.Of(session.Current, session.Player);
    private static readonly Color OwnColor = Colors.White;
    private static readonly Color EnemyColor = new("b5483c");

    private readonly Dictionary<int, SoldierView> _soldiers = [];
    private readonly Dictionary<int, Label3D> _signs = [];
    private readonly List<(Label3D Mark, MeshInstance3D Area)> _suspicions = [];
    private readonly HashSet<int> _selected = [];
    private readonly Material _ownRing = WorldSpace.Marker(WorldSpace.Bright(new Color(OwnColor, 0.6f)));
    private readonly Material _selectedRing = WorldSpace.OutlinedMarker(OwnColor);
    private readonly Material _enemyRing = WorldSpace.Marker(new Color(EnemyColor, 0.85f));
    private readonly Material _suspectedArea = WorldSpace.Marker(new Color(EnemyColor, 0.13f));
    private readonly Material[] _uniforms = [WorldMaterials.Uniform(new Color("54553f")), WorldMaterials.Uniform(new Color("5f5142"))];
    private readonly MultiMesh _destinations = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        Mesh = new CylinderMesh
        {
            TopRadius = 0.22f,
            BottomRadius = 0.22f,
            Height = 0.05f,
            Material = WorldSpace.OutlinedMarker(OwnColor),
        },
        InstanceCount = 256,
        VisibleInstanceCount = 0,
    };

    public IReadOnlyCollection<int> Selected => _selected;

    public static string TypeName(SquadType type) => type switch
    {
        SquadType.Rifle => "Schützen",
        SquadType.MachineGun => "MG-Trupp",
        SquadType.Engineer => "Pioniere",
        SquadType.Medic => "Sanitäter",
        _ => type.ToString(),
    };

    public override void _Ready()
    {
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _destinations,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(Vector3.Zero, new Vector3(session.Map.Width, 20, session.Map.Depth)),
        });
        session.Ticked += NoticeShots;
    }

    public override void _ExitTree() => session.Ticked -= NoticeShots;

    public override void _Process(double delta)
    {
        var before = session.Previous.Soldiers.ToDictionary(soldier => soldier.Id);
        var squads = session.Current.Squads.ToDictionary(squad => squad.Id);
        var destinations = 0;
        foreach (var view in _soldiers.Values) view.Visible = false;
        foreach (var now in session.Current.Soldiers)
        {
            // An enemy who comes into view has no earlier place to blend from.
            var last = before.GetValueOrDefault(now.Id, now);
            var position = SimVector.Lerp(last.Position, now.Position, session.Blend);
            var facing = Mathf.LerpAngle(last.Facing, now.Facing, session.Blend);
            var view = ViewOf(now, squads[now.SquadId].Type);
            view.Visible = true;
            var place = session.Map.ToWorld(position);
            var isOnWall = now.Activity == Activity.Climbing && session.Map.TerrainAt(position) == Terrain.LowWall;
            // A trench is too narrow to lie in: whoever keeps his head down there is shown crouching.
            var shown = now.Lift <= -DeepAsATrench && now is { Stance: Stance.Prone, Wound: < Wound.Critical }
                ? now with { Stance = Stance.Kneeling, Height = Mathf.Max(now.Height, CrouchedHeight) } : now;
            // In a hole or a trench he stands lower, but never so low that nothing of him is left to see.
            var inHole = -Mathf.Min(-now.Lift, Mathf.Max(0, shown.Height - LeastToSee));
            view.Show(place, facing, shown, isOnWall ? 0.95f : inHole, (float)delta, PauseAt(place));

            if (now.Details is not { } details || !_selected.Contains(now.SquadId) || now.Wound >= Wound.Critical) continue;
            if (SimVector.Distance(position, details.Destination) < 0.8f || destinations == _destinations.InstanceCount) continue;
            _destinations.SetInstanceTransform(destinations++,
                new Transform3D(Basis.Identity, session.Map.ToWorld(details.Destination) + Vector3.Up * 0.08f));
        }
        _destinations.VisibleInstanceCount = destinations;
        ShowSigns(squads);
        ShowSuspicions();
    }

    public void Select(IEnumerable<int> squads)
    {
        _selected.Clear();
        _selected.UnionWith(squads);
        foreach (var soldier in session.Current.Soldiers)
            if (_soldiers.TryGetValue(soldier.Id, out var view)) view.Selected = _selected.Contains(soldier.SquadId);
    }

    /// <summary>Own men who can still act, with the point that selection tests against: the chest.</summary>
    public IEnumerable<(int SquadId, Vector3 Chest)> OwnSoldiers() =>
        session.Current.Soldiers.Where(soldier => soldier.Player == session.Player && soldier.Wound < Wound.Critical)
            .Where(soldier => _soldiers.ContainsKey(soldier.Id))
            .Select(soldier => (soldier.SquadId, _soldiers[soldier.Id].Position + Vector3.Up * soldier.Height * 0.65f));

    /// <summary>Seconds between two changes of the body: far away or out of the picture nobody sees them.</summary>
    private float PauseAt(Vector3 place)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return 0;
        var distance = camera.GlobalPosition.DistanceTo(place);
        if (distance > 12 && !camera.IsPositionInFrustum(place + Vector3.Up)) return 0.25f;
        return distance < 45 ? 0 : distance < 90 ? 0.03f : 0.06f;
    }

    private void NoticeShots(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
            if (simEvent is ShotEvent shot && _soldiers.TryGetValue(shot.SoldierId, out var view)) view.Fired();
    }

    private SoldierView ViewOf(in SoldierState soldier, SquadType type)
    {
        if (_soldiers.TryGetValue(soldier.Id, out var view))
        {
            if (view.Weapon == soldier.Weapon) return view;
            // He has picked up another weapon, such as the machine gun of a man who is down.
            view.QueueFree();
        }
        var isOwn = soldier.Player == session.Player;
        var side = isOwn ? 0 : 1;
        view = new SoldierView(soldier.Id, type == SquadType.Medic, soldier.Weapon, _uniforms[side],
            isOwn ? _ownRing : _enemyRing, isOwn ? _selectedRing : _enemyRing) { Selected = _selected.Contains(soldier.SquadId) };
        _soldiers[soldier.Id] = view;
        AddChild(view);
        return view;
    }

    private void ShowSigns(Dictionary<int, SquadState> squads)
    {
        var fit = session.Current.Soldiers
            .Where(soldier => soldier.Player == session.Player && soldier.Wound < Wound.Critical)
            .GroupBy(soldier => soldier.SquadId).ToDictionary(squad => squad.Key, squad => squad.ToList());
        foreach (var squad in squads.Values.Where(squad => squad.Player == session.Player))
        {
            if (!_signs.TryGetValue(squad.Id, out var sign))
            {
                sign = _signs[squad.Id] = WorldSpace.Sign(20);
                AddChild(sign);
            }
            sign.Visible = fit.ContainsKey(squad.Id);
            if (!sign.Visible) continue;
            var men = fit[squad.Id];
            var centre = men.Aggregate(Vector3.Zero, (sum, man) => sum + _soldiers[man.Id].Position) / men.Count;
            sign.Position = centre + Vector3.Up * 3;
            var drill = TacticsView.DrillName(squad.Drill);
            sign.Text = $"{_callSigns[squad.Id]}, {TypeName(squad.Type)} {men.Count}" + ((squad.Trouble ?? drill) is { } state ? $"\n{state}" : "");
            sign.Modulate = WorldSpace.Bright(squad.Trouble is null ? MenuStyle.Light : MenuStyle.Alarm);
            sign.OutlineModulate = new Color(MenuStyle.Night, _selected.Contains(squad.Id) ? 1 : 0.85f);
        }
    }

    private void ShowSuspicions()
    {
        var suspicions = session.Current.Suspicions;
        while (_suspicions.Count < suspicions.Length)
        {
            var mark = WorldSpace.Sign(26);
            mark.Modulate = EnemyColor;
            var area = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 0.05f, RadialSegments = 40 },
                MaterialOverride = _suspectedArea,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(mark);
            AddChild(area);
            _suspicions.Add((mark, area));
        }
        for (var i = 0; i < _suspicions.Count; i++)
        {
            var (mark, area) = _suspicions[i];
            mark.Visible = area.Visible = i < suspicions.Length;
            if (!mark.Visible) continue;
            var ground = session.Map.ToWorld(suspicions[i].Position);
            mark.Text = suspicions[i].Kind == ContactKind.MachineGun ? "MG?" : "?";
            mark.Position = ground + Vector3.Up * 1.5f;
            var radius = Mathf.Max(1, suspicions[i].Uncertainty);
            area.Position = ground + Vector3.Up * 0.12f;
            area.Scale = new Vector3(radius, 1, radius);
        }
    }
}
