using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

/// <summary>The height travels in signed steps like that of smoke, as the ground may lie below zero.</summary>
internal readonly record struct WireDrone(
    int Id, byte Player, byte Kind, byte Phase, ushort X, short Height, ushort Y, ushort Facing, byte Battery);

internal readonly record struct WireJammer(int Squad, ushort X, ushort Y, ushort Radius);

internal readonly record struct WireDroneTeam(int Squad, byte Scouts, byte Strikes);

/// <summary>Drones, jammers and what the teams have left. There are few, and what flies changes all the time, so all is sent.</summary>
internal sealed record WireAir(WireDrone[] Drones, WireJammer[] Jammers, WireDroneTeam[] Teams)
{
    public const int MostDrones = 1024;
    public const int MostTeams = 1024;
    private const float HeightSteps = 32;
    private const float ShareSteps = 255;

    public static readonly WireAir Empty = new([], [], []);

    public bool Equals(WireAir? other) => other is not null && Drones.AsSpan().SequenceEqual(other.Drones)
        && Jammers.AsSpan().SequenceEqual(other.Jammers) && Teams.AsSpan().SequenceEqual(other.Teams);

    public override int GetHashCode() => HashCode.Combine(Drones.Length, Jammers.Length, Teams.Length);

    private bool IsEmpty => Drones.Length + Jammers.Length + Teams.Length == 0;

    public static WireAir ToWire(AirState state) => new(
        [.. state.Drones.Select(drone => new WireDrone(
            drone.Id, (byte)drone.Player, (byte)drone.Kind, (byte)drone.Phase, Place(drone.Position.X),
            (short)Whole(drone.Position.Y * HeightSteps, short.MinValue, short.MaxValue), Place(drone.Position.Z),
            WireForm.Angle(drone.Facing), (byte)Whole(drone.Battery * ShareSteps, 0, 255)))],
        [.. state.Jammers.Select(jammer => new WireJammer(jammer.SquadId, Place(jammer.Position.X), Place(jammer.Position.Y), Place(jammer.Radius)))],
        [.. state.Teams.Select(team => new WireDroneTeam(team.SquadId, (byte)Whole(team.Scouts, 0, 255), (byte)Whole(team.Strikes, 0, 255)))]);

    /// <summary>Back to what the view works with. Fails when the host sent a value no enum knows.</summary>
    public AirState ToState() => IsEmpty ? AirState.Empty : new AirState(
        [.. Drones.Select(drone => new DroneState(
            drone.Id, drone.Player, WireForm.Known<DroneKind>(drone.Kind), WireForm.Known<DronePhase>(drone.Phase),
            new Vector3(drone.X / WireForm.PlaceSteps, drone.Height / HeightSteps, drone.Y / WireForm.PlaceSteps),
            (short)drone.Facing / WireForm.AngleSteps, drone.Battery / ShareSteps))],
        [.. Jammers.Select(jammer => new JammerState(jammer.Squad, new Vector2(jammer.X, jammer.Y) / WireForm.PlaceSteps, jammer.Radius / WireForm.PlaceSteps))],
        [.. Teams.Select(team => new DroneTeamState(team.Squad, team.Scouts, team.Strikes))]);

    public static void Write(ByteWriter writer, WireAir air)
    {
        writer.Flag(!air.IsEmpty);
        if (air.IsEmpty) return;
        writer.UInt(air.Drones.Length);
        foreach (var drone in air.Drones)
        {
            writer.UInt(drone.Id);
            writer.Byte(drone.Player);
            writer.Byte(drone.Kind);
            writer.Byte(drone.Phase);
            writer.Fixed16(drone.X);
            writer.Fixed16((ushort)drone.Height);
            writer.Fixed16(drone.Y);
            writer.Fixed16(drone.Facing);
            writer.Byte(drone.Battery);
        }
        writer.UInt(air.Jammers.Length);
        foreach (var jammer in air.Jammers)
        {
            writer.UInt(jammer.Squad);
            writer.Fixed16(jammer.X);
            writer.Fixed16(jammer.Y);
            writer.Fixed16(jammer.Radius);
        }
        writer.UInt(air.Teams.Length);
        foreach (var team in air.Teams)
        {
            writer.UInt(team.Squad);
            writer.Byte(team.Scouts);
            writer.Byte(team.Strikes);
        }
    }

    public static WireAir Read(ref ByteReader reader)
    {
        if (!reader.Flag()) return Empty;
        var drones = new WireDrone[reader.UInt(MostDrones)];
        for (var i = 0; i < drones.Length; i++)
            drones[i] = new WireDrone(reader.UInt(int.MaxValue), reader.Byte(), reader.Byte(), reader.Byte(),
                reader.Fixed16(), (short)reader.Fixed16(), reader.Fixed16(), reader.Fixed16(), reader.Byte());
        var jammers = new WireJammer[reader.UInt(MostTeams)];
        for (var i = 0; i < jammers.Length; i++)
            jammers[i] = new WireJammer(reader.UInt(int.MaxValue), reader.Fixed16(), reader.Fixed16(), reader.Fixed16());
        var teams = new WireDroneTeam[reader.UInt(MostTeams)];
        for (var i = 0; i < teams.Length; i++) teams[i] = new WireDroneTeam(reader.UInt(int.MaxValue), reader.Byte(), reader.Byte());
        return new WireAir(drones, jammers, teams);
    }

    private static ushort Place(float metres) => (ushort)Whole(metres * WireForm.PlaceSteps, 0, ushort.MaxValue);

    private static int Whole(float value, int least, int most) => float.IsNaN(value) ? 0 : (int)Math.Clamp(MathF.Round(value), least, most);
}
