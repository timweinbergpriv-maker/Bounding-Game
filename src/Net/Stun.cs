using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Bounding.Net;

/// <summary>
/// The one question of the STUN protocol (RFC 8489) that a game needs: "under which address
/// does the internet see what I send from this port?" Public servers answer it for anyone.
/// </summary>
public static class Stun
{
    /// <summary>Asked in this order. Both are open to everyone and need no account.</summary>
    public static readonly IReadOnlyList<(string Name, int Port)> Servers = [("stun.cloudflare.com", 3478), ("stun.l.google.com", 19302)];

    public const int TransactionLength = 12;

    private const int HeaderLength = 20;
    private const uint Cookie = 0x2112A442;
    private const ushort Request = 0x0001;
    private const ushort Answer = 0x0101;
    private const ushort MappedAddress = 0x0001;
    private const ushort XorMappedAddress = 0x0020;

    /// <summary>A question, marked with twelve bytes of the asker's choice that come back with the answer.</summary>
    public static byte[] Ask(ReadOnlySpan<byte> transaction)
    {
        var packet = new byte[HeaderLength];
        BinaryPrimitives.WriteUInt16BigEndian(packet, Request);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), Cookie);
        transaction[..TransactionLength].CopyTo(packet.AsSpan(8));
        return packet;
    }

    /// <summary>Whether this packet is an answer, and to which question.</summary>
    public static bool IsAnswer(ReadOnlySpan<byte> packet, out ReadOnlySpan<byte> transaction)
    {
        transaction = default;
        if (packet.Length < HeaderLength
            || BinaryPrimitives.ReadUInt16BigEndian(packet) != Answer
            || BinaryPrimitives.ReadUInt32BigEndian(packet[4..]) != Cookie) return false;
        transaction = packet.Slice(8, TransactionLength);
        return true;
    }

    /// <summary>The address in an answer, or null if it holds none that can be read.</summary>
    public static IPEndPoint? ReadAddress(ReadOnlySpan<byte> packet)
    {
        if (!IsAnswer(packet, out _)) return null;
        var length = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(packet[2..]), packet.Length - HeaderLength);
        var rest = packet.Slice(HeaderLength, length);
        IPEndPoint? plain = null;
        while (rest.Length >= 4)
        {
            var type = BinaryPrimitives.ReadUInt16BigEndian(rest);
            var size = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (size > rest.Length - 4) break;
            var value = rest.Slice(4, size);
            // The hidden form is the one to trust: some routers rewrite addresses they find in packets.
            if (type == XorMappedAddress && Address(value, packet.Slice(4, 16)) is { } hidden) return hidden;
            if (type == MappedAddress) plain ??= Address(value, default);
            // Values are filled up to whole groups of four bytes.
            rest = rest[Math.Min(rest.Length, 4 + (size + 3) / 4 * 4)..];
        }
        return plain;
    }

    /// <summary>An answer as a server gives it. For tests and the lab, which have no public server at hand.</summary>
    public static byte[] Answering(ReadOnlySpan<byte> question, IPEndPoint seen)
    {
        var address = seen.Address.GetAddressBytes();
        var packet = new byte[HeaderLength + 8 + address.Length];
        BinaryPrimitives.WriteUInt16BigEndian(packet, Answer);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)(8 + address.Length));
        question.Slice(4, 16).CopyTo(packet.AsSpan(4));
        var mask = packet.AsSpan(4, 16);
        var value = packet.AsSpan(HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(value, XorMappedAddress);
        BinaryPrimitives.WriteUInt16BigEndian(value[2..], (ushort)(4 + address.Length));
        value[5] = seen.AddressFamily == AddressFamily.InterNetworkV6 ? (byte)2 : (byte)1;
        BinaryPrimitives.WriteUInt16BigEndian(value[6..], (ushort)(seen.Port ^ (Cookie >> 16)));
        for (var index = 0; index < address.Length; index++) value[8 + index] = (byte)(address[index] ^ mask[index]);
        return packet;
    }

    /// <param name="mask">The cookie and the transaction, which hide the address, or nothing if it stands plain.</param>
    private static IPEndPoint? Address(ReadOnlySpan<byte> value, ReadOnlySpan<byte> mask)
    {
        if (value.Length < 8) return null;
        var size = value[1] switch { 1 => 4, 2 => 16, _ => 0 };
        if (size == 0 || value.Length < 4 + size) return null;
        var port = BinaryPrimitives.ReadUInt16BigEndian(value[2..]);
        Span<byte> address = stackalloc byte[size];
        value.Slice(4, size).CopyTo(address);
        if (!mask.IsEmpty)
        {
            port ^= (ushort)(Cookie >> 16);
            for (var index = 0; index < size; index++) address[index] ^= mask[index];
        }
        return port == 0 ? null : new IPEndPoint(new IPAddress(address), port);
    }
}
