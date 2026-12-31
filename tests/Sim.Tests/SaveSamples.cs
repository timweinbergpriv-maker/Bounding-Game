using System.Collections;
using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// The matches whose files show that later versions still read those of this one. Together they are meant to contain
/// everything a match can: what is new in the game belongs into one of them.
/// </summary>
internal static class SaveSamples
{
    public static IEnumerable<(string Name, Func<LocalSession> Play)> All =>
    [
        ("operation", Operation),
        ("bruecken", Bridges),
        ("gefecht", Battle),
        ("daecher", Roofs),
        ("verteidigung", Defence),
        ("uebungsplatz", Practice),
        ("handgriffe-1", Moments),
        ("handgriffe-2", Moments),
        ("hinterland-1", Rear),
        ("hinterland-2", Rear),
        ("entschieden", Decided),
        ("mission-1", () => Played(new MissionTests.Commander(3, trucks: 4), commander => commander.Play(300)).Session),
        ("mission-2", () => Played(new KaltenriedTests.Commander(3), commander => commander.Play(600)).Session),
        ("mission-3", () => Played(new BrueckmuehlTests.Commander(3), commander => commander.Play(500)).Session),
        ("mission-4", () => Played(new HoeheTests.Commander(3), commander => commander.Play(500)).Session),
        ("mission-5", () => Played(new JuliTests.Commander(3, JuliTests.With(holdsHill: false)), commander =>
        {
            commander.Play(1000, () => commander.Run.Step.Id == "truce");
            commander.Play(20);
        }).Session),
        ("mission-6", () => Played(new SeptemberTests.Commander(3, SeptemberTests.With(isGood: true)), commander => commander.Play(400)).Session),
        ("mission-7", () => Played(new AussenpostenTests.Commander(3, AussenpostenTests.With(village: 3), [0, 2, 0]), commander =>
        {
            commander.Play(900, () => commander.Night == 2);
            commander.Play(90);
        }).Session),
    ];

    /// <summary>A short match from its beginning on, with all its orders.</summary>
    public static MatchRecording Recording()
    {
        var simulation = VillageMatch.Create(7);
        var session = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        session.Record();
        int[] own = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        session.Send(new MoveCommand(own, new Order(new(100, 100), 0, Formation.Line, Approach.Fast)));
        session.Send(new QueueCommand([own[0]], new AttackCommand([], new Order(new(130, 100)), AttackWay.Bounds)));
        foreach (var deed in Enum.GetValues<Deed>())
        {
            Run(session, 5);
            session.Send(new ActCommand([own[(int)deed % own.Length]], deed, new(110, 90 + (int)deed)));
        }
        return session.TakeRecording(DateTime.Now, "Ansicht")!;
    }

    /// <summary>A campaign that has come to its end, with a platoon that remembers what happened.</summary>
    public static Campaign Campaign()
    {
        var first = Platoon.Create();
        return new Campaign([first, .. Enumerable.Range(1, Bounding.Sim.Campaign.Missions.Count).Select(mission => AussenpostenTests.With(village: mission % 4) with { HoldsHill = mission > 4 })]);
    }

