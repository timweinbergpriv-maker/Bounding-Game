using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the missions of the campaign, well and badly, to see that they can be won, lost and saved.</summary>
public class MissionTests
{
    private static readonly Scenario Oberlauve = Campaign.Missions[0];

    /// <summary>Holds the village, goes back when enough trucks are out, and ends it at the sawmill.</summary>
    internal sealed class Commander(uint seed, int trucks, bool usesHouses = false)
    {
        private const float LongestWait = 240;

        private bool _isLeaving;
        private float _since;

        public LocalSession Session { get; private set; } = ScenarioRun.Start(Oberlauve, seed);
        public ScenarioRun Run => Session.Script!;

        public void Play(float seconds, Action<Simulation>? watch = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open; tick++)
            {
                if (tick % Simulation.TicksPerSecond == 0) Act();
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
                watch?.Invoke(Session.Simulation);
            }
        }

        private void Act()
        {
            var clock = Run.Stage.Clock;
            if (trucks == 0) return;
            if (clock == 1)
            {
                Send("Alfa", usesHouses ? new(286, 188) : new(286, 172), Freedom.Normal);
                Send("Bravo", usesHouses ? new(310, 217) : new(292, 226), Freedom.Normal);
                Send("Charlie", usesHouses ? new(290, 214) : new(275, 206), Freedom.Normal);
                Send("Delta", new(232, 208), Freedom.Tight);
            }
            if (clock == 300 && !usesHouses) Send("Alfa", new(232, 160), Freedom.Normal);
            var isTime = Run.Stage.Note("Wagen") >= trucks || Run.Stage.Note("Straße zu") != 0;
            if (!isTime) return;
            _since = _isLeaving ? _since : clock;
            var walkers = Run.Stage.Squads.SelectMany(squad => squad.Fit).Where(man => man.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }).ToList();
            var areThere = walkers.All(man => Vector2.Distance(man.Position, OberlauveGround.Sawmill) < 38);
            if (Run.CanLeave && clock > _since + 20 && (areThere || clock > _since + LongestWait)) Run.GoOn();
            if ((int)(clock - _since) % 60 != 0) return;
            foreach (var name in new[] { "Delta", "Alfa", "Bravo", "Charlie" }) Send(name, OberlauveGround.Sawmill, Freedom.Tight, Approach.Fast);
            _isLeaving = true;
        }

        private void Send(string name, Vector2 place, Freedom freedom, Approach approach = Approach.Careful) =>
            Session.Send(new MoveCommand([Run.Stage[name].Id], new Order(place, Approach: approach, Freedom: freedom)));

        public void SaveAndLoad()
        {
            using var file = new MemoryStream();
            Session.Save(file, "Test", new DateTime(2026, 12, 28));
            file.Position = 0;
            Session = LocalSession.Load(file).Session;
        }
    }

    /// <summary>Plays the mission with many seeds and returns how each ended.</summary>
    private static List<Commander> PlayMany(int trucks, int runs, bool usesHouses = false)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = new Commander((uint)seed, trucks, usesHouses);
            commander.Play(1100);
            played.Add(commander);
        });
        var men = played.Select(commander => commander.Run.Stage.Squads.SelectMany(squad => squad.Members).ToList()).ToList();
        Console.WriteLine($"Oberlauve, {trucks} Wagen{(usesHouses ? ", in Häusern" : "")}: {played.Count(IsWon)} von {runs} gewonnen, im Mittel "
            + $"{men.Average(own => own.Count(man => !man.Condition.IsAlive)):0.0} gefallen, {men.Average(own => own.Count(man => man.Condition.IsEvacuated)):0.0} ausgefahren");
        return [.. played];
    }

    private static bool IsWon(Commander commander) => commander.Run.Outcome == Outcome.Won;

    [Fact]
    public void Whoever_leaves_in_time_mostly_brings_the_platoon_home()
    {
        var played = PlayMany(trucks: 4, runs: 16);
        Assert.InRange(played.Count(IsWon), 11, 16);
        foreach (var run in played.Where(IsWon).Select(commander => commander.Run))
        {
            Assert.NotEqual(Success.Failed, run.Ending!.Success);
            Assert.True(run.Ending.Platoon!.Strength >= Platoon.Least);
            Assert.NotEmpty(run.Ending.Scene);
        }
    }

    [Fact]
    public void Whoever_stays_for_all_trucks_risks_much_more()
    {
        // Well below what leaving in time brings, and paid for with far more men.
        var played = PlayMany(trucks: 6, runs: 16);
        Assert.InRange(played.Count(IsWon), 1, 11);
        Assert.InRange(played.Average(commander => commander.Run.Stage.Squads.SelectMany(squad => squad.Members).Count(man => !man.Condition.IsAlive)), 7, 16);
    }

    [Fact]
    public void The_houses_are_worth_holding() => Assert.InRange(PlayMany(trucks: 4, runs: 16, usesHouses: true).Count(IsWon), 11, 16);

    [Fact]
    public void Nobody_wins_without_giving_an_order() => Assert.DoesNotContain(PlayMany(trucks: 0, runs: 6), IsWon);

    [Fact]
    public void A_mission_goes_on_the_same_after_loading()
    {
        Commander whole = new(5, 4), halved = new(5, 4);
        whole.Play(420);
        halved.Play(300);
        halved.SaveAndLoad();
        halved.Play(120);
        Assert.Equal(whole.Session.Current.Soldiers.Select(man => (man.Id, man.Position)), halved.Session.Current.Soldiers.Select(man => (man.Id, man.Position)));
        Assert.Equal(whole.Run.Lines, halved.Run.Lines);
        Assert.Equal(whole.Run.Platoon!.Members, halved.Run.Platoon!.Members);
        Assert.Contains(whole.Run.Lines, line => line.Id == "truck_1");
    }

    [Fact]
    public void Trucks_take_only_the_bandaged_along()
    {
        var run = ScenarioRun.Start(Oberlauve, 1);
        var men = run.Script!.Stage["Alfa"].Members;
        run.Script.Stage.Wound(men[0], Wound.Severe);
        run.Script.Stage.Wound(men[1], Wound.Critical);
        men[0].Condition.StopBleeding();
        // Medics would treat the first one on the spot, and then he stays to fight.
        foreach (var medic in run.Script.Stage["Delta"].Members) run.Script.Stage.Wound(medic, Wound.Dead);
        for (var tick = 0; tick < 241 * Simulation.TicksPerSecond && !men[0].Condition.IsEvacuated; tick++)
        {
            run.Advance(Simulation.TickSeconds);
            run.Script.Update(new PlayerView(), Simulation.TickSeconds);
        }
        Assert.True(men[0].Condition.IsEvacuated);
        // The picture of the last step still shows him being loaded.
        run.Advance(Simulation.TickSeconds);
        Assert.NotEqual(men[0], run.Script.Stage["Alfa"].Leader);
        Assert.DoesNotContain(run.Current.Soldiers, soldier => soldier.Id == men[0].Id);
        var after = run.Script.Platoon!.After(men, _ => false, "hier").Squads[0].Members[0];
        Assert.Equal((Fate.Serving, 2), (after.Fate, after.Away));
    }

    [Fact]
    public void The_campaign_goes_on_from_the_mission_played_last()
    {
        var campaign = Campaign.Begin();
        Assert.Equal(0, campaign.Next);
        var before = campaign.Stations[0];
        var after = before with { Supplies = new Supplies(2, 2) };
        campaign = campaign.After(0, before, after);
        Assert.Equal(1, campaign.Next);
        var read = Campaign.FromJson(campaign.ToJson())!;
        Assert.Equal(campaign.Stations[1].Supplies, read.Stations[1].Supplies);
        Assert.Equal(campaign.Stations[1].Members, read.Stations[1].Members);
        Assert.Equal(1, read.After(0, before, before).Next);
        Assert.Null(Campaign.FromJson("{}"));
        Assert.Null(Campaign.FromJson("kaputt"));
    }

    [Fact]
    public void The_crates_behind_the_village_are_used_and_last_until_the_fourth_truck()
    {
        // Whether a squad finds a quiet moment to send a man depends on how the fight goes: in about
        // four of ten missions one does. So many are played, and none may leave the crates empty.
        // Eight were too few: after a change to how men stand behind walls none of them sent a man,
        // although over forty-eight missions the crates were used as often as before.
        var seeds = Enumerable.Range(1, 16).Select(seed => (uint)seed).ToArray();
        var left = new int[seeds.Length];
        var full = 0;
        Parallel.For(0, seeds.Length, i =>
        {
            var commander = new Commander(seeds[i], trucks: 6);
            full = commander.Run.Stage.AmmunitionAt(OberlauveMission.Crates);
            commander.Play(640);
            left[i] = commander.Run.Stage.AmmunitionAt(OberlauveMission.Crates);
            Assert.Contains(commander.Run.Lines, line => line.Id == "ammunition");
        });
        Assert.True(full > 0);
        Assert.All(left, rest => Assert.InRange(rest, 1, full));
        Assert.True(left.Any(rest => rest < full), $"Von den Kisten ist übrig: {string.Join(", ", left)} von {full}");
    }

    [Fact]
    public void Every_house_can_be_entered()
    {
        var map = OberlauveGround.Create();
        var road = map.CellOf(OberlauveGround.Village);
        Assert.Equal(18, map.Buildings.Count);
        Assert.All(map.Buildings, house =>
        {
            Assert.True(house.IsEnterable, house.ToString());
            var inside = Enumerable.Range(house.X, house.Width).SelectMany(x => Enumerable.Range(house.Z, house.Depth).Select(z => new Vector2(x + 0.5f, z + 0.5f)))
                .Where(place => map[(int)place.X, (int)place.Y] == Terrain.Floor).ToList();
            Assert.NotEmpty(inside);
            Assert.All(inside, place => Assert.True(map.AreConnected(road, map.CellOf(place)), $"{house.X}, {house.Z}: {place}"));
        });
    }

    [Fact]
    public void A_squad_sent_into_a_house_mans_its_windows()
    {
        var session = ScenarioRun.Start(Oberlauve, 3);
        var squad = session.Script!.Stage["Bravo"];
        var house = session.Map.Buildings.Single(house => (house.X, house.Z) == (306, 209));
        var middle = new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f + 2);
        session.Send(new MoveCommand([squad.Id], new Order(middle, Facing: 0)));
        for (var tick = 0; tick < 80 * Simulation.TicksPerSecond; tick++) session.Advance(Simulation.TickSeconds);
        var inside = squad.Fit.Count(man => man.Position.X > house.X && man.Position.X < house.X + house.Width && man.Position.Y > house.Z && man.Position.Y < house.Z + house.Depth);
        Assert.InRange(inside, 6, 8);
    }

    [Fact]
    public void Every_way_through_the_village_is_open()
    {
        var map = OberlauveGround.Create();
        Vector2[] places = [.. OberlauveGround.Road.Skip(1).SkipLast(1), .. OberlauveGround.Track, OberlauveGround.Sawmill, OberlauveGround.TrackEnd];
        Assert.All(places, place => Assert.True(map.AreConnected(map.CellOf(places[0]), map.CellOf(place)), place.ToString()));
    }
}
