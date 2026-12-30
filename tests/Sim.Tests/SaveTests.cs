using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A loaded match has to go on exactly as the original one would have.</summary>
public class SaveTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static byte[] Save(LocalSession session)
    {
        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 28, 14, 5, 0), "Kamera");
        return file.ToArray();
    }

    private static LocalSession Load(byte[] file) => LocalSession.Load(new MemoryStream(file)).Session;

    private static void Run(LocalSession session, int ticks)
    {
        for (var i = 0; i < ticks; i++) session.Advance(Simulation.TickSeconds);
    }

    private static string Describe(Snapshot snapshot) =>
        JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);

    /// <summary>Everyone meets in the village, with direct orders of all kinds in between.</summary>
    private static (LocalSession Session, Simulation Simulation) Battle(uint seed)
    {
        var simulation = VillageMatch.Create(seed);
        var session = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        int[] own = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        session.Send(new MoveCommand(own, new Order(new(100, 100), 0, Formation.Line, Approach.Fast)));
        return (session, simulation);
    }

    private static void Order(LocalSession session, Simulation simulation, int step)
    {
        var squad = simulation.Squads.Where(s => s.Player == 0).ElementAt(step % 11);
        var deed = (Deed)(step % Enum.GetValues<Deed>().Length);
        session.Send(new ActCommand([squad.Id], deed, squad.Centre + new Vector2(25, step % 7)));
    }

    [Fact]
    public void Everything_a_match_consists_of_can_be_saved() =>
        Assert.True(StateSchema.Match.Problems.Count == 0, string.Join('\n', StateSchema.Match.Problems));

    [Fact]
    public void A_match_on_a_generated_map_can_be_saved()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 2, Rivers = 1, Woods = 4, Seed = 4 });
        Assert.NotEmpty(map.Bridges);
        var simulation = new Simulation(map, seed: 4);
        Armies.Deploy(simulation);
        var original = new LocalSession(simulation, 0, new GarrisonBot(1, map));
        Run(original, 200);

        var file = Save(original);
        var loaded = Load(file);
        Assert.Equal(map.Bridges, loaded.Map.Bridges);
        Assert.Equal(map.WaterLevel, loaded.Map.WaterLevel);
        Run(original, 200);
        Run(loaded, 200);
        Assert.Equal(Describe(original.Current), Describe(loaded.Current));
    }

    [Fact]
    public void A_loaded_match_goes_on_like_the_original()
    {
        // Between them the saves catch every action and drill in the middle of what it does.
        var kinds = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        Parallel.For(1, 5, seed =>
        {
            var (original, simulation) = Battle((uint)seed);
            for (var step = 0; step < 24; step++)
            {
                Run(original, 137);
                Order(original, simulation, step + seed);
                foreach (var soldier in simulation.Soldiers) if (soldier.Action is { } action) kinds[action.GetType().Name] = true;
                foreach (var soldier in simulation.Soldiers) if (soldier.Duty is { } duty) kinds[duty.GetType().Name] = true;

                var file = Save(original);
                var loaded = Load(file);
                Assert.Equal(Describe(original.Current), Describe(loaded.Current));
                // Written again, not a single value may differ.
                Assert.True(file.AsSpan().SequenceEqual(Save(loaded)), $"Seed {seed}, tick {original.Current.Tick}");

                // The original goes on from its own memory, so both take the same way only if nothing is missing.
                for (var tick = 0; tick < 60; tick++)
                {
                    Run(original, 1);
                    Run(loaded, 1);
                    Assert.True(Describe(original.Current) == Describe(loaded.Current),
                        $"Seed {seed}: different {tick + 1} ticks after the save at tick {original.Current.Tick - tick - 1}.");
                }
            }
        });
        // A grenade is thrown and dodged within seconds, and a gun changes hands only now and then: no save above is sure to catch either.
        foreach (var kind in GrenadeAmongTheOwnMen().Union(DronesOverASquad())) kinds[kind] = true;
        // These battles have no base, so nobody is carried to an aid station in them.
        foreach (var kind in ManOnAStretcher()) kinds[kind] = true;
        foreach (var kind in RunnerForAmmunition()) kinds[kind] = true;
        foreach (var kind in MagazinesAmongComrades()) kinds[kind] = true;

        var expected = typeof(Simulation).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && (type.IsSubclassOf(typeof(SoldierAction)) || type.IsSubclassOf(typeof(Duty)))).Select(type => type.Name);
        Assert.Empty(expected.Except(kinds.Keys));
    }

    /// <summary>
    /// One man is on his last magazine and gets one from the man next to him, and the squad takes the
    /// magazines of a man who is down. Saved every half second, and each loaded match has to go on like the original.
    /// </summary>
    private static HashSet<string> MagazinesAmongComrades()
    {
        var kinds = new HashSet<string>();
        foreach (var hasFallen in new[] { false, true })
        {
            var simulation = new Simulation(new GameMap(120, 60), 3);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
            var rifles = squad.Members.Where(member => member.Weapon.Type == WeaponType.Rifle).ToList();
            if (hasFallen)
            {
                var fallen = rifles[^1];
                fallen.Position = new(38, 36);
                simulation.World.Combat.Strike(fallen, Wound.Dead);
                foreach (var member in rifles.Where(member => member != fallen)) member.Weapon.SpareMagazines = 1;
            }
            else rifles.First(member => member != squad.Leader).Weapon.SpareMagazines = 0;
            var original = new LocalSession(simulation, 0);
            for (var part = 0; part < (hasFallen ? 120 : 30); part++)
            {
                Run(original, Simulation.TicksPerSecond / 2);
                foreach (var man in simulation.Soldiers) if (man.Action is { } action) kinds.Add(action.GetType().Name);
                var loaded = Load(Save(original));
                Run(original, 40);
                Run(loaded, 40);
                Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Magazines: different at tick {original.Current.Tick}.");
            }
        }
        return kinds;
    }

    /// <summary>A runner brings ammunition. Saved every ten seconds on his way there and back, and each loaded match has to go on like the original.</summary>
    private static HashSet<string> RunnerForAmmunition()
    {
        var simulation = new Simulation(new GameMap(120, 60), 1);
        foreach (var man in simulation.AddSquad(0, SquadType.Rifle, new(80, 30), 0).Members) man.Weapon.SpareMagazines = 1;
        simulation.World.Ammunition.PutDown(0, new(20, 30), 60);
        var original = new LocalSession(simulation, 0);
        var kinds = new HashSet<string>();
        for (var part = 0; part < 10; part++)
        {
            Run(original, 10 * Simulation.TicksPerSecond);
            foreach (var man in simulation.Soldiers)
                foreach (var doing in new object?[] { man.Action, man.Duty }.OfType<object>()) kinds.Add(doing.GetType().Name);
            var loaded = Load(Save(original));
            Run(original, 100);
            Run(loaded, 100);
            Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Runner: different at tick {original.Current.Tick}.");
        }
        return kinds;
    }

    /// <summary>
    /// Medics carry a man to the aid station. Saved on the way to him, while they carry him and while he is treated,
    /// and each loaded match then has to go on like the original. Returns what was caught.
    /// </summary>
    private static HashSet<string> ManOnAStretcher()
    {
        var (simulation, station) = MedicalTests.WithStation();
        simulation.AddSquad(0, SquadType.Medic, station.Outside(new(150, 60), 4), 0);
        var original = new LocalSession(simulation, 0);
        Run(original, 40);
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        var man = MedicalTests.Down(simulation, squad, Wound.Critical, station.Centre + new Vector2(50, 0));

        var kinds = new HashSet<string>();
        var wasCarried = false;
        for (var part = 0; part < 40 && !man.Condition.IsConscious; part++)
        {
            Run(original, 5 * Simulation.TicksPerSecond);
            wasCarried |= man.IsCarried;
            foreach (var soldier in simulation.Soldiers.Where(s => s.Duty is StretcherDuty))
            {
                kinds.Add(nameof(StretcherDuty));
                if (soldier.Action is { } action) kinds.Add(action.GetType().Name);
            }
            var loaded = Load(Save(original));
            Run(original, 60);
            Run(loaded, 60);
            Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Stretcher: different at tick {original.Current.Tick}.");
        }
        Assert.True(wasCarried && man.Condition.IsConscious);
        return kinds;
    }

    [Fact]
    public void A_match_with_vehicles_goes_on_like_the_original()
    {
        // A wall hides the tank until it is sent out.
        var map = new GameMap(300, 120);
        for (var z = 50; z < map.Depth; z++) map.Set(240, z, Terrain.Building);
        var simulation = new Simulation(map, 4);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(30, 60), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        simulation.AddSquad(1, SquadType.AntiTank, new(290, 40), MathF.PI);
        var tank = simulation.AddSquad(1, SquadType.Tank, new(270, 90), MathF.PI);
        var original = new LocalSession(simulation, 0);
        var (wereAboard, someoneGotOut) = (false, false);
        original.Send(new ActCommand([riders.Id], Deed.Board, new(30, 60)));
        Run(original, 1);
        original.Send(new MoveCommand([carrier.Id], new Order(new Vector2(120, 60)) { Approach = Approach.Fast }));
        for (var part = 0; part < 20; part++)
        {
            Run(original, 53);
            wereAboard |= original.Current.Vehicles.Any(vehicle => vehicle.Aboard == 8);
            // They get out on the way, with somewhere to go after that.
            if (part == 7) original.Send(new MoveCommand([riders.Id], new Order(new Vector2(110, 40))));
            if (part == 9) simulation.Submit(1, new MoveCommand([tank.Id], new Order(new Vector2(230, 25))));
            var loaded = Load(Save(original));
            for (var tick = 0; tick < 40; tick++)
            {
                Run(original, 1);
                Run(loaded, 1);
                someoneGotOut |= part == 7 && original.Current.Vehicles.Any(vehicle => vehicle.Aboard is > 0 and < 8);
                Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Vehicles: different at tick {original.Current.Tick}.");
            }
        }
        Assert.True(wereAboard);
        Assert.True(someoneGotOut);
        Assert.Contains(original.Current.Vehicles, vehicle => vehicle.Damage > 0);
    }

    /// <summary>
    /// A grenade falls short among the own men while others dig and a third squad loses its machine gunner. Saved at every tick at which a man begins something
    /// new, and each loaded match then has to go on like the original. Returns what was caught.
    /// </summary>
    private static HashSet<string> GrenadeAmongTheOwnMen()
    {
        var simulation = new Simulation(new GameMap(240, 40), 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 20), 0);
        var original = new LocalSession(simulation, 0);
        original.Send(new ActCommand([squad.Id], Deed.Grenade, squad.Members[^1].Position + new Vector2(2, 0)));
        // Out of the way of the grenade a second squad digs a trench.
        var diggers = simulation.AddSquad(0, SquadType.Engineer, new(90, 20), 0);
        original.Send(new FortifyCommand([diggers.Id], WorkKind.Trench, new(95, 14), new(95, 26)));
        // And a third loses its machine gunner, so that another man takes the gun over.
        var gunners = simulation.AddSquad(0, SquadType.MachineGun, new(15, 20), 0);
        simulation.World.Combat.Strike(gunners.Members.First(man => man.Weapon.Type == WeaponType.MachineGun), Wound.Critical);
        // One launcher fires, another loses its gunner.
        var launchers = simulation.AddSquad(0, SquadType.AntiTank, new(70, 35), 0);
        original.Send(new ActCommand([launchers.Id], Deed.Bombard, new(112, 36)));
        var mortar = simulation.AddSquad(0, SquadType.Mortar, new(235, 20), MathF.PI);
        original.Send(new ActCommand([mortar.Id], Deed.Bombard, new(165, 20)));
        var others = simulation.AddSquad(0, SquadType.AntiTank, new(65, 6), 0);
        simulation.World.Combat.Strike(others.Members.First(man => man.Gear is not null), Wound.Critical);

        var kinds = new HashSet<string>();
        var copies = new List<(LocalSession Loaded, int Until)>();
        for (var tick = 0; tick < 15 * Simulation.TicksPerSecond; tick++)
        {
            Run(original, 1);
            foreach (var (loaded, until) in copies)
            {
                if (tick >= until) continue;
                Run(loaded, 1);
                Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Grenade: different at tick {original.Current.Tick}.");
            }
            var doing = simulation.Soldiers.SelectMany(soldier => new object?[] { soldier.Action, soldier.Duty }).OfType<object>().Select(o => o.GetType().Name);
            if (doing.Count(kinds.Add) > 0) copies.Add((Load(Save(original)), tick + 60));
        }
        Assert.Contains(nameof(DigAction), kinds);
        Assert.Contains(nameof(TakeWeaponAction), kinds);
        Assert.Contains(nameof(LaunchAction), kinds);
        Assert.Contains(nameof(FireMissionAction), kinds);
        Assert.Contains(nameof(TakeGearAction), kinds);
        Assert.Contains(original.Current.Works, work => work.Progress > 0);
        return kinds;
    }

    /// <summary>Drones watch and attack a squad with a jammer behind it. Saved and gone on with like the grenade above.</summary>
    private static HashSet<string> DronesOverASquad()
    {
        var map = new GameMap(200, 60);
        // A wall keeps the pilots out of the fight.
        for (var z = 0; z < map.Depth; z++) map.Set(60, z, Terrain.Building);
        var simulation = new Simulation(map, 3);
        var pilots = simulation.AddSquad(0, SquadType.Drone, new(20, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(110, 30), MathF.PI);
        // Its field ends short of the riflemen, so that some drones get through and some do not.
        simulation.AddSquad(1, SquadType.Jammer, new(190, 30), MathF.PI);
        var original = new LocalSession(simulation, 0);
        original.Send(new ActCommand([pilots.Id], Deed.Scout, new(110, 30)));

        var kinds = new HashSet<string>();
        var copies = new List<(LocalSession Loaded, int Until)>();
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            // A copy does not get this order, so none is compared beyond it.
            if (tick == 100) original.Send(new ActCommand([pilots.Id], Deed.DroneStrike, new(110, 30)));
            Run(original, 1);
            foreach (var (loaded, until) in copies)
            {
                if (tick >= until) continue;
                Run(loaded, 1);
                Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Drones: different at tick {original.Current.Tick}.");
            }
            var doing = simulation.Soldiers.SelectMany(soldier => new object?[] { soldier.Action, soldier.Duty }).OfType<object>().Select(o => o.GetType().Name);
            if (doing.Count(kinds.Add) > 0) copies.Add((Load(Save(original)), tick < 100 ? Math.Min(tick + 80, 100) : tick + 80));
        }
        return kinds;
    }

    [Fact]
    public void A_match_loaded_early_ends_the_same_way()
    {
        var (original, _) = Battle(3);
        Run(original, 400);
        var loaded = Load(Save(original));
        Run(original, 3000);
        Run(loaded, 3000);
        Assert.Equal(Describe(original.Current), Describe(loaded.Current));
    }

    [Fact]
    public void Commands_planned_during_a_pause_are_carried_out_after_loading()
    {
        var simulation = new Simulation(new GameMap(120, 40), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0);
        var session = new LocalSession(simulation, 0);
        session.Send(new MoveCommand([squad.Id], new Order(new(60, 20))));

        var loaded = Load(Save(session));
        Run(loaded, 60 * Simulation.TicksPerSecond);

        var men = loaded.Current.Soldiers;
        Assert.True(Vector2.Distance(men.Aggregate(Vector2.Zero, (sum, man) => sum + man.Position) / men.Length, new(60, 20)) < 5);
        Assert.Equal(20, simulation.Squads[0].Centre.X, 3f);
    }

    [Fact]
    public void Changes_to_the_map_are_kept()
    {
        var simulation = new Simulation(new GameMap(60, 40), 1);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0);
        var session = new LocalSession(simulation, 0);
        Run(session, 10);
        simulation.Map.AddBuilding(new Building(30, 10, 5, 6, 4));
        simulation.Map.SetVertexHeight(40, 20, -1.5f);

        var map = Load(Save(session)).Map;
        Assert.Equal(simulation.Map.Buildings, map.Buildings);
        Assert.False(map.IsPassable(32, 12));
        Assert.Equal(-1.5f, map.VertexHeight(40, 20));
        Assert.Equal(simulation.Map.TopOf(32, 12), map.TopOf(32, 12));
    }

    /// <summary>Everybody numbers the points of the roads for himself, so they have to come out the same.</summary>
    [Fact]
    public void Roads_stay_the_same_when_obstacles_are_put_on_them()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 1);
        simulation.BeginOperation();
        var before = SupplyRoads.Of(simulation.Map).Points;
        foreach (var point in before.Skip(20).Take(6))
            for (var z = -3; z <= 3; z++)
                for (var x = -3; x <= 3; x++) simulation.Map.Set((int)point.X + x, (int)point.Y + z, Terrain.TankTrap);
        var loaded = SavedMatch.Restore(new MemoryStream(SavedMatch.State(simulation, 0, [], null)), hasLayout: true).Simulation;
        Assert.Equal(before, SupplyRoads.Of(loaded.Map).Points);
        for (var tick = 0; tick < 2000; tick++)
        {
            simulation.Step();
            loaded.Step();
        }
        Assert.Equal(simulation.StateHash(), loaded.StateHash());
    }

    [Fact]
    public void The_head_tells_what_the_file_holds()
    {
        var (session, _) = Battle(1);
        Run(session, 20);
        var info = LocalSession.ReadInfo(new MemoryStream(Save(session)));
        Assert.Equal(new SaveInfo("Test", new DateTime(2026, 12, 28, 14, 5, 0), 20, session.Current.Soldiers.Length, session.Current.Soldiers.Length, "Kamera"), info);
    }

    [Fact]
    public void Broken_files_are_refused()
    {
        var file = Save(Battle(1).Session);
        foreach (var length in new[] { 0, 5, 30, file.Length / 2, file.Length - 100 })
            Assert.Equal(SaveProblem.Damaged, Assert.Throws<SaveException>(() => Load(file[..length])).Problem);

        var changed = file.ToArray();
        // One bit alone may point the packer to another copy of the same bytes. Then the match is still whole, as the checksum says.
        for (var i = 200; i < 220; i++) changed[^i] ^= 0xFF;
        Assert.Equal(SaveProblem.Damaged, Assert.Throws<SaveException>(() => Load(changed)).Problem);
    }

    [Fact]
    public void Files_from_another_version_are_recognised_and_loaded()
    {
        var (original, _) = Battle(1);
        Run(original, 100);
        var file = Save(original);
        // The fingerprint follows the magic word, the format and its own length.
        file[8 + 4 + 1] ^= 1;
        Assert.True(LocalSession.ReadInfo(new MemoryStream(file)) is { IsFromOtherVersion: true, IsLoadable: true });
        // The trial of such a match must leave no trace in what the player gets.
        Assert.Equal(Describe(original.Current), Describe(Load(file).Current));
    }

    [Fact]
    public void Files_without_a_description_of_their_types_need_the_same_version()
    {
        var file = Save(Battle(1).Session);
        file[8] = 1;
        file[8 + 4 + 1] ^= 1;
        Assert.False(LocalSession.ReadInfo(new MemoryStream(file)).IsLoadable);
        Assert.Equal(SaveProblem.OtherVersion, Assert.Throws<SaveException>(() => Load(file)).Problem);
    }

    [Fact]
    public void A_captured_match_can_be_written_while_the_original_goes_on()
    {
        var (session, _) = Battle(2);
        Run(session, 100);
        var before = Save(session);
        var captured = session.Capture("Test", new DateTime(2026, 12, 28, 14, 5, 0), "Kamera");
        Run(session, 50);
        using var file = new MemoryStream();
        captured.Write(file);
        Assert.Equal(before, file.ToArray());
    }

    [Fact]
    public void Fields_that_cannot_be_saved_are_found_and_named()
    {
        var problem = Assert.Single(new StateSchema(typeof(Forgetful)).Problems);
        Assert.Contains("Forgetful._whatNext", problem);
        Assert.NotEqual(new StateSchema(typeof(Forgetful)).Fingerprint, new StateSchema(typeof(Mindful)).Fingerprint);
    }

#pragma warning disable CS0169, CS0649 // Only the declarations matter.
    private sealed class Forgetful
    {
        private Func<int>? _whatNext;
        private List<int>? _fine;
        [NotSaved] private Action? _leftOut;
    }

    private sealed class Mindful
    {
        private List<int>? _fine;
    }
#pragma warning restore CS0169, CS0649
}
