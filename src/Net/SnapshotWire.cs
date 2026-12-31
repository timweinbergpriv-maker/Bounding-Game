using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

// A snapshot as it travels: every value rounded to the whole numbers that go over the wire.
// Host and client compare and store snapshots in this form, so both always mean exactly the
// same numbers when one snapshot is described by its difference to an earlier one.
//
// A new field in Snapshot.cs needs a line in four places: the record here, ToWire, ToSnapshot
// and SnapshotCodec. The test "Wire form knows every field of the snapshot" says when one is missing.

internal readonly record struct WireSoldier(
    int Id, int SquadId, byte Player, byte Weapon, ushort X, ushort Y, ushort Facing,
    byte Stance, byte Height, byte Activity, byte Wound,
    bool IsOwn, ushort DestinationX, ushort DestinationY, byte Pressure, byte Spirit, byte Stamina,
    bool IsBleeding, int Rounds, int SpareMagazines, int Doing, byte Action, byte Level, byte Gesture,
    byte Gear, int GearLeft, bool IsTended, bool IsAboard, bool GoesUpstairs, byte Experience, bool IsDown, byte Rest, byte RestHeight);

internal readonly record struct WireSquad(int Id, byte Player, byte Type, byte Formation, byte Drill, int Trouble, WirePlan Plan, byte Conduct, WireSteps Next);

/// <summary>Exists is false for enemies. Deed is one more than its number, 0 stands for none.</summary>
internal readonly record struct WirePlan(
    bool Exists, byte Deed, bool HasAim, ushort AimX, ushort AimY, bool HasGoal, ushort GoalX, ushort GoalY,
    ushort Facing, byte Approach, WireRoute Way);

/// <summary>The way a squad means to take, as X and Y by turns. Two routes are equal when their points are.</summary>
internal readonly struct WireRoute(ushort[]? points) : IEquatable<WireRoute>
{
    public const int MostPoints = 256;

    public ReadOnlySpan<ushort> Points => points;

    public bool Equals(WireRoute other) => Points.SequenceEqual(other.Points);
    public override bool Equals(object? other) => other is WireRoute route && Equals(route);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var point in Points) hash.Add(point);
        return hash.ToHashCode();
    }
}

/// <summary>The orders that wait: kind, detail, whether it has a place, and X and Y of that by turns.</summary>
internal readonly struct WireSteps(int[]? values) : IEquatable<WireSteps>
{
    public const int MostSteps = 64;
    public const int ValuesPerStep = 5;

    public ReadOnlySpan<int> Values => values;

    public bool Equals(WireSteps other) => Values.SequenceEqual(other.Values);
    public override bool Equals(object? other) => other is WireSteps steps && Equals(steps);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var value in Values) hash.Add(value);
        return hash.ToHashCode();
    }
}

/// <summary>What the squads of a mission are to do: squad, role, X and Y of the place by turns.</summary>
internal readonly struct WireTasks(int[]? values) : IEquatable<WireTasks>
{
    public const int MostTasks = 256;
    public const int ValuesPerTask = 4;

    public ReadOnlySpan<int> Values => values;

    public bool Equals(WireTasks other) => Values.SequenceEqual(other.Values);
    public override bool Equals(object? other) => other is WireTasks tasks && Equals(tasks);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var value in Values) hash.Add(value);
        return hash.ToHashCode();
    }
}

/// <summary>Status is the number of the text that says how the mission is going.</summary>
internal readonly record struct WireMission(int Id, byte Kind, WireRoute Points, ushort Radius, ushort Facing, int Status, WireTasks Tasks);

internal readonly record struct WireSuspicion(byte Kind, ushort X, ushort Y, ushort Uncertainty);

internal readonly record struct WireFlare(short X, short Y, short Z, byte Strength);

/// <summary>The weather just now, the next one, and how far it has turned from 0 to 255.</summary>
internal readonly record struct WireWeather(byte Now, byte Next, byte Share);

internal readonly record struct WireSmoke(short X, short Y, short Z, ushort Radius, byte Strength);

