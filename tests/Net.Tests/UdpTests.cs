using System.Diagnostics;
using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Net.Tests;

/// <summary>The same match as in the other tests, but over real sockets on this computer and in real time.</summary>
public class UdpTests(ITestOutputHelper output)
{
    private static void Run(HostSession host, ClientSession client, double seconds, Func<bool>? until = null)
    {
        var watch = Stopwatch.StartNew();
        var last = 0.0;
        while (watch.Elapsed.TotalSeconds < seconds && until?.Invoke() != true)
        {
            Thread.Sleep(4);
            var now = watch.Elapsed.TotalSeconds;
            host.Advance(now - last);
            client.Advance(now - last);
            last = now;
        }
    }

    [Fact]
    public void A_client_gets_in_over_ipv6()
    {
        if (!System.Net.Sockets.Socket.OSSupportsIPv6) return;
        var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        var (address, port) = Addresses.Parse($"[::1]:{listening.Port}")!.Value;
        using var client = new ClientSession(UdpTransport.Join(address, port));
        Run(host, client, 5, () => client.IsReady);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.075)]
    public void Host_and_client_play_over_udp(double delaySeconds)
    {
        var line = new LineQuality(delaySeconds, delaySeconds / 3, delaySeconds > 0 ? 0.03 : 0);
        ITransport Line(ITransport transport) => line.IsPerfect ? transport : new LaggyTransport(transport, line);

        var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), Line(listening));
        using var client = new ClientSession(Line(UdpTransport.Join("127.0.0.1", listening.Port)));
        var shown = new List<Snapshot>();
        client.Ticked += shown.Add;

        Run(host, client, 5, () => client.IsReady);
        Assert.True(client.IsReady, $"The client did not get in: {client.State}, {client.Problem}.");
        Assert.Equal(1, client.Player);

        int[] own = [.. client.Current.Squads.Select(squad => squad.Id)];
        var startY = client.Current.Soldiers.Average(soldier => soldier.Position.Y);
        client.Send(new MoveCommand(own, new Order(new Vector2(188, 30), null, Formation.Column, Approach.Fast)));
        Run(host, client, 4);

        output.WriteLine($"{shown.Count} snapshots shown of {host.Current.Tick} ticks, {client.Received.TotalBytes} bytes received, "
            + $"round trip {client.RoundTripMs} ms, picture {client.PictureDelaySeconds * 1000:0} ms behind.");
        Assert.Single(host.Simulation.TakeReplay().Commands);
        Assert.True(shown.Count > 50, $"Only {shown.Count} snapshots arrived.");
        Assert.True(client.Current.Soldiers.Average(soldier => soldier.Position.Y) < startY - 3, "The client's men did not set off.");
        Assert.InRange(host.Current.Tick - client.Current.Tick, 0, 12);
        Assert.Equal(shown.Select(snapshot => snapshot.Tick).Order(), shown.Select(snapshot => snapshot.Tick));
    }

    [Fact]
    public void Nobody_at_the_address_is_reported_as_unreachable()
    {
        using var client = new ClientSession(UdpTransport.Join("127.0.0.1", port: 9));
        var watch = Stopwatch.StartNew();
        while (client.State == ClientState.Connecting && watch.Elapsed.TotalSeconds < 15)
        {
            Thread.Sleep(20);
            client.Advance(0.02);
        }
        output.WriteLine($"Given up after {watch.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(ClientState.Lost, client.State);
        Assert.Equal(ClientProblem.Unreachable, client.Problem);
    }

    [Fact]
    public void A_name_nobody_knows_is_reported_as_unreachable()
    {
        using var client = new ClientSession(UdpTransport.Join("gibt-es-nicht.invalid"));
        var watch = Stopwatch.StartNew();
        while (client.State == ClientState.Connecting && watch.Elapsed.TotalSeconds < 15)
        {
            Thread.Sleep(20);
            client.Advance(0.02);
        }
        Assert.Equal(ClientState.Lost, client.State);
        Assert.Equal(ClientProblem.Unreachable, client.Problem);
    }

    [Fact]
    public void A_port_in_use_is_said_plainly()
    {
        using var first = UdpTransport.Host(port: 0);
        Assert.Throws<InvalidOperationException>(() => UdpTransport.Host(first.Port));
    }

    [Fact]
    public void A_client_that_vanishes_frees_his_place()
    {
        var listening = UdpTransport.Host(port: 0);
        using var host = new HostSession(new MatchSetup(MatchSetup.Village, 3), listening);
        var client = new ClientSession(UdpTransport.Join("127.0.0.1", listening.Port));
        Run(host, client, 5, () => client.IsReady);
        Assert.Equal(HostState.Running, host.State);

        client.Dispose();
        var watch = Stopwatch.StartNew();
        while (host.State == HostState.Running && watch.Elapsed.TotalSeconds < 10)
        {
            Thread.Sleep(10);
            host.Advance(0.01);
        }
        output.WriteLine($"Noticed after {watch.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(HostState.WaitingForPlayers, host.State);
    }
}
