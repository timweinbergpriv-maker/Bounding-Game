using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

public enum MatchKind
{
    /// <summary>Alone against the computer.</summary>
    Local,
    Host,
    Join,
}

/// <summary>A practice ground to begin with, or to change first.</summary>
/// <param name="Looks">Where the camera was, to go on from there.</param>
public sealed record SandboxLaunch(SandboxPlan Plan, bool IsSetup, CameraPlace? Looks = null);

/// <summary>
/// How matches of this program are started. The menus set it, and so does the command
/// line: <c>--host</c> or <c>--join=address</c>, each with an optional <c>:port</c>.
/// </summary>
/// <param name="Invite">The invitation of the host to join by, instead of <paramref name="Address"/>.</param>
/// <param name="AddressServers">
/// Whom to ask where the internet sees this game, instead of the public servers: <c>--stun=address:port,address:port</c>.
/// For the lab of the developers, where two games sit behind routers that lead nowhere.
/// </param>
/// <param name="Map">Which map is played, as in <see cref="MatchSetup"/>. Who joins gets the map of the host.</param>
/// <param name="Mode">
/// The game is the operation, with bases and supply. <c>--mode=battle</c> starts the bare fight with all squads from the
/// start that lessons, missions and pictures of the developers build on. Who joins plays what the host plays.
/// </param>
/// <param name="Force">How many men each side of an operation can bring up. <c>--force=large</c> on the command line.</param>
/// <param name="Victory">What decides an operation, instead of the usual rules: <c>--victory=lastman</c>, <c>--limit=30</c> in minutes.</param>
/// <param name="EnemySupply">How much of the usual supply the computer gets in an operation: <c>--enemy-supply=150</c> in percent.</param>
/// <param name="Level">How well the computer plays in an operation. <c>--level=hard</c> sets it.</param>
/// <param name="Defence">How many waves come if the mode is a defence. <c>--waves=5</c> sets it, 0 goes on without an end.</param>
/// <param name="Sandbox">How the practice ground is set up if that is the mode. Without it the player sets it up first, <c>--mode=sandbox</c>.</param>
/// <param name="Conditions">Time of day and weather: <c>--time=night</c> and <c>--weather=snow</c>, or <c>--weather=changing</c>.</param>
/// <param name="IsTogether">Who hosts and who joins lead one side together against the computer: <c>--together</c> beside <c>--host</c>.</param>
/// <param name="IsPairs">Two against two, with two places on each side: <c>--pairs</c> beside <c>--host</c>.</param>
/// <param name="Name">What this player calls himself towards the others, instead of the name from the settings: <c>--name=Ada</c>.</param>
/// <param name="LagMs">Makes the line worse by this many milliseconds each way, to try out the internet at home.</param>
/// <param name="IsDemo">Sends all own squads to the village at once, so that a test needs no clicks.</param>
/// <param name="IsLogged">Writes a line about the connection to the output every second.</param>
/// <param name="RematchAfter">Asks for another match after this many seconds of every match, so that a test needs no clicks: <c>--rematch=20</c>.</param>
/// <param name="PlaysOn">Asks to go on as soon as an operation is decided, so that a test needs no clicks: <c>--playon</c>.</param>
/// <param name="Scenario">The scripted match to play instead of one on <paramref name="Map"/>, such as a lesson of the tutorial.</param>
/// <param name="Platoon">Who goes into it, if that is a mission of the campaign.</param>
/// <param name="Replay">A recorded match to watch instead of playing one. <c>--replay=file</c> takes one from anywhere.</param>
/// <param name="Loaded">A saved match to go on with instead of a new one. <c>--load=file</c> takes one from anywhere, such as a scene that a test has set up.</param>
public sealed record MatchLaunch(
    MatchKind Kind, string Address = "127.0.0.1", int Port = Protocol.DefaultPort, int LagMs = 0, bool IsDemo = false, bool IsLogged = false,
    string Map = MatchSetup.Village, Scenario? Scenario = null, Platoon? Platoon = null,
    LoadedMatch? Loaded = null,
    GameMode Mode = GameMode.Operation, BotLevel Level = BotLevel.Normal, DefenceOptions? Defence = null, ForceSize Force = ForceSize.Small,
    Invite? Invite = null,
    SandboxLaunch? Sandbox = null,
    IPEndPoint[]? AddressServers = null,
    int RematchAfter = 0,
    bool PlaysOn = false,
    Conditions Conditions = default,
    ReplayLaunch? Replay = null,
    bool IsTogether = false,
    bool IsPairs = false,
    string? Name = null,
    VictoryRules? Victory = null,
    int EnemySupply = 100)
{
    /// <summary>What the next match will be. A lobby or a list of saved matches may set this before it changes to the match.</summary>
    public static MatchLaunch Next { get; set; } = FromCommandLine(OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()));

    public bool IsNetwork => Kind != MatchKind.Local;

    public LineQuality Line => new(LagMs / 1000.0, LagMs / 3000.0, LagMs > 0 ? 0.02 : 0);

    public static MatchLaunch FromCommandLine(IEnumerable<string> arguments)
    {
        var launch = new MatchLaunch(MatchKind.Local);
        foreach (var argument in arguments)
        {
            var (name, value) = argument.Split('=', 2) is [var left, var right] ? (left, right) : (argument, "");
            launch = name switch
            {
                "--host" => launch with { Kind = MatchKind.Host, Port = Number(value, launch.Port) },
                "--join" => WithAddress(launch with { Kind = MatchKind.Join }, value),
                "--lag" => launch with { LagMs = Math.Clamp(Number(value, 75), 0, 1000) },
                "--demo" => launch with { IsDemo = true },
                "--map" when MatchSetup.Knows(value) => launch with { Map = value },
                "--mode" when Enum.TryParse<GameMode>(value, ignoreCase: true, out var mode) => launch with { Mode = mode },
                "--time" when Enum.TryParse<Daylight>(value, ignoreCase: true, out var daylight) => launch with { Conditions = launch.Conditions with { Daylight = daylight } },
                "--weather" when value == "changing" => launch with { Conditions = launch.Conditions with { IsChanging = true } },
                "--weather" when Enum.TryParse<Weather>(value, ignoreCase: true, out var weather) => launch with { Conditions = launch.Conditions with { Weather = weather } },
                "--force" when Enum.TryParse<ForceSize>(value, ignoreCase: true, out var force) => launch with { Force = force },
                "--victory" when Enum.TryParse<VictoryGoal>(value, ignoreCase: true, out var goal) => launch with { Victory = (launch.Victory ?? new()) with { Goal = goal } },
                "--limit" => launch with { Victory = (launch.Victory ?? new()) with { LimitMinutes = Number(value, 0) } },
                "--enemy-supply" => launch with { EnemySupply = Number(value, 100) },
                "--level" when Enum.TryParse<BotLevel>(value, ignoreCase: true, out var level) && Enum.IsDefined(level) => launch with { Level = level, Defence = (launch.Defence ?? new DefenceOptions()) with { Level = level } },
                "--waves" => launch with { Defence = (launch.Defence ?? new DefenceOptions()) with { Waves = Number(value, new DefenceOptions().Waves) } },
                "--lesson" when ScenarioCatalog.Find(value) is { } lesson => launch with { Scenario = lesson },
                "--load" when value.Length > 0 => launch with { Loaded = SaveFiles.Load(new SavedGame(value, null, default)) },
                "--replay" when value.Length > 0 => launch with { Replay = new ReplayLaunch(ReplayFiles.Open(value)) },
                "--together" => launch with { IsTogether = true },
                "--pairs" => launch with { IsPairs = true },
                "--name" => launch with { Name = value },
                "--netlog" => launch with { IsLogged = true },
                "--rematch" => launch with { RematchAfter = Math.Clamp(Number(value, 20), 1, 3600) },
                "--playon" => launch with { PlaysOn = true },
                "--stun" => launch with { AddressServers = [.. value.Split(',').Select(server => IPEndPoint.TryParse(server, out var parsed) ? parsed : null).OfType<IPEndPoint>()] },
                _ => launch,
            };
        }
        return launch;
    }

    private static MatchLaunch WithAddress(MatchLaunch launch, string value)
    {
        if (value.Length == 0) return launch;
        if (Bounding.Net.Invite.Parse(value) is { IsAnswer: false } invite) return launch with { Invite = invite };
        // What cannot be an address is tried as it stands, and the match then says that nobody answers there.
        return Addresses.Parse(value) is var (host, port) ? launch with { Address = host, Port = port } : launch with { Address = value };
    }

    private static int Number(string value, int otherwise) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : otherwise;
}