    /// <summary>Two bases by night while the weather turns, supply, and squads of every kind in contact with each other.</summary>
    private static LocalSession Operation()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 1, Rivers = 0, Woods = 2, Seed = 4 });
        map.Conditions = new(Daylight.Night, Weather.Clear, IsChanging: true);
        map.Weather = new(Weather.Clear, Weather.Rain, 0.4f);
        var simulation = new Simulation(map, seed: 4);
        simulation.BeginOperation(ForceSize.Medium);
        var middle = map.Depth / 2f;
        foreach (var player in new[] { 0, 1 })
        {
            var start = simulation.Squads.First(squad => squad.Player == player).Centre;
            foreach (var (index, type) in Enum.GetValues<SquadType>().Index())
                simulation.AddSquad(player, type, new(start.X, middle + (index - 6) * 9), player == 0 ? 0 : MathF.PI);
        }
        PutUp(simulation, StructureKind.AidStation);
        return Fight(simulation, 90, new OperationBot(1, map));
    }

    /// <summary>What takes a few seconds only, all in one place: heavy weapons, grenades, an attack on a house.</summary>
    private static LocalSession Moments()
    {
        var map = new GameMap(200, 120);
        var house = Houses.Plan(120, 56, 11, 8, 6.5f, 1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed: 8);
        simulation.BeginOperation();
        Squad Add(int player, SquadType type, float x, float z) => simulation.AddSquad(player, type, Near(map, new(x, z)), player == 0 ? 0 : MathF.PI);

        var (mortar, launcher, throwers) = (Add(0, SquadType.Mortar, 40, 90), Add(0, SquadType.AntiTank, 85, 80), Add(0, SquadType.Rifle, 107, 60));
        var guns = Add(0, SquadType.MachineGun, 80, 40);
        var enemy = Add(1, SquadType.Rifle, 138, 60);
        Add(1, SquadType.Tank, 150, 90);
        Add(1, SquadType.Rifle, 140, 34);

        var session = new LocalSession(simulation, 0, new OperationBot(1, map));
        session.Send(new ActCommand([mortar.Id], Deed.Bombard, enemy.Centre));
        session.Send(new ActCommand([launcher.Id], Deed.Bombard, Middle(house)));
        session.Send(new ActCommand([throwers.Id], Deed.Grenade, Middle(house)));
        session.Send(new SetMissionCommand([throwers.Id, guns.Id], 1, MissionKind.Attack, [Middle(house)], 20));
        return session;
    }

    /// <summary>Behind the front, out of sight of the enemy: a stretcher, men who need ammunition or a fallen man's weapon, and guns that fire.</summary>
    private static LocalSession Rear()
    {
        var (simulation, station) = MedicalTests.WithStation();
        Squad Add(SquadType type, float x, float z) => simulation.AddSquad(0, type, Near(simulation.Map, station.Centre + new Vector2(x, z)), 0);
        var (hit, empty, guns, launcher, mortar) = (Add(SquadType.Rifle, 60, 0), Add(SquadType.Rifle, 70, 25), Add(SquadType.MachineGun, 60, -25), Add(SquadType.AntiTank, 80, -15), Add(SquadType.Mortar, 80, 10));
        var session = new LocalSession(simulation, 0);
        Run(session, (int)Balance.Default.Artillery.FirstReadySeconds + 1);

        var victim = MedicalTests.Down(simulation, hit, Wound.Critical, hit.Members[^1].Position);
        session.Send(new ActCommand([hit.Id], Deed.Recover, victim.Position));
        foreach (var man in empty.Members) man.Weapon.SpareMagazines = 0;
        // Whoever has the heavy weapon is down, and another takes it over.
        simulation.World.Combat.Strike(guns.Members.First(man => man.Weapon.Type == WeaponType.MachineGun), Wound.Dead);
        simulation.World.Combat.Strike(launcher.Members.First(man => man.Gear is not null), Wound.Dead);
        simulation.World.Operation!.Sides[0].Supply = 500;
        session.Send(new FireSupportCommand(FireKind.Explosive, station.Centre + new Vector2(170, 0)));
        session.Send(new ActCommand([mortar.Id], Deed.Bombard, station.Centre + new Vector2(180, 10)));
        return session;
    }

    /// <summary>The time is up, and the result is on the screen.</summary>
    private static LocalSession Decided()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 1, Woods = 2, Seed = 4 });
        var simulation = new Simulation(map, seed: 9);
        simulation.BeginOperation(victory: new VictoryRules(LimitMinutes: 1));
        var session = new LocalSession(simulation, 0, new OperationBot(1, map));
        Run(session, 65);
        return session;
    }

    private static void PutUp(Simulation simulation, StructureKind kind)
    {
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        var place = Enumerable.Range(0, 400).Select(i => home + (10 + i / 20) * Formations.Direction(i * 0.7f)).First(place => simulation.CanBuild(0, kind, place));
        simulation.Submit(0, new BuildCommand([], kind, place));
        simulation.Step();
        simulation.World.Operation.Structures.Single(structure => structure.Kind == kind).Built = 1;
    }

    /// <summary>One bridge is down and engineers lay a new deck, at the other one they put charges.</summary>
    private static LocalSession Bridges()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 3, Rivers = 1, Woods = 4, Seed = 4 });
        var simulation = new Simulation(map, seed: 4);
        simulation.BeginOperation(ForceSize.Large);
        var session = new LocalSession(simulation, 0, new OperationBot(1, map, BotLevel.Hard));
        Run(session, 60);
        simulation.World.Crossings.Blow(0, 1);
        foreach (var (number, deed) in new[] { (0, Deed.Mend), (1, Deed.Demolish) })
        {
            var bridge = map.Bridges[number];
            var squad = simulation.AddSquad(0, SquadType.Engineer, Near(map, bridge.Centre - new Vector2(bridge.Width / 2f + 4, 0)), 0);
            session.Send(new ActCommand([squad.Id], deed, bridge.Centre));
        }
        for (var second = 0; second < 90 && simulation.World.Crossings.Report(0, all: true).Count(work => work.Progress > 0.1f) < 2; second++) Run(session, 1);
        return session;
    }

    private static LocalSession Battle()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 2, Rivers = 1, Woods = 4, Seed = 4 });
        var simulation = new Simulation(map, seed: 5);
        Armies.Deploy(simulation);
        var session = Fight(simulation, 75, new GarrisonBot(1, map));
        // One who has given up and whom the others lead away.
        foreach (var man in simulation.Squads.Where(squad => squad.Player == 1).SelectMany(squad => squad.Fit).Take(2).ToList()) Captives.GiveUp(simulation.World, man, 0);
        Run(session, 3);
        return session;
    }

    /// <summary>A desert village in a sandstorm that is about to end, with men on flat roofs and in the houses below.</summary>
    private static LocalSession Roofs()
    {
        var map = new GameMap(200, 120) { Scenery = Scenery.Desert, Conditions = new(Daylight.Dusk, Weather.Sandstorm, IsChanging: true) };
        map.Weather = new(Weather.Sandstorm, Weather.Clear, 0.2f);
        Building[] houses = [.. new[] { (70, 30), (70, 70), (110, 30), (110, 70) }.Select(place => Houses.Plan(place.Item1, place.Item2, 11, 8, 4.5f, 1, 0, hasFlatRoof: true))];
        foreach (var house in houses) map.AddBuilding(house);
        var simulation = new Simulation(map, seed: 6);
        foreach (var (index, house) in houses.Index())
        {
            var player = index / 2;
            var squad = simulation.AddSquad(player, SquadType.Rifle, Middle(house) + new Vector2(player == 0 ? -25 : 25, 0), player == 0 ? 0 : MathF.PI);
            simulation.Submit(player, new MoveCommand([squad.Id], new Order(Middle(house))));
        }
        var session = new LocalSession(simulation, 0);
        Run(session, 60);
        return session;
    }

    private static LocalSession Defence()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 2, Woods = 3, Seed = 7 });
        var simulation = new Simulation(map, seed: 7);
        simulation.BeginDefence(new DefenceOptions(Waves: 5, Level: BotLevel.Hard));
        var session = new LocalSession(simulation, 0, new WaveBot(1, map));
        Run(session, 5);
        session.Send(new CallWaveCommand());
        Run(session, 90);
        return session;
    }

    private static LocalSession Practice()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Seed = 1 });
        var plan = Setup(map);
        var simulation = new Simulation(map, seed: 3);
        simulation.BeginSandbox(plan);
        var session = new LocalSession(simulation, 0, SandboxBot.For(map, plan));
        Run(session, 75);
        return session;
    }

    /// <summary>Two platoons, and behind them everything one can dig or put up.</summary>
    public static SandboxPlan Setup(GameMap map)
    {
        var plan = SandboxPlan.Empty.AddPlatoon(map, 0).AddPlatoon(map, 1);
        foreach (var (index, kind) in Enum.GetValues<WorkKind>().Index())
        {
            var start = new Vector2(map.Width / 2f + 20, 30 + index * 16);
            plan = plan.Build(1, kind, [start, start + new Vector2(2, 8)], MathF.PI, hasCoveredWay: kind == WorkKind.Trench);
        }
        return plan;
    }

    private static LocalSession Fight(Simulation simulation, int seconds, IBot bot)
    {
        var session = new LocalSession(simulation, 0, bot);
        var enemy = simulation.Squads.First(squad => squad.Player == 1).Centre;
        var own = simulation.Squads.Where(squad => squad.Player == 0).ToList();
        var half = Vector2.Lerp(simulation.Squads[0].Centre, enemy, 0.5f);
        int[] some = [.. own.Take(own.Count / 2).Select(squad => squad.Id)];
        session.Send(new MoveCommand(some, new Order(half, 0, Formation.Line, Approach.Fast)));
        session.Send(new QueueCommand(some, new AttackCommand([], new Order(Vector2.Lerp(half, enemy, 0.5f)))));
        session.Send(new FortifyCommand([own[^1].Id], WorkKind.Trench, half + new Vector2(-30, 0), half + new Vector2(-30, 12)));
        session.Send(new SetMissionCommand([own[^2].Id], 1, MissionKind.HoldLine, [half + new Vector2(-15, -20), half + new Vector2(-15, 20)]));
        session.Send(new SetMissionCommand([own[^3].Id], 2, MissionKind.SecureArea, [half + new Vector2(-40, 0)], 25));
        Run(session, seconds - 15);
        // These are under way at the moment of saving.
        if (own.Find(squad => squad.Type == SquadType.Drone) is { } drones) session.Send(new ActCommand([drones.Id], Deed.Scout, half));
        if (own.Find(squad => squad.Type == SquadType.Engineer) is { } engineers) session.Send(new ActCommand([engineers.Id], Deed.Entrench, engineers.Centre + new Vector2(10, 0)));
        session.Send(new FireSupportCommand(FireKind.Explosive, enemy));
        Run(session, 15);
        return session;
    }

    private static Vector2 Middle(Building house) => new(house.X + house.Width / 2f, house.Z + house.Depth / 2f);

    private static Vector2 Near(GameMap map, Vector2 wish) =>
        Enumerable.Range(0, 400).Select(step => wish + Formations.Direction(step * 0.7f) * (step * 0.1f)).First(map.IsPassable);

    private static T Played<T>(T commander, Action<T> play)
    {
        play(commander);
        return commander;
    }

    private static void Run(LocalSession session, int seconds)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++) session.Advance(Simulation.TickSeconds);
    }

    /// <summary>
    /// Lets the match go on for a while and holds on to it at the moment at which it contains the most of what is still
    /// missing: a grenade in the air, a man who fetches ammunition. Takes that off the list.
    /// </summary>
    public static CapturedMatch BestMoment(LocalSession session, string name, HashSet<Type> missing)
    {
        const int Seconds = 90, TicksBetween = 5;
        HashSet<Type> best = [.. ClassesIn(session).Where(missing.Contains)];
        var captured = session.Capture(name, DateTime.Now);
        // The commanders of the missions would have to go on giving orders.
        for (var look = 0; session.Script is null && look < Seconds * Simulation.TicksPerSecond / TicksBetween; look++)
        {
            for (var tick = 0; tick < TicksBetween; tick++) session.Advance(Simulation.TickSeconds);
            HashSet<Type> found = [.. ClassesIn(session).Where(missing.Contains)];
            if (found.Count <= best.Count) continue;
            (best, captured) = (found, session.Capture(name, DateTime.Now));
        }
        missing.ExceptWith(best);
        return captured;
    }

    /// <summary>The classes of which a match contains at least one object.</summary>
    public static HashSet<Type> ClassesIn(LocalSession session)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var classes = new HashSet<Type>();
        var open = new Stack<object?>([session.Simulation, session.Map, session.Script, .. session.Bots]);
        while (open.TryPop(out var next))
        {
            if (next is null or string || StateSchema.IsPlain(next.GetType()) || !next.GetType().IsValueType && !seen.Add(next)) continue;
            if (next.GetType().Assembly == typeof(Simulation).Assembly) classes.Add(next.GetType());
            if (next is IDictionary pairs)
            {
                foreach (DictionaryEntry pair in pairs)
                {
                    open.Push(pair.Key);
                    open.Push(pair.Value);
                }
            }
            else if (next is IEnumerable many)
            {
                foreach (var item in many) open.Push(item);
            }
            else
            {
                foreach (var field in StateSchema.Fields(next.GetType())) open.Push(field.GetValue(next));
            }
        }
        return classes;
    }
}
