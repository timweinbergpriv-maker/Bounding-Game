using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

/// <summary>Owner and taker are one more than the player, 0 stands for nobody.</summary>
internal readonly record struct WireSite(ushort X, ushort Y, ushort Radius, byte Kind, byte Owner, byte Taker, byte Progress, bool IsLinked, bool IsWatched);

internal readonly record struct WireStructure(
    int Id, byte Player, byte Kind, ushort X, ushort Z, byte Width, byte Depth, byte Height, byte Built,
    SquadQueue Queue, byte Trained, bool IsDamaged, byte Stock, bool IsLinked, byte Wanted, bool IsWaiting);

/// <summary>The load travels in tenths.</summary>
internal readonly record struct WireTruck(int Id, byte Player, ushort X, ushort Y, ushort Facing, ushort Load, bool IsHeld, bool IsWreck);

/// <summary>Patient is one more than the number of the man on it, 0 stands for nobody.</summary>
internal readonly record struct WireStretcher(int Id, byte Player, ushort X, ushort Y, ushort Facing, int Patient, bool IsCarried);

/// <summary>The guns off the map: whole seconds until they are ready, and the call they work on in tenths of a second. Kind is one more than the kind, 0 stands for no call.</summary>
internal readonly record struct WireArtillery(byte ReadyIn, byte Kind, ushort X, ushort Y, byte Phase, byte Seconds, byte Left, bool IsWatched, bool IsHeld)
{
    private const float Tenths = 10;

    public static WireArtillery ToWire(ArtilleryState state)
    {
        // Rounded up, so that they never seem ready too soon.
        var readyIn = (byte)WireOperation.Whole(MathF.Ceiling(state.ReadyIn), 255);
        return state.Mission is not { } mission ? new WireArtillery(readyIn, 0, 0, 0, 0, 0, 0, false, false)
            : new WireArtillery(readyIn, (byte)(mission.Kind + 1), WireOperation.Place(mission.Target.X), WireOperation.Place(mission.Target.Y), (byte)mission.Phase,
                (byte)WireOperation.Whole(mission.Seconds * Tenths, 255), (byte)WireOperation.Whole(mission.Left, 255), mission.IsWatched, mission.IsHeld);
    }

    public ArtilleryState ToState() => new(ReadyIn, Kind == 0 ? null
        : new FireMissionState(WireForm.Known<FireKind>((byte)(Kind - 1)), new Vector2(X, Y) / WireForm.PlaceSteps, WireForm.Known<FirePhase>(Phase), Seconds / Tenths, Left, IsWatched, IsHeld));

    public void Write(ByteWriter writer)
    {
        writer.Byte(ReadyIn);
        writer.Byte(Kind);
        if (Kind == 0) return;
        writer.Fixed16(X);
        writer.Fixed16(Y);
        writer.Byte(Phase);
        writer.Byte(Seconds);
        writer.Byte(Left);
        writer.Flag(IsWatched);
        writer.Flag(IsHeld);
    }

    public static WireArtillery Read(ref ByteReader reader)
    {
        var (readyIn, kind) = (reader.Byte(), reader.Byte());
        return kind == 0 ? new WireArtillery(readyIn, 0, 0, 0, 0, 0, 0, false, false)
            : new WireArtillery(readyIn, kind, reader.Fixed16(), reader.Fixed16(), reader.Byte(), reader.Byte(), reader.Byte(), reader.Flag(), reader.Flag());
    }
}

/// <summary>How the operation ended. It is there only once it is over.</summary>
internal sealed record WireResult(int Tick, SideResult[] Sides)
{
    private const int MostSides = 8;

    public bool Equals(WireResult? other) => other is not null && Tick == other.Tick && Sides.AsSpan().SequenceEqual(other.Sides);

    public override int GetHashCode() => HashCode.Combine(Tick, Sides.Length);

