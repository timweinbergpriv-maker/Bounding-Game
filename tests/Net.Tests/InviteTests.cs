using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Bounding.Net.Tests;

/// <summary>How two games find each other without anyone setting up a router.</summary>
public class InviteTests
{
    private static readonly IPEndPoint Public = IPEndPoint.Parse("84.12.34.56:41822");
    private static readonly IPEndPoint Home = IPEndPoint.Parse("192.168.178.20:24680");
    private static readonly IPEndPoint Global = IPEndPoint.Parse("[2a02:810d:1234::5]:24680");

    /// <summary>What a game behind an ordinary router passes on: its address on the internet and at home, both on the port of the game.</summary>
    private static readonly Invite Usual = new(IPEndPoint.Parse("84.12.34.56:24680"), Home, null);

    public static TheoryData<IPEndPoint?, IPEndPoint?, IPEndPoint?, bool> Invites => new()
    {
        { Public, Home, Global, false },
        { Public, Home, Global, true },
        { Public, null, null, false },
        { null, Home, null, false },
        { null, null, Global, true },
        { Public, null, Global, false },
        { Usual.Public, Usual.Home, null, false },
        { Usual.Public, Usual.Home, null, true },
        // Home networks that do not begin with 192.168, and ports other than the one of the game, in every place.
        { Usual.Public, IPEndPoint.Parse("10.0.1.7:24680"), null, false },
        { Usual.Public, IPEndPoint.Parse("172.16.4.9:24680"), null, false },
        { Usual.Public, IPEndPoint.Parse("192.168.0.255:50000"), IPEndPoint.Parse("[2a02:810d:1234::5]:50000"), false },
        { IPEndPoint.Parse("255.255.255.255:65535"), IPEndPoint.Parse("192.168.255.255:1"), IPEndPoint.Parse("[ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff]:65535"), true },
        // An address of the other kind in a place is unusual, and still has to come through.
        { Global, null, Usual.Public, false },
        { null, Global, null, false },
    };

    [Theory]
    [MemberData(nameof(Invites))]
    public void An_invite_survives_being_passed_on(IPEndPoint? reached, IPEndPoint? home, IPEndPoint? global, bool isAnswer)
    {
        var invite = new Invite(reached, home, global, isAnswer);
        Assert.Equal(invite, Invite.Parse(invite.Code));
        // People copy with blanks and line breaks around, and chat programs change the case.
        Assert.Equal(invite, Invite.Parse($"  {invite.Code.ToLowerInvariant().Replace("-", " -\n")} "));
        Assert.Matches("^[0-9A-Z]{4}(-[0-9A-Z]{1,4})*$", invite.Code);
    }

    [Fact]
    public void The_usual_invitation_is_short()
    {
        // Three groups of four: little enough to read out over the phone.
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", Usual.Code);
        Assert.Equal(12, Signs(Usual with { IsAnswer = true }));
        // Every address that is out of the ordinary costs something, the IPv6 address most of all.
        Assert.Equal(6, Signs(new Invite(null, Home, null)));
        Assert.Equal(16, Signs(new Invite(Public, Home, null)));
        Assert.Equal(38, Signs(Usual with { Global = Global }));
        Assert.Equal(41, Signs(new Invite(Public, Home, Global)));

        static int Signs(Invite invite) => invite.Code.Count(char.IsLetterOrDigit);
    }

    [Fact]
    public void The_same_addresses_give_the_same_code()
    {
        // No server hands out codes: the code is the address, and stays as long as the address does.
        Assert.Equal(Usual.Code, new Invite(IPEndPoint.Parse("84.12.34.56:24680"), IPEndPoint.Parse("192.168.178.20:24680"), null).Code);
        Assert.NotEqual(Usual.Code, (Usual with { Public = IPEndPoint.Parse("84.12.34.57:24680") }).Code);
    }

    [Fact]
    public void A_code_read_aloud_still_works()
    {
        var code = new Invite(Public, Home, null).Code;
        Assert.Equal(Invite.Parse(code), Invite.Parse(code.Replace('0', 'O').Replace('1', 'l')));
    }

