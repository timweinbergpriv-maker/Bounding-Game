using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The computer player of an operation: it has to build up, take sites and come for the base by itself.</summary>
public class OperationBotTests
{
    private const string Generated = "gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-1";
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static Simulation Operation(string code, uint seed)
    {
        var map = code == "village" ? VillageMatch.CreateMap() : MapCatalog.Find(code) is { } known ? known.Create() : MapGenerator.Create(MapSettings.FromCode(code)!);
        var simulation = new Simulation(map, seed);
        simulation.BeginOperation();
        return simulation;
    }

    /// <summary>Lets the bots play the given players for so many seconds, or until the operation is over.</summary>
    private static void Play(Simulation simulation, float seconds, params int[] players)
    {
        IBot[] bots = [.. players.Select(player => new OperationBot(player, simulation.Map))];
        Play(simulation, seconds, bots);
    }

    private static void Play(Simulation simulation, float seconds, IBot[] bots)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && StateOf(simulation, 0).Winner < 0; i++)
        {
            foreach (var bot in bots)
                foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
            simulation.Step();
        }
    }

    private static OperationState StateOf(Simulation simulation, int player) => simulation.TakeSnapshot(player).Operation!;

    private static int Squads(Simulation simulation, int player, params SquadType[] types) =>
        simulation.Squads.Count(squad => squad.Player == player && types.Contains(squad.Type) && squad.Members.Any(member => member.Condition.IsConscious));

    [Theory]
    [InlineData("village", 1)]
    [InlineData("village", 4)]
    [InlineData(Generated, 2)]
    public void It_builds_a_barracks_sends_for_riflemen_and_takes_a_site(string code, uint seed)
    {
        var simulation = Operation(code, seed);
        Play(simulation, 240, 1);

        var state = StateOf(simulation, 1);
        Assert.Contains(state.Structures, structure => structure is { Player: 1, Kind: StructureKind.Barracks, Built: 1 });
        // The squad it sent for counts, whatever became of the first one in the fight for the site.
        Assert.True(simulation.Squads.Count(squad => squad is { Player: 1, Type: SquadType.Rifle }) >= 2, "No second squad of riflemen.");
        Assert.Contains(state.Sites, site => site.Owner == 1);
        Assert.True(state.Inflow > Balance.Default.Operation.BaseInflow, "The site brings no supply.");
    }

    [Fact]
    public void It_goes_on_to_armoury_aid_station_and_machine_guns()
    {
        var simulation = Operation(Generated, 1);
        Play(simulation, 450, 1);

        var built = StateOf(simulation, 1).Structures.Where(structure => structure is { Player: 1, Built: 1 }).Select(structure => structure.Kind).ToList();
        Assert.Contains(StructureKind.Armoury, built);
        Assert.Contains(StructureKind.AidStation, built);
        Assert.True(Squads(simulation, 1, SquadType.MachineGun) >= 1, "No machine gun.");
        Assert.True(StateOf(simulation, 1).Men <= StateOf(simulation, 1).MenLimit, "More men than the sites allow.");
    }

    [Fact]
    public void Not_every_match_brings_the_same_heavier_squads()
    {
        var kinds = new System.Collections.Concurrent.ConcurrentDictionary<SquadType, bool>();
        var matches = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        // Three matches out of four bring the same mix, so twelve of them were all alike every now and then.
        Parallel.For(1, 25, seed =>
        {
            var simulation = Operation(Generated, (uint)seed);
            Play(simulation, 700, 0, 1);
            foreach (var squad in simulation.Squads) kinds[squad.Type] = true;
            matches[string.Join(",", simulation.Squads.Select(squad => squad.Type).Distinct().Order())] = true;
        });
        Assert.Contains(SquadType.MachineGun, kinds.Keys);
        Assert.Contains(SquadType.Drone, kinds.Keys);
        // Which of the other kinds shows up within these few matches hangs on how the fights go: over 24 of
        // them a mortar came in 4, a jammer in 2 to 6, and one of the two in 6 to 8. So any of them will do, as long as the matches differ.
        Assert.Contains(kinds.Keys, kind => kind is SquadType.Mortar or SquadType.Jammer or SquadType.AntiTank or SquadType.Marksman);
        Assert.True(matches.Count >= 2, "Every match brought the same kinds of squads.");
    }

    [Fact]
    public void A_crew_without_bombs_goes_home_for_new_ones_and_comes_back()
    {
        var simulation = Operation("village", 1);
        // Nobody disturbs it on its way.
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        var crew = simulation.AddSquad(1, SquadType.Mortar, home + new Vector2(-90, 0), 0);
        var gear = crew.Members.Single(man => man.Gear is not null).Gear!;
        gear.Left = 0;
        Play(simulation, 160, 1);
        Assert.Equal(gear.Values.Supply, gear.Left);
    }

    [Fact]
    public void With_supply_to_spare_it_sends_for_vehicles()
    {
        var simulation = Operation(Generated, 1);
        IBot[] bots = [new OperationBot(1, simulation.Map)];
        for (var i = 0; i < 12; i++)
        {
            simulation.World.Operation!.Sides[1].Supply = 1000;
            Play(simulation, 60, bots);
        }
        Assert.Contains(simulation.Squads, squad => squad.Player == 1 && squad.Type.Part() == SquadPart.Armour);
    }

    [Fact]
    public void A_damaged_vehicle_goes_home_and_is_mended()
    {
        var simulation = Operation("village", 1);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var side = simulation.World.Operation!.Sides[1];
        var vehicle = simulation.AddSquad(1, SquadType.Carrier, side.Base.Centre + new Vector2(-90, 0), 0).Vehicle!;
        vehicle.Damage = 0.5f;
        IBot[] bots = [new OperationBot(1, simulation.Map)];
        var least = 1f;
        for (var i = 0; i < 15; i++)
        {
            side.Supply = 500;
            Play(simulation, 10, bots);
            least = MathF.Min(least, vehicle.Damage);
        }
        Assert.Equal(0, least);
    }

    /// <summary>A squad of the enemy stands in the open where a squad of the computer player can see it, but too far off to be hit by its shells.</summary>
    [Theory]
    [InlineData(125, true)]
    [InlineData(70, false)]
    public void It_fires_its_artillery_at_men_in_the_open_but_not_beside_its_own(float distance, bool isExpected)
    {
        var simulation = new Simulation(new GameMap(200, 200), 3);
        simulation.BeginOperation();
        var place = new Vector2(80, 30);
        simulation.AddSquad(0, SquadType.Rifle, place, 0);
        simulation.AddSquad(1, SquadType.Rifle, place + new Vector2(0, distance), 0);
        simulation.AddSquad(1, SquadType.Rifle, place + new Vector2(20, distance), 0);
        foreach (var squad in simulation.Squads)
            simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        for (var i = 0; i < Balance.Default.Artillery.FirstReadySeconds * Simulation.TicksPerSecond + 2; i++) simulation.Step();
        simulation.World.Operation!.Sides[1].Supply = 500;

        // Only its thoughts are asked for, so that nobody moves in the meantime. While it has other wishes it spends its supply on them.
        var bot = new OperationBot(1, simulation.Map);
        var calls = new List<FireSupportCommand>();
        for (var i = 0; i < 10 * Simulation.TicksPerSecond; i++)
        {
            var commands = bot.Think(simulation.TakeSnapshot(1)).ToList();
            calls.AddRange(commands.OfType<FireSupportCommand>());
            foreach (var command in commands.Where(command => command is BuildCommand or RecruitCommand)) simulation.Submit(1, command);
            simulation.Step();
        }

        Assert.Equal(isExpected, calls.Count > 0);
        var men = simulation.TakeSnapshot(1).Soldiers;
        Assert.All(calls, call =>
        {
            Assert.True(men.Count(man => man.Player == 0 && Vector2.Distance(man.Position, call.Target) < 20) >= 5);
            Assert.DoesNotContain(men, man => man.Player == 1 && Vector2.Distance(man.Position, call.Target) < Balance.Default.Artillery.OwnMenClearance);
        });
    }

    /// <summary>Its men hear the enemy in the dark but do not see him.</summary>
    [Theory]
    [InlineData(Daylight.Night, BotLevel.Normal, 100, true)]
    [InlineData(Daylight.Night, BotLevel.Easy, 100, false)]
    [InlineData(Daylight.Day, BotLevel.Normal, 100, false)]
    [InlineData(Daylight.Night, BotLevel.Normal, 30, false)]
    public void At_night_it_fires_flares_over_enemies_it_only_suspects(Daylight daylight, BotLevel level, float distance, bool isExpected)
    {
        var simulation = new Simulation(new GameMap(200, 200) { Conditions = new(daylight) }, 3);
        simulation.BeginOperation();
        var own = simulation.AddSquad(1, SquadType.Rifle, new(80, 150), 0);
        simulation.Submit(1, new MoveCommand([own.Id], new Order(own.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        for (var i = 0; i < Balance.Default.Artillery.FirstReadySeconds * Simulation.TicksPerSecond + 2; i++) simulation.Step();
        simulation.World.Operation!.Sides[1].Supply = 500;

        var place = own.Centre - new Vector2(0, distance);
        Suspicion[] heard = [.. Enumerable.Range(0, 4).Select(i => new Suspicion(ContactKind.Infantry, place + new Vector2(i * 4 - 6, 0), 15))];
        var bot = new OperationBot(1, simulation.Map, level);
        var calls = new List<FireSupportCommand>();
        for (var i = 0; i < 10 * Simulation.TicksPerSecond; i++)
        {
            calls.AddRange(bot.Think(simulation.TakeSnapshot(1) with { Suspicions = heard }).OfType<FireSupportCommand>().Where(call => call.Kind == FireKind.Flare));
            simulation.Step();
        }
        Assert.Equal(isExpected, calls.Count > 0);
        Assert.All(calls, call => Assert.True(Vector2.Distance(call.Target, place) < 5));
    }

    [Fact]
    public void A_harder_one_brings_more_men_and_an_easy_one_takes_its_time()
    {
        var levels = Enum.GetValues<BotLevel>();
        var men = new int[levels.Length];
        var first = new int[levels.Length];
        Parallel.For(0, levels.Length, i =>
        {
            var simulation = Operation(Generated, 1);
            IBot[] bots = [new OperationBot(1, simulation.Map, levels[i])];
            Play(simulation, 10, bots);
            first[i] = simulation.TakeReplay().Commands.Count;
            Play(simulation, 440, bots);
            men[i] = simulation.Soldiers.Count(man => man.Squad.Player == 1 && man.Squad.Type.IsFighting());
        });
        Assert.Equal(0, first[(int)BotLevel.Easy]);
        Assert.True(first[(int)BotLevel.Normal] > 0);
        Assert.True(men[(int)BotLevel.Easy] < men[(int)BotLevel.Normal] && men[(int)BotLevel.Normal] <= men[(int)BotLevel.Hard], string.Join(", ", men));
    }

    /// <summary>Gives one site to the enemy of the computer player and puts squads of theirs there. All others are its own.</summary>
    private static SiteState Garrisoned(Simulation simulation, params SquadType[] types)
    {
        var operation = simulation.World.Operation!;
        var home = operation.Sides[1].Base.Centre;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, home)).ElementAt(1);
        foreach (var other in operation.Sites) other.Owner = other.KnownOwner[0] = other.KnownOwner[1] = other == site ? 0 : 1;
        var facing = Formations.Facing(home - site.Position);
        for (var i = 0; i < types.Length; i++) simulation.AddSquad(0, types[i], site.Position + Formations.Direction(facing + i * 1.2f) * 12, facing);
        return StateOf(simulation, 0).Sites.Single(state => state.Position == site.Position);
    }

    [Fact]
    public void A_hard_one_gathers_out_of_sight_before_it_storms_a_site()
    {
        var simulation = Operation(Generated, 3);
        simulation.BeginLesson();
        var site = Garrisoned(simulation, SquadType.Rifle);
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        for (var i = 0; i < 3; i++) simulation.AddSquad(1, SquadType.Rifle, home + new Vector2(-20, 12 * i - 12), 0);
        var bot = new OperationBot(1, simulation.Map, BotLevel.Hard);

        SetMissionCommand? attack = null;
        for (var i = 0; i < 400 * Simulation.TicksPerSecond && attack is null; i++)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(1)))
            {
                attack ??= command as SetMissionCommand;
                simulation.Submit(1, command);
            }
            simulation.Step();
        }

        Assert.NotNull(attack);
        Assert.Equal(site.Position, attack.Points[0]);
        var men = attack.SquadIds.SelectMany(id => simulation.Squads[id].Fit).ToList();
        Assert.True(men.Count >= 11, $"Only {men.Count} men attack.");
        // They set out together and not from right in front of the site.
        var middle = men.Aggregate(Vector2.Zero, (sum, man) => sum + man.Position) / men.Count;
        Assert.True(Vector2.Distance(middle, site.Position) > 45, "They came together too close to the enemy.");
        Assert.True(men.Average(man => Vector2.Distance(man.Position, middle)) < 35, "They are not together.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_hard_one_keeps_clear_of_its_own_shells_and_runs_in_behind_them(uint seed)
    {
        var simulation = Operation(Generated, seed);
        simulation.BeginLesson();
        for (var i = 0; i < Balance.Default.Artillery.FirstReadySeconds * Simulation.TicksPerSecond + 2; i++) simulation.Step();
        foreach (var man in simulation.Squads.Where(squad => squad.Player == 0).SelectMany(squad => squad.Members)) man.Condition.Evacuate();
        var site = Garrisoned(simulation, SquadType.Rifle);
        var side = simulation.World.Operation!.Sides[1];
        var way = Vector2.Normalize(side.Base.Centre - site.Position);
        for (var i = 0; i < 3; i++) simulation.AddSquad(1, SquadType.Rifle, site.Position + way * 105 + new Vector2(-way.Y, way.X) * (14 * i - 14), Formations.Facing(-way));
        var bot = new OperationBot(1, simulation.Map, BotLevel.Hard);

        int? attacked = null;
        var left = int.MaxValue;
        for (var i = 0; i < 400 * Simulation.TicksPerSecond && (attacked is null || simulation.Tick < attacked + 25 * Simulation.TicksPerSecond); i++)
        {
            side.Supply = 500;
            foreach (var command in bot.Think(simulation.TakeSnapshot(1)))
            {
                if (command is SetMissionCommand) attacked ??= simulation.Tick;
                if (command is AttackCommand attack && attacked is null)
                {
                    Assert.Equal(AttackWay.Storm, attack.Way);
                    // They set off while the guns are still firing.
                    Assert.True(simulation.TakeSnapshot(1).Operation!.Artillery.Mission is { IsHeld: false });
                    attacked = simulation.Tick;
                }
                simulation.Submit(1, command);
            }
            simulation.Step();
            if (simulation.TakeSnapshot(1).Operation!.Artillery.Mission is { Kind: FireKind.Explosive } mission && Vector2.Distance(mission.Target, site.Position) < 60) left = Math.Min(left, mission.Left);
        }

        Assert.NotNull(attacked);
        Assert.True(left <= 2, $"Of the shells for the site {left} were not fired.");
    }

    [Fact]
    public void A_hard_one_with_few_men_does_not_leave_a_held_site_alone()
    {
        var simulation = Operation(Generated, 3);
        simulation.BeginLesson();
        var site = Garrisoned(simulation, SquadType.Rifle);
        // One of its two squads has met the enemy, so it knows that the site is held.
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        var scouts = simulation.AddSquad(1, SquadType.Rifle, site.Position + Vector2.Normalize(home - site.Position) * 70, Formations.Facing(site.Position - home));
        // Two full squads would be just enough to gather for an attack.
        foreach (var man in scouts.Members.Skip(5)) man.Condition.Evacuate();
        for (var i = 0; i < 10 * Simulation.TicksPerSecond; i++) simulation.Step();
        var bot = new OperationBot(1, simulation.Map, BotLevel.Hard);
        while (!bot.IsDue(simulation.Tick)) simulation.Step();

        var orders = bot.Think(simulation.TakeSnapshot(1)).ToList();

        Assert.True(simulation.TakeSnapshot(1).Soldiers.Count(man => man.Player == 0) >= 3, "It does not see the enemy.");
        Assert.DoesNotContain(orders, order => order is SetMissionCommand);
        Assert.Contains(orders.OfType<MoveCommand>(), order => Vector2.Distance(order.Order.Target, site.Position) < 15);
    }

    [Theory]
    [InlineData(BotLevel.Easy, false)]
    [InlineData(BotLevel.Normal, true)]
    public void A_carrier_takes_a_new_squad_to_the_front(BotLevel level, bool rides)
    {
        var simulation = Operation(Generated, 3);
        simulation.BeginLesson();
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        foreach (var squad in simulation.Squads.Where(squad => squad.Player == 0)) foreach (var man in squad.Members) man.Condition.Evacuate();
        simulation.AddSquad(1, SquadType.Carrier, simulation.World.Operation.Sides[1].Base.Outside(new Vector2(200, 200), 8), 0);
        var bot = new OperationBot(1, simulation.Map, level);

        var hasRidden = false;
        for (var i = 0; i < 240 * Simulation.TicksPerSecond && !hasRidden; i++)
        {
            Step(simulation, bot);
            hasRidden = simulation.World.Vehicles.All.Any(vehicle => vehicle.Riders is not null && Vector2.Distance(vehicle.Position, home) > 80);
        }
        Assert.Equal(rides, hasRidden);
        if (!rides) return;

        var riders = simulation.World.Vehicles.All.Single().Riders!;
        for (var i = 0; i < 120 * Simulation.TicksPerSecond && riders.Ride is not null; i++) Step(simulation, bot);
        Assert.Null(riders.Ride);
        Assert.Contains(riders.Fit, man => man.Vehicle is null);

        static void Step(Simulation simulation, OperationBot bot)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(1))) simulation.Submit(1, command);
            simulation.Step();
        }
    }

    /// <summary>In a village a squad is worth more behind windows than in the open. The easy one leaves that to the player.</summary>
    [Theory]
    [InlineData(BotLevel.Easy, false)]
    [InlineData(BotLevel.Normal, true)]
    [InlineData(BotLevel.Hard, true)]
    public void Squads_that_are_to_take_a_place_hold_it_from_a_house(BotLevel level, bool isExpected)
    {
        var simulation = Operation("village", 1);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var bot = new OperationBot(1, simulation.Map, level);
        var orders = new List<MoveCommand>();
        for (var i = 0; i < 150 * Simulation.TicksPerSecond; i++)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(1)))
            {
                if (command is MoveCommand move) orders.Add(move);
                simulation.Submit(1, command);
            }
            simulation.Step();
        }
        Assert.Contains(StateOf(simulation, 1).Sites, site => site.Owner == 1);
        var houses = orders.Where(order => simulation.Map.HouseAt(order.Order.Target) is not null).Select(order => order.Order).ToList();
        Assert.Equal(isExpected, houses.Count > 0);
        // They look towards the enemy, and hold the place from in there.
        Assert.All(houses, order => Assert.True(Vector2.Dot(Formations.Direction(order.Facing!.Value), simulation.World.Operation!.Sides[0].Base.Centre - order.Target) > 0));
        Assert.All(houses, order => Assert.Contains(simulation.World.Operation!.Sites, site => Vector2.Distance(site.Position, order.Target) <= 20));
    }

    /// <summary>What is left of a squad waits at the base for replacements, and does so in a house if one stands close enough.</summary>
    [Fact]
    public void Whoever_stays_at_the_base_does_so_in_a_house_there()
    {
        var simulation = Operation("winter-1", 1);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        var squad = simulation.AddSquad(1, SquadType.Rifle, home + new Vector2(0, 14), 0);
        foreach (var man in squad.Members.Skip(2).ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
        simulation.World.Operation.Sides[1].Supply = 0;
        Play(simulation, 5, [new OperationBot(1, simulation.Map)]);
        Assert.NotNull(simulation.Map.HouseAt(squad.OrderCentre));
        Assert.InRange(Vector2.Distance(squad.OrderCentre, home), 0, Balance.Default.Operation.BaseRadius + 4);
    }

    /// <summary>Once it knows of vehicles, a crew with rockets goes behind cover from where it has the road in view.</summary>
    [Theory]
    [InlineData(BotLevel.Easy, false)]
    [InlineData(BotLevel.Normal, true)]
    public void Against_vehicles_a_crew_with_rockets_lies_in_wait_at_the_road(BotLevel level, bool isExpected)
    {
        var simulation = Operation(Generated, 1);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var home = simulation.World.Operation!.Sides[1].Base.Centre;
        var site = simulation.World.Operation.Sites.MinBy(site => Vector2.Distance(site.Position, home))!;
        site.Owner = 1;
        var crew = simulation.AddSquad(1, SquadType.AntiTank, site.Position, 0);
        // A wreck of the enemy beside the crew tells it that there are vehicles.
        var seen = simulation.AddSquad(0, SquadType.Carrier, site.Position + new Vector2(20, 0), 0).Vehicle!;
        (seen.Damage, seen.IsWreck) = (1, true);
        Play(simulation, 90, [new OperationBot(1, simulation.Map, level)]);

        var order = crew.OrderCentre;
        var roads = SupplyRoads.Of(simulation.Map);
        var isInWait = crew.HasDestination && Enumerable.Range(0, roads.Points.Count).Any(point => Vector2.Distance(roads.Points[point], order) is > 30 and < 115
            && MathF.Abs(MathF.IEEERemainder(Formations.Facing(roads.Points[point] - order) - crew.OrderFacing, MathF.Tau)) < 0.02f
            && simulation.World.Cover.Protection(simulation.Map.CellOf(order), roads.Points[point] - order, Stance.Kneeling) >= 30);
        Assert.Equal(isExpected, isInWait);
    }

    [Fact]
    public void Crews_with_rockets_leave_their_ambush_for_the_attack_that_ends_the_operation()
    {
        var simulation = Operation(Generated, 1);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Dead);
        var operation = simulation.World.Operation!;
        foreach (var site in operation.Sites) site.Owner = site.KnownOwner[0] = site.KnownOwner[1] = 1;
        var front = operation.Sites.MinBy(site => Vector2.Distance(site.Position, operation.Sides[0].Base.Centre))!.Position;
        var crew = simulation.AddSquad(1, SquadType.AntiTank, front, 0);
        simulation.AddSquad(1, SquadType.Rifle, front, 0);
        // The last man of the enemy sits in a vehicle in his base.
        simulation.AddSquad(0, SquadType.AntiAir, operation.Sides[0].Base.Centre + new Vector2(0, 14), 0);
        var wreck = simulation.AddSquad(0, SquadType.Carrier, front + new Vector2(20, 0), 0);
        var seen = wreck.Vehicle!;
        (seen.Damage, seen.IsWreck) = (1, true);
        // Nobody is left in the wreck: with its crew alive beside the rockets, a fight at twenty metres would decide the test.
        foreach (var man in wreck.Members) simulation.World.Combat.Strike(man, Wound.Dead);
        Play(simulation, 60, [new OperationBot(1, simulation.Map)]);
        Assert.InRange(Vector2.Distance(crew.OrderCentre, operation.Sides[0].Base.Centre), 0, 15);
    }

    [Fact]
    public void For_a_squad_of_nobody_but_badly_wounded_men_it_sends_for_another_one()
    {
        var simulation = Operation(Generated, 3);
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) man.Condition.Evacuate();
        var side = simulation.World.Operation!.Sides[1];
        side.Supply = 2000;
        // As many as an easy one wants, and none of them can walk.
        for (var i = 0; i < Balance.Default.Opponents[BotLevel.Easy].MostFighters; i++)
        {
            var squad = simulation.AddSquad(1, SquadType.Rifle, simulation.World.Operation.Sites[0].Position + new Vector2(6 * i, 0), 0);
            foreach (var man in squad.Members.ToList()) simulation.World.Combat.Strike(man, man == squad.Members[1] ? Wound.Severe : Wound.Dead);
        }
        var before = simulation.Squads.Count(squad => squad is { Player: 1, Type: SquadType.Rifle });
        Play(simulation, 420, [new OperationBot(1, simulation.Map, BotLevel.Easy)]);
        Assert.True(simulation.Squads.Count(squad => squad is { Player: 1, Type: SquadType.Rifle }) > before);
    }

    [Fact]
    public void A_saved_operation_keeps_how_well_the_computer_plays()
    {
        var simulation = Operation("village", 1);
        var session = new LocalSession(simulation, 0, new OperationBot(1, simulation.Map, BotLevel.Hard));
        using var file = new MemoryStream();
        session.Save(file, "Operation", new DateTime(2026, 12, 29, 12, 0, 0));
        file.Position = 0;
        Assert.Equal(BotLevel.Hard, LocalSession.Load(file).Session.Level);
    }

    [Fact]
    public void Against_nobody_it_wins_the_operation()
    {
        var simulation = Operation("village", 1);
        // The other side stands at its base and does nothing.
        foreach (var squad in simulation.Squads.Where(squad => squad.Player == 0))
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight)));
        Play(simulation, 1200, 1);

        Assert.Equal(1, StateOf(simulation, 0).Winner);
    }

    [Fact]
    public void An_easy_one_that_holds_all_sites_sends_for_more_squads_to_end_the_operation()
    {
        var simulation = Operation(Generated, 3);
        simulation.BeginLesson();
        foreach (var site in simulation.World.Operation!.Sites) site.Owner = site.KnownOwner[0] = site.KnownOwner[1] = 1;
        // The other side is gone, so that nothing but its own limit keeps it from sending for squads.
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) man.Condition.Evacuate();
        Play(simulation, 420, [new OperationBot(1, simulation.Map, BotLevel.Easy)]);

        Assert.True(simulation.Squads.Count(squad => squad.Player == 1 && squad.Type.IsFighting() && squad.Type != SquadType.Engineer) > Balance.Default.Opponents[BotLevel.Easy].MostFighters);
    }

    // In the village the houses can be entered since stage 4, and the fight for it runs differently. With seed 3 one
    // side's engineers lie under fire at their base for five minutes; with 23 of the first 24 seeds both sides build up.
    [Theory]
    [InlineData("village", 4)]
    [InlineData(Generated, 5)]
    public void Two_of_them_both_build_up_and_fight_over_the_sites(string code, uint seed)
    {
        var simulation = Operation(code, seed);
        Play(simulation, 360, 0, 1);

        for (var player = 0; player < 2; player++)
        {
            var state = StateOf(simulation, player);
            if (state.Winner >= 0) continue;
            // By then the other side may have shot at it, so a damaged one counts as well.
            Assert.Contains(state.Structures, structure => structure.Player == player && structure is { Kind: StructureKind.Barracks } and ({ Built: 1 } or { IsDamaged: true }));
        }
        Assert.Contains(StateOf(simulation, 0).Sites.Concat(StateOf(simulation, 1).Sites), site => site.Owner >= 0);
    }

    [Fact]
    public void The_same_start_gives_the_same_operation()
    {
        Simulation first = Operation("village", 7), second = Operation("village", 7);
        Play(first, 150, 0, 1);
        Play(second, 150, 0, 1);

        Assert.Equal(first.StateHash(), second.StateHash());
    }

    [Fact]
    public void A_saved_operation_against_it_goes_on_the_same_way()
    {
        var simulation = Operation("village", 6);
        var original = new LocalSession(simulation, 0, new OperationBot(1, simulation.Map));
        Advance(original, 70);

        using var file = new MemoryStream();
        original.Save(file, "Operation", new DateTime(2026, 12, 28, 16, 0, 0));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;

        for (var second = 0; second < 120; second++)
        {
            Advance(original, 1);
            Advance(loaded, 1);
            Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Different {second + 1} s after loading.");
        }

        static void Advance(LocalSession session, float seconds)
        {
            for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) session.Advance(Simulation.TickSeconds);
        }

        static string Describe(Snapshot snapshot) =>
            JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);
    }
}
