using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What a squad does on its own: going round, fetching the wounded, carrying on without its leader.</summary>
public class SquadTests
{
    private const int Runs = 200;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    private static bool IsBeaten(Squad squad) => squad.Fit.All(m => m.Condition.Spirit == Spirit.Broken);

    [Fact]
    public void Two_squads_go_round_a_machine_gun_behind_a_hedge_and_win()
    {
        int flanked = 0, won = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(220, 140);
            map.Fill(167, 52, 1, 16, Terrain.LowWall);
            map.Fill(30, 82, 175, 1, Terrain.Hedge);
            var simulation = new Simulation(map, (uint)seed);
            var first = simulation.AddSquad(0, SquadType.Rifle, new(40, 54), 0);
            var second = simulation.AddSquad(0, SquadType.Rifle, new(40, 70), 0);
            var defenders = simulation.AddSquad(1, SquadType.MachineGun, new(170, 60), MathF.PI);
            simulation.Submit(0, new MoveCommand([first.Id, second.Id], new Order(new(170, 60), 0, Formation.Line)));

            var hasFlanked = false;
            for (var tick = 0; tick < 300 * Simulation.TicksPerSecond && !IsBeaten(defenders); tick++)
            {
                simulation.Step();
                hasFlanked |= first.Tactics.Drill == Drill.Flank || second.Tactics.Drill == Drill.Flank;
            }
            if (hasFlanked) Interlocked.Increment(ref flanked);
            if (IsBeaten(defenders)) Interlocked.Increment(ref won);
        });
        Assert.True(flanked >= 0.7 * Runs, $"They went round in {flanked} of {Runs} battles.");
        Assert.True(won >= 0.65 * Runs, $"They won {won} of {Runs} battles.");
    }

    /// <summary>A squad behind a wall in a firefight with a machine gun, and one of its men down in front of the wall.</summary>
    private static (Simulation Simulation, Squad Squad, Soldier Victim) ManDownInFrontOfTheWall(int seed, bool hasSmoke)
    {
        var map = new GameMap(160, 60);
        map.Fill(30, 18, 1, 24, Terrain.LowWall);
        var simulation = new Simulation(map, (uint)seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(26, 30), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(130, 30), MathF.PI);
        if (!hasSmoke) foreach (var member in squad.Members) member.SmokeGrenades = 0;
        Run(simulation, 10);

        var victim = squad.Members[5];
        victim.Position = new(45, 30);
        simulation.World.Combat.Strike(victim, Wound.Critical);
        return (simulation, squad, victim);
    }

    [Fact]
    public void Without_smoke_a_squad_does_not_send_man_after_man_into_the_fire()
    {
        var careful = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, _) = ManDownInFrontOfTheWall(seed, hasSmoke: false);
            Assert.True(squad.IsUnderFire(10));
            var hit = new HashSet<int>();
            var before = new Dictionary<int, Wound>();
            for (var tick = 0; tick < 150 * Simulation.TicksPerSecond; tick++)
            {
                before.Clear();
                foreach (var member in squad.Members.Where(m => m.Duty?.Kind == ActionKind.Rescue))
                    before[member.Id] = member.Condition.Wound;
                simulation.Step();
                foreach (var member in squad.Members)
                    if (before.TryGetValue(member.Id, out var wound) && member.Condition.Wound > wound) hit.Add(member.Id);
            }
            if (hit.Count <= 1) Interlocked.Increment(ref careful);
        });
        Assert.True(careful >= 0.95 * Runs, $"At most one rescuer was hit in {careful} of {Runs} battles.");
    }

    [Fact]
    public void With_smoke_the_man_down_is_usually_brought_in()
    {
        var saved = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, _, victim) = ManDownInFrontOfTheWall(seed, hasSmoke: true);
            Run(simulation, 150);
            if (victim.Condition is { IsAlive: true, IsBleeding: false } && victim.Position.X < 30) Interlocked.Increment(ref saved);
        });
        Assert.True(saved >= 0.7 * Runs, $"The man was brought behind the wall in {saved} of {Runs} battles.");
    }

    [Fact]
    public void When_the_leader_falls_in_a_bound_the_squad_soon_acts_as_one_again()
    {
        int started = 0, led = 0, moving = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(200, 60);
            map.Fill(150, 20, 1, 20, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
            simulation.AddSquad(1, SquadType.Engineer, new(153, 30), MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id],
                new Order(new(150, 30), 0, Formation.Line, Approach.Careful, Freedom.Tight)));

            var fallen = false;
            for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && !fallen; tick++)
            {
                simulation.Step();
                if (squad.Leader is not { } leader || squad.Tactics.Drill != Drill.Bounding) continue;
                if (leader.Action is not MoveAction { Kind: ActionKind.FollowOrder } || leader.Velocity.Length() < 1) continue;
                simulation.World.Combat.Strike(leader, Wound.Dead);
                fallen = true;
            }
            if (!fallen) return;
            Interlocked.Increment(ref started);
            Assert.True(squad.IsLeaderless);

            bool wasLed = false, isMoving = false;
            Run(simulation, Balance.Default.Tactics.NextManSeconds, () =>
            {
                wasLed |= !squad.IsLeaderless && squad.Leader is not null;
                isMoving |= !squad.IsLeaderless && squad.Members.Any(m => m.Action is MoveAction { Kind: ActionKind.FollowOrder });
            });
            if (wasLed) Interlocked.Increment(ref led);
            if (isMoving) Interlocked.Increment(ref moving);
        });
        Assert.True(started >= 0.9 * Runs, $"The leader fell in a bound in {started} of {Runs} battles.");
        // In the few others the man next in line fell as well before he could take over.
        Assert.True(led >= 0.97 * started, $"The squad had a leader again within 20 s in {led} of {started} battles.");
        Assert.True(moving >= 0.9 * started, $"The squad was bounding again within 20 s in {moving} of {started} battles.");
    }

    [Fact]
    public void The_deputy_takes_over_after_five_seconds_and_the_last_order_still_holds()
    {
        var simulation = new Simulation(new GameMap(120, 40), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(100, 20))));
        Run(simulation, 3);
        var deputy = squad.Members.First(m => m.Fireteam == 1);

        simulation.World.Combat.Strike(squad.Leader!, Wound.Dead);
        Assert.True(squad.IsLeaderless);
        Run(simulation, Balance.Default.Tactics.DeputySeconds - 0.5f);
        Assert.True(squad.IsLeaderless);
        Run(simulation, 1);
        Assert.False(squad.IsLeaderless);
        Assert.Same(deputy, squad.Leader);

        Run(simulation, 60);
        Assert.All(squad.Fit, m => Assert.True(Vector2.Distance(m.Position, new(100, 20)) < 15));
    }

    [Fact]
    public void Somebody_picks_up_the_machine_gun_of_a_gunner_who_is_down()
    {
        var simulation = new Simulation(new GameMap(60, 40), 1);
        var squad = simulation.AddSquad(0, SquadType.MachineGun, new(20, 20), 0);
        var gunner = squad.Members.Single(m => m.Weapon.Type == WeaponType.MachineGun);
        simulation.World.Combat.Strike(gunner, Wound.Critical);

        Run(simulation, 30);

        Assert.Equal(WeaponType.Rifle, gunner.Weapon.Type);
        Assert.Single(squad.Fit, m => m.Weapon.Type == WeaponType.MachineGun);
    }

    [Fact]
    public void Thick_smoke_hides_and_clears_again()
    {
        var simulation = new Simulation(new GameMap(120, 40), 1);
        var watcher = simulation.AddSquad(0, SquadType.Medic, new(20, 20), 0).Members[0];
        var target = simulation.AddSquad(1, SquadType.Medic, new(80, 20), MathF.PI).Members[0];
        var perception = simulation.World.Perception;
        Assert.True(perception.NoticeRate(watcher, target, 60) > 0);

        simulation.World.Smoke.Add(new(50, 20));
        Run(simulation, Balance.Default.Smoke.GrowSeconds);
        Assert.Equal(0, perception.NoticeRate(watcher, target, 60));

        Run(simulation, Balance.Default.Smoke.Seconds);
        Assert.True(perception.NoticeRate(watcher, target, 60) > 0);
        Assert.Empty(simulation.TakeSnapshot(0).Smoke);
    }

    [Fact]
    public void Direct_orders_are_carried_out_at_once()
    {
        var simulation = new Simulation(new GameMap(120, 60), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);

        simulation.Submit(0, new ActCommand([squad.Id], Deed.Smoke, new(40, 30)));
        Run(simulation, 4);
        var cloud = Assert.Single(simulation.TakeSnapshot(0).Smoke);
        Assert.True(Vector2.Distance(new(cloud.Centre.X, cloud.Centre.Z), new(40, 30)) < 1);

        var shots = 0;
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Suppress, new(100, 20)));
        Run(simulation, 10, () => shots += simulation.Events.OfType<ShotEvent>().Count(e =>
            Vector2.Dot(Vector2.Normalize(new(e.To.X - e.From.X, e.To.Z - e.From.Z)), Vector2.Normalize(new Vector2(100, 20) - new Vector2(e.From.X, e.From.Z))) > 0.995f));
        Assert.True(shots >= 16, $"{shots} shots went towards the place.");

        simulation.Submit(0, new ActCommand([squad.Id], Deed.Storm, new(70, 30)));
        Run(simulation, 1);
        Assert.Equal(Drill.Assault, squad.Tactics.Drill);
        Run(simulation, 60);
        Assert.True(Vector2.Distance(squad.Centre, new(70, 30)) < 8, $"The squad is at {squad.Centre}.");

        simulation.World.Combat.Strike(squad.Members[6], Wound.Critical);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Recover, default));
        Run(simulation, 45);
        Assert.False(squad.Members[6].Condition.IsBleeding);
    }

    [Fact]
    public void A_squad_that_cannot_do_what_it_is_told_says_so()
    {
        var simulation = new Simulation(new GameMap(200, 60), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        var calls = new List<string>();

        simulation.Submit(0, new ActCommand([squad.Id], Deed.Smoke, new(150, 30)));
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Recover, default));
        var reports = new List<string>();
        Run(simulation, 1, () =>
        {
            var events = simulation.TakeSnapshot(0).Events;
            calls.AddRange(events.OfType<CallEvent>().Select(e => e.Text));
            reports.AddRange(events.OfType<RadioEvent>().Select(e => e.Text));
            Assert.DoesNotContain(simulation.TakeSnapshot(1).Events, e => e is RadioEvent);
        });

        Assert.Empty(calls);
        Assert.Equal(["Rauch nicht möglich, zu weit.", "Niemand zu bergen."], reports);
        Assert.DoesNotContain(simulation.TakeSnapshot(1).Events, e => e is CallEvent);
    }

    [Fact]
    public void One_squad_answers_an_order_and_each_reports_its_arrival()
    {
        var simulation = new Simulation(new GameMap(200, 60), 1);
        var first = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0);
        var second = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        var reports = new List<string>();

        simulation.Submit(0, new MoveCommand([first.Id, second.Id], new Order(new(50, 30))));
        Run(simulation, 60, () => reports.AddRange(simulation.Events.OfType<RadioEvent>().Select(e => e.Text)));

        Assert.Equal(["Verstanden. Rücken vor.", "Stellung erreicht. Kein Feind in Sicht.", "Stellung erreicht. Kein Feind in Sicht."], reports);
    }

    [Fact]
    public void Contact_is_reported_with_its_direction()
    {
        var simulation = new Simulation(new GameMap(200, 60), 1);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(90, 30), MathF.PI);
        var reports = new List<string>();

        Run(simulation, 20, () => reports.AddRange(simulation.TakeSnapshot(0).Events.OfType<RadioEvent>().Select(e => e.Text)));

        Assert.Contains(reports, text => text is "Feindkontakt. Ost." or "Feindliches MG. Ost.");
    }

    [Theory]
    [InlineData(0, -1, "Nord")]
    [InlineData(1, -1, "Nordost")]
    [InlineData(1, 0, "Ost")]
    [InlineData(0, 1, "Süd")]
    [InlineData(-1, 0.1f, "West")]
    [InlineData(-1, -0.1f, "West")]
    [InlineData(-1, 1, "Südwest")]
    public void Directions_are_named_with_north_at_the_top(float x, float y, string name) => Assert.Equal(name, Compass.NameOf(new(x, y)));

    [Fact]
    public void Ordered_to_break_away_a_squad_falls_back_and_stays_there()
    {
        var map = new GameMap(200, 60);
        var simulation = new Simulation(map, 4);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(60, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(170, 30), MathF.PI);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(170, 30))));
        Run(simulation, 12);
        var before = squad.Centre.X;

        simulation.Submit(0, new ActCommand([squad.Id], Deed.BreakAway, default));
        Run(simulation, 2);
        Assert.Equal(Drill.BreakAway, squad.Tactics.Drill);
        Run(simulation, 90);

        Assert.True(squad.Centre.X < before - 10, $"The squad went from {before} to {squad.Centre.X}.");
        Assert.Equal("Löst sich auf Befehl", squad.Tactics.Report);
        Assert.DoesNotContain(squad.Fit, m => m.Action is MoveAction { Kind: ActionKind.FollowOrder });
    }

    [Fact]
    public void After_a_halt_in_a_fight_the_squad_does_not_set_off_again()
    {
        var simulation = new Simulation(new GameMap(200, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(170, 30), MathF.PI);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(170, 30))));
        Run(simulation, 10);

        simulation.Submit(0, new StopCommand([squad.Id]));
        Run(simulation, 3);
        var place = squad.Centre;
        Run(simulation, 60);

        // It may still fall back from the fire, but it no longer goes for the old destination.
        Assert.True(squad.Centre.X < place.X + 12, $"The squad went from {place} to {squad.Centre}.");
    }

    [Fact]
    public void News_of_the_enemy_reaches_another_squad_by_radio_after_a_while()
    {
        var map = new GameMap(200, 120);
        map.Fill(0, 60, 200, 1, Terrain.Hedge);
        var simulation = new Simulation(map, 1);
        var watchers = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var others = simulation.AddSquad(0, SquadType.Rifle, new(30, 90), 0);
        var enemies = simulation.AddSquad(1, SquadType.Rifle, new(110, 30), MathF.PI);
        foreach (var squad in simulation.Squads) simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, FireRule: FireRule.Hold)));

        int? seenAt = null, heardAt = null;
        Run(simulation, 30, () =>
        {
            bool Knows(Squad squad) => squad.Leader!.Knowledge.Contacts.Any(c => enemies.Members.Any(e => e.Id == c.EnemyId));
            if (Knows(watchers)) seenAt ??= simulation.Tick;
            if (Knows(others)) heardAt ??= simulation.Tick;
        });

        Assert.NotNull(seenAt);
        Assert.NotNull(heardAt);
        var seconds = (heardAt.Value - seenAt.Value) * Simulation.TickSeconds;
        Assert.InRange(seconds, Balance.Default.Perception.RadioSeconds - 0.1f, Balance.Default.Perception.RadioSeconds + 6);
    }
}
