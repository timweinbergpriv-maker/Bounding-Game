using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Bounding.Net;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Shows the own men, the enemies in view and the places where enemies are suspected, smoothly
/// between two simulation ticks.
/// </summary>
public partial class ArmyView(IGameSession session, Earthworks earthworks) : Node3D
{
    private const float DeepAsATrench = 1;

    /// <summary>Nearer to the camera than this, every man is drawn anew in every picture.</summary>
    private const float CloseUp = 18;

    /// <summary>With more men than this in view, those farther away move less smoothly.</summary>
    private const int Crowd = 90;

    private const float OutOfSight = 0.25f;

    private const float CrouchedHeight = 1.1f;

    private static readonly Color OwnColor = Colors.White;

    private readonly Dictionary<int, SoldierView> _soldiers = [];
    private readonly List<MeshInstance3D> _suspicions = [];
    private readonly HashSet<int> _selected = [];
    private readonly Dictionary<int, Gathering> _gatherings = [];
    private readonly Material _ownRing = WorldSpace.Marker(WorldSpace.Bright(new Color(OwnColor, 0.6f)));
    private readonly Material _selectedRing = WorldSpace.OutlinedMarker(OwnColor);
    /// <summary>For the men of the other player on the own side: paler, and in the colour of the side's signs.</summary>
    private readonly StandardMaterial3D _partnerRing = WorldSpace.Marker(SideColors.Own);
    private readonly StandardMaterial3D _enemyRing = WorldSpace.Marker(SideColors.EnemyCloth);
    private readonly StandardMaterial3D _suspectedArea = WorldSpace.Marker(SideColors.EnemyCloth);
    private readonly Material[] _uniforms = [WorldMaterials.Uniform(new Color("54553f")), WorldMaterials.Uniform(new Color("5f5142"))];
    private const float AtTheEnd = 0.9f;
    private const float AtTheRamp = 1.6f;
    private const float AtTheStretcher = 4;

    private readonly Dictionary<int, bool> _aboard = [];
    private readonly Dictionary<int, RampWalk> _walks = [];

    // Medics who have been at an aid station and took a stretcher along.
    private readonly HashSet<int> _withStretcher = [];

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

    /// <summary>Where most of the men of an own squad are who can still act. Its sign and its plans are shown there.</summary>
    public SimVector PlaceOf(int squadId) => _gatherings.TryGetValue(squadId, out var gathering) ? gathering.Place : SimVector.Zero;

    /// <summary>A drone this near and on its way out has just been started.</summary>
    private const float LaunchMetres = 8;

    /// <summary>So close to a door a man waits to go in and not for something else.</summary>
    private const float DoorRange = 2;

    /// <summary>What a man works at is no farther from him than this.</summary>
    private const float WorkRange = 2.5f;

    /// <summary>So far a man lying down reaches forward with his weapon and back with his feet.</summary>
    private const float ProneReach = 1.25f;
    private const float LegReach = 0.95f;

    private readonly Edges _edges = new(session.Map, earthworks);
    private Ragdolls _dolls = null!;

    /// <summary>For pictures of the developers.</summary>
    public Ragdolls Dolls => _dolls;

    /// <summary>Farther from the camera nobody sees how somebody falls.</summary>
    private const float LimpWithin = 100;

    public static string TypeName(SquadType type) => OperationText.NameOf(type);