    public void Write(ByteWriter writer)
    {
        writer.UInt(Tick);
        writer.UInt(Sides.Length);
        foreach (var side in Sides)
        {
            writer.UInt(side.Squads);
            writer.UInt(side.Men);
            writer.UInt(side.Out);
            writer.UInt(side.Dead);
            writer.UInt(side.VehiclesLost);
            writer.UInt(side.LorriesLost);
            writer.UInt(side.Sites);
            writer.UInt(side.Captured);
        }
    }

    public static WireResult Read(ref ByteReader reader)
    {
        var tick = reader.UInt(int.MaxValue);
        var sides = new SideResult[reader.UInt(MostSides)];
        for (var i = 0; i < sides.Length; i++)
            sides[i] = new SideResult(Number(ref reader), Number(ref reader), Number(ref reader), Number(ref reader), Number(ref reader), Number(ref reader), Number(ref reader), Number(ref reader));
        return new WireResult(tick, sides);

        static int Number(ref ByteReader reader) => reader.UInt(int.MaxValue);
    }
}

/// <summary>How a defence stands. Of the time left only whole seconds travel.</summary>
internal sealed record WireDefence(ushort Wave, ushort Waves, byte Phase, ushort SecondsLeft, ushort Fallen, (ushort X, ushort Y)[] Axes)
{
    public const int MostAxes = 16;

    public bool Equals(WireDefence? other) => other is not null
        && (Wave, Waves, Phase, SecondsLeft, Fallen) == (other.Wave, other.Waves, other.Phase, other.SecondsLeft, other.Fallen)
        && Axes.AsSpan().SequenceEqual(other.Axes);

    public override int GetHashCode() => HashCode.Combine(Wave, Waves, Phase, SecondsLeft, Fallen, Axes.Length);
}