/// <summary>A hole, a piece of trench, of sandbags or of an obstacle, by its cell. Kind holds the owner in its upper four bits. Progress runs from 0 to 255.</summary>
internal readonly record struct WireWork(ushort X, ushort Z, byte Kind, byte Progress);
internal readonly record struct WirePlanned(ushort X, ushort Z, byte Kind, int Plan, bool IsIdle);
internal readonly record struct WireBridge(int Bridge, byte Deed, byte Progress, bool IsIdle);

internal readonly record struct WireWreck(ushort X, ushort Z, byte Kind, byte Damage);

internal enum WireEventKind : byte
{
    Shot,
    Casualty,
    Call,
    Radio,
    News,
    Grenade,
    Blast,
    Rocket,
    Mortar,
    Cannon,
    Armour,
    Incoming,
    Thrown,
}

/// <summary>
/// Soldier is -1 for a shooter or thrower out of sight, and for a blast. Detail is the weapon of
/// a shot, the wound of a casualty or the flight of a grenade in tenths of a second, Text the
/// number of what was called or reported. A blast has its place in From. News carries the player
/// as Soldier, what happened as Detail and where as FromX and FromY. ToSquad is one more than the number of the
/// squad a radio message is meant for, or 0 when it goes to all. Only for a man who is thrown the place of the
/// blast is there too, and Detail holds its force.
/// </summary>
internal readonly record struct WireEvent(
    int Tick, WireEventKind Kind, int Soldier, byte Detail, bool Hit,
    short FromX, short FromY, short FromZ, short ToX, short ToY, short ToZ, int Text = 0, int ToSquad = 0,
    short BlastX = 0, short BlastY = 0, short BlastZ = 0);

/// <summary>Soldiers, squads and missions are in the order of their numbers.</summary>
internal sealed record WireSnapshot(
    int Tick, WireSoldier[] Soldiers, WireSquad[] Squads, WireSuspicion[] Suspicions, WireSmoke[] Smoke, WireWork[] Works, WireWreck[] Wrecks,
    WireMission[] Missions,
    WireOperation? Operation = null)
{
    public WireAir Air { get; init; } = WireAir.Empty;
    public WireVehicle[] Vehicles { get; init; } = [];
    public WirePlanned[] Planned { get; init; } = [];
    public WireFlare[] Flares { get; init; } = [];
    public WireWeather Weather { get; init; }
    public WireBridge[] Bridges { get; init; } = [];
}

/// <summary>
/// Texts such as "Geht in Deckung" travel once, after that only their number does. The host
/// gives out the numbers; 0 stands for no text.
/// </summary>
internal sealed class TextTable
{
    public const int Limit = 4096;
    public const int LongestText = 200;

    private readonly Dictionary<string, int> _numbers = [];
    private readonly Dictionary<int, string> _texts = [];

    /// <summary>Texts that got a number since the last call, for the host to announce.</summary>
    public List<(int Number, string Text)> Unannounced { get; } = [];

    public int NumberOf(string? text)
    {
        if (text is null) return 0;
        if (_numbers.TryGetValue(text, out var number)) return number;
        // More texts than anyone planned for: rather show none than grow without end.
        if (_numbers.Count >= Limit || text.Length > LongestText) return 0;
        number = _numbers.Count + 1;
        _numbers[text] = number;
        Unannounced.Add((number, text));
        return number;
    }

    public void Learn(int number, string text) => _texts[number] = text;

    public bool Knows(int number) => number == 0 || _texts.ContainsKey(number);

    public string? TextOf(int number) => number == 0 ? null : _texts[number];
}

internal static class WireForm
{
    /// <summary>Places are sent in steps of 1/64 m, which reaches 1024 m.</summary>
    public const float PlaceSteps = 64;

    /// <summary>Points of shots may lie outside the map and below zero: steps of 1/32 m up to 1024 m either way.</summary>
    public const float ShotSteps = 32;

    public const float HeightSteps = 100;

    /// <summary>The edge a rifle lies on is told to two centimetres.</summary>
    public const float RestSteps = 50;
    public const float StaminaSteps = 2;
    public const float StrengthSteps = 255;
    private const int OwnerShift = 4;
    public const float FlightSteps = 10;
    public const float ForceSteps = 80;

    internal const float AngleSteps = 65536 / MathF.Tau;

