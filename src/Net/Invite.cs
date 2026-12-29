using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Bounding.Net;

/// <summary>
/// Where a game can be reached, as a short text that one player sends to the other. The host
/// passes on an invitation. If the routers stand in the way, the one who joins sends an answer
/// back, so that both games can call each other at the same time and the routers let that pass.
/// <para>
/// The text is nothing but these addresses, written as tightly as they go: no server hands out
/// codes, so the code has to say by itself where to call. That is why it stays the same as long as
/// the addresses do, and why it gets longer with every address in it. What is usual costs little:
/// the port of the game is left out, and so is the beginning of a home address.
/// </para>
/// </summary>
/// <param name="Public">Where the internet sees this game, over IPv4.</param>
/// <param name="Home">Where the home network sees it. Only of use to a computer in the same network.</param>
/// <param name="Global">Its IPv6 address, which is the same everywhere.</param>
/// <param name="IsAnswer">True for what the joining player sends back.</param>
public sealed record Invite(IPEndPoint? Public, IPEndPoint? Home, IPEndPoint? Global, bool IsAnswer = false)
{
    /// <summary>Letters and digits that are hard to mix up: no I, L, O or U.</summary>
    private const string Signs = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private const int BitsPerSign = 5;
    private const int GroupLength = 4;

    /// <summary>The check takes what the last sign has left, and never less than this: so one wrong sign is always noticed.</summary>
    private const int LeastCheck = BitsPerSign;

    /// <summary>One polynomial for every width of the check, from <see cref="LeastCheck"/> bits on.</summary>
    private static readonly int[] Polynomials = [0x05, 0x03, 0x09, 0x07, 0x11];

    /// <summary>How an address is written. The short way differs by place and always leaves out the port of the game.</summary>
    private enum Form
    {
        None,

        /// <summary>IPv4 for the public address, the last two numbers of 192.168.x.y for the home, IPv6 for the global one.</summary>
        Short,
        V4WithPort,
        V6WithPort,
    }

    /// <summary>Everything worth trying, the most likely way first.</summary>
    public IEnumerable<IPEndPoint> EndPoints => new[] { Home, Global, Public }.OfType<IPEndPoint>();

    public bool IsEmpty => Public is null && Home is null && Global is null;

    /// <summary>The text to pass on, such as <c>2D4K-90QZ-1A7C</c>.</summary>
    public string Code
    {
        get
        {
            IPEndPoint?[] places = [Public, Home, Global];
            var forms = places.Select((place, index) => FormOf(place, index)).ToArray();
            var bits = new List<bool> { IsAnswer };
            foreach (var form in forms) Write(bits, (int)form, 2);
            for (var index = 0; index < places.Length; index++)
            {
                if (places[index] is not { } place) continue;
                var address = place.Address.GetAddressBytes();
                // Of a home address written short only the end is needed.
                foreach (var part in forms[index] == Form.Short && index == 1 ? address[2..] : address) Write(bits, part, 8);
                if (forms[index] != Form.Short) Write(bits, place.Port, 16);
            }
            var width = CheckWidth(bits.Count);
            Write(bits, Check(bits, width), width);

            var text = new StringBuilder();
            for (var at = 0; at < bits.Count; at += BitsPerSign)
            {
                if (text.Length % (GroupLength + 1) == GroupLength) text.Append('-');
                text.Append(Signs[Read(bits, at, BitsPerSign)]);
            }
            return text.ToString();
        }
    }

    /// <summary>Reads a code, however it was typed or broken into lines. Null if it is none or got damaged on the way.</summary>
    public static Invite? Parse(string text)
    {
        var bits = new List<bool>();
        foreach (var sign in text)
        {
            if (char.IsWhiteSpace(sign) || sign == '-') continue;
            var value = Signs.IndexOf(char.ToUpperInvariant(sign) switch { 'O' => '0', 'I' or 'L' => '1', var other => other });
            if (value < 0) return null;
            Write(bits, value, BitsPerSign);
        }
        const int head = 7;
        if (bits.Count < head + LeastCheck) return null;
        var forms = Enumerable.Range(0, 3).Select(index => (Form)Read(bits, 1 + 2 * index, 2)).ToArray();
        var written = head + forms.Select(LengthOf).Sum();
        var width = CheckWidth(written);
        // A code is exactly as long as what it says it holds: this alone sorts out most of what is none.
        if (bits.Count != written + width || Read(bits, written, width) != Check(bits.GetRange(0, written), width)) return null;

        var at = head;
        var places = new IPEndPoint?[forms.Length];
        for (var index = 0; index < forms.Length; index++)
        {
            if (forms[index] == Form.None) continue;
            var isShort = forms[index] == Form.Short;
            var isHomeEnd = isShort && index == 1;
            var size = isHomeEnd ? 2 : forms[index] == Form.V6WithPort || isShort && index == 2 ? 16 : 4;
            var address = new byte[size];
            for (var part = 0; part < size; part++, at += 8) address[part] = (byte)Read(bits, at, 8);
            var port = isShort ? Protocol.DefaultPort : Read(bits, at, 16);
            if (!isShort) at += 16;
            if (port == 0) return null;
            places[index] = new IPEndPoint(new IPAddress(isHomeEnd ? [192, 168, .. address] : address), port);
        }
        var invite = new Invite(places[0], places[1], places[2], bits[0]);
        return invite.IsEmpty ? null : invite;
    }

    private static Form FormOf(IPEndPoint? place, int index)
    {
        if (place is null) return Form.None;
        var isV4 = place.AddressFamily == AddressFamily.InterNetwork;
        var address = place.Address.GetAddressBytes();
        var fitsShort = place.Port == Protocol.DefaultPort && index switch
        {
            0 => isV4,
            1 => isV4 && address[0] == 192 && address[1] == 168,
            _ => !isV4,
        };
        return fitsShort ? Form.Short : isV4 ? Form.V4WithPort : Form.V6WithPort;
    }

    /// <summary>The bits an address takes in a code, which for the short way depends on its place.</summary>
    private static int LengthOf(Form form, int index) => form switch
    {
        Form.None => 0,
        Form.Short => index switch { 0 => 32, 1 => 16, _ => 128 },
        Form.V4WithPort => 32 + 16,
        _ => 128 + 16,
    };

    /// <summary>The width of the check behind this many bits: it fills the last sign.</summary>
    private static int CheckWidth(int written) => LeastCheck + (BitsPerSign - written % BitsPerSign) % BitsPerSign;

    private static void Write(List<bool> bits, int value, int width)
    {
        for (var bit = width - 1; bit >= 0; bit--) bits.Add(((value >> bit) & 1) != 0);
    }

    private static int Read(List<bool> bits, int at, int width)
    {
        var value = 0;
        for (var bit = 0; bit < width; bit++) value = (value << 1) | (bits[at + bit] ? 1 : 0);
        return value;
    }

    /// <summary>A few bits that no longer fit after a typo or a lost sign (a CRC of the given width).</summary>
    private static int Check(List<bool> bits, int width)
    {
        var (mask, polynomial) = ((1 << width) - 1, Polynomials[width - LeastCheck]);
        var check = mask;
        foreach (var bit in bits)
        {
            var isCarried = ((check >> (width - 1)) & 1) != (bit ? 1 : 0);
            check = (check << 1) & mask;
            if (isCarried) check ^= polynomial;
        }
        return check;
    }
}
