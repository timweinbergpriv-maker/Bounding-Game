using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Bounding.Net;

/// <summary>Who can reach an address.</summary>
public enum Reach
{
    /// <summary>Anyone on the internet.</summary>
    Internet,

    /// <summary>Only computers in the same home or office network.</summary>
    Home,

    /// <summary>One address that the provider shares among many customers. Nobody gets in from outside.</summary>
    Shared,

    /// <summary>Only this computer, or nobody at all.</summary>
    Nobody,
}

/// <summary>The addresses a player types in and passes on.</summary>
public static class Addresses
{
    /// <summary>Any address out on the internet (the documentation range would not do: systems know it leads nowhere).</summary>
    private static readonly IPAddress SomewhereV6 = IPAddress.Parse("2001:4860:4860::8888");

    /// <summary>
    /// Reads what a player typed: a name or an address, with or without a port. A bare IPv6
    /// address has colons of its own, so with a port it stands in brackets: <c>[2001:db8::1]:24680</c>.
    /// </summary>
    public static (string Host, int Port)? Parse(string typed, int port = Protocol.DefaultPort)
    {
        var text = typed.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return null;
        if (text[0] == '[')
        {
            var end = text.IndexOf(']');
            if (end < 2) return null;
            var rest = text[(end + 1)..];
            if (rest.Length > 0 && (rest[0] != ':' || !TryPort(rest[1..], out port))) return null;
            return IPAddress.TryParse(text[1..end], out var inside) && inside.AddressFamily == AddressFamily.InterNetworkV6
                ? (text[1..end], port)
                : null;
        }
        var colon = text.LastIndexOf(':');
        // More than one colon is an IPv6 address without a port.
        if (colon >= 0 && text.IndexOf(':') != colon)
            return IPAddress.TryParse(text, out var bare) && bare.AddressFamily == AddressFamily.InterNetworkV6 ? (text, port) : null;
        var host = colon < 0 ? text : text[..colon];
        if (colon >= 0 && !TryPort(text[(colon + 1)..], out port)) return null;
        return IsName(host) ? (host, port) : null;
    }

    /// <summary>An IPv4 address with all four numbers, or a name as computers have them.</summary>
    private static bool IsName(string host)
    {
        var parts = host.Split('.');
        if (parts.All(part => part.All(char.IsAsciiDigit)))
            return parts.Length == 4 && parts.All(part => part.Length is > 0 and <= 3 && int.Parse(part, CultureInfo.InvariantCulture) <= 255);
        return parts.All(part => part.Length > 0 && part[0] != '-' && part[^1] != '-' && part.All(sign => char.IsLetterOrDigit(sign) || sign == '-'));
    }

    /// <summary>The address as a player passes it on. The usual port is left out.</summary>
    public static string ToShare(IPAddress address, int port = Protocol.DefaultPort)
    {
        var isLong = address.AddressFamily == AddressFamily.InterNetworkV6;
        if (port == Protocol.DefaultPort) return address.ToString();
        return (isLong ? $"[{address}]" : address.ToString()) + ":" + port.ToString(CultureInfo.InvariantCulture);
    }

    public static Reach ReachOf(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return Reach.Nobody;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Global addresses begin with the bits 001. The rest is for one network or one line only.
            return (bytes[0] & 0xE0) == 0x20 ? Reach.Internet : (bytes[0] & 0xFE) == 0xFC ? Reach.Home : Reach.Nobody;
        }
        return bytes switch
        {
            [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..] => Reach.Home,
            [100, >= 64 and <= 127, ..] => Reach.Shared,
            [169, 254, ..] or [0, ..] or [>= 224, ..] => Reach.Nobody,
            _ => Reach.Internet,
        };
    }

    /// <summary>The address of this computer in its home network, if it is in one.</summary>
    public static IPAddress? InHomeNetwork() => Own(AddressFamily.InterNetwork).FirstOrDefault(address => ReachOf(address) == Reach.Home);

    /// <summary>An IPv6 address of this computer that the internet knows, if it has one.</summary>
    public static IPAddress? OnInternetV6() => Own(AddressFamily.InterNetworkV6).FirstOrDefault(address => ReachOf(address) == Reach.Internet);

    /// <summary>
    /// The IPv6 address this computer sends from towards the internet, if it has one. Windows
    /// prefers a short-lived one there, and the other side has to call at exactly that one.
    /// </summary>
    public static IPAddress? TowardsInternet()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
            // Nothing is sent: for UDP this only asks the system which way it would take.
            socket.Connect(SomewhereV6, 9);
            return socket.LocalEndPoint is IPEndPoint { Address: var address } && ReachOf(address) == Reach.Internet ? address : null;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private static IEnumerable<IPAddress> Own(AddressFamily family)
    {
        try
        {
            return
            [
                .. NetworkInterface.GetAllNetworkInterfaces()
                    .Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    // A card with a gateway leads somewhere, which the cards of virtual machines mostly do not.
                    .OrderByDescending(card => card.GetIPProperties().GatewayAddresses.Count > 0)
                    .SelectMany(card => card.GetIPProperties().UnicastAddresses)
                    // Windows hands out short-lived IPv6 addresses beside the lasting one. The lasting one is what a router lets through.
                    .OrderBy(entry => OperatingSystem.IsWindows() && entry.SuffixOrigin == SuffixOrigin.Random)
                    .Select(entry => entry.Address)
                    .Where(address => address.AddressFamily == family),
            ];
        }
        catch (Exception problem) when (problem is NetworkInformationException or PlatformNotSupportedException or NotImplementedException)
        {
            return [];
        }
    }

    private static bool TryPort(string text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= ushort.MaxValue;
}