    /// <summary>Every kind of event the wire form can carry. Others are left out, and a test says so.</summary>
    public static readonly Type[] KnownEvents = [
        typeof(ShotEvent), typeof(CasualtyEvent), typeof(CallEvent), typeof(RadioEvent), typeof(NewsEvent), typeof(GrenadeEvent), typeof(BlastEvent), typeof(RocketEvent), typeof(MortarEvent),
        typeof(CannonEvent), typeof(ArmourEvent), typeof(IncomingEvent), typeof(ThrownEvent),
    ];

    public static WireSnapshot ToWire(Snapshot snapshot, TextTable texts)
    {
        var soldiers = new WireSoldier[snapshot.Soldiers.Length];
        for (var i = 0; i < soldiers.Length; i++) soldiers[i] = ToWire(snapshot.Soldiers[i], texts);
        var squads = new WireSquad[snapshot.Squads.Length];
        for (var i = 0; i < squads.Length; i++)
        {
            var squad = snapshot.Squads[i];
            squads[i] = new WireSquad(squad.Id, (byte)squad.Player, (byte)squad.Type, (byte)squad.Formation, (byte)squad.Drill,
                texts.NumberOf(squad.Trouble), ToWire(squad.Plan), ToWire(squad.Conduct), ToWire(squad.Next));
        }
        var suspicions = new WireSuspicion[snapshot.Suspicions.Length];
        for (var i = 0; i < suspicions.Length; i++)
        {
            var suspicion = snapshot.Suspicions[i];
            suspicions[i] = new WireSuspicion((byte)suspicion.Kind, Place(suspicion.Position.X), Place(suspicion.Position.Y), Place(suspicion.Uncertainty));
        }
        var smoke = new WireSmoke[snapshot.Smoke.Length];
        for (var i = 0; i < smoke.Length; i++)
        {
            var cloud = snapshot.Smoke[i];
            smoke[i] = new WireSmoke(Shot(cloud.Centre.X), Shot(cloud.Centre.Y), Shot(cloud.Centre.Z), Place(cloud.Radius), Small(cloud.Strength * StrengthSteps));
        }
        var works = new WireWork[snapshot.Works.Length];
        for (var i = 0; i < works.Length; i++)
        {
            var work = snapshot.Works[i];
            works[i] = new WireWork((ushort)work.X, (ushort)work.Z, (byte)((byte)work.Kind | work.Player << OwnerShift), Small(work.Progress * StrengthSteps));
        }
        var wrecks = new WireWreck[snapshot.Wrecks.Length];
        for (var i = 0; i < wrecks.Length; i++)
        {
            var wreck = snapshot.Wrecks[i];
            // Rounding must not bring down a house that still stands.
            var damage = wreck.Damage < 1 ? Math.Min((byte)(StrengthSteps - 1), Small(wreck.Damage * StrengthSteps)) : (byte)StrengthSteps;
            wrecks[i] = new WireWreck((ushort)wreck.X, (ushort)wreck.Z, (byte)wreck.Kind, damage);
        }
        var missions = new WireMission[snapshot.Missions.Length];
        for (var i = 0; i < missions.Length; i++)
        {
            var mission = snapshot.Missions[i];
            var tasks = new int[WireTasks.ValuesPerTask * Math.Min(mission.Tasks.Length, WireTasks.MostTasks)];
            for (var t = 0; t < tasks.Length; t += WireTasks.ValuesPerTask)
            {
                var task = mission.Tasks[t / WireTasks.ValuesPerTask];
                (tasks[t], tasks[t + 1], tasks[t + 2], tasks[t + 3]) = (task.SquadId, (int)task.Role, Place(task.Place.X), Place(task.Place.Y));
            }
            missions[i] = new WireMission(mission.Id, (byte)mission.Kind, ToWire(mission.Points), Place(mission.Radius), Angle(mission.Facing),
                texts.NumberOf(mission.Status), new WireTasks(tasks));
        }
        // The codec counts on rising numbers. The simulation reports them that way already.
        if (!IsRising(soldiers, soldier => soldier.Id)) Array.Sort(soldiers, (a, b) => a.Id.CompareTo(b.Id));
        if (!IsRising(squads, squad => squad.Id)) Array.Sort(squads, (a, b) => a.Id.CompareTo(b.Id));
        if (!IsRising(missions, mission => mission.Id)) Array.Sort(missions, (a, b) => a.Id.CompareTo(b.Id));
        return new WireSnapshot(snapshot.Tick, soldiers, squads, suspicions, smoke, works, wrecks, missions, WireOperation.ToWire(snapshot.Operation))
        {
            Air = WireAir.ToWire(snapshot.Air),
            Vehicles = [.. snapshot.Vehicles.Select(WireVehicles.ToWire)],
            Weather = new WireWeather((byte)snapshot.Weather.Now, (byte)snapshot.Weather.Next, Small(snapshot.Weather.Share * StrengthSteps)),
            Flares = [.. snapshot.Flares.Select(flare => new WireFlare(Shot(flare.Position.X), Shot(flare.Position.Y), Shot(flare.Position.Z), Small(flare.Strength * StrengthSteps)))],
            Bridges = [.. snapshot.Bridges.Select(work => new WireBridge(work.Bridge, (byte)work.Deed, work.Progress < 1 ? Math.Min((byte)(StrengthSteps - 1), Small(work.Progress * StrengthSteps)) : (byte)StrengthSteps, work.IsIdle))],
            Planned = [.. snapshot.Planned.Select(work => new WirePlanned((ushort)work.X, (ushort)work.Z, (byte)work.Kind, work.Plan, work.IsIdle))],
        };
    }