    public override void _Ready()
    {
        Recolour();
        GameSettings.Changed += Recolour;
        AddChild(_dolls = new Ragdolls(session.Map, earthworks, _edges));
        // The first picture already needs the places.
        Gather(0);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _destinations,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(Vector3.Zero, new Vector3(session.Map.Width, 20, session.Map.Depth)),
        });
        session.Ticked += NoticeShots;
    }

    public override void _ExitTree()
    {
        session.Ticked -= NoticeShots;
        GameSettings.Changed -= Recolour;
    }

    private void Recolour()
    {
        _partnerRing.AlbedoColor = WorldSpace.Bright(new Color(SideColors.Own, 0.4f));
        _enemyRing.AlbedoColor = new Color(SideColors.EnemyCloth, 0.85f);
        _suspectedArea.AlbedoColor = new Color(SideColors.EnemyCloth, 0.13f);
    }

    /// <summary>What there is to know about a man for one step of the simulation. Worked out once for all the pictures until the next.</summary>
    private readonly record struct Shown(
        SoldierState Now, SimVector LastPosition, float LastFacing, float LastLift, SoldierView View, SoldierView.Bearing Bearing, float Raised);

    private const float OpeningPause = 0.1f;
    private readonly Clearings _clearings = new(session.Map.Width, session.Map.Depth);
    private float _untilOpening;

    private readonly List<Shown> _shown = [];
    private Snapshot? _shownStep;

    public override void _Process(double delta)
    {
        if (!ReferenceEquals(_shownStep, session.Current)) LookAtStep();
        LookCloser();
        var camera = GetViewport().GetCamera3D();
        var destinations = 0;
        foreach (var shown in _shown)
        {
            try
            {
                ShowMan(shown, camera, (float)delta, ref destinations);
            }
            catch (Exception problem)
            {
                // The others must not stand still because of him, and he at least stays where he belongs.
                Faults.Note(problem);
                _walks.Remove(shown.Now.Id);
                shown.View.Position = session.Map.ToWorld(shown.Now.Position);
                (shown.View.IsOnRamp, shown.View.Visible) = (false, !shown.Now.IsAboard);
            }
        }
        _destinations.VisibleInstanceCount = destinations;
        _untilOpening -= (float)delta;
        if (_untilOpening <= 0)
        {
            _clearings.Update(_shown.Where(shown => shown.View.Visible).Select(shown => shown.View.Position), OpeningPause);
            _untilOpening = OpeningPause;
        }
        Gather((float)delta);
        ShowSuspicions();
    }

    private void ShowMan(in Shown shown, Camera3D? camera, float seconds, ref int destinations)
    {
        var (now, lastPosition, lastFacing, lastLift, view, bearing, raised) = shown;
        var position = SimVector.Lerp(lastPosition, now.Position, session.Blend);
        var facing = Mathf.LerpAngle(lastFacing, now.Facing, session.Blend);
        // On the stairs and on the upper floor of a house. Holes are only seen in the pose of the man.
        var place = session.Map.ToWorld(position) + Vector3.Up * Mathf.Max(0, Mathf.Lerp(lastLift, now.Lift, session.Blend));
        if (WalkOf(now, place) is { } walk)
        {
            if (walk.Step(seconds, place))
            {
                view.Visible = !walk.IsHidden;
                var ducked = now with { IsAboard = false, Stance = Stance.Standing, Height = CrouchedHeight, Activity = walk.IsMoving ? Activity.Running : Activity.Idle, Gesture = Gesture.None };
                view.IsOnRamp = walk.IsOnRamp;
                view.Show(walk.Place, Mathf.Atan2(walk.Ahead.Z, walk.Ahead.X), ducked, 0, seconds, 0);
                return;
            }
            _walks.Remove(now.Id);
            view.IsOnRamp = false;
        }
        // Whoever sits in a vehicle is not seen, but his squad can still be picked there.
        view.Visible = !now.IsAboard;
        if (now.IsAboard)
        {
            view.Position = place;
            return;
        }
        view.OnWall = now.Activity == Activity.Idle || now.Stance == Stance.Prone ? null : WallAt(now, position, facing, view.OnWall is not null);
        var distance = camera?.GlobalPosition.DistanceTo(place) ?? 0;
        var pause = PauseAt(camera, place, distance, _shown.Count);
        view.Dolls = distance < LimpWithin ? _dolls : null;
        view.Ground = distance < 80 && pause < OutOfSight ? _ground : null;
        view.IsClose = pause == 0 && camera is not null && camera.GlobalPosition.DistanceSquaredTo(place) < CloseUp * CloseUp;
        // A trench is too narrow to lie in: whoever keeps his head down there is shown crouching.
        var posed = now.Lift <= -DeepAsATrench && now is { Stance: Stance.Prone, IsFit: true }
            ? now with { Stance = Stance.Kneeling, Height = Mathf.Max(now.Height, CrouchedHeight) } : now;
        var lift = earthworks.OffsetAt(place) + raised;
        view.Show(place, facing, posed, lift, seconds, pause, bearing);

        if (now.Details is not { } details || !_selected.Contains(now.SquadId) || !now.IsFit) return;
        if (SimVector.Distance(position, details.Destination) < 0.8f || destinations == _destinations.InstanceCount) return;
        _destinations.SetInstanceTransform(destinations++,
            new Transform3D(Basis.Identity, session.Map.ToWorld(details.Destination) + Vector3.Up * (details.GoesUpstairs ? Building.StoreyHeight + 0.08f : 0.08f)));
    }

    /// <summary>Works out what stays the same until the next step of the simulation, which is most of it.</summary>
    private void LookAtStep()
    {
        _shownStep = session.Current;
        _before.Clear();
        foreach (var soldier in session.Previous.Soldiers) _before[soldier.Id] = soldier;
        var squads = session.Current.Squads.ToDictionary(squad => squad.Id);
        var bearings = Bearings();
        var keepers = StretcherKeepers();
        _shown.Clear();
        // A squad that has just been handed to the other player leaves the selection.
        if (_selected.Any(squad => !Leads(squad))) Select([.. _selected]);
        foreach (var now in session.Current.Soldiers)
        {
            try
            {
                LookAt(now, _before.GetValueOrDefault(now.Id, now), squads[now.SquadId].Type, bearings.GetValueOrDefault(now.Id), keepers);
            }
            catch (Exception problem)
            {
                Faults.Note(problem);
            }
        }
        // Whoever is no longer in sight.
        var seen = _shown.Select(shown => shown.Now.Id).ToHashSet();
        foreach (var (id, view) in _soldiers)
        {
            if (seen.Contains(id)) continue;
            view.Visible = false;
            view.Settle();
            // Seen again later, he does not go on over a ramp that may be far away or gone by then.
            if (_walks.Remove(id)) view.IsOnRamp = false;
        }
        _unlooked = _shown.Count;
    }

    /// <param name="last">What he did a step before. An enemy who comes into view has no earlier place to blend from, so it is the same then.</param>
    private void LookAt(SoldierState now, SoldierState last, SquadType type, (SoldierView.Bearing Bearing, float Lift) bearing, HashSet<int> keepers)
    {
        var isNew = !_soldiers.ContainsKey(now.Id);
        var view = ViewOf(now, type);
        if (now.Player == session.Player) view.RingLook = Leads(now.SquadId) ? _ownRing : _partnerRing;
        // On a stretcher he is as high as those hold it who carry him.
        _shown.Add(new Shown(now, last.Position, last.Facing, last.Lift, view, bearing.Bearing,
            bearing.Bearing == SoldierView.Bearing.LiesOn ? StretcherModel.CanvasHeight + bearing.Lift : 0));
        if (now.IsAboard) return;
        view.HasStretcher = keepers.Contains(now.Id);
        view.Builds = type == SquadType.Engineer && now.Activity == Activity.Idle && (IsBuilding(now) || IsAtBridge(now));
        if (isNew) LookCloser(now, view);
        if (now.Gesture == Gesture.Digging) ShowWork(view, now.Position);
        // How much an enemy has left nobody knows, but his hands are seen.
        if (now is { Details: null, Gesture: Gesture.Refilling }) view.KeepRefilling();
        if (now.Details is { } known && last.Details is { } earlier)
        {
            if (earlier.SpareMagazines < known.SpareMagazines) view.GotRound(null);
            else if (earlier.GearLeft < known.GearLeft && now.Gear is GearType.Launcher or GearType.Mortar) view.GotRound(now.Gear == GearType.Mortar ? WeaponModel.Bomb : WeaponModel.Rocket);
        }
    }

    private readonly Dictionary<int, SoldierState> _before = [];

    /// <summary>In so many pictures everybody has been looked at closer after a step.</summary>
    private const int PicturesForAll = 3;
    private int _unlooked;
    private int _nextLook;

    /// <summary>
    /// What is around a man changes slowly, so it is worked out for some of them in every picture. For all at once it would hold
    /// up the picture that shows a new step. When pictures are rare they go on with those who have waited longest.
    /// </summary>
    private void LookCloser()
    {
        for (var many = Math.Min(_unlooked, _shown.Count / PicturesForAll + 1); many > 0; many--, _unlooked--)
        {
            _nextLook = (_nextLook + 1) % _shown.Count;
            var (now, view) = (_shown[_nextLook].Now, _shown[_nextLook].View);
            if (now.IsAboard) continue;
            try
            {
                LookCloser(now, view);
            }
            catch (Exception problem)
            {
                Faults.Note(problem);
            }
        }
    }

    private void LookCloser(in SoldierState man, SoldierView view)
    {
        var now = man;
        view.IsIndoors = IsIndoors(now.Position);
        view.Crowded = now.Stance == Stance.Prone && now.IsFit ? CrowdedBy(now.Position, now.Facing) : 0;
        var stays = now.Stance != Stance.Prone && now.IsFit && now.Activity == Activity.Idle && now.Gesture != Gesture.Digging && !view.Builds;
        var aside = stays ? _edges.Aside(now.Position, now.Lift) : SimVector.Zero;
        view.Aside = new Vector3(aside.X, 0, aside.Y);
        view.Edge = stays ? _edges.Ahead(now.Position + aside, now.Lift, Formations.Direction(now.Facing)) : null;
        // Where he lays his weapon down the simulation knows best.
        view.RestsOn = !stays || now.Rest == Rest.None ? null
            // Thrown up earth lies on the rim of a trench.
            : now.Rest == Rest.Rim && view.Edge is { } rim ? Mathf.Clamp(rim.Top, now.RestHeight, BodyPose.HighestRest) : now.RestHeight;
        view.HasLaunched = session.Current.Air.Drones.Any(drone => drone.Player == now.Player && drone.Phase == DronePhase.Outbound
            && SimVector.Distance(new(drone.Position.X, drone.Position.Z), now.Position) < LaunchMetres);
        view.Jams = session.Current.Air.Jammers.Any(jammer => jammer.SquadId == now.SquadId && SimVector.Distance(jammer.Position, now.Position) < 0.1f);
        view.IsAtDoor = !view.IsIndoors && now.Activity == Activity.Idle && IsAtDoor(now.Position);
    }

    private bool IsIndoors(SimVector position)
    {
        foreach (var house in session.Map.Buildings)
            if (house.IsEnterable && house.Contains(position)) return true;
        return false;
    }

    /// <summary>
    /// In each squad of medics with a stretcher the last man has it on his back, unless it is in use. The simulation only
    /// tells of those in the field, so this goes by its rule that medics take one along when they are at the tent.
    /// </summary>
    private HashSet<int> StretcherKeepers()
    {
        if (session.Current.Operation is not { } operation) return [];
        var keepers = new HashSet<int>();
        foreach (var squad in session.Current.Squads.Where(squad => squad.Type == SquadType.Medic))
        {
            var men = session.Current.Soldiers.Where(man => man.SquadId == squad.Id && man.Wound < Wound.Severe).ToArray();
            if (men.Length == 0) continue;
            if (!_withStretcher.Contains(squad.Id) && operation.Structures.Any(tent => tent is { Kind: StructureKind.AidStation, Built: >= 1 } && tent.Player == squad.Player
                && SimVector.Distance(OperationText.Middle(tent), men[0].Position) < Balance.Default.Medical.TentRange * 2)) _withStretcher.Add(squad.Id);
            if (!_withStretcher.Contains(squad.Id)) continue;
            var isInUse = men.Any(man => man is { Gesture: Gesture.Treating, Details.Action: ActionKind.CarryStretcher }
                || operation.Stretchers.Any(one => one.Player == squad.Player && one.PatientId >= 0 && SimVector.Distance(one.Position, man.Position) < AtTheStretcher));
            if (!isInUse) keepers.Add(men[^1].Id);
        }
        return keepers;
    }

    /// <summary>Who lies on a stretcher and how high it is held, and who is carrying one: the two men at its ends.</summary>
    private Dictionary<int, (SoldierView.Bearing Bearing, float Lift)> Bearings()
    {
        var bearings = new Dictionary<int, (SoldierView.Bearing Bearing, float Lift)>();
        foreach (var stretcher in session.Current.Operation?.Stretchers ?? [])
        {
            if (stretcher.PatientId >= 0) bearings[stretcher.PatientId] = (SoldierView.Bearing.LiesOn, stretcher.IsCarried ? StretcherModel.CarriedHeight : 0);
            if (!stretcher.IsCarried) continue;
            foreach (var side in new[] { -1, 1 })
            {
                var end = stretcher.Position + Formations.Direction(stretcher.Facing) * side * StretcherModel.Length / 2;
                var bearer = session.Current.Soldiers.Where(man => man.Player == stretcher.Player && man.Id != stretcher.PatientId && man.Wound < Wound.Severe
                    && man.Stance == Stance.Standing && SimVector.Distance(man.Position, end) < AtTheEnd).OrderBy(man => SimVector.Distance(man.Position, end)).Take(1).ToArray();
                if (bearer is [var man]) bearings[man.Id] = (SoldierView.Bearing.Carries, 0);
            }
        }
        return bearings;
    }

    /// <summary>His way over the ramp, when he has just got into a vehicle or out of it.</summary>
    private RampWalk? WalkOf(in SoldierState man, Vector3 place)
    {
        var isKnown = _aboard.TryGetValue(man.Id, out var was);
        _aboard[man.Id] = man.IsAboard;
        // An enemy whom nobody saw getting in turns up at the foot of an open ramp.
        var hasChanged = isKnown ? was != man.IsAboard : !man.IsAboard && Vehicles?.CarrierNear(place) is { IsOpen: true } carrier && carrier.WayIn[0].DistanceTo(place) < AtTheRamp;
        if (hasChanged)
        {
            _walks.Remove(man.Id);
            if (man.IsFit && Vehicles?.CarrierNear(place) is { } vehicle) _walks[man.Id] = new RampWalk(vehicle, man.IsAboard, _soldiers[man.Id].Position);
        }
        return _walks.GetValueOrDefault(man.Id);
    }

    /// <summary>Knows where the guns of the vehicles are.</summary>
    public VehicleView? Vehicles { get; set; }

    /// <summary>Where the bullets of this man leave his weapon. Null for somebody who is not in view.</summary>
    public Vector3? MuzzleOf(int soldier) => Vehicles?.MuzzleOf(soldier) ?? (_soldiers.TryGetValue(soldier, out var view) && view.IsVisibleInTree() ? view.Muzzle : (Vector3?)null);

    /// <summary>What this man does with his hands and how far he is with it. Null for somebody who is not in view or does nothing of the kind.</summary>
    public (Handwork Kind, float Share)? HandworkOf(int soldier) => _soldiers.TryGetValue(soldier, out var view) && view.IsVisibleInTree() ? view.Handwork : null;

    /// <summary>How far a man lying here has to move back so that his weapon does not stick in a wall.</summary>
    private float CrowdedBy(SimVector position, float facing)
    {
        var yaw = WorldSpace.ToYaw(facing) + Mathf.Pi;
        var ahead = new SimVector(Mathf.Sin(yaw), Mathf.Cos(yaw));
        var missing = ProneReach - FreeAlong(ahead, ProneReach);
        // His legs need room as well.
        return missing <= 0 ? 0 : Mathf.Min(missing, FreeAlong(-ahead, ProneReach + missing) - LegReach) is var back and > 0 ? back : 0;

        float FreeAlong(SimVector way, float farthest)
        {
            for (var gone = 0.1f; gone < farthest; gone += 0.1f)
            {
                var place = position + way * gone;
                int x = Mathf.FloorToInt(place.X), z = Mathf.FloorToInt(place.Y);
                if (!session.Map.IsPassable(x, z) || session.Map.IsPost(x, z) || session.Map.IsBarrier(x, z)) return gone - 0.1f;
            }
            return farthest;
        }
    }

    private bool IsAtDoor(SimVector position)
    {
        foreach (var house in session.Map.Buildings)
        {
            // Only a few of the houses are anywhere near.
            if (position.X < house.X - DoorRange || position.X > house.X + house.Width + DoorRange) continue;
            if (position.Y < house.Z - DoorRange || position.Y > house.Z + house.Depth + DoorRange || !house.IsEnterable) continue;
            foreach (var opening in house.Openings)
                if (opening is { Kind: OpeningKind.Door, Storey: 0 } && SimVector.Distance(position, new SimVector(opening.X + 0.5f, opening.Z + 0.5f)) < DoorRange) return true;
        }
        return false;
    }

    /// <summary>He stands at an unfinished building of his side, as near as the simulation wants him to.</summary>
    private bool IsBuilding(SoldierState man) => session.Current.Operation is { } operation && operation.Structures.Any(structure =>
    {
        if (structure.Built >= 1 || structure.Player != man.Player) return false;
        var nearest = new SimVector(Mathf.Clamp(man.Position.X, structure.X, structure.X + structure.Width), Mathf.Clamp(man.Position.Y, structure.Z, structure.Z + structure.Depth));
        return SimVector.Distance(man.Position, nearest) <= Balance.Default.Operation.WorkRange;
    });

    /// <summary>He stands at the end of a bridge that engineers of his side are blowing up or mending.</summary>
    private bool IsAtBridge(SoldierState man)
    {
        if (man.Player != session.Player) return false;
        foreach (var work in session.Current.Bridges)
        {
            if (work.IsIdle || work.Progress is <= 0 or >= 1) continue;
            var bridge = session.Map.Bridges[work.Bridge];
            if (SimVector.Distance(man.Position, bridge.End(false)) <= Balance.Default.Bridges.WorkRange
                || SimVector.Distance(man.Position, bridge.End(true)) <= Balance.Default.Bridges.WorkRange) return true;
        }
        return false;
    }

    /// <summary>Tells his figure what he works at and how far it is: the unfinished piece closest to him, or without a progress an obstacle that he takes away.</summary>
    private void ShowWork(SoldierView view, SimVector position)
    {
        WorkState? begun = null, finished = null;
        float toBegun = WorkRange, toFinished = WorkRange;
        foreach (var work in session.Current.Works)
        {
            var isBegun = work.Progress < 1;
            if (!isBegun && !work.Kind.IsObstacle()) continue;
            var distance = SimVector.Distance(position, new SimVector(work.X + 0.5f, work.Z + 0.5f));
            if (distance >= (isBegun ? toBegun : toFinished)) continue;
            if (isBegun) (begun, toBegun) = (work, distance);
            else (finished, toFinished) = (work, distance);
        }
        (view.Work, view.WorkDone) = ((begun ?? finished)?.Kind, begun?.Progress);
        if ((begun ?? finished) is { } piece) view.WorkPlace = session.Map.ToWorld(new SimVector(piece.X + 0.5f, piece.Z + 0.5f));
    }

    /// <summary>Where the men of each squad are, only kept to use the memory again.</summary>
    private readonly Dictionary<int, List<SimVector>> _places = [];

    private void Gather(float seconds)
    {
        foreach (var places in _places.Values) places.Clear();
        foreach (var man in session.Current.Soldiers)
        {
            if (man.Player != session.Player || !man.IsFit) continue;
            if (!_places.TryGetValue(man.SquadId, out var places)) _places[man.SquadId] = places = [];
            places.Add(PlaceOf(man).ToSim());
        }
        foreach (var (squad, places) in _places)
        {
            if (places.Count == 0) continue;
            if (!_gatherings.TryGetValue(squad, out var gathering)) _gatherings[squad] = gathering = new Gathering();
            gathering.Update(CollectionsMarshal.AsSpan(places), seconds);
        }
    }

    /// <summary>False for a squad of the own side that the other player leads, where two share a side, or that goes its own way in a mission.</summary>
    public bool Leads(int squad) => (session as ISharedLead)?.Leads(squad) ?? Allies.NameOf(session, squad) is null;

    /// <summary>Squads that another player leads cannot be selected: they would not follow.</summary>
    public void Select(IEnumerable<int> squads)
    {
        int[] led = [.. squads.Where(Leads)];
        _selected.Clear();
        _selected.UnionWith(led);
        foreach (var soldier in session.Current.Soldiers)
            if (_soldiers.TryGetValue(soldier.Id, out var view)) view.Selected = _selected.Contains(soldier.SquadId);
    }

    /// <summary>Whether a man of the selected squads could still get into a vehicle.</summary>
    public bool IsAnyOnFoot => session.Current.Soldiers.Any(man => man is { IsAboard: false, IsFit: true } && Selected.Contains(man.SquadId));

    /// <summary>Whether one of the selected squads rides in a vehicle, or a selected vehicle has passengers.</summary>
    public bool CanDismount => session.Current.Vehicles.Any(vehicle => vehicle.Aboard > 0 && Selected.Contains(vehicle.SquadId))
        || session.Current.Soldiers.Any(man => Selected.Contains(man.SquadId) && IsPassenger(man));

    /// <summary>Whether he sits in the vehicle of another squad.</summary>
    public bool IsPassenger(SoldierState man)
    {
        if (!man.IsAboard || man.Player != session.Player) return false;
        foreach (var vehicle in session.Current.Vehicles)
            if (vehicle.SquadId == man.SquadId) return false;
        return true;
    }

    /// <summary>True when a man of the selected squads carries something to bombard a place with.</summary>
    public bool HasHeavyWeapon => session.Current.Soldiers.Any(man =>
        _selected.Contains(man.SquadId) && man is { IsFit: true, Gear: GearType.Launcher or GearType.Mortar or GearType.Cannon or GearType.Autocannon or GearType.AirGun });

    /// <summary>Where the man is shown just now, between two ticks.</summary>
    public Vector3 PlaceOf(in SoldierState man) =>
        _soldiers.TryGetValue(man.Id, out var view) ? view.Position : session.Map.ToWorld(man.Position);

    /// <summary>Own men who can still act, without the passengers of vehicles, with the point that selection tests against: the chest.</summary>
    public IEnumerable<(int SquadId, Vector3 Chest)> OwnSoldiers() =>
        session.Current.Soldiers.Where(soldier => soldier.Player == session.Player && soldier.IsFit)
            .Where(soldier => _soldiers.ContainsKey(soldier.Id) && !IsPassenger(soldier))
            .Select(soldier => (soldier.SquadId, _soldiers[soldier.Id].Position + Vector3.Up * soldier.Height * 0.65f));

    /// <summary>Seconds between two changes of the body: far away or out of the picture nobody sees them.</summary>
    private static float PauseAt(Camera3D? camera, Vector3 place, float distance, int men)
    {
        if (camera is null) return 0;
        if (distance > 12 && !camera.IsPositionInFrustum(place + Vector3.Up)) return OutOfSight;
        // In a crowd nobody can follow every single man. His place still changes in every picture, only his limbs do not.
        var isCrowd = men > Crowd;
        if (distance < (isCrowd ? 30 : 80)) return 0;
        return distance < 80 ? 0.025f : distance < 120 ? isCrowd ? 0.045f : 0.03f : distance < 160 ? isCrowd ? 0.08f : 0.06f : isCrowd ? 0.14f : 0.1f;
    }

    private readonly System.Func<Vector3, float> _ground = place => session.Map.SurfaceAt(place.ToSim());

    /// <summary>
    /// How far he is over the barrier that he crosses, and how high that is. He begins with it a step before, but only when he is known
    /// to go beyond it: many just run up to a wall to take cover behind it.
    /// </summary>
    private (float Share, float Height)? WallAt(in SoldierState man, SimVector position, float facing, bool wasOnWall)
    {
        var way = new SimVector(Mathf.Cos(facing), Mathf.Sin(facing));
        const float step = BodyPose.VaultLength / 4;
        if (Barrier(position) is { } under) return Over(under);
        if (wasOnWall && Barrier(position - way * step) is { } behind) return Over(behind);
        if (man.Details is { } details && Barrier(position + way * step) is { } ahead && SimVector.Dot(details.Destination - ahead, way) > 0.8f) return Over(ahead);
        return null;

        SimVector? Barrier(SimVector at)
        {
            int x = Mathf.FloorToInt(at.X), z = Mathf.FloorToInt(at.Y);
            return session.Map.Contains(x, z) && session.Map.IsBarrier(x, z) ? new SimVector(x + 0.5f, z + 0.5f) : null;
        }

        (float, float) Over(SimVector middle) => (Mathf.Clamp(0.5f + SimVector.Dot(position - middle, way) / BodyPose.VaultLength, 0, 1),
            Mathf.Clamp(session.Map.ObstacleHeight(Mathf.FloorToInt(middle.X), Mathf.FloorToInt(middle.Y)), 0.4f, 1.1f));
    }

    /// <summary>Pushes everybody around a blast away from it.</summary>
    private void NoticeBlast(BlastEvent blast, Snapshot snapshot)
    {
        var size = GrenadeEffects.SizeOf(blast.Explosive);
        var place = new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z);
        var reach = 2 + 3 * size;
        foreach (var man in snapshot.Soldiers)
        {
            // Whoever is thrown away lies elsewhere by now. What counts is where he was seen last.
            if (man.IsAboard || !_soldiers.TryGetValue(man.Id, out var view)) continue;
            var distance = SimVector.Distance(view.Position.ToSim(), place.ToSim());
            if (distance > reach) continue;
            view.Blasted(place, Mathf.Min(3, size * 1.2f * (1 - distance / reach)));
        }
    }

    /// <summary>The man nearest to where a bullet has struck somebody.</summary>
    private void NoticeHit(ShotEvent shot, Snapshot snapshot)
    {
        Vector3 from = new(shot.From.X, shot.From.Y, shot.From.Z), to = new(shot.To.X, shot.To.Y, shot.To.Z);
        var nearest = snapshot.Soldiers.Where(man => man.Id != shot.SoldierId && !man.IsAboard).OrderBy(man => SimVector.DistanceSquared(man.Position, to.ToSim())).Take(1).ToArray();
        if (nearest is [var struck] && SimVector.Distance(struck.Position, to.ToSim()) < 1.5f && _soldiers.TryGetValue(struck.Id, out var view)) view.Struck(to - from);
    }

    private void NoticeShots(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is ShotEvent shot && _soldiers.TryGetValue(shot.SoldierId, out var view)) view.Fired(new Vector3(shot.To.X, shot.To.Y, shot.To.Z));
            if (simEvent is ShotEvent { HitSomeone: true } hit) NoticeHit(hit, snapshot);
            if (simEvent is BlastEvent blast) NoticeBlast(blast, snapshot);
            if (simEvent is ThrownEvent thrown && _soldiers.TryGetValue(thrown.SoldierId, out var flung)) flung.Flung(new Vector3(thrown.BlastPosition.X, thrown.BlastPosition.Y, thrown.BlastPosition.Z), thrown.Force, new Vector3(thrown.To.X, thrown.To.Y, thrown.To.Z));
            if (simEvent is RocketEvent rocket && _soldiers.TryGetValue(rocket.SoldierId, out var gunner)) gunner.FiredRocket();
            if (simEvent is MortarEvent bomb && _soldiers.TryGetValue(bomb.SoldierId, out var mortarman)) mortarman.FiredMortar();
        }
    }

    private SoldierView ViewOf(in SoldierState soldier, SquadType type)
    {
        if (_soldiers.TryGetValue(soldier.Id, out var view))
        {
            if (view.Weapon == soldier.Weapon && view.Gear == soldier.Gear) return view;
            // He has picked up another weapon, such as the machine gun of a man who is down.
            view.QueueFree();
        }
        var isOwn = soldier.Player == session.Player;
        var side = isOwn ? 0 : 1;
        view = new SoldierView(soldier.Id, type, soldier.Weapon, soldier.Gear, _uniforms[side],
            isOwn ? _ownRing : _enemyRing, isOwn ? _selectedRing : _enemyRing) { Selected = _selected.Contains(soldier.SquadId) };
        if (_soldiers.TryGetValue(soldier.Id, out var before)) view.LiesLike(before);
        _soldiers[soldier.Id] = view;
        AddChild(view);
        if (_soldiers.Count == 1) view.Stock(_dolls);
        return view;
    }

    private void ShowSuspicions()
    {
        var suspicions = session.Current.Suspicions;
        while (_suspicions.Count < suspicions.Length)
        {
            var area = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 0.05f, RadialSegments = 40 },
                MaterialOverride = _suspectedArea,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(area);
            _suspicions.Add(area);
        }
        for (var i = 0; i < _suspicions.Count; i++)
        {
            var area = _suspicions[i];
            area.Visible = i < suspicions.Length;
            if (!area.Visible) continue;
            var ground = session.Map.ToWorld(suspicions[i].Position);
            var radius = Mathf.Max(1, suspicions[i].Uncertainty);
            area.Position = ground + Vector3.Up * 0.12f;
            area.Scale = new Vector3(radius, 1, radius);
        }
    }
}
