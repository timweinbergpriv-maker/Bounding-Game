using System.Buffers.Binary;
using System.Text;

namespace Bounding.Net;

/// <summary>Received bytes that make no sense. Whoever sent them does not speak our protocol.</summary>
public sealed class WireException(string message) : Exception(message);

/// <summary>Writes a message. Whole numbers take as few bytes as their size needs.</summary>
internal sealed class ByteWriter
{
    private byte[] _bytes = new byte[512];

    public int Length { get; private set; }
    public ReadOnlySpan<byte> Written => _bytes.AsSpan(0, Length);

    public void Clear() => Length = 0;

    public void Byte(byte value) => Room(1)[0] = value;

    public void Flag(bool value) => Byte(value ? (byte)1 : (byte)0);

    public void Fixed16(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Room(2), value);

    /// <summary>A number that is never negative: 7 bits per byte, small numbers in one byte.</summary>
    public void UInt(uint value)
    {
        for (; value >= 0x80; value >>= 7) Byte((byte)(value | 0x80));
        Byte((byte)value);
    }

    public void UInt(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        UInt((uint)value);
    }

    /// <summary>A number of either sign. Small differences in both directions stay short.</summary>
    public void Int(int value) => UInt((uint)((value << 1) ^ (value >> 31)));

    public void Text(string value)
    {
        var size = Encoding.UTF8.GetByteCount(value);
        UInt(size);
        Encoding.UTF8.GetBytes(value, Room(size));
    }

    public void Bytes(ReadOnlySpan<byte> value) => value.CopyTo(Room(value.Length));

    private Span<byte> Room(int size)
    {
        if (Length + size > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, Length + size));
        Length += size;
        return _bytes.AsSpan(Length - size, size);
    }
}

/// <summary>Reads a message and never trusts it: whatever does not fit ends in a <see cref="WireException"/>.</summary>
internal ref struct ByteReader(ReadOnlySpan<byte> bytes)
{
    private ReadOnlySpan<byte> _rest = bytes;

    public readonly int Remaining => _rest.Length;

    public byte Byte() => Take(1)[0];

    public bool Flag() => Byte() switch
    {
        0 => false,
        1 => true,
        var other => throw new WireException($"Flag with value {other}."),
    };

    public ushort Fixed16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    public uint UInt()
    {
        var value = 0u;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var part = Byte();
            if (shift == 28 && part > 0x0F) break;
            value |= (uint)(part & 0x7F) << shift;
            if (part < 0x80) return value;
        }
        throw new WireException("Number too long.");
    }

    public int Int()
    {
        var value = UInt();
        return (int)(value >> 1) ^ -(int)(value & 1);
    }

    /// <summary>A number from 0 to the given limit, for sizes and numbers of things.</summary>
    public int UInt(int limit)
    {
        var value = UInt();
        if (value > (uint)limit) throw new WireException($"{value} is more than the {limit} allowed here.");
        return (int)value;
    }

    public string Text(int limit)
    {
        var bytes = Take(UInt(limit));
        try
        {
            return Strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new WireException("Text is not UTF-8.");
        }
    }

    public ReadOnlySpan<byte> Rest() => Take(_rest.Length);

    public readonly void End()
    {
        if (_rest.Length > 0) throw new WireException($"{_rest.Length} bytes too many.");
    }

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private ReadOnlySpan<byte> Take(int size)
    {
        if (size > _rest.Length) throw new WireException("Message ends too early.");
        var taken = _rest[..size];
        _rest = _rest[size..];
        return taken;
    }
}