    /// <summary>All four settings fit into one byte, with two bits each. The highest value, which no formation has, stands for an enemy.</summary>
    private const byte NoConduct = 0xff;

    private static byte ToWire(Conduct? conduct) => conduct is not { } known ? NoConduct
        : (byte)((int)known.Formation << 6 | (int)known.Approach << 4 | (int)known.Freedom << 2 | (int)known.FireRule);

    private static Conduct? ToConduct(byte wire) => wire == NoConduct ? null
        : new Conduct(Known<Formation>((byte)(wire >> 6)), Known<Approach>((byte)(wire >> 4 & 3)), Known<Freedom>((byte)(wire >> 2 & 3)), Known<FireRule>((byte)(wire & 3)));

    /// <summary>Adds the events of the snapshot to the list. Texts that are new get their number here.</summary>
    public static void ToWire(Snapshot snapshot, List<WireEvent> events, TextTable texts)
    {
        foreach (var simEvent in snapshot.Events)
        {
            switch (simEvent)
            {
                case ShotEvent shot:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Shot, shot.SoldierId, (byte)shot.Weapon, shot.HitSomeone,
                        Shot(shot.From.X), Shot(shot.From.Y), Shot(shot.From.Z), Shot(shot.To.X), Shot(shot.To.Y), Shot(shot.To.Z)));
                    break;
                case CasualtyEvent casualty:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Casualty, casualty.SoldierId, (byte)casualty.Wound, false, 0, 0, 0, 0, 0, 0));
                    break;
                case CallEvent call:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Call, call.SoldierId, 0, false, 0, 0, 0, 0, 0, 0, texts.NumberOf(call.Text)));
                    break;
                case RadioEvent report:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Radio, report.SoldierId, 0, false, 0, 0, 0, 0, 0, 0, texts.NumberOf(report.Text), (report.ToSquad ?? -1) + 1));
                    break;
                case NewsEvent news:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.News, news.Player, (byte)news.News, false,
                        Shot(news.Place.X), Shot(news.Place.Y), 0, 0, 0, 0));
                    break;
                case GrenadeEvent grenade:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Grenade, grenade.SoldierId, Small(grenade.Seconds * FlightSteps), false,
                        Shot(grenade.From.X), Shot(grenade.From.Y), Shot(grenade.From.Z), Shot(grenade.To.X), Shot(grenade.To.Y), Shot(grenade.To.Z)));
                    break;
                case RocketEvent rocket:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Rocket, rocket.SoldierId, Small(rocket.Seconds * FlightSteps), false,
                        Shot(rocket.From.X), Shot(rocket.From.Y), Shot(rocket.From.Z), Shot(rocket.To.X), Shot(rocket.To.Y), Shot(rocket.To.Z)));
                    break;
                case MortarEvent bomb:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Mortar, bomb.SoldierId, Small(bomb.Seconds * FlightSteps), false,
                        Shot(bomb.From.X), Shot(bomb.From.Y), Shot(bomb.From.Z), Shot(bomb.To.X), Shot(bomb.To.Y), Shot(bomb.To.Z)));
                    break;
                case CannonEvent shell:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Cannon, shell.SoldierId, Small(shell.Seconds * FlightSteps), shell.IsAutomatic,
                        Shot(shell.From.X), Shot(shell.From.Y), Shot(shell.From.Z), Shot(shell.To.X), Shot(shell.To.Y), Shot(shell.To.Z)));
                    break;
                case ArmourEvent armour:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Armour, -1, armour.IsThrough ? (byte)1 : (byte)0, false,
                        Shot(armour.Position.X), Shot(armour.Position.Y), Shot(armour.Position.Z), 0, 0, 0));
                    break;
                case IncomingEvent shell:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Incoming, -1, Small(shell.Seconds * FlightSteps), false,
                        Shot(shell.Position.X), Shot(shell.Position.Y), Shot(shell.Position.Z), 0, 0, 0));
                    break;
                case ThrownEvent thrown:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Thrown, thrown.SoldierId, Small(thrown.Force * ForceSteps), false,
                        Shot(thrown.From.X), Shot(thrown.From.Y), Shot(thrown.From.Z), Shot(thrown.To.X), Shot(thrown.To.Y), Shot(thrown.To.Z),
                        BlastX: Shot(thrown.BlastPosition.X), BlastY: Shot(thrown.BlastPosition.Y), BlastZ: Shot(thrown.BlastPosition.Z)));
                    break;
                case BlastEvent blast:
                    events.Add(new WireEvent(snapshot.Tick, WireEventKind.Blast, -1, (byte)blast.Explosive, false,
                        Shot(blast.Position.X), Shot(blast.Position.Y), Shot(blast.Position.Z), 0, 0, 0));
                    break;
            }
        }
    }

    /// <summary>Back to what the view works with. Fails when the host sent a value no enum knows.</summary>
    public static Snapshot ToSnapshot(WireSnapshot wire, IEnumerable<WireEvent> events, TextTable texts)
    {
        var soldiers = new SoldierState[wire.Soldiers.Length];
        for (var i = 0; i < soldiers.Length; i++) soldiers[i] = ToState(wire.Soldiers[i], texts);
        var squads = new SquadState[wire.Squads.Length];
        for (var i = 0; i < squads.Length; i++)
        {
            var squad = wire.Squads[i];
            squads[i] = new SquadState(squad.Id, squad.Player, Known<SquadType>(squad.Type), Known<Formation>(squad.Formation),
                Known<Drill>(squad.Drill), texts.TextOf(squad.Trouble), ToPlan(squad.Plan), ToConduct(squad.Conduct), ToSteps(squad.Next));
        }
        var suspicions = new Suspicion[wire.Suspicions.Length];
        for (var i = 0; i < suspicions.Length; i++)
        {
            var suspicion = wire.Suspicions[i];
            suspicions[i] = new Suspicion(Known<ContactKind>(suspicion.Kind),
                new Vector2(suspicion.X, suspicion.Y) / PlaceSteps, suspicion.Uncertainty / PlaceSteps);
        }
        var smoke = new SmokeState[wire.Smoke.Length];
        for (var i = 0; i < smoke.Length; i++)
        {
            var cloud = wire.Smoke[i];
            smoke[i] = new SmokeState(new Vector3(cloud.X, cloud.Y, cloud.Z) / ShotSteps, cloud.Radius / PlaceSteps, cloud.Strength / StrengthSteps);
        }
        var works = new WorkState[wire.Works.Length];
        for (var i = 0; i < works.Length; i++)
        {
            var work = wire.Works[i];
            works[i] = new WorkState(work.X, work.Z, Known<WorkKind>((byte)(work.Kind & (1 << OwnerShift) - 1)), work.Progress / StrengthSteps, work.Kind >> OwnerShift);
        }
        var wrecks = new WreckState[wire.Wrecks.Length];
        for (var i = 0; i < wrecks.Length; i++)
        {
            var wreck = wire.Wrecks[i];
            wrecks[i] = new WreckState(wreck.X, wreck.Z, Known<WreckKind>(wreck.Kind), wreck.Damage / StrengthSteps);
        }
        var missions = new MissionState[wire.Missions.Length];
        for (var i = 0; i < missions.Length; i++)
        {
            var mission = wire.Missions[i];
            var values = mission.Tasks.Values;
            var tasks = new MissionTask[values.Length / WireTasks.ValuesPerTask];
            for (var t = 0; t < tasks.Length; t++)
            {
                var at = t * WireTasks.ValuesPerTask;
                tasks[t] = new MissionTask(values[at], Known<MissionRole>((byte)Math.Clamp(values[at + 1], 0, byte.MaxValue)),
                    new Vector2(values[at + 2], values[at + 3]) / PlaceSteps);
            }
            missions[i] = new MissionState(mission.Id, Known<MissionKind>(mission.Kind), ToRoute(mission.Points), mission.Radius / PlaceSteps,
                (short)mission.Facing / AngleSteps, texts.TextOf(mission.Status), tasks);
        }
        return new Snapshot(wire.Tick, soldiers, squads, suspicions, smoke, works, wrecks, missions, [.. events.Select(simEvent => ToEvent(simEvent, texts))])
        {
            Operation = wire.Operation?.ToState(),
            Air = wire.Air.ToState(),
            Vehicles = [.. wire.Vehicles.Select(WireVehicles.ToState)],
            Bridges = [.. wire.Bridges.Select(work => new BridgeWork(work.Bridge, Known<Deed>(work.Deed), work.Progress / StrengthSteps, work.IsIdle))],
            Weather = new WeatherState(Known<Weather>(wire.Weather.Now), Known<Weather>(wire.Weather.Next), wire.Weather.Share / StrengthSteps),
            Flares = [.. wire.Flares.Select(flare => new FlareState(new Vector3(flare.X, flare.Y, flare.Z) / ShotSteps, flare.Strength / StrengthSteps))],
            Planned = [.. wire.Planned.Select(work => new PlannedWork(work.X, work.Z, Known<WorkKind>(work.Kind), work.Plan, work.IsIdle))],
        };
    }

    /// <summary>True when every text of the snapshot and of its events has arrived.</summary>
    public static bool HasAllTexts(WireSnapshot wire, IEnumerable<WireEvent> events, TextTable texts)
    {
        foreach (var simEvent in events)
            if (!texts.Knows(simEvent.Text)) return false;
        foreach (var soldier in wire.Soldiers)
            if (!texts.Knows(soldier.Doing)) return false;
        foreach (var squad in wire.Squads)
            if (!texts.Knows(squad.Trouble)) return false;
        foreach (var mission in wire.Missions)
            if (!texts.Knows(mission.Status)) return false;
        return true;
    }

    /// <summary>
    /// How high or low a man stands, in one byte: up to two metres down into a hole by the centimetre,
    /// and above that the way up to the next floor of a house.
    /// </summary>
    private static byte Level(float lift) => lift <= 0 ? Math.Min(DeepestStep, Small(-lift * HeightSteps))
        : (byte)(DeepestStep + Math.Clamp((int)MathF.Round(lift / Building.StoreyHeight * StairSteps), 1, StairSteps));

    private static float LiftOf(byte level) => level <= DeepestStep ? -level / HeightSteps : (level - DeepestStep) * Building.StoreyHeight / StairSteps;

    private const byte DeepestStep = 200;
    private const int StairSteps = byte.MaxValue - DeepestStep;

    private static WireSoldier ToWire(in SoldierState soldier, TextTable texts)
    {
        var details = soldier.Details;
        return new WireSoldier(
            soldier.Id, soldier.SquadId, (byte)soldier.Player, (byte)soldier.Weapon,
            Place(soldier.Position.X), Place(soldier.Position.Y), Angle(soldier.Facing),
            (byte)soldier.Stance, Small(soldier.Height * HeightSteps), (byte)soldier.Activity, (byte)soldier.Wound,
            details is not null,
            Place(details?.Destination.X ?? 0), Place(details?.Destination.Y ?? 0),
            (byte)(details?.Pressure ?? 0), (byte)(details?.Spirit ?? 0), Small((details?.Stamina ?? 0) * StaminaSteps),
            details?.IsBleeding ?? false, Math.Max(0, details?.Rounds ?? 0), Math.Max(0, details?.SpareMagazines ?? 0),
            texts.NumberOf(details?.Doing),
            // Zero stands for a man who does nothing in particular.
            details?.Action is { } action ? (byte)(action + 1) : (byte)0,
            Level(soldier.Lift), (byte)soldier.Gesture,
            (byte)soldier.Gear, Math.Max(0, details?.GearLeft ?? 0),
            details?.IsTended ?? false, soldier.IsAboard, details?.GoesUpstairs ?? false, (byte)(details?.Experience ?? 0), soldier.KnockedDown,
            (byte)soldier.Rest, soldier.Rest == Rest.None ? (byte)0 : Small(soldier.RestHeight * RestSteps));
    }

    private static SoldierState ToState(in WireSoldier soldier, TextTable texts)
    {
        var details = soldier.IsOwn
            ? new SoldierDetails(
                new Vector2(soldier.DestinationX, soldier.DestinationY) / PlaceSteps,
                Known<Pressure>(soldier.Pressure), Known<Spirit>(soldier.Spirit), soldier.Stamina / StaminaSteps,
                soldier.IsBleeding, soldier.Rounds, soldier.SpareMagazines, texts.TextOf(soldier.Doing),
                soldier.Action == 0 ? null : Known<ActionKind>((byte)(soldier.Action - 1)), soldier.GearLeft, soldier.IsTended, soldier.GoesUpstairs, Known<Experience>(soldier.Experience))
            : null;
        // Angles come back between -π and π, as the simulation gives them.
        return new SoldierState(
            soldier.Id, soldier.SquadId, soldier.Player, Known<WeaponType>(soldier.Weapon),
            new Vector2(soldier.X, soldier.Y) / PlaceSteps, (short)soldier.Facing / AngleSteps,
            Known<Stance>(soldier.Stance), soldier.Height / HeightSteps, Known<Activity>(soldier.Activity),
            Known<Wound>(soldier.Wound), details, LiftOf(soldier.Level), Known<Gesture>(soldier.Gesture), Known<GearType>(soldier.Gear), soldier.IsAboard, soldier.IsDown,
            Known<Rest>(soldier.Rest), soldier.RestHeight / RestSteps);
    }

    private static WirePlan ToWire(SquadPlan? plan) => plan is null ? default : new WirePlan(
        true, plan.Deed is { } deed ? (byte)(deed + 1) : (byte)0,
        plan.Aim is not null, Place(plan.Aim?.X ?? 0), Place(plan.Aim?.Y ?? 0),
        plan.Goal is not null, Place(plan.Goal?.X ?? 0), Place(plan.Goal?.Y ?? 0),
        Angle(plan.Facing), (byte)plan.Approach, ToWire(plan.Way));

    private static SquadPlan? ToPlan(in WirePlan wire) => !wire.Exists ? null : new SquadPlan(
        ToRoute(wire.Way), wire.Deed == 0 ? null : Known<Deed>((byte)(wire.Deed - 1)),
        wire.HasAim ? new Vector2(wire.AimX, wire.AimY) / PlaceSteps : null,
        wire.HasGoal ? new Vector2(wire.GoalX, wire.GoalY) / PlaceSteps : null,
        (short)wire.Facing / AngleSteps, Known<Approach>(wire.Approach));

    private static WireSteps ToWire(QueuedStep[]? steps) => steps is null ? default : new WireSteps(
        [.. steps.Take(WireSteps.MostSteps).SelectMany(step => new int[] { (int)step.Kind, step.Detail, step.Place is null ? 0 : 1, Place(step.Place?.X ?? 0), Place(step.Place?.Y ?? 0) })]);

    private static QueuedStep[]? ToSteps(WireSteps wire)
    {
        if (wire.Values.Length == 0) return null;
        var steps = new QueuedStep[wire.Values.Length / WireSteps.ValuesPerStep];
        for (var i = 0; i < steps.Length; i++)
        {
            var values = wire.Values.Slice(i * WireSteps.ValuesPerStep, WireSteps.ValuesPerStep);
            steps[i] = new QueuedStep(Known<StepKind>((byte)values[0]), (byte)values[1], values[2] == 0 ? null : new Vector2(values[3], values[4]) / PlaceSteps);
        }
        return steps;
    }

    private static WireRoute ToWire(Vector2[] route)
    {
        var points = new ushort[2 * Math.Min(route.Length, WireRoute.MostPoints)];
        for (var i = 0; i < points.Length; i += 2) (points[i], points[i + 1]) = (Place(route[i / 2].X), Place(route[i / 2].Y));
        return new WireRoute(points);
    }

    private static Vector2[] ToRoute(WireRoute wire)
    {
        var route = new Vector2[wire.Points.Length / 2];
        for (var i = 0; i < route.Length; i++) route[i] = new Vector2(wire.Points[2 * i], wire.Points[2 * i + 1]) / PlaceSteps;
        return route;
    }

    private static SimEvent ToEvent(WireEvent wire, TextTable texts) => wire.Kind switch
    {
        WireEventKind.Shot => new ShotEvent(wire.Soldier, Known<WeaponType>(wire.Detail),
            new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps, new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Hit),
        WireEventKind.Casualty => new CasualtyEvent(wire.Soldier, Known<Wound>(wire.Detail)),
        WireEventKind.Call => new CallEvent(wire.Soldier, texts.TextOf(wire.Text) ?? ""),
        WireEventKind.Radio => new RadioEvent(wire.Soldier, texts.TextOf(wire.Text) ?? "", wire.ToSquad == 0 ? null : wire.ToSquad - 1),
        WireEventKind.Grenade => new GrenadeEvent(wire.Soldier, new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps,
            new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Detail / FlightSteps),
        WireEventKind.Rocket => new RocketEvent(wire.Soldier, new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps,
            new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Detail / FlightSteps),
        WireEventKind.Mortar => new MortarEvent(wire.Soldier, new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps,
            new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Detail / FlightSteps),
        WireEventKind.Cannon => new CannonEvent(wire.Soldier, new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps,
            new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Detail / FlightSteps, wire.Hit),
        WireEventKind.Armour => new ArmourEvent(new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps, wire.Detail != 0),
        WireEventKind.Incoming => new IncomingEvent(new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps, wire.Detail / FlightSteps),
        WireEventKind.Blast => new BlastEvent(new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps, Known<Explosive>(wire.Detail)),
        WireEventKind.Thrown => new ThrownEvent(wire.Soldier, new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps,
            new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, new Vector3(wire.BlastX, wire.BlastY, wire.BlastZ) / ShotSteps, wire.Detail / ForceSteps),
        WireEventKind.News => new NewsEvent(wire.Soldier, Known<News>(wire.Detail), new Vector2(wire.FromX, wire.FromY) / ShotSteps),
        _ => throw new WireException($"Unknown event {wire.Kind}."),
    };

    private static ushort Place(float metres) => (ushort)Whole(metres * PlaceSteps, 0, ushort.MaxValue);

    private static short Shot(float metres) => (short)Whole(metres * ShotSteps, short.MinValue, short.MaxValue);

    private static byte Small(float value) => (byte)Whole(value, 0, byte.MaxValue);

    internal static ushort Angle(float radians) => (ushort)(Whole(radians * AngleSteps, int.MinValue / 2, int.MaxValue / 2) & 0xFFFF);

    private static int Whole(float value, int least, int most) =>
        float.IsNaN(value) ? Math.Max(0, least) : (int)Math.Clamp(MathF.Round(value), least, most);

    private static bool IsRising<T>(T[] items, Func<T, int> number)
    {
        for (var i = 1; i < items.Length; i++)
            if (number(items[i]) <= number(items[i - 1])) return false;
        return true;
    }

    public static T Known<T>(byte value) where T : struct, Enum =>
        value < EnumSize<T>.Count ? EnumSize<T>.Values[value] : throw new WireException($"{typeof(T).Name} has no value {value}.");

    /// <summary>The enums of the simulation count up from 0 without gaps.</summary>
    private static class EnumSize<T> where T : struct, Enum
    {
        public static readonly T[] Values = Enum.GetValues<T>();
        public static readonly int Count = Values.Length;
    }
}
