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
    bool IsBleeding, int Rounds, int SpareMagazines, int Doing);

internal readonly record struct WireSquad(int Id, byte Player, byte Type, byte Formation, int Trouble);

internal readonly record struct WireSuspicion(byte Kind, ushort X, ushort Y, ushort Uncertainty);

internal enum WireEventKind : byte
{
    Shot,
    Casualty,
}

/// <summary>Soldier is -1 for a shooter out of sight. Detail is the weapon of a shot or the wound of a casualty.</summary>
internal readonly record struct WireEvent(
    int Tick, WireEventKind Kind, int Soldier, byte Detail, bool Hit,
    short FromX, short FromY, short FromZ, short ToX, short ToY, short ToZ);

/// <summary>Soldiers and squads are in the order of their numbers.</summary>
internal sealed record WireSnapshot(int Tick, WireSoldier[] Soldiers, WireSquad[] Squads, WireSuspicion[] Suspicions);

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
    public const float StaminaSteps = 2;

    private const float AngleSteps = 65536 / MathF.Tau;

    /// <summary>Every kind of event the wire form can carry. Others are left out, and a test says so.</summary>
    public static readonly Type[] KnownEvents = [typeof(ShotEvent), typeof(CasualtyEvent)];

    public static WireSnapshot ToWire(Snapshot snapshot, TextTable texts)
    {
        var soldiers = new WireSoldier[snapshot.Soldiers.Length];
        for (var i = 0; i < soldiers.Length; i++) soldiers[i] = ToWire(snapshot.Soldiers[i], texts);
        var squads = new WireSquad[snapshot.Squads.Length];
        for (var i = 0; i < squads.Length; i++)
        {
            var squad = snapshot.Squads[i];
            squads[i] = new WireSquad(squad.Id, (byte)squad.Player, (byte)squad.Type, (byte)squad.Formation, texts.NumberOf(squad.Trouble));
        }
        var suspicions = new WireSuspicion[snapshot.Suspicions.Length];
        for (var i = 0; i < suspicions.Length; i++)
        {
            var suspicion = snapshot.Suspicions[i];
            suspicions[i] = new WireSuspicion((byte)suspicion.Kind, Place(suspicion.Position.X), Place(suspicion.Position.Y), Place(suspicion.Uncertainty));
        }
        // The codec counts on rising numbers. The simulation reports them that way already.
        if (!IsRising(soldiers, soldier => soldier.Id)) Array.Sort(soldiers, (a, b) => a.Id.CompareTo(b.Id));
        if (!IsRising(squads, squad => squad.Id)) Array.Sort(squads, (a, b) => a.Id.CompareTo(b.Id));
        return new WireSnapshot(snapshot.Tick, soldiers, squads, suspicions);
    }

    public static void ToWire(Snapshot snapshot, List<WireEvent> events)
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
            squads[i] = new SquadState(squad.Id, squad.Player, Known<SquadType>(squad.Type), Known<Formation>(squad.Formation), texts.TextOf(squad.Trouble));
        }
        var suspicions = new Suspicion[wire.Suspicions.Length];
        for (var i = 0; i < suspicions.Length; i++)
        {
            var suspicion = wire.Suspicions[i];
            suspicions[i] = new Suspicion(Known<ContactKind>(suspicion.Kind),
                new Vector2(suspicion.X, suspicion.Y) / PlaceSteps, suspicion.Uncertainty / PlaceSteps);
        }
        return new Snapshot(wire.Tick, soldiers, squads, suspicions, [.. events.Select(ToEvent)]);
    }

    /// <summary>True when every text of the snapshot has arrived.</summary>
    public static bool HasAllTexts(WireSnapshot wire, TextTable texts)
    {
        foreach (var soldier in wire.Soldiers)
            if (!texts.Knows(soldier.Doing)) return false;
        foreach (var squad in wire.Squads)
            if (!texts.Knows(squad.Trouble)) return false;
        return true;
    }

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
            texts.NumberOf(details?.Doing));
    }

    private static SoldierState ToState(in WireSoldier soldier, TextTable texts)
    {
        var details = soldier.IsOwn
            ? new SoldierDetails(
                new Vector2(soldier.DestinationX, soldier.DestinationY) / PlaceSteps,
                Known<Pressure>(soldier.Pressure), Known<Spirit>(soldier.Spirit), soldier.Stamina / StaminaSteps,
                soldier.IsBleeding, soldier.Rounds, soldier.SpareMagazines, texts.TextOf(soldier.Doing))
            : null;
        // Angles come back between -π and π, as the simulation gives them.
        return new SoldierState(
            soldier.Id, soldier.SquadId, soldier.Player, Known<WeaponType>(soldier.Weapon),
            new Vector2(soldier.X, soldier.Y) / PlaceSteps, (short)soldier.Facing / AngleSteps,
            Known<Stance>(soldier.Stance), soldier.Height / HeightSteps, Known<Activity>(soldier.Activity),
            Known<Wound>(soldier.Wound), details);
    }

    private static SimEvent ToEvent(WireEvent wire) => wire.Kind switch
    {
        WireEventKind.Shot => new ShotEvent(wire.Soldier, Known<WeaponType>(wire.Detail),
            new Vector3(wire.FromX, wire.FromY, wire.FromZ) / ShotSteps, new Vector3(wire.ToX, wire.ToY, wire.ToZ) / ShotSteps, wire.Hit),
        WireEventKind.Casualty => new CasualtyEvent(wire.Soldier, Known<Wound>(wire.Detail)),
        _ => throw new WireException($"Unknown event {wire.Kind}."),
    };

    private static ushort Place(float metres) => (ushort)Whole(metres * PlaceSteps, 0, ushort.MaxValue);

    private static short Shot(float metres) => (short)Whole(metres * ShotSteps, short.MinValue, short.MaxValue);

    private static byte Small(float value) => (byte)Whole(value, 0, byte.MaxValue);

    private static ushort Angle(float radians) => (ushort)(Whole(radians * AngleSteps, int.MinValue / 2, int.MaxValue / 2) & 0xFFFF);

    private static int Whole(float value, int least, int most) =>
        float.IsNaN(value) ? Math.Max(0, least) : (int)Math.Clamp(MathF.Round(value), least, most);

    private static bool IsRising<T>(T[] items, Func<T, int> number)
    {
        for (var i = 1; i < items.Length; i++)
            if (number(items[i]) <= number(items[i - 1])) return false;
        return true;
    }

    private static T Known<T>(byte value) where T : struct, Enum =>
        value < EnumSize<T>.Count ? EnumSize<T>.Values[value] : throw new WireException($"{typeof(T).Name} has no value {value}.");

    /// <summary>The enums of the simulation count up from 0 without gaps.</summary>
    private static class EnumSize<T> where T : struct, Enum
    {
        public static readonly T[] Values = Enum.GetValues<T>();
        public static readonly int Count = Values.Length;
    }
}