    [Fact]
    public void The_home_network_is_tried_first()
    {
        Assert.Equal([Home, Global, Public], new Invite(Public, Home, Global).EndPoints);
        Assert.True(new Invite(null, null, null).IsEmpty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("84.12.34.56")]
    [InlineData("mein-rechner")]
    [InlineData("localhost")]
    [InlineData("spiel.example.org:24681")]
    [InlineData("[2a02:810d:1234::5]:5000")]
    [InlineData("ABCD-EFGH")]
    [InlineData("ABC")]
    // What the game gave out before the codes got shorter.
    [InlineData("2F5G-0W8A-C1MC-1A01-09G6-HSR5")]
    public void What_is_no_invite_is_not_taken_for_one(string text) => Assert.Null(Invite.Parse(text));

    [Fact]
    public void A_code_that_names_no_address_is_none() => Assert.Null(Invite.Parse(new Invite(null, null, null).Code));

    [Theory]
    [MemberData(nameof(Invites))]
    public void A_damaged_code_is_noticed(IPEndPoint? reached, IPEndPoint? home, IPEndPoint? global, bool isAnswer)
    {
        var code = new Invite(reached, home, global, isAnswer).Code;
        Assert.Null(Invite.Parse(code[..^1]));
        Assert.Null(Invite.Parse(code + "7"));
        // One wrong sign never gets through, wherever it is and whatever it became.
        for (var at = 0; at < code.Length; at++)
        {
            if (code[at] == '-') continue;
            foreach (var other in "0123456789ABCDEFGHJKMNPQRSTVWXYZ".Where(sign => sign != code[at]))
                Assert.Null(Invite.Parse(code[..at] + other + code[(at + 1)..]));
        }
    }

    [Fact]
    public void Two_signs_that_changed_places_are_mostly_noticed()
    {
        var (missed, tried) = (0, 0);
        foreach (var invite in new[] { Usual, Usual with { IsAnswer = true }, new Invite(Public, Home, null), new Invite(Public, Home, Global) })
        {
            var signs = invite.Code.Replace("-", "");
            for (var at = 0; at + 1 < signs.Length; at++)
            {
                if (signs[at] == signs[at + 1]) continue;
                tried++;
                if (Invite.Parse($"{signs[..at]}{signs[at + 1]}{signs[at]}{signs[(at + 2)..]}") is not null) missed++;
            }
        }
        Assert.True(missed * 10 <= tried, $"{missed} of {tried} swaps went unnoticed.");
    }

    [Theory]
    [InlineData("84.12.34.56:41822")]
    [InlineData("[2a02:810d:1234::5]:24680")]
    public void An_address_server_is_understood(string seen)
    {
        var mark = Enumerable.Range(1, Stun.TransactionLength).Select(number => (byte)number).ToArray();
        var question = Stun.Ask(mark);
        Assert.Equal(20, question.Length);
        Assert.False(Stun.IsAnswer(question, out _));

        var answer = Stun.Answering(question, IPEndPoint.Parse(seen));
        Assert.True(Stun.IsAnswer(answer, out var back));
        Assert.Equal(mark, back.ToArray());
        Assert.Equal(IPEndPoint.Parse(seen), Stun.ReadAddress(answer));
    }

    [Fact]
    public void An_older_server_that_writes_the_address_plainly_is_understood_too()
    {
        // Binding success with one MAPPED-ADDRESS: 192.0.2.1, port 32853.
        byte[] answer = [1, 1, 0, 12, 0x21, 0x12, 0xA4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 0, 1, 0, 8, 0, 1, 0x80, 0x55, 192, 0, 2, 1];
        Assert.Equal(IPEndPoint.Parse("192.0.2.1:32853"), Stun.ReadAddress(answer));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 1, 0, 0 })]
    [InlineData(new byte[] { 1, 1, 0, 200, 0x21, 0x12, 0xA4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 0, 0x20, 0, 99, 0, 1 })]
    [InlineData(new byte[] { 9, 66, 111, 117, 110, 100, 105, 110, 103, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void Garbage_is_no_answer(byte[] packet) => Assert.Null(Stun.ReadAddress(packet));

    [Fact]
    public void The_game_learns_its_address_through_the_port_it_plays_on()
    {
        using var server = new FakeServer();
        using var liar = new FakeServer(portOffset: 1);
        using var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        using var client = new ClientSession(UdpTransport.Join("127.0.0.1", listening.Port));

        Assert.Equal(AddressSearch.None, listening.Search);
        listening.AskForAddress([server.EndPoint]);
        Assert.Equal(AddressSearch.Asking, listening.Search);
        Run(5, () => listening.Search == AddressSearch.Known && client.IsReady, host, client);

        // Both go through the one port: the question about the address, and the match.
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, listening.Port), listening.PublicEndPoint);
        Assert.True(listening.KeepsPort);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");
        Assert.Equal(listening.PublicEndPoint, listening.Describe().Public);
        // Seen under its own port, and under the same from everywhere: IPv4 will do, and the long IPv6 address stays out.
        Assert.True(listening.IsPlainlyReached);
        Assert.Null(listening.Describe().Global);
        // An answer follows the invitation: without the host's IPv6 address there is nothing to do with one's own.
        Assert.Equal((true, null), (listening.Describe(answerTo: Usual).IsAnswer, listening.Describe(answerTo: Usual).Global));

        using var other = UdpTransport.Host(port: 0);
        other.AskForAddress([server.EndPoint, liar.EndPoint]);
        Run(5, () => !other.KeepsPort, other);
        // Two servers that see two different ports: this router hands out a new one for everybody.
        Assert.False(other.KeepsPort);
        Assert.False(other.IsPlainlyReached);
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, other.Port), other.PublicEndPoint);

        using var renumbered = UdpTransport.Host(port: 0);
        Assert.False(renumbered.IsPlainlyReached);
        renumbered.AskForAddress([liar.EndPoint]);
        Run(5, () => renumbered.Search == AddressSearch.Known, renumbered);
        // One port for everybody, but not the game's own: that is a router of the provider, and nothing to count on.
        Assert.True(renumbered.KeepsPort);
        Assert.False(renumbered.IsPlainlyReached);
    }

    [Fact]
    public void Without_an_answer_the_search_ends()
    {
        using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var transport = UdpTransport.Host(port: 0);
        transport.AskForAddress([(IPEndPoint)silent.Client.LocalEndPoint!]);
        Run(6, () => transport.Search == AddressSearch.Failed, transport);
        Assert.Equal(AddressSearch.Failed, transport.Search);
        Assert.Null(transport.PublicEndPoint);
    }

    [Fact]
    public void Of_several_ways_in_the_one_that_answers_is_taken()
    {
        using var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        IPEndPoint[] ways = [new(IPAddress.Loopback, 9), new(IPAddress.Parse("192.0.2.77"), 24680), new(IPAddress.Loopback, listening.Port)];
        using var client = new ClientSession(UdpTransport.Join(ways, TimeSpan.FromSeconds(2)));
        // Long enough for the dead ways to be given up, which must not end the match.
        Run(4, null, host, client);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");
        Assert.Equal(ClientState.Joined, client.State);
        Assert.Equal(HostState.Running, host.State);
    }

    [Fact]
    public void When_no_way_leads_in_that_is_said_after_the_patience_is_over()
    {
        IPEndPoint[] ways = [new(IPAddress.Loopback, 9), new(IPAddress.Loopback, 10)];
        using var client = new ClientSession(UdpTransport.Join(ways, TimeSpan.FromSeconds(2)));
        var watch = Stopwatch.StartNew();
        Run(10, () => client.State == ClientState.Lost, client);
        Assert.Equal(ClientProblem.Unreachable, client.Problem);
        Assert.InRange(watch.Elapsed.TotalSeconds, 1.5, 6);
    }

    [Fact]
    public void A_host_who_knocks_is_still_joined_and_stops_knocking_then()
    {
        using var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        var joining = UdpTransport.Join([new IPEndPoint(IPAddress.Loopback, listening.Port)], TimeSpan.FromSeconds(5));
        using var client = new ClientSession(joining);
        listening.Knock([new IPEndPoint(IPAddress.Loopback, joining.Port), new IPEndPoint(IPAddress.Loopback, 9)], seconds: 1.5);
        Assert.True(listening.IsKnocking);
        Run(5, () => client.IsReady, host, client);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");
        Run(2.5, () => !listening.IsKnocking, host, client);
        Assert.False(listening.IsKnocking);
        Assert.Equal(ClientState.Joined, client.State);
    }

    [Fact]
    public void After_a_dead_line_the_client_comes_back_by_itself()
    {
        using var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        using var relay = new Relay(listening.Port);
        using var client = new ClientSession(UdpTransport.Join([new IPEndPoint(IPAddress.Loopback, relay.Port)], TimeSpan.FromSeconds(5)));
        Run(5, () => client.IsReady && host.State == HostState.Running, host, client);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");

        // Both sides give the other one up after five seconds of silence.
        relay.IsDown = true;
        Run(10, () => client.State == ClientState.Rejoining && host.State == HostState.WaitingForPlayers, host, client);
        Assert.Equal(ClientState.Rejoining, client.State);
        Assert.Equal(Absence.LineBroke, host.Missing);
        // The host calls at the door of the one who is gone, so that his own router lets him back in.
        Assert.True(listening.IsKnocking);
        Assert.True(client.IsReady);
        var tick = client.Current.Tick;

        relay.IsDown = false;
        Run(6, () => client.State == ClientState.Joined && client.Current.Tick > tick + 10, host, client);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.Equal(HostState.Running, host.State);
        Assert.True(client.Current.Tick > tick + 10, "The match did not go on.");
        Assert.False(listening.IsKnocking);
    }

    private static void Run(double seconds, Func<bool>? until, params object[] parts)
    {
        var watch = Stopwatch.StartNew();
        var last = 0.0;
        while (watch.Elapsed.TotalSeconds < seconds && until?.Invoke() != true)
        {
            Thread.Sleep(4);
            var now = watch.Elapsed.TotalSeconds;
            foreach (var part in parts)
            {
                if (part is HostSession host) host.Advance(now - last);
                else if (part is ClientSession client) client.Advance(now - last);
                else ((UdpTransport)part).Poll();
            }
            last = now;
        }
    }

    /// <summary>Answers like a public address server, on this computer.</summary>
    private sealed class FakeServer : IDisposable
    {
        private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));
        private readonly CancellationTokenSource _stop = new();

        /// <param name="portOffset">Makes it report another port than the true one, as a second server would see behind some routers.</param>
        public FakeServer(int portOffset = 0)
        {
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    try
                    {
                        var question = await _socket.ReceiveAsync(_stop.Token);
                        var seen = new IPEndPoint(question.RemoteEndPoint.Address, question.RemoteEndPoint.Port + portOffset);
                        if (question.Buffer.Length == 20) await _socket.SendAsync(Stun.Answering(question.Buffer, seen), question.RemoteEndPoint);
                    }
                    catch (Exception problem) when (problem is OperationCanceledException or SocketException or ObjectDisposedException)
                    {
                        // Stopped, or the asker is gone.
                    }
                }
            });
        }

        public IPEndPoint EndPoint => (IPEndPoint)_socket.Client.LocalEndPoint!;

        public void Dispose()
        {
            _stop.Cancel();
            _socket.Dispose();
        }
    }

    /// <summary>A stretch of line between a client and the host that can go dead.</summary>
    private sealed class Relay : IDisposable
    {
        private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));
        private readonly IPEndPoint _host;
        private IPEndPoint? _client;

        public Relay(int hostPort)
        {
            _host = new IPEndPoint(IPAddress.Loopback, hostPort);
            _ = Task.Run(Carry);
        }

        public int Port => ((IPEndPoint)_socket.Client.LocalEndPoint!).Port;
        public volatile bool IsDown;

        public void Dispose() => _socket.Dispose();

        private async Task Carry()
        {
            try
            {
                while (true)
                {
                    var packet = await _socket.ReceiveAsync();
                    var fromHost = packet.RemoteEndPoint.Equals(_host);
                    if (!fromHost) _client = packet.RemoteEndPoint;
                    if (IsDown || _client is null) continue;
                    await _socket.SendAsync(packet.Buffer, fromHost ? _client : _host);
                }
            }
            catch (Exception problem) when (problem is ObjectDisposedException or SocketException)
            {
                // The test is over.
            }
        }
    }
}
