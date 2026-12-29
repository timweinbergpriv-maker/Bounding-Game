using System.Diagnostics;
using System.Net;

namespace Bounding.Net.Tests;

public class AddressTests
{
    [Theory]
    [InlineData("84.12.34.56", "84.12.34.56", Protocol.DefaultPort)]
    [InlineData("  84.12.34.56  ", "84.12.34.56", Protocol.DefaultPort)]
    [InlineData("84.12.34.56:5000", "84.12.34.56", 5000)]
    [InlineData("mein-rechner", "mein-rechner", Protocol.DefaultPort)]
    [InlineData("spiel.example.org:24681", "spiel.example.org", 24681)]
    [InlineData("2a02:810d:1234::5", "2a02:810d:1234::5", Protocol.DefaultPort)]
    [InlineData("[2a02:810d:1234::5]", "2a02:810d:1234::5", Protocol.DefaultPort)]
    [InlineData("[2a02:810d:1234::5]:5000", "2a02:810d:1234::5", 5000)]
    public void What_a_player_types_is_understood(string typed, string host, int port) =>
        Assert.Equal((host, port), Addresses.Parse(typed));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("84.12.34.56:")]
    [InlineData("84.12.34.56:0")]
    [InlineData("84.12.34.56:70000")]
    [InlineData("84.12.34.56:port")]
    [InlineData(":24680")]
    [InlineData("zwei worte")]
    [InlineData("[84.12.34.56]:5000")]
    [InlineData("[2a02::5]5000")]
    [InlineData("[]")]
    [InlineData("quatsch!")]
    [InlineData("84.12.34")]
    [InlineData("84.12.34.256")]
    [InlineData("84.12..56")]
    [InlineData("1:2:3")]
    [InlineData("-rechner")]
    [InlineData("rechner.")]
    public void What_cannot_be_an_address_is_turned_down(string typed) => Assert.Null(Addresses.Parse(typed));

    [Theory]
    [InlineData("84.12.34.56", Protocol.DefaultPort, "84.12.34.56")]
    [InlineData("84.12.34.56", 24681, "84.12.34.56:24681")]
    [InlineData("2a02:810d::5", Protocol.DefaultPort, "2a02:810d::5")]
    [InlineData("2a02:810d::5", 24681, "[2a02:810d::5]:24681")]
    public void An_address_is_passed_on_the_way_it_can_be_typed_in(string address, int port, string shared)
    {
        Assert.Equal(shared, Addresses.ToShare(IPAddress.Parse(address), port));
        Assert.Equal((address, port), Addresses.Parse(shared));
    }

    [Theory]
    [InlineData("84.12.34.56", Reach.Internet)]
    [InlineData("172.32.0.1", Reach.Internet)]
    [InlineData("192.168.178.20", Reach.Home)]
    [InlineData("10.0.0.7", Reach.Home)]
    [InlineData("172.16.4.1", Reach.Home)]
    [InlineData("172.31.255.255", Reach.Home)]
    [InlineData("100.64.0.1", Reach.Shared)]
    [InlineData("100.127.255.254", Reach.Shared)]
    [InlineData("100.128.0.1", Reach.Internet)]
    [InlineData("127.0.0.1", Reach.Nobody)]
    [InlineData("169.254.3.4", Reach.Nobody)]
    [InlineData("0.0.0.0", Reach.Nobody)]
    [InlineData("2a02:810d:1234::5", Reach.Internet)]
    [InlineData("fd00::1", Reach.Home)]
    [InlineData("fe80::1", Reach.Nobody)]
    [InlineData("::1", Reach.Nobody)]
    [InlineData("::ffff:192.168.1.2", Reach.Home)]
    public void It_is_known_who_can_reach_an_address(string address, Reach reach) =>
        Assert.Equal(reach, Addresses.ReachOf(IPAddress.Parse(address)));

    [Fact]
    public void The_own_addresses_are_of_the_kind_asked_for()
    {
        // Which ones this computer has is not for a test to know, only that none is of the wrong kind.
        if (Addresses.InHomeNetwork() is { } home) Assert.Equal(Reach.Home, Addresses.ReachOf(home));
        if (Addresses.OnInternetV6() is { } global) Assert.Equal(Reach.Internet, Addresses.ReachOf(global));
    }

    [Fact]
    public void Without_a_router_the_search_ends_and_harms_nothing()
    {
        // Where tests run there is no router that opens ports, and at home the test must not open one either:
        // it asks for a port no router hands out to a program.
        var watch = Stopwatch.StartNew();
        using var router = RouterPort.Open(port: 9, patience: TimeSpan.FromSeconds(1));
        while (router.State == RouterState.Searching && watch.Elapsed.TotalSeconds < 5) Thread.Sleep(20);
        Assert.NotEqual(RouterState.Searching, router.State);
        Assert.NotEqual(RouterState.Open, router.State);
    }
}
