using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests.Lab;

/// <summary>One battle to measure: the match, who leads it, and how long it is watched.</summary>
internal sealed class Scenario(Simulation simulation, float seconds, Action? step = null)
{
    public Simulation Simulation => simulation;

    /// <summary>Plays the battle to the end and returns what was counted.</summary>
    public BattleLog Play(Action<BattleLog>? afterEachStep = null)
    {
        var log = new BattleLog(simulation, step);
        while (simulation.Tick < seconds * Simulation.TicksPerSecond)
        {
            log.Step();
            afterEachStep?.Invoke(log);
        }
        return log;
    }
}

/// <summary>
/// The test battles of the soldier AI. In each of them side 0 is the one whose behaviour is
/// in question, and each starts the same way for the same seed.
/// </summary>
internal static class Scenarios
{
    public static readonly (string Name, Func<uint, Scenario> Create)[] All =
    [
        ("Von hinten angegriffen", FromBehind),
        ("Von der Seite angegriffen", FromTheSide),
        ("Begegnung an der Hausecke", AroundTheCorner),
        ("Vorbeimarsch im Rücken", PassingBehind),
        ("Nachbartrupp im Gefecht", NeighbourInContact),
        ("Feuerüberfall von vorn", AmbushedFromTheFront),
        ("Begegnungsgefecht im Dorf", seed => Village(seed, SkirmishKind.Encounter)),
        ("Angriff im Dorf", seed => Village(seed, SkirmishKind.Attack)),
    ];

    /// <summary>Whole matches as they are played: both armies, each led by the simple opponent of the game.</summary>
    public static readonly (string Name, Func<uint, Scenario> Create)[] Whole =
    [
        ("Dorfkarte, ganze Armeen", seed => Match(VillageMatch.CreateMap(), seed, 420)),
        ("400 m mit Stadt", seed => Match(MapGenerator.Create(Town(seed)), seed, 600)),
        ("400 m mit Fluss", seed => Match(MapGenerator.Create(River(seed)), seed, 600)),
    ];

    public static MapSettings Town(uint seed) => MapSettings.Default with { Towns = 1, Villages = 1, Farms = 3, Seed = seed };

    public static MapSettings River(uint seed) => MapSettings.Default with { Rivers = 1, Villages = 2, Farms = 3, Seed = seed };

    public static Scenario Match(GameMap map, uint seed, float seconds)
    {
        var simulation = new Simulation(map, seed);
        Armies.Deploy(simulation);
        IBot[] bots = [new GarrisonBot(0, map), new GarrisonBot(1, map)];
        return new Scenario(simulation, seconds, () =>
        {
            foreach (var bot in bots)
                foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player)))
                    simulation.Submit(bot.Player, command);
            simulation.Step();
        });
    }

    /// <summary>A halted squad looks east while an enemy squad walks up from the west.</summary>
    public static Scenario FromBehind(uint seed) => Approached(seed, new Vector2(30, 50));

    public static Scenario FromTheSide(uint seed) => Approached(seed, new Vector2(120, 140));

    private static Scenario Approached(uint seed, Vector2 from)
    {
        var map = new GameMap(220, 180);
        Scatter(map, seed);
        var simulation = new Simulation(map, seed);
        var place = new Vector2(120, 50);
        simulation.AddSquad(0, SquadType.Rifle, place, 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, from, Formations.Facing(place - from));
        var goal = place + Vector2.Normalize(from - place) * 8;
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(goal, null, Formation.Line)));
        return new Scenario(simulation, 150);
    }

    /// <summary>Two squads walk round the same end of a long building and meet at a few metres.</summary>
    public static Scenario AroundTheCorner(uint seed)
    {
        var map = new GameMap(120, 80);
        map.AddBuilding(new Building(56, 0, 8, 50, 5));
        var simulation = new Simulation(map, seed);
        var own = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(90, 30), MathF.PI);
        simulation.Submit(0, new MoveCommand([own.Id], new Order(new(90, 30), null, Formation.Column)));
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(30, 30), null, Formation.Column)));
        return new Scenario(simulation, 90);
    }

    /// <summary>An enemy squad that must not fire crosses 15 m behind a halted squad.</summary>
    public static Scenario PassingBehind(uint seed)
    {
        var map = new GameMap(160, 100);
        var simulation = new Simulation(map, seed);
        simulation.AddSquad(0, SquadType.Rifle, new(80, 50), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(65, 6), MathF.PI / 2);
        simulation.Submit(1, new MoveCommand([enemy.Id],
            new Order(new(65, 94), null, Formation.Column, Approach.Careful, Freedom.Tight, FireRule.Hold)));
        return new Scenario(simulation, 70);
    }

    /// <summary>
    /// One squad fights an enemy that the squad next to it cannot see behind a hedge. Side 0 is
    /// measured on how fast the second squad learns of him.
    /// </summary>
    public static Scenario NeighbourInContact(uint seed)
    {
        var map = new GameMap(200, 120);
        map.Fill(60, 0, 1, 60, Terrain.LowWall);
        map.Fill(0, 60, 200, 1, Terrain.Hedge);
        var simulation = new Simulation(map, seed);
        simulation.AddSquad(0, SquadType.Rifle, new(56, 30), 0);
        simulation.AddSquad(0, SquadType.Rifle, new(56, 85), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(170, 30), MathF.PI);
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(70, 30), null, Formation.Line)));
        return new Scenario(simulation, 90);
    }

    /// <summary>A halted squad in the open is fired at from the front, with a wall a few steps away.</summary>
    public static Scenario AmbushedFromTheFront(uint seed)
    {
        var map = new GameMap(160, 60);
        map.Fill(28, 16, 1, 28, Terrain.LowWall);
        map.Fill(120, 16, 1, 28, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(123, 30), MathF.PI);
        return new Scenario(simulation, 60);
    }

    /// <summary>The self-playing skirmishes of the title screen, of the wanted kind only.</summary>
    public static Scenario Village(uint seed, SkirmishKind kind)
    {
        for (var attempt = seed * 1000; ; attempt++)
        {
            var skirmish = new Skirmish(attempt);
            if (skirmish.Kind != kind) continue;
            return new Scenario(skirmish.Simulation, 100, skirmish.Step);
        }
    }

    /// <summary>A few walls and trees, different for every seed, so that no result hangs on one layout.</summary>
    private static void Scatter(GameMap map, uint seed)
    {
        var random = new RandomStream(seed, 9999);
        for (var i = 0; i < 14; i++)
        {
            int x = (int)(random.Next() * (map.Width - 12)) + 2, z = (int)(random.Next() * (map.Depth - 12)) + 2;
            switch (i % 3)
            {
                case 0:
                    map.Fill(x, z, 1 + (int)(random.Next() * 8), 1, Terrain.LowWall);
                    break;
                case 1:
                    map.Fill(x, z, 1, 1 + (int)(random.Next() * 8), Terrain.LowWall);
                    break;
                default:
                    map.Set(x, z, Terrain.Tree);
                    break;
            }
        }
    }
}