/// <summary>
/// The operation as it travels. The figures, the lorries and the stretchers change all the time and are always sent; sites,
/// structures and roads are sent only when they differ from the baseline.
/// </summary>
internal sealed record WireOperation(
    ushort Supply, ushort Inflow, ushort Men, ushort MenLimit, byte Support, byte EnemySupport, bool IsBaseLinked,
    byte BaseFall, byte EnemyBaseFall, byte Winner, byte Ending, WireResult? Result, WireDefence? Defence,
    WireSite[] Sites, WireStructure[] Structures, byte[] Roads, WireTruck[] Trucks, WireStretcher[] Stretchers, WireArtillery Artillery, VictoryRules Victory)
{
    public const int MostSites = 256;
    public const int LongestQueue = 64;
    public const int MostTrucks = 1024;
    public const int MostStretchers = 1024;
    private const float LoadSteps = 10;
    public const int MostStructures = 1024;
    public const int MostRoadPoints = 1 << 16;

    /// <summary>The size of the armies shares a byte with the ending.</summary>
    private const int ForceShift = 4;

    private const float SupportSteps = 2;
    private const float ShareSteps = 255;
    private const float HeightSteps = 20;

    public bool Equals(WireOperation? other) => other is not null
        && (Supply, Inflow, Men, MenLimit, Support, EnemySupport, IsBaseLinked, BaseFall, EnemyBaseFall, Winner, Ending)
            == (other.Supply, other.Inflow, other.Men, other.MenLimit, other.Support, other.EnemySupport, other.IsBaseLinked,
                other.BaseFall, other.EnemyBaseFall, other.Winner, other.Ending)
        && Result == other.Result
        && Defence == other.Defence
        && Sites.AsSpan().SequenceEqual(other.Sites) && Structures.AsSpan().SequenceEqual(other.Structures)
        && Roads.AsSpan().SequenceEqual(other.Roads) && Trucks.AsSpan().SequenceEqual(other.Trucks)
        && Stretchers.AsSpan().SequenceEqual(other.Stretchers) && Artillery == other.Artillery && Victory == other.Victory;

    public override int GetHashCode() => HashCode.Combine(Supply, Men, Sites.Length, Structures.Length, Roads.Length);

    public static WireOperation? ToWire(OperationState? state)
    {
        if (state is null) return null;
        var sites = new WireSite[state.Sites.Length];
        for (var i = 0; i < sites.Length; i++)
        {
            var site = state.Sites[i];
            sites[i] = new WireSite(Place(site.Position.X), Place(site.Position.Y), Place(site.Radius), (byte)site.Kind,
                Player(site.Owner), Player(site.Taker), Share(site.Progress), site.IsLinked, site.IsWatched);
        }
        var structures = new WireStructure[state.Structures.Length];
        for (var i = 0; i < structures.Length; i++)
        {
            var structure = state.Structures[i];
            structures[i] = new WireStructure(structure.Id, (byte)structure.Player, (byte)structure.Kind,
                (ushort)Whole(structure.X, ushort.MaxValue), (ushort)Whole(structure.Z, ushort.MaxValue),
                (byte)Whole(structure.Width, 255), (byte)Whole(structure.Depth, 255), (byte)Whole(structure.Height * HeightSteps, 255),
                Share(structure.Built), structure.Queue, Share(structure.Trained), structure.IsDamaged,
                (byte)Whole(structure.Stock, 255), structure.IsLinked, (byte)Whole(structure.Wanted, 255), structure.IsWaiting);
        }
        var trucks = new WireTruck[state.Trucks.Length];
        for (var i = 0; i < trucks.Length; i++)
        {
            var truck = state.Trucks[i];
            trucks[i] = new WireTruck(truck.Id, (byte)truck.Player, Place(truck.Position.X), Place(truck.Position.Y),
                WireForm.Angle(truck.Facing), (ushort)Whole(truck.Load * LoadSteps, ushort.MaxValue), truck.IsHeld, truck.IsWreck);
        }
        var stretchers = new WireStretcher[state.Stretchers.Length];
        for (var i = 0; i < stretchers.Length; i++)
        {
            var stretcher = state.Stretchers[i];
            stretchers[i] = new WireStretcher(stretcher.Id, (byte)stretcher.Player, Place(stretcher.Position.X), Place(stretcher.Position.Y),
                WireForm.Angle(stretcher.Facing), stretcher.PatientId + 1, stretcher.IsCarried);
        }
        return new WireOperation(
            (ushort)Whole(state.Supply, ushort.MaxValue), (ushort)Whole(state.Inflow, ushort.MaxValue),
            (ushort)Whole(state.Men, ushort.MaxValue), (ushort)Whole(state.MenLimit, ushort.MaxValue),
            (byte)Whole(state.Support * SupportSteps, 255), (byte)Whole(state.EnemySupport * SupportSteps, 255), state.IsBaseLinked,
            Share(state.BaseFall), Share(state.EnemyBaseFall), Player(state.Winner), (byte)((byte)state.Force << ForceShift | (byte)state.Ending),
            state.Result is { } result ? new WireResult(result.Tick, result.Sides) : null, ToWire(state.Defence), sites, structures, state.Roads, trucks, stretchers,
            WireArtillery.ToWire(state.Artillery), state.Victory);
    }

    private static WireDefence? ToWire(DefenceState? state) => state is null ? null : new WireDefence(
        (ushort)Whole(state.Wave, ushort.MaxValue), (ushort)Whole(state.Waves, ushort.MaxValue), (byte)state.Phase,
        (ushort)Whole(state.SecondsLeft, ushort.MaxValue), (ushort)Whole(state.Fallen, ushort.MaxValue),
        [.. state.Axes.Select(axis => (Place(axis.X), Place(axis.Y)))]);

    /// <summary>Back to what the view works with. Fails when the host sent a value no enum knows.</summary>
    public OperationState ToState()
    {
        var sites = new SiteState[Sites.Length];
        for (var i = 0; i < sites.Length; i++)
        {
            var site = Sites[i];
            sites[i] = new SiteState(new Vector2(site.X, site.Y) / WireForm.PlaceSteps, site.Radius / WireForm.PlaceSteps,
                WireForm.Known<SiteKind>(site.Kind), site.Owner - 1, site.Taker - 1, site.Progress / ShareSteps, site.IsLinked, site.IsWatched);
        }
        var structures = new StructureState[Structures.Length];
        for (var i = 0; i < structures.Length; i++)
        {
            var structure = Structures[i];
            structures[i] = new StructureState(structure.Id, structure.Player, WireForm.Known<StructureKind>(structure.Kind),
                structure.X, structure.Z, structure.Width, structure.Depth, structure.Height / HeightSteps, structure.Built / ShareSteps,
                structure.Queue, structure.Trained / ShareSteps, structure.IsDamaged, structure.Stock, structure.IsLinked, structure.Wanted, structure.IsWaiting);
        }
        var trucks = new TruckState[Trucks.Length];
        for (var i = 0; i < trucks.Length; i++)
        {
            var truck = Trucks[i];
            // Angles come back between -π and π, as the simulation gives them.
            trucks[i] = new TruckState(truck.Id, truck.Player, new Vector2(truck.X, truck.Y) / WireForm.PlaceSteps,
                (short)truck.Facing / WireForm.AngleSteps, truck.Load / LoadSteps, truck.IsHeld, truck.IsWreck);
        }
        var stretchers = new StretcherState[Stretchers.Length];
        for (var i = 0; i < stretchers.Length; i++)
        {
            var stretcher = Stretchers[i];
            stretchers[i] = new StretcherState(stretcher.Id, stretcher.Player, new Vector2(stretcher.X, stretcher.Y) / WireForm.PlaceSteps,
                (short)stretcher.Facing / WireForm.AngleSteps, stretcher.Patient - 1, stretcher.IsCarried);
        }
        return new OperationState(Supply, Inflow, Men, MenLimit, Support / SupportSteps, EnemySupport / SupportSteps, IsBaseLinked,
            BaseFall / ShareSteps, EnemyBaseFall / ShareSteps, sites, structures, Roads, Winner - 1, WireForm.Known<Ending>((byte)(Ending & (1 << ForceShift) - 1)))
        {
            Force = WireForm.Known<ForceSize>((byte)(Ending >> ForceShift)),
            Trucks = trucks,
            Stretchers = stretchers,
            Artillery = Artillery.ToState(),
            Victory = Victory with { Goal = WireForm.Known<VictoryGoal>((byte)Victory.Goal) },
            Result = Result is { } result ? new OperationResult(result.Tick, result.Sides) : null,
            Defence = Defence is not { } defence ? null : new DefenceState(defence.Wave, defence.Waves, WireForm.Known<WavePhase>(defence.Phase),
                defence.SecondsLeft, [.. defence.Axes.Select(axis => new Vector2(axis.X, axis.Y) / WireForm.PlaceSteps)], defence.Fallen),
        };
    }

    public static void Write(ByteWriter writer, WireOperation? now, WireOperation? before)
    {
        writer.Flag(now is not null);
        if (now is null) return;
        writer.UInt(now.Supply);
        writer.UInt(now.Inflow);
        writer.UInt(now.Men);
        writer.UInt(now.MenLimit);
        writer.Byte(now.Support);
        writer.Byte(now.EnemySupport);
        writer.Flag(now.IsBaseLinked);
        writer.Byte(now.BaseFall);
        writer.Byte(now.EnemyBaseFall);
        writer.Byte(now.Winner);
        writer.Byte(now.Ending);
        now.Artillery.Write(writer);
        writer.Byte((byte)now.Victory.Goal);
        writer.UInt(now.Victory.BaseSeconds);
        writer.Byte((byte)now.Victory.SupportMinutes);
        writer.Byte((byte)now.Victory.LimitMinutes);
        writer.Flag(now.Result is not null);
        now.Result?.Write(writer);
        writer.Flag(now.Defence is not null);
        if (now.Defence is { } defence)
        {
            writer.UInt(defence.Wave);
            writer.UInt(defence.Waves);
            writer.Byte(defence.Phase);
            writer.UInt(defence.SecondsLeft);
            writer.UInt(defence.Fallen);
            writer.UInt(defence.Axes.Length);
            foreach (var (x, y) in defence.Axes)
            {
                writer.Fixed16(x);
                writer.Fixed16(y);
            }
        }
        writer.UInt(now.Trucks.Length);
        foreach (var truck in now.Trucks)
        {
            writer.UInt(truck.Id);
            writer.Byte(truck.Player);
            writer.Fixed16(truck.X);
            writer.Fixed16(truck.Y);
            writer.Fixed16(truck.Facing);
            writer.UInt(truck.Load);
            writer.Flag(truck.IsHeld);
            writer.Flag(truck.IsWreck);
        }
        writer.UInt(now.Stretchers.Length);
        foreach (var stretcher in now.Stretchers)
        {
            writer.UInt(stretcher.Id);
            writer.Byte(stretcher.Player);
            writer.Fixed16(stretcher.X);
            writer.Fixed16(stretcher.Y);
            writer.Fixed16(stretcher.Facing);
            writer.UInt(stretcher.Patient);
            writer.Flag(stretcher.IsCarried);
        }

        var isSame = before is not null && now.Sites.AsSpan().SequenceEqual(before.Sites);
        writer.Flag(isSame);
        if (!isSame)
        {
            writer.UInt(now.Sites.Length);
            foreach (var site in now.Sites)
            {
                writer.Fixed16(site.X);
                writer.Fixed16(site.Y);
                writer.Fixed16(site.Radius);
                writer.Byte(site.Kind);
                writer.Byte(site.Owner);
                writer.Byte(site.Taker);
                writer.Byte(site.Progress);
                writer.Flag(site.IsLinked);
                writer.Flag(site.IsWatched);
            }
        }

        isSame = before is not null && now.Structures.AsSpan().SequenceEqual(before.Structures);
        writer.Flag(isSame);
        if (!isSame)
        {
            writer.UInt(now.Structures.Length);
            foreach (var structure in now.Structures)
            {
                writer.UInt(structure.Id);
                writer.Byte(structure.Player);
                writer.Byte(structure.Kind);
                writer.Fixed16(structure.X);
                writer.Fixed16(structure.Z);
                writer.Byte(structure.Width);
                writer.Byte(structure.Depth);
                writer.Byte(structure.Height);
                writer.Byte(structure.Built);
                writer.UInt(structure.Queue.Count);
                foreach (var type in structure.Queue.Types) writer.Byte((byte)type);
                writer.Byte(structure.Trained);
                writer.Flag(structure.IsDamaged);
                writer.Byte(structure.Stock);
                writer.Flag(structure.IsLinked);
                writer.Byte(structure.Wanted);
                writer.Flag(structure.IsWaiting);
            }
        }

        isSame = before is not null && now.Roads.AsSpan().SequenceEqual(before.Roads);
        writer.Flag(isSame);
        if (isSame) return;
        writer.UInt(now.Roads.Length);
        writer.Bytes(now.Roads);
    }

    public static WireOperation? Read(ref ByteReader reader, WireOperation? before)
    {
        if (!reader.Flag()) return null;
        var supply = (ushort)reader.UInt(ushort.MaxValue);
        var inflow = (ushort)reader.UInt(ushort.MaxValue);
        var men = (ushort)reader.UInt(ushort.MaxValue);
        var menLimit = (ushort)reader.UInt(ushort.MaxValue);
        var support = reader.Byte();
        var enemySupport = reader.Byte();
        var isBaseLinked = reader.Flag();
        var baseFall = reader.Byte();
        var enemyBaseFall = reader.Byte();
        var winner = reader.Byte();
        var ending = reader.Byte();
        var artillery = WireArtillery.Read(ref reader);
        var victory = new VictoryRules((VictoryGoal)reader.Byte(), reader.UInt(VictoryRules.LongestBaseSeconds), reader.Byte(), reader.Byte());
        var result = reader.Flag() ? WireResult.Read(ref reader) : null;
        var defence = reader.Flag() ? ReadDefence(ref reader) : null;
        var trucks = new WireTruck[reader.UInt(MostTrucks)];
        for (var i = 0; i < trucks.Length; i++)
            trucks[i] = new WireTruck(reader.UInt(int.MaxValue), reader.Byte(), reader.Fixed16(), reader.Fixed16(), reader.Fixed16(),
                (ushort)reader.UInt(ushort.MaxValue), reader.Flag(), reader.Flag());
        var stretchers = new WireStretcher[reader.UInt(MostStretchers)];
        for (var i = 0; i < stretchers.Length; i++)
            stretchers[i] = new WireStretcher(reader.UInt(int.MaxValue), reader.Byte(), reader.Fixed16(), reader.Fixed16(), reader.Fixed16(),
                reader.UInt(int.MaxValue), reader.Flag());

        var sites = before?.Sites;
        if (!reader.Flag())
        {
            sites = new WireSite[reader.UInt(MostSites)];
            for (var i = 0; i < sites.Length; i++)
                sites[i] = new WireSite(reader.Fixed16(), reader.Fixed16(), reader.Fixed16(), reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte(), reader.Flag(), reader.Flag());
        }

        var structures = before?.Structures;
        if (!reader.Flag())
        {
            structures = new WireStructure[reader.UInt(MostStructures)];
            for (var i = 0; i < structures.Length; i++)
                // The numbers go on counting when buildings are destroyed and built anew.
                structures[i] = new WireStructure(reader.UInt(int.MaxValue), reader.Byte(), reader.Byte(), reader.Fixed16(), reader.Fixed16(),
                    reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte(), ReadQueue(ref reader), reader.Byte(), reader.Flag(),
                    reader.Byte(), reader.Flag(), reader.Byte(), reader.Flag());
        }

        var roads = before?.Roads;
        if (!reader.Flag())
        {
            roads = new byte[reader.UInt(MostRoadPoints)];
            for (var i = 0; i < roads.Length; i++) roads[i] = reader.Byte();
        }

        if (sites is null || structures is null || roads is null) throw new WireException("Operation as before, but there is no before.");
        return new WireOperation(supply, inflow, men, menLimit, support, enemySupport, isBaseLinked, baseFall, enemyBaseFall, winner, ending, result, defence,
            sites, structures, roads, trucks, stretchers, artillery, victory);
    }

    private static WireDefence ReadDefence(ref ByteReader reader)
    {
        var wave = (ushort)reader.UInt(ushort.MaxValue);
        var waves = (ushort)reader.UInt(ushort.MaxValue);
        var phase = reader.Byte();
        var secondsLeft = (ushort)reader.UInt(ushort.MaxValue);
        var fallen = (ushort)reader.UInt(ushort.MaxValue);
        var axes = new (ushort X, ushort Y)[reader.UInt(WireDefence.MostAxes)];
        for (var i = 0; i < axes.Length; i++) axes[i] = (reader.Fixed16(), reader.Fixed16());
        return new WireDefence(wave, waves, phase, secondsLeft, fallen, axes);
    }

    private static SquadQueue ReadQueue(ref ByteReader reader)
    {
        var types = new SquadType[reader.UInt(LongestQueue)];
        for (var i = 0; i < types.Length; i++) types[i] = WireForm.Known<SquadType>(reader.Byte());
        return new SquadQueue(types);
    }

    internal static ushort Place(float metres) => (ushort)Whole(metres * WireForm.PlaceSteps, ushort.MaxValue);

    private static byte Share(float share) => (byte)Whole(share * ShareSteps, 255);

    private static byte Player(int player) => (byte)Whole(player + 1, 255);

    internal static int Whole(float value, int most) => float.IsNaN(value) ? 0 : (int)Math.Clamp(MathF.Round(value), 0, most);
}
