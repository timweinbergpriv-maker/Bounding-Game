using System.Numerics;
using System.Reflection;
using Bounding.Sim;

namespace Bounding.Net.Tests;

public class SnapshotCodecTests
{
    /// <summary>A snapshot in which no field has the value it would have by default.</summary>
    private static Snapshot Colourful() => new(
        Tick: 4711,
        Soldiers:
        [
            new SoldierState(3, 1, 1, WeaponType.MachineGun, new Vector2(120.5f, 33.25f), -2.5f, Stance.Kneeling, 1.25f,
                Activity.Running, Wound.Light,
                new SoldierDetails(new Vector2(140.75f, 60), Pressure.Pinned, Spirit.Wavering, 62.5f, true, 87, 3, "Hält nieder", ActionKind.SuppressiveFire, GearLeft: 2, IsTended: true, GoesUpstairs: true, Experience: Experience.Veteran), Gear: GearType.Launcher),
            new SoldierState(40, 7, 0, WeaponType.Rifle, new Vector2(60, 199.5f), 3.1f, Stance.Prone, 0.4f,
                Activity.Climbing, Wound.Severe, null, Lift: -0.75f, Gesture: Gesture.PickingUp, Gear: GearType.Launcher, IsAboard: true, KnockedDown: true, Rest: Rest.Rim, RestHeight: 1.4f),
        ],
        Squads:
        [
            new SquadState(1, 1, SquadType.MachineGun, Formation.Column, Drill.Flank, "Niedergehalten",
                new SquadPlan([new Vector2(120.5f, 40), new Vector2(150.25f, 80.5f), new Vector2(140.75f, 60)],
                    Deed.Storm, new Vector2(130, 62.5f), new Vector2(160, 70.25f), 0, Approach.Stealthy),
                new Conduct(Formation.Column, Approach.Stealthy, Freedom.Free, FireRule.Hold),
                [new QueuedStep(StepKind.Fortify, (byte)WorkKind.Trench, new Vector2(150.5f, 71.25f)), new QueuedStep(StepKind.Act, (byte)Deed.BreakAway, null)]),
            new SquadState(7, 0, SquadType.Engineer, Formation.Line, Drill.Support, null, null),
        ],
        Suspicions: [new Suspicion(ContactKind.MachineGun, new Vector2(77.5f, 12), 9.5f)],
        Smoke: [new SmokeState(new Vector3(101.5f, 1.25f, 99), 4.5f, 0.6f), new SmokeState(new Vector3(-3, 0, 12.5f), 6, 1)],
        Works: [new WorkState(120, 33, WorkKind.Trench, 0.6f), new WorkState(121, 33, WorkKind.Sandbags, 1), new WorkState(140, 30, WorkKind.TankMine, 1, 1)],
        Wrecks: [new WreckState(84, 82, WreckKind.House, 0.6f), new WreckState(86, 89, WreckKind.Cell, 1)],
        Missions:
        [
            new MissionState(2, MissionKind.HoldLine, [new Vector2(40.5f, 60), new Vector2(80, 62.25f), new Vector2(110, 90)], 0, 1.5f, "Linie steht",
                [new MissionTask(1, MissionRole.Hold, new Vector2(50.25f, 61)), new MissionTask(7, MissionRole.Aid, new Vector2(70, 40.5f))]),
            new MissionState(9, MissionKind.Attack, [new Vector2(150.75f, 33)], 12.5f, -2.25f, null, []),
        ],
        Events:
        [
            new ShotEvent(3, WeaponType.MachineGun, new Vector3(120.5f, 2.75f, 33.25f), new Vector3(-12.5f, -1.5f, 240), true),
            new ShotEvent(-1, WeaponType.Rifle, new Vector3(1, 2, 3), new Vector3(4, 5, 6), false),
            new CasualtyEvent(40, Wound.Critical),
            new CallEvent(3, "Stellungswechsel!"),
            new RadioEvent(3, "Feindkontakt."),
            new RadioEvent(3, "Feuerschutz steht.", 2),
            new GrenadeEvent(3, new Vector3(120.5f, 2.75f, 33.25f), new Vector3(131, 1.5f, 40.25f), 1.5f),
            new GrenadeEvent(-1, new Vector3(1, 2, 3), new Vector3(4, 5, 6), 0.5f),
            new RocketEvent(3, new Vector3(120.5f, 2.75f, 33.25f), new Vector3(131, 1.5f, 40.25f), 1.5f),
            new MortarEvent(3, new Vector3(120.5f, 2.75f, 33.25f), new Vector3(131, 1.5f, 40.25f), 11.5f),
            new IncomingEvent(new Vector3(131, 1.5f, 40.25f), 1.5f),
            new BlastEvent(new Vector3(131, 1.5f, 40.25f), Explosive.Shell),
            new ThrownEvent(40, new Vector3(131, 1.5f, 40.25f), new Vector3(133.5f, 1.25f, 40.25f), new Vector3(130, 1.75f, -40.25f), 2.25f),
            new CannonEvent(3, new Vector3(120.5f, 2.75f, 33.25f), new Vector3(131, 1.5f, 40.25f), 0.3f, IsAutomatic: true),
            new ArmourEvent(new Vector3(131, 1.5f, 40.25f), true),
            new NewsEvent(1, News.RoadCut, new Vector2(88.5f, 140.25f)),
        ])
    {
        Operation = new OperationState(
            Supply: 315, Inflow: 70, Men: 23, MenLimit: 40, Support: 87.5f, EnemySupport: 12, IsBaseLinked: true,
            BaseFall: 0.2f, EnemyBaseFall: 0.6f,
            Sites:
            [
                new SiteState(new Vector2(100.5f, 38), 30, SiteKind.Village, 1, 0, 0.2f, true, true),
                new SiteState(new Vector2(60, 162.25f), 40, SiteKind.Town, -1, -1, 0, false),
            ],
            Structures:
            [
                new StructureState(0, 1, StructureKind.Base, 12, 96, 8, 6, 3, 1, new SquadQueue(SquadType.Engineer, SquadType.Rifle), 0.6f),
                new StructureState(700, 0, StructureKind.AidStation, 180, 90, 7, 5, 1.4f, 0.2f, default, 0, IsDamaged: true),
                new StructureState(702, 0, StructureKind.Armoury, 60, 90, 7, 5, 0.6f, 0, default, 0, IsWaiting: true),
                new StructureState(701, 0, StructureKind.Outpost, 90, 120, 6, 5, 2.4f, 1, default, 0, Stock: 87, IsLinked: true, Wanted: 3),
            ],
            Roads: [0, 1, 1, 2, 0],
            Winner: 1, Ending: Ending.SupportLost)
        {
            Force = ForceSize.Large,
            Victory = new VictoryRules(VictoryGoal.LastMan, 600, 45, 90),
            Trucks = [new TruckState(7, 0, new Vector2(40.5f, 110.25f), 0, 20, false), new TruckState(12, 1, new Vector2(150, 96), MathF.PI / 2, 7.5f, true, true)],
            Stretchers = [new StretcherState(9, 0, new Vector2(33.5f, 71.25f), 0, -1, false), new StretcherState(31, 1, new Vector2(122, 14), MathF.PI / 2, 17, true)],
            Artillery = new ArtilleryState(120, new FireMissionState(FireKind.Smoke, new Vector2(88.5f, 71.25f), FirePhase.Ranging, 6.5f, 6, true, true)),
            Result = new OperationResult(24_600, [new SideResult(6, 41, 12, 5, 1, 2, 3, 2), new SideResult(7, 44, 30, 21, 0, 4, 1, 6)]),
            Defence = new DefenceState(4, 8, WavePhase.Assault, 45, [new Vector2(6, 120.25f), new Vector2(140, 193.5f)], 61),
        },
        Air = new AirState(
            [
                new DroneState(5, 1, DroneKind.Strike, DronePhase.Diving, new Vector3(88.5f, 14.25f, 40.75f), 0, 0.6f),
                new DroneState(900, 0, DroneKind.Scout, DronePhase.Returning, new Vector3(12, -1.5f, 199.5f), MathF.PI / 2, 1),
            ],
            [new JammerState(7, new Vector2(60, 199.5f), 60)],
            [new DroneTeamState(1, 2, 6)]),
        Bridges = [new BridgeWork(1, Deed.Demolish, 0.6f, IsIdle: false), new BridgeWork(2, Deed.Mend, 1, IsIdle: true)],
        Weather = new WeatherState(Weather.Clear, Weather.Sandstorm, 0.6f),
        Flares = [new FlareState(new Vector3(60.5f, 44.25f, 71), 0.8f)],
        Planned = [new PlannedWork(40, 41, WorkKind.Trench, 1), new PlannedWork(41, 41, WorkKind.Dugout, 300, IsIdle: true)],
        Vehicles =
        [
            new VehicleState(0, 7, 0, VehicleType.Carrier, new Vector2(60, 199.5f), MathF.PI / 2, 0, -3.5f, 0.6f, false, 8, true),
            new VehicleState(3, 12, 1, VehicleType.Tank, new Vector2(88.25f, 40), 0, MathF.PI / 2, 0, 1, true),
        ],
    };

