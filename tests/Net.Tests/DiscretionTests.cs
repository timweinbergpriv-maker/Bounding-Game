using Bounding.Net;

namespace Bounding.Tests;

public class DiscretionTests
{
    [Theory]
    [InlineData(@"C:\Users\Kim Muster\AppData\Roaming\Godot", @"~\AppData\Roaming\Godot")]
    [InlineData("in c:/users/kim muster/Bounding/Main.cs:line 40", "in ~/Bounding/Main.cs:line 40")]
    [InlineData("\"C:\\\\Users\\\\Kim Muster\\\\x\"", "\"~\\\\x\"")]
    [InlineData("Kim Muster hat gespeichert", "<Name> hat gespeichert")]
    [InlineData("Verbinde mit 192.168.178.20:24680 …", "Verbinde mit <Adresse>:24680 …")]
    [InlineData("von 2001:db8::1 und [fe80::1]", "von <Adresse> und [<Adresse>]")]
    [InlineData("Treiber 32.0.15.6109, um 12:30:11, Vulkan 1.4.354", "Treiber 32.0.15.6109, um 12:30:11, Vulkan 1.4.354")]
    [InlineData("at Bounding.Sim.Mind::Decide", "at Bounding.Sim.Mind::Decide")]
    public void What_tells_who_the_player_is_disappears(string text, string expected) =>
        Assert.Equal(expected, Discretion.Hide(text, @"C:\Users\Kim Muster", "Kim Muster"));

    [Fact]
    public void A_short_name_stays_inside_other_words() =>
        Assert.Equal("Animation von <Name>", Discretion.Hide("Animation von Nim", "", "nim"));
}
