using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Shows all soldiers and squad signs, smoothly between two simulation ticks.</summary>
public partial class ArmyView(IGameSession session) : Node3D
{
    private static readonly Color OwnColor = new("5fa8e8");
    private static readonly Color EnemyColor = new("d8604f");

    private readonly Dictionary<int, SoldierView> _soldiers = [];
    private readonly Dictionary<int, Label3D> _signs = [];
    private readonly HashSet<int> _selected = [];
    private readonly MultiMesh _destinations = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        Mesh = new CylinderMesh
        {
            TopRadius = 0.28f,
            BottomRadius = 0.28f,
            Height = 0.05f,
            Material = WorldSpace.Marker(new Color(OwnColor, 0.7f)),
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

        var ring = WorldSpace.Marker(OwnColor);
        var uniforms = new[] { WorldSpace.Paint(new Color("5d6650")), WorldSpace.Paint(new Color("85755a")) };
        var gear = new[] { WorldSpace.Paint(new Color("3f4f5c")), WorldSpace.Paint(new Color("6b4238")) };
        var squads = session.Current.Squads.ToDictionary(squad => squad.Id);
        var squadsWithGunner = new HashSet<int>();
        foreach (var soldier in session.Current.Soldiers)
        {
            var type = squads[soldier.SquadId].Type;
            var isGunner = type == SquadType.MachineGun && squadsWithGunner.Add(soldier.SquadId);
            var side = soldier.Player == session.Player ? 0 : 1;
            var view = new SoldierView(type, isGunner, uniforms[side], gear[side], ring);
            _soldiers[soldier.Id] = view;
            AddChild(view);
        }
        foreach (var squad in session.Current.Squads)
        {
            var sign = new Label3D
            {
                Text = TypeName(squad.Type),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FixedSize = true,
                NoDepthTest = true,
                PixelSize = 0.00075f,
                FontSize = 22,
                OutlineSize = 8,
                Modulate = squad.Player == session.Player ? OwnColor : EnemyColor,
            };
            _signs[squad.Id] = sign;
            AddChild(sign);
        }
    }

    public override void _Process(double delta)
    {
        var before = session.Previous.Soldiers;
        var now = session.Current.Soldiers;
        var centres = new Dictionary<int, (Vector3 Sum, int Count)>();
        var destinations = 0;
        for (var i = 0; i < now.Length; i++)
        {
            var position = SimVector.Lerp(before[i].Position, now[i].Position, session.Blend);
            var facing = Mathf.LerpAngle(before[i].Facing, now[i].Facing, session.Blend);
            var world = session.Map.ToWorld(position);
            var view = _soldiers[now[i].Id];
            var moved = SimVector.Distance(view.Position.ToSim(), position);
            view.Show(world, facing, now[i].Stance, now[i].Activity, Mathf.Min(moved, 0.5f));

            var (sum, count) = centres.GetValueOrDefault(now[i].SquadId);
            centres[now[i].SquadId] = (sum + world, count + 1);

            if (!_selected.Contains(now[i].SquadId) || SimVector.Distance(position, now[i].Destination) < 0.8f) continue;
            if (destinations == _destinations.InstanceCount) continue;
            _destinations.SetInstanceTransform(destinations++,
                new Transform3D(Basis.Identity, session.Map.ToWorld(now[i].Destination) + Vector3.Up * 0.08f));
        }
        _destinations.VisibleInstanceCount = destinations;
        foreach (var (squad, (sum, count)) in centres) _signs[squad].Position = sum / count + Vector3.Up * 3.2f;
    }

    public void Select(IEnumerable<int> squads)
    {
        _selected.Clear();
        _selected.UnionWith(squads);
        foreach (var soldier in session.Current.Soldiers)
            _soldiers[soldier.Id].Selected = _selected.Contains(soldier.SquadId);
        foreach (var (squad, sign) in _signs) sign.OutlineModulate = _selected.Contains(squad) ? new Color("1d4f7c") : Colors.Black;
    }

    /// <summary>Own soldiers with the point that selection tests against: the chest.</summary>
    public IEnumerable<(int SquadId, Vector3 Chest)> OwnSoldiers() =>
        session.Current.Soldiers.Where(soldier => soldier.Player == session.Player)
            .Select(soldier => (soldier.SquadId, _soldiers[soldier.Id].Position + Vector3.Up * 1.1f));
}