    private static (WireSnapshot Wire, List<WireEvent> Events, TextTable Texts) Wire(Snapshot snapshot, TextTable? texts = null)
    {
        texts ??= new TextTable();
        var wire = WireForm.ToWire(snapshot, texts);
        var events = new List<WireEvent>();
        WireForm.ToWire(snapshot, events, texts);
        foreach (var (number, text) in texts.Unannounced) texts.Learn(number, text);
        return (wire, events, texts);
    }

    private static (WireSnapshot Wire, List<WireEvent> Events, int Size) Trip(WireSnapshot wire, WireSnapshot? baseline, List<WireEvent> events)
    {
        var writer = new ByteWriter();
        SnapshotCodec.Write(writer, wire, baseline, events);
        Assert.Equal((wire.Tick, baseline?.Tick ?? -1), SnapshotCodec.Peek(writer.Written));
        var read = new List<WireEvent>();
        return (SnapshotCodec.Read(writer.Written, baseline, read), read, writer.Length);
    }

    private static void AssertSame(WireSnapshot expected, WireSnapshot actual)
    {
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.Soldiers, actual.Soldiers);
        Assert.Equal(expected.Squads, actual.Squads);
        Assert.Equal(expected.Suspicions, actual.Suspicions);
        Assert.Equal(expected.Smoke, actual.Smoke);
        Assert.Equal(expected.Missions, actual.Missions);
        Assert.Equal(expected.Operation, actual.Operation);
        Assert.Equal(expected.Air, actual.Air);
        Assert.Equal(expected.Vehicles, actual.Vehicles);
    }

    [Fact]
    public void A_whole_snapshot_survives_the_trip()
    {
        var original = Colourful();
        var (wire, events, texts) = Wire(original);
        var (read, readEvents, _) = Trip(wire, null, events);
        AssertSame(wire, read);
        Assert.Equal(events, readEvents);

        // Nothing was rounded here, because every value lies on a step of the wire.
        var arrived = WireForm.ToSnapshot(read, readEvents, texts);
        Assert.Equal(original.Tick, arrived.Tick);
        Table.AssertSameSquads(original.Squads, arrived.Squads);
        Assert.Equal(original.Suspicions, arrived.Suspicions);
        Assert.Equal(original.Smoke, arrived.Smoke);
        Assert.Equal(original.Works, arrived.Works);
        Assert.Equal(original.Wrecks, arrived.Wrecks);
        Assert.Equal(original.Bridges, arrived.Bridges);
        Assert.Equal(original.Weather, arrived.Weather);
        Table.AssertSameMissions(original.Missions, arrived.Missions);
        Assert.Equal(original.Events, arrived.Events);
        AssertSame(original.Operation!, arrived.Operation!);
        Assert.Equal(original.Air.Jammers, arrived.Air.Jammers);
        Assert.Equal(original.Air.Teams, arrived.Air.Teams);
        Assert.Equal(original.Air.Drones.Select(drone => drone with { Facing = 0 }), arrived.Air.Drones.Select(drone => drone with { Facing = 0 }));
        Assert.Equal(original.Air.Drones[1].Facing, arrived.Air.Drones[1].Facing, 0.0002f);
        Assert.Equal(original.Vehicles.Length, arrived.Vehicles.Length);
        foreach (var (expected, actual) in original.Vehicles.Zip(arrived.Vehicles))
        {
            Assert.Equal(expected with { Facing = 0, TurretFacing = 0 }, actual with { Facing = 0, TurretFacing = 0 });
            Assert.Equal(expected.Facing, actual.Facing, 0.0002f);
            Assert.Equal(expected.TurretFacing, actual.TurretFacing, 0.0002f);
        }
        foreach (var (expected, actual) in original.Soldiers.Zip(arrived.Soldiers))
        {
            Assert.Equal(expected with { Facing = 0 }, actual with { Facing = 0 });
            Assert.Equal(expected.Facing, actual.Facing, 0.0002f);
        }
    }

    private static void AssertSame(OperationState expected, OperationState actual)
    {
        Assert.Equal(expected with { Sites = [], Structures = [], Roads = [], Trucks = [], Stretchers = [], Defence = null, Result = null }, actual with { Sites = [], Structures = [], Roads = [], Trucks = [], Stretchers = [], Defence = null, Result = null });
        Assert.Equal(expected.Defence! with { Axes = [] }, actual.Defence! with { Axes = [] });
        Assert.Equal(expected.Defence!.Axes, actual.Defence!.Axes);
        Assert.Equal(expected.Result?.Tick, actual.Result?.Tick);
        Assert.Equal(expected.Result?.Sides, actual.Result?.Sides);
        Assert.Equal(expected.Trucks.Length, actual.Trucks.Length);
        foreach (var (truck, arrived) in expected.Trucks.Zip(actual.Trucks))
        {
            Assert.Equal(truck with { Facing = 0 }, arrived with { Facing = 0 });
            Assert.Equal(truck.Facing, arrived.Facing, 0.0002f);
        }
        Assert.Equal(expected.Stretchers.Length, actual.Stretchers.Length);
        foreach (var (stretcher, arrived) in expected.Stretchers.Zip(actual.Stretchers))
        {
            Assert.Equal(stretcher with { Facing = 0 }, arrived with { Facing = 0 });
            Assert.Equal(stretcher.Facing, arrived.Facing, 0.0002f);
        }
        Assert.Equal(expected.Sites, actual.Sites);
        Assert.Equal(expected.Structures, actual.Structures);
        Assert.Equal(expected.Roads, actual.Roads);
    }

    [Fact]
    public void An_operation_is_sent_whole_once_and_then_only_where_it_changed()
    {
        var first = Colourful();
        var (wire, events, texts) = Wire(first);
        var whole = Trip(wire, null, []).Size;

        // Only the purse moved: sites, buildings and roads cost three flags.
        var second = first with { Tick = first.Tick + 2, Events = [], Operation = first.Operation! with { Supply = 316 } };
        var (next, _, _) = Wire(second, texts);
        var (read, _, size) = Trip(next, wire, []);
        AssertSame(second.Operation!, WireForm.ToSnapshot(read, [], texts).Operation!);
        Assert.True(size < whole - 60, $"{size} of {whole} bytes.");

        // A building that grows is sent again, the roads are not.
        var grown = second.Operation!.Structures[1] with { Built = 0.6f, Height = 0.5f };
        var third = second with { Tick = second.Tick + 2, Operation = second.Operation with { Structures = [second.Operation.Structures[0], grown] } };
        var (last, _, _) = Wire(third, texts);
        AssertSame(third.Operation!, WireForm.ToSnapshot(Trip(last, next, []).Wire, [], texts).Operation!);

        // A plain battle has none, and says so in one byte.
        var battle = first with { Operation = null };
        Assert.Null(WireForm.ToSnapshot(Trip(Wire(battle, texts).Wire, null, []).Wire, [], texts).Operation);
    }

    [Fact]
    public void Values_are_rounded_to_what_the_view_cannot_tell_apart()
    {
        var soldier = Colourful().Soldiers[0] with { Position = new Vector2(17.123f, 199.987f), Facing = 10, Height = 1.777f };
        var (wire, events, texts) = Wire(Colourful() with { Soldiers = [soldier] });
        var arrived = WireForm.ToSnapshot(wire, events, texts).Soldiers[0];
        Assert.True(Vector2.Distance(soldier.Position, arrived.Position) < 0.012f);
        Assert.Equal(1.78f, arrived.Height, 0.001f);
        // Angles come back between -π and π, whatever turn they had.
        Assert.Equal(10 - MathF.Tau * 2, arrived.Facing, 0.0002f);
    }

    [Fact]
    public void Values_out_of_range_are_cut_off_and_do_no_harm()
    {
        var soldier = Colourful().Soldiers[0] with { Position = new Vector2(-5, float.NaN), Height = 99, Facing = float.PositiveInfinity };
        var (wire, events, texts) = Wire(Colourful() with { Soldiers = [soldier] });
        var arrived = WireForm.ToSnapshot(Trip(wire, null, events).Wire, events, texts).Soldiers[0];
        Assert.Equal(Vector2.Zero, arrived.Position);
        Assert.Equal(2.55f, arrived.Height);
        Assert.True(float.IsFinite(arrived.Facing));
    }

    [Fact]
    public void A_snapshot_survives_as_the_difference_to_any_earlier_one()
    {
        var simulation = VillageMatch.Create(5);
        int[] west = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        int[] east = [.. simulation.Squads.Where(squad => squad.Player == 1).Select(squad => squad.Id)];
        simulation.Submit(0, new MoveCommand(west, new Order(new Vector2(92, 100), null, Formation.Line, Approach.Fast)));
        simulation.Submit(1, new MoveCommand(east, new Order(new Vector2(108, 100), null, Formation.Line, Approach.Fast)));

        var texts = new TextTable();
        var history = new List<WireSnapshot>();
        var random = new Random(1);
        int whole = 0, wholes = 0, differences = 0, enemiesSeen = 0;
        for (var tick = 0; tick < 70 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            var snapshot = simulation.TakeSnapshot(1);
            var (wire, events, _) = Wire(snapshot, texts);
            enemiesSeen = Math.Max(enemiesSeen, snapshot.Soldiers.Count(soldier => soldier.Player == 0));
            // Against the one before, against an old one, and now and then against none.
            WireSnapshot?[] baselines = [history.LastOrDefault(), history.Count > 0 ? history[random.Next(history.Count)] : null, null];
            foreach (var baseline in tick % 100 == 0 ? baselines : baselines[..2])
            {
                var (read, readEvents, size) = Trip(wire, baseline, events);
                AssertSame(wire, read);
                Assert.Equal(events, readEvents);
                if (baseline is null) (whole, wholes) = (whole + size, wholes + 1);
                else differences += size;
            }
            history.Add(wire);
            if (history.Count > 64) history.RemoveAt(0);
        }
        Assert.True(enemiesSeen > 5, "The armies never met, so the test saw no enemy come and go.");
        var (averageWhole, averageDifference) = (whole / wholes, differences / (2 * 70 * Simulation.TicksPerSecond));
        Assert.True(averageDifference * 3 < averageWhole, $"A difference took {averageDifference} bytes on average, a whole snapshot {averageWhole}.");
    }

    [Fact]
    public void An_army_that_stands_still_costs_a_few_bytes()
    {
        var simulation = VillageMatch.Create(5);
        var texts = new TextTable();
        // Let the men settle: lie down, look around. Later the first of them notice the enemy across the map.
        for (var i = 0; i < 200; i++) simulation.Step();
        var before = Wire(simulation.TakeSnapshot(0), texts).Wire;
        simulation.Step();
        var (now, events, _) = Wire(simulation.TakeSnapshot(0), texts);
        var whole = Trip(now, null, events).Size;
        var difference = Trip(now, before, events).Size;
        Assert.True(whole > 1000, $"A whole snapshot took {whole} bytes.");
        Assert.True(difference < 80, $"The difference took {difference} bytes.");
    }

    [Fact]
    public void An_enemy_out_of_sight_leaves_nothing_behind_in_the_bytes()
    {
        // The reporter leaves him out; here it is the bytes that must not remember him.
        var seen = Colourful() with { Operation = null };
        var gone = seen with { Tick = seen.Tick + 1, Soldiers = [seen.Soldiers[0]], Squads = [seen.Squads[0]], Suspicions = [], Events = [] };
        var texts = new TextTable();
        var before = Wire(seen, texts).Wire;
        var (now, events, _) = Wire(gone, texts);
        var (read, _, size) = Trip(now, before, events);
        Assert.Equal([3], read.Soldiers.Select(soldier => soldier.Id));
        Assert.Equal([1], read.Squads.Select(squad => squad.Id));
        Assert.True(size <= 15, $"Removing one soldier and one squad took {size} bytes.");
    }

    [Fact]
    public void Smoke_plans_and_missions_cost_nothing_while_they_stay_as_they_are()
    {
        var first = Colourful() with { Operation = null };
        var texts = new TextTable();
        var before = Wire(first, texts).Wire;
        var (same, _, _) = Wire(first with { Tick = first.Tick + 1, Events = [] }, texts);
        var (read, _, size) = Trip(same, before, []);
        AssertSame(same, read);
        // The one suspicion is sent whole each time and takes most of this.
        Assert.True(size <= 20, $"A snapshot without news took {size} bytes.");

        // One more point on a route and one cloud less both arrive.
        var plan = first.Squads[0].Plan!;
        var squad = first.Squads[0] with { Plan = plan with { Way = [.. plan.Way, new Vector2(10, 20)], Aim = null } };
        var (changed, _, _) = Wire(first with { Tick = first.Tick + 2, Squads = [squad, first.Squads[1]], Smoke = [first.Smoke[1]], Events = [] }, texts);
        var arrived = WireForm.ToSnapshot(Trip(changed, before, []).Wire, [], texts);
        Table.AssertSameSquads([squad, first.Squads[1]], arrived.Squads);
        Assert.Equal([first.Smoke[1]], arrived.Smoke);

        // A mission that turns, one that goes and one that is new all arrive as well.
        var turned = first.Missions[0] with { Status = "Im Gefecht", Tasks = [first.Missions[0].Tasks[1]] };
        var added = new MissionState(5, MissionKind.SecureArea, [new Vector2(20, 30)], 25, 0.5f, "Auf dem Weg in den Bereich", []);
        var (moved, _, _) = Wire(first with { Tick = first.Tick + 3, Missions = [turned, added], Events = [] }, texts);
        Table.AssertSameMissions([turned, added], WireForm.ToSnapshot(Trip(moved, before, []).Wire, [], texts).Missions);
    }

    [Fact]
    public void A_call_waits_for_its_text()
    {
        var texts = new TextTable();
        var events = new List<WireEvent>();
        var wire = WireForm.ToWire(Colourful(), texts);
        WireForm.ToWire(Colourful(), events, texts);
        var heard = new TextTable();
        Assert.False(WireForm.HasAllTexts(wire, events, heard));
        foreach (var (number, text) in texts.Unannounced) heard.Learn(number, text);
        Assert.True(WireForm.HasAllTexts(wire, events, heard));
        Assert.Contains(new CallEvent(3, "Stellungswechsel!"), WireForm.ToSnapshot(wire, events, heard).Events);
    }

    [Fact]
    public void Garbage_is_refused_and_never_crashes_the_reader()
    {
        var (wire, events, _) = Wire(Colourful());
        var writer = new ByteWriter();
        SnapshotCodec.Write(writer, wire, null, events);
        var good = writer.Written.ToArray();
        var random = new Random(7);
        var refused = 0;
        for (var round = 0; round < 20000; round++)
        {
            var bytes = (round % 3) switch
            {
                0 => good[..random.Next(good.Length)],
                1 => Mutated(good, random),
                _ => Noise(random),
            };
            try
            {
                SnapshotCodec.Read(bytes, null, []);
            }
            catch (WireException)
            {
                refused++;
            }
        }
        Assert.True(refused > 10000);

        static byte[] Mutated(byte[] good, Random random)
        {
            var bytes = good.ToArray();
            for (var i = random.Next(1, 4); i > 0; i--) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            return bytes;
        }

        static byte[] Noise(Random random)
        {
            var bytes = new byte[random.Next(200)];
            random.NextBytes(bytes);
            return bytes;
        }
    }

    [Fact]
    public void A_snapshot_on_the_wrong_baseline_is_refused()
    {
        var (wire, events, _) = Wire(Colourful());
        var writer = new ByteWriter();
        SnapshotCodec.Write(writer, wire with { Tick = wire.Tick + 2 }, wire, []);
        var bytes = writer.Written.ToArray();
        Assert.Throws<WireException>(() => SnapshotCodec.Read(bytes, null, []));
        Assert.Throws<WireException>(() => SnapshotCodec.Read(bytes, wire with { Tick = wire.Tick + 1 }, []));
    }

    /// <summary>
    /// The simulation is changed by others while this module stands still. This test fails as
    /// soon as the snapshot carries something the wire form does not know, instead of the
    /// client silently never seeing it.
    /// </summary>
    [Fact]
    public void The_wire_form_knows_every_field_of_the_snapshot()
    {
        var hint = " has changed. Carry the change through src/Net/SnapshotWire.cs and SnapshotCodec.cs, "
            + "raise Protocol.Version, add the field to Colourful() in this file and then to this list.";
        AssertFields<Snapshot>(hint, "Tick", "Soldiers", "Squads", "Suspicions", "Smoke", "Works", "Wrecks", "Missions", "Events", "Operation", "Air", "Vehicles", "Planned", "Flares", "Weather", "Bridges",
            // The practice ground is for one player alone, so this never goes over the net.
            "Sandbox", "Dumps");
        AssertFields<WeatherState>(hint, "Now", "Next", "Share",
            // Worked out from the others.
            "IsKnown", "IsTurning", "Main", "Sight");
        AssertFields<VehicleState>(hint, "Id", "SquadId", "Player", "Type", "Position", "Facing", "TurretFacing", "Speed", "Damage", "IsWreck", "Aboard", "IsOpen");
        AssertFields<AirState>(hint, "Drones", "Jammers", "Teams");
        AssertFields<DroneState>(hint, "Id", "Player", "Kind", "Phase", "Position", "Facing", "Battery");
        AssertFields<JammerState>(hint, "SquadId", "Position", "Radius");
        AssertFields<DroneTeamState>(hint, "SquadId", "Scouts", "Strikes");
        AssertFields<MissionState>(hint, "Id", "Kind", "Points", "Radius", "Facing", "Status", "Tasks");
        AssertFields<MissionTask>(hint, "SquadId", "Role", "Place");
        AssertFields<OperationState>(hint, "Supply", "Inflow", "Men", "MenLimit", "Support", "EnemySupport", "IsBaseLinked", "BaseFall",
            "EnemyBaseFall", "Sites", "Structures", "Roads", "Winner", "Ending", "Trucks", "Stretchers", "Force", "Artillery", "Defence", "Result", "Victory");
        AssertFields<VictoryRules>(hint, "Goal", "BaseSeconds", "SupportMinutes", "LimitMinutes");
        AssertFields<ArtilleryState>(hint, "ReadyIn", "Mission");
        AssertFields<FireMissionState>(hint, "Kind", "Target", "Phase", "Seconds", "Left", "IsWatched", "IsHeld");
        AssertFields<DefenceState>(hint, "Wave", "Waves", "Phase", "SecondsLeft", "Axes", "Fallen");
        AssertFields<OperationResult>(hint, "Tick", "Sides");
        AssertFields<SideResult>(hint, "Squads", "Men", "Out", "Dead", "VehiclesLost", "LorriesLost", "Sites", "Captured");
        AssertFields<StretcherState>(hint, "Id", "Player", "Position", "Facing", "PatientId", "IsCarried");
        AssertFields<TruckState>(hint, "Id", "Player", "Position", "Facing", "Load", "IsHeld", "IsWreck");
        AssertFields<SiteState>(hint, "Position", "Radius", "Kind", "Owner", "Taker", "Progress", "IsLinked", "IsWatched");
        AssertFields<StructureState>(hint, "Id", "Player", "Kind", "X", "Z", "Width", "Depth", "Height", "Built", "Queue", "Trained", "IsDamaged", "Stock", "IsLinked", "Wanted", "IsWaiting");
        AssertFields<NewsEvent>(hint, "Player", "News", "Place");
        AssertFields<SoldierState>(hint, "Id", "SquadId", "Player", "Weapon", "Position", "Facing", "Stance", "Height", "Activity", "Wound", "Details", "Lift", "Gesture", "Gear", "IsAboard", "KnockedDown", "Rest", "RestHeight",
            // Worked out from the wound and the gesture, so there is nothing to send.
            "IsFit");
        AssertFields<SoldierDetails>(hint, "Destination", "Pressure", "Spirit", "Stamina", "IsBleeding", "Rounds", "SpareMagazines", "Doing", "Action", "GearLeft", "IsTended", "GoesUpstairs", "Experience");
        AssertFields<SquadState>(hint, "Id", "Player", "Type", "Formation", "Drill", "Trouble", "Plan", "Conduct", "Next");
        AssertFields<QueuedStep>(hint, "Kind", "Detail", "Place");
        AssertFields<Conduct>(hint, "Formation", "Approach", "Freedom", "FireRule");
        AssertFields<SquadPlan>(hint, "Way", "Deed", "Aim", "Goal", "Facing", "Approach");
        AssertFields<Suspicion>(hint, "Kind", "Position", "Uncertainty");
        AssertFields<ShotEvent>(hint, "SoldierId", "Weapon", "From", "To", "HitSomeone");
        AssertFields<SmokeState>(hint, "Centre", "Radius", "Strength");
        AssertFields<CasualtyEvent>(hint, "SoldierId", "Wound");
        AssertFields<CallEvent>(hint, "SoldierId", "Text");
        AssertFields<RadioEvent>(hint, "SoldierId", "Text", "ToSquad");
        AssertFields<WorkState>(hint, "X", "Z", "Kind", "Progress", "Player");
        AssertFields<GrenadeEvent>(hint, "SoldierId", "From", "To", "Seconds");
        AssertFields<RocketEvent>(hint, "SoldierId", "From", "To", "Seconds");
        AssertFields<MortarEvent>(hint, "SoldierId", "From", "To", "Seconds");
        AssertFields<CannonEvent>(hint, "SoldierId", "From", "To", "Seconds", "IsAutomatic");
        AssertFields<ArmourEvent>(hint, "Position", "IsThrough");
        AssertFields<IncomingEvent>(hint, "Position", "Seconds");
        AssertFields<ThrownEvent>(hint, "SoldierId", "From", "To", "BlastPosition", "Force");
        AssertFields<BlastEvent>(hint, "Position", "Explosive");
        AssertFields<WreckState>(hint, "X", "Z", "Kind", "Damage");

        static void AssertFields<T>(string hint, params string[] expected)
        {
            var actual = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.Name != "EqualityContract").Select(property => property.Name);
            Assert.True(expected.Order().SequenceEqual(actual.Order()), typeof(T).Name + hint);
        }
    }

    [Fact]
    public void A_house_about_to_fall_does_not_fall_on_the_way()
    {
        var original = Colourful() with { Wrecks = [new WreckState(84, 82, WreckKind.House, 0.9999f)] };
        var (wire, events, texts) = Wire(original);
        Assert.InRange(WireForm.ToSnapshot(wire, events, texts).Wrecks[0].Damage, 0.9f, 0.9999f);
    }

    [Fact]
    public void Every_kind_of_event_can_travel()
    {
        var kinds = typeof(SimEvent).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(SimEvent)) && !type.IsAbstract);
        Assert.Equal(WireForm.KnownEvents.OrderBy(type => type.Name), kinds.OrderBy(type => type.Name));
    }

    [Theory]
    [InlineData(typeof(WeaponType))]
    [InlineData(typeof(Stance))]
    [InlineData(typeof(Activity))]
    [InlineData(typeof(Wound))]
    [InlineData(typeof(Pressure))]
    [InlineData(typeof(Spirit))]
    [InlineData(typeof(SquadType))]
    [InlineData(typeof(GearType))]
    [InlineData(typeof(DroneKind))]
    [InlineData(typeof(VehicleType))]
    [InlineData(typeof(DronePhase))]
    [InlineData(typeof(Formation))]
    [InlineData(typeof(Drill))]
    [InlineData(typeof(ActionKind))]
    [InlineData(typeof(ContactKind))]
    [InlineData(typeof(MissionKind))]
    [InlineData(typeof(MissionRole))]
    [InlineData(typeof(Deed))]
    [InlineData(typeof(Approach))]
    [InlineData(typeof(WorkKind))]
    [InlineData(typeof(WreckKind))]
    [InlineData(typeof(Explosive))]
    [InlineData(typeof(SiteKind))]
    [InlineData(typeof(StructureKind))]
    [InlineData(typeof(Ending))]
    [InlineData(typeof(News))]
    public void Enums_count_up_from_zero_without_gaps(Type type)
    {
        // The wire form checks received values against the number of names.
        var values = Enum.GetValues(type).Cast<object>().Select(Convert.ToInt32).ToArray();
        Assert.Equal(Enumerable.Range(0, values.Length), values);
        Assert.True(values.Length <= 256);
    }
}
