namespace Bounding.Net;

/// <summary>
/// Cuts an unreliable message that is too large for one packet into pieces and puts them
/// together again. A message with a lost piece is lost as a whole, like any unreliable one.
/// </summary>
internal static class Pieces
{
    public const int MostPieces = 255;
    private const int HeaderSize = 1 + 5 + 1 + 1;

    /// <summary>Sends the message as it is when it fits, otherwise in numbered pieces.</summary>
    public static void Send(ITransport transport, int peer, ReadOnlySpan<byte> message, ref uint number, ByteWriter scratch, Traffic traffic)
    {
        var room = transport.MaxUnreliableSize(peer);
        if (message.Length <= room)
        {
            traffic.Count(message.Length);
            transport.Send(peer, message, Delivery.Unreliable);
            return;
        }
        var size = room - HeaderSize;
        var count = (message.Length + size - 1) / size;
        if (size <= 0 || count > MostPieces) return;
        number++;
        for (var index = 0; index < count; index++)
        {
            scratch.Clear();
            scratch.Byte((byte)MessageType.Piece);
            scratch.UInt(number);
            scratch.Byte((byte)index);
            scratch.Byte((byte)count);
            scratch.Bytes(message.Slice(index * size, Math.Min(size, message.Length - index * size)));
            traffic.Count(scratch.Length);
            transport.Send(peer, scratch.Written, Delivery.Unreliable);
        }
    }
}

/// <summary>Collects the pieces of the latest few messages of one peer.</summary>
internal sealed class PieceCollector
{
    private const int Kept = 4;
    private const int LargestPiece = 2048;

    private readonly Dictionary<uint, byte[]?[]> _waiting = [];
    private uint _newest;

    /// <summary>Takes a piece (without its type byte). Returns the whole message once it is complete.</summary>
    public byte[]? Add(ReadOnlySpan<byte> piece)
    {
        var reader = new ByteReader(piece);
        var number = reader.UInt();
        var index = reader.Byte();
        var count = reader.Byte();
        var content = reader.Rest();
        if (count == 0 || index >= count || content.Length is 0 or > LargestPiece) throw new WireException("Piece does not fit.");

        // Numbers only rise. What is far behind the newest is too old to matter.
        if (number + Kept <= _newest) return null;
        if (number > _newest)
        {
            _newest = number;
            foreach (var old in _waiting.Keys.Where(key => key + Kept <= number).ToList()) _waiting.Remove(old);
        }
        if (!_waiting.TryGetValue(number, out var pieces)) pieces = _waiting[number] = new byte[]?[count];
        if (pieces.Length != count) throw new WireException("Piece does not fit.");
        pieces[index] ??= content.ToArray();
        if (pieces.Any(part => part is null)) return null;

        _waiting.Remove(number);
        var whole = new byte[pieces.Sum(part => part!.Length)];
        var at = 0;
        foreach (var part in pieces)
        {
            part!.CopyTo(whole, at);
            at += part.Length;
        }
        return whole;
    }
}
