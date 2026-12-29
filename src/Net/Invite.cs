using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Bounding.Net;

/// <summary>
/// Where a game can be reached, as a short text that one player sends to the other. The host
/// passes on an invitation. If the routers stand in the way, the one who joins sends an answer
/// back, so that both games can call each other at the same time and the routers let that pass.
/// </summary>
/// <param name="Public">Where the internet sees this game, over IPv4.</param>
/// <param name="Home">Where the home network sees it. Only of use to a computer in the same network.</param>
/// <param name="Global">Its IPv6 address, which is the same everywhere.</param>
/// <param name="IsAnswer">True for what the joining player sends back.</param>
public sealed record Invite(IPEndPoint? Public, IPEndPoint? Home, IPEndPoint? Global, bool IsAnswer = false)
{
    /// <summary>Letters and digits that are hard to mix up: no I, L, O or U.</summary>
    private const string Signs = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private const int Format = 1;
    private const int GroupLength = 4;

    /// <summary>Everything worth trying, the most likely way first.</summary>
    public IEnumerable<IPEndPoint> EndPoints => new[] { Home, Global, Public }.OfType<IPEndPoint>();

    public bool IsEmpty => Public is null && Home is null && Global is null;

    /// <summary>The text to pass on, such as <c>2D4K-90QZ-…</c>.</summary>
    public string Code
    {
        get
        {
            var bytes = new List<byte> { (byte)((Format << 4) | (Public is null ? 0 : 1) | (Home is null ? 0 : 2) | (Global is null ? 0 : 4) | (IsAnswer ? 8 : 0)) };
            foreach (var endPoint in new[] { Public, Home, Global }.OfType<IPEndPoint>())
            {
                bytes.AddRange(endPoint.Address.GetAddressBytes());
                bytes.Add((byte)(endPoint.Port >> 8));
                bytes.Add((byte)endPoint.Port);
            }
            var check = Check(bytes);
            bytes.Add((byte)(check >> 8));
            bytes.Add((byte)check);

            var text = new StringBuilder();
            var (bits, held) = (0, 0);
            foreach (var value in bytes)
            {
                (bits, held) = ((bits << 8) | value, held + 8);
                for (; held >= 5; held -= 5) Put(text, Signs[(bits >> (held - 5)) & 31]);
            }
            if (held > 0) Put(text, Signs[(bits << (5 - held)) & 31]);
            return text.ToString();
        }
    }

    /// <summary>Reads a code, however it was typed or broken into lines. Null if it is none or got damaged on the way.</summary>
    public static Invite? Parse(string text)
    {
        var bytes = new List<byte>();
        var (bits, held) = (0, 0);
        foreach (var sign in text)
        {
            if (char.IsWhiteSpace(sign) || sign == '-') continue;
            var value = Signs.IndexOf(char.ToUpperInvariant(sign) switch { 'O' => '0', 'I' or 'L' => '1', var other => other });
            if (value < 0) return null;
            (bits, held) = ((bits << 5) | value, held + 5);
            if (held < 8) continue;
            held -= 8;
            bytes.Add((byte)(bits >> held));
            bits &= (1 << held) - 1;
        }
        // Left-over bits only fill up the last sign.
        if (bytes.Count < 3 || bits != 0 || bytes[0] >> 4 != Format) return null;
        var check = Check(bytes.GetRange(0, bytes.Count - 2));
        if (bytes[^2] != check >> 8 || bytes[^1] != (byte)check) return null;

        var at = 1;
        IPEndPoint? Next(int flag, int size)
        {
            if ((bytes[0] & flag) == 0) return null;
            if (at + size + 2 > bytes.Count - 2) throw new FormatException();
            var endPoint = new IPEndPoint(new IPAddress([.. bytes.GetRange(at, size)]), (bytes[at + size] << 8) | bytes[at + size + 1]);
            at += size + 2;
            return endPoint;
        }
        try
        {
            var invite = new Invite(Next(1, 4), Next(2, 4), Next(4, 16), (bytes[0] & 8) != 0);
            return at == bytes.Count - 2 && invite.EndPoints.All(endPoint => endPoint.Port != 0) ? invite : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Put(StringBuilder text, char sign)
    {
        if (text.Length % (GroupLength + 1) == GroupLength) text.Append('-');
        text.Append(sign);
    }

    /// <summary>Two bytes that no longer fit after a typo or a lost sign (CRC-16).</summary>
    private static ushort Check(IEnumerable<byte> bytes)
    {
        ushort check = 0xB0D1;
        foreach (var value in bytes)
        {
            check ^= (ushort)(value << 8);
            for (var bit = 0; bit < 8; bit++) check = (ushort)((check & 0x8000) != 0 ? (check << 1) ^ 0x1021 : check << 1);
        }
        return check;
    }
}
