using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

internal readonly record struct WireVehicle(
    int Id, int Squad, byte Player, byte Type, ushort X, ushort Y, ushort Facing, ushort TurretFacing,
    short Speed, byte Damage, bool IsWreck, byte Aboard, bool IsOpen);

/// <summary>The vehicles a player sees. There are few, so all are sent as soon as one has changed.</summary>
internal static class WireVehicles
{
    public const int Most = 1024;
    private const float SpeedSteps = 64;
    private const float DamageSteps = 255;

    public static WireVehicle ToWire(VehicleState vehicle) => new(
        vehicle.Id, vehicle.SquadId, (byte)vehicle.Player, (byte)vehicle.Type, Place(vehicle.Position.X), Place(vehicle.Position.Y),
        WireForm.Angle(vehicle.Facing), WireForm.Angle(vehicle.TurretFacing),
        (short)Whole(vehicle.Speed * SpeedSteps, short.MinValue, short.MaxValue), (byte)Whole(vehicle.Damage * DamageSteps, 0, 255), vehicle.IsWreck, (byte)vehicle.Aboard, vehicle.IsOpen);

    /// <summary>Back to what the view works with. Fails when the host sent a value no enum knows.</summary>
    public static VehicleState ToState(WireVehicle vehicle) => new(
        vehicle.Id, vehicle.Squad, vehicle.Player, WireForm.Known<VehicleType>(vehicle.Type),
        new Vector2(vehicle.X, vehicle.Y) / WireForm.PlaceSteps,
        (short)vehicle.Facing / WireForm.AngleSteps, (short)vehicle.TurretFacing / WireForm.AngleSteps,
        vehicle.Speed / SpeedSteps, vehicle.Damage / DamageSteps, vehicle.IsWreck, vehicle.Aboard, vehicle.IsOpen);

    public static void Write(ByteWriter writer, WireVehicle[] vehicles)
    {
        writer.UInt(vehicles.Length);
        foreach (var vehicle in vehicles)
        {
            writer.UInt(vehicle.Id);
            writer.UInt(vehicle.Squad);
            writer.Byte(vehicle.Player);
            writer.Byte(vehicle.Type);
            writer.Fixed16(vehicle.X);
            writer.Fixed16(vehicle.Y);
            writer.Fixed16(vehicle.Facing);
            writer.Fixed16(vehicle.TurretFacing);
            writer.Fixed16((ushort)vehicle.Speed);
            writer.Byte(vehicle.Damage);
            writer.Flag(vehicle.IsWreck);
            writer.Byte(vehicle.Aboard);
            writer.Flag(vehicle.IsOpen);
        }
    }

    public static WireVehicle[] Read(ref ByteReader reader)
    {
        var vehicles = new WireVehicle[reader.UInt(Most)];
        for (var i = 0; i < vehicles.Length; i++)
            vehicles[i] = new WireVehicle(reader.UInt(int.MaxValue), reader.UInt(int.MaxValue), reader.Byte(), reader.Byte(),
                reader.Fixed16(), reader.Fixed16(), reader.Fixed16(), reader.Fixed16(), (short)reader.Fixed16(), reader.Byte(), reader.Flag(), reader.Byte(), reader.Flag());
        return vehicles;
    }

    private static ushort Place(float metres) => (ushort)Whole(metres * WireForm.PlaceSteps, 0, ushort.MaxValue);

    private static int Whole(float value, int least, int most) => float.IsNaN(value) ? 0 : (int)Math.Clamp(MathF.Round(value), least, most);
}
