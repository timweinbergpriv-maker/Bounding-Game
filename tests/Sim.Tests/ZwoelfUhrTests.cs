using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the ninth mission in each of the ways the player can choose.</summary>
public class ZwoelfUhrTests
{
    private static readonly Scenario Last = Campaign.Missions[8];

    internal enum Plan
    {
        Idle,
        Attack,
        StraightAhead,
        Pretend,
        PretendWithoutGoing,
        Refuse,
    }

    internal sealed class Commander(uint seed, Platoon platoon, Plan plan)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(Last, seed, platoon: platoon);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;

        private int _step;

        public void Play(float seconds, Func<bool>? until = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open && until?.Invoke() != true; tick++)
            {
                if (tick % Simulation.TicksPerSecond == 0 && Stage.Clock > 5 && Stage.Note("Zwölf Uhr") == 0) Act((int)Stage.Clock);
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        public bool Press(string start)
        {
            if (Run.Actions.FirstOrDefault(action => action.Text.StartsWith(start)) is not { } action) return false;
            Run.Do(action);
            return true;
        }

        private void Act(int clock)
        {
            if (plan is Plan.Attack or Plan.StraightAhead) Attack(clock);
            if (plan is Plan.Pretend or Plan.PretendWithoutGoing && Stage.IsFirst("Test meldet")) Press("Angriff nur");
            if (plan == Plan.Pretend && Stage.Note("Entscheidung") == 2) Pretend(clock);
            if (plan == Plan.Pretend && Stage.Note("Entscheidung") == 3 && Stage.IsFirst("Test zurück")) GoBack();
            if (plan is Plan.Refuse or Plan.Pretend && Stage.HasSaid("trench_shelled") && Stage.IsFirst("Test Häuser"))
                foreach (var (name, place) in new (string, Vector2)[] { ("Alfa", new(86, 192)), ("Bravo", new(89, 230)), ("Charlie", new(89, 222)), ("Echo", new(76, 246)), ("Foxtrot", new(86, 186)), ("Golf", new(52, 211)) }) Send(name, place, Approach.Fast);
            if (plan is Plan.Refuse or Plan.Pretend && Stage.HasSaid("trench_back") && Stage.IsFirst("Test wieder vorn"))
            {
                GoBack();
                Send("Charlie", new(111, 214), Approach.Fast);
                Send("Golf", new(111, 222), Approach.Fast);
            }
            if (plan == Plan.Refuse && Stage.IsFirst("Test meldet")) Press("Melden");
        }

        /// <summary>Two squads to the wall shortly before the brigade looks, and back afterwards.</summary>
        private void Pretend(int clock)
        {
            var untilLook = Stage.Note("Entschieden seit") + 180 + Stage.Note("Nachgesehen") * 240 - clock;
            string[] names = Stage.Note("Nachgesehen") % 2 == 0 ? ["Alfa", "Bravo"] : ["Echo", "Foxtrot"];
            if (untilLook == 115) for (var i = 0; i < 2; i++) Send(names[i], new(191, 200 + i * 26));
            if (untilLook == 238) GoBack();
        }

        private void GoBack()
        {
            foreach (var (name, z) in new[] { ("Alfa", 200), ("Bravo", 230), ("Echo", 246), ("Foxtrot", 184) }) Send(name, new(111, z), Approach.Fast);
        }

        private void Attack(int clock)
        {
            string[] assault = ["Alfa", "Bravo", "Echo", "Foxtrot"];
            var isWood = plan == Plan.Attack;
            var start = isWood ? new Vector2(258, 124) : new Vector2(191, 210);
            switch (_step)
            {
                case 0:
                    Vector2[] way = isWood ? [new(150, 100), new(226, 104), start] : [start];
                    for (var i = 0; i < assault.Length; i++)
                        for (var leg = 0; leg < way.Length; leg++)
                        {
                            var move = new MoveCommand([Stage[assault[i]].Id], new Order(way[leg] + new Vector2(isWood ? i % 2 * 10 - 10 : 0, isWood ? i / 2 * 10 - 5 : i * 13 - 20), 0, Approach: Approach.Careful, FireRule: null));
                            Session.Send(leg == 0 ? move : new QueueCommand([Stage[assault[i]].Id], move));
                        }
                    Send("Charlie", isWood ? new(192, 206) : new(192, 190));
                    Send("Delta", start + new Vector2(isWood ? -26 : -8, -12));
                    _step++;
                    break;
                case 1 when clock > 60 && (assault.Count(name => Vector2.Distance(Stage[name].Centre, start) < 26) >= 3 || clock > 420):
                    Press("Artillerie");
                    _step = 2;
                    Stage.Note("Test Sturm", clock + 56);
                    break;
                case 2 when clock >= Stage.Note("Test Sturm"):
                    Session.Send(new ActCommand([Stage["Charlie"].Id], Deed.Suppress, new(292, 214)));
                    foreach (var (name, z) in assault.Zip(isWood ? new[] { 200, 208, 200, 214 } : [202, 214, 226, 214])) Session.Send(new ActCommand([Stage[name].Id], Deed.Storm, new(293, z)));
                    _step = 3;
                    break;
                case 3 when Stage.Note("Höhe genommen seit") != 0:
                    Vector2[] hold = [new(312, 204), new(312, 216), new(310, 228), new(306, 196)];
                    for (var i = 0; i < 4; i++) Send(assault[i], hold[i]);
                    Send("Charlie", new(308, 212));
                    Send("Golf", new(302, 220));
                    Send("Delta", new(294, 212));
                    _step = 4;
                    break;
                case 3 when clock > Stage.Note("Test Sturm") + 130:
                    Press("Artillerie");
                    _step = 2;
                    Stage.Note("Test Sturm", clock + 62);
                    break;
            }
        }

        private void Send(string name, Vector2 place, Approach approach = Approach.Careful)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, 0, Approach: approach, FireRule: null)));
        }
    }

    internal static Platoon With(bool isGood) => Platoon.Create().Join(1, Cast.Harms, 5) with
    {
        VillageTaken = isGood ? 3 : 0, KeptTruce = isGood, SilencedDrones = isGood, ScoutsHome = isGood ? 4 : 0,
    };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(1500);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} {each.Run.Ending?.Platoon?.LastDay} nach {each.Stage.Clock:0} s, genommen {each.Stage.Note("Höhe genommen seit")}, einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, "
                + $"Gegner {each.Stage.Enemies.Sum(squad => squad.Fit.Count())} von {each.Stage.Enemies.Sum(squad => squad.Members.Count)}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    private static int Successes(List<Commander> played) => played.Count(commander => commander.Run.Ending?.Success == Success.Full);

    [Fact]
    public void Through_the_wood_and_with_the_guns_the_hill_is_mostly_taken_and_held()
    {
        var played = PlayMany(6, seed => new Commander(seed, With(isGood: true), Plan.Attack));
        Assert.True(Successes(played) >= 4);
        Assert.True(played.Count(commander => commander.Run.Ending!.Platoon!.LastDay == LastDay.HillTaken) >= 4);
    }

    [Fact]
    public void After_a_bad_year_the_attack_is_harder_but_can_be_done() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(isGood: false), Plan.Attack))) >= 2);

    [Fact]
    public void Straight_over_the_field_it_costs_the_platoon() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(isGood: true), Plan.StraightAhead))) <= 2);

    [Fact]
    public void Whoever_only_pretends_is_mostly_still_able_at_noon()
    {
        var played = PlayMany(6, seed => new Commander(seed, With(isGood: false), Plan.Pretend));
        Assert.True(Successes(played) >= 4);
        Assert.Contains(played, commander => commander.Stage.HasSaid("seen_1"));
        Assert.All(played, commander => Assert.Equal(LastDay.Unchanged, commander.Run.Ending!.Platoon!.LastDay));
    }

    [Fact]
    public void The_brigade_notices_when_nobody_is_at_the_wall()
    {
        var commander = new Commander(1, With(isGood: false), Plan.PretendWithoutGoing);
        commander.Play(200);
        Assert.Contains(commander.Run.Lines, line => line.Id == "caught");
        Assert.Equal("stay", commander.Run.Step.Id);
    }

    [Fact]
    public void Whoever_says_no_can_hold_the_trench() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(isGood: false), Plan.Refuse))) >= 5);

    [Fact]
    public void Without_any_order_the_shells_find_everybody_in_the_trench()
    {
        var played = PlayMany(6, seed => new Commander(seed, With(isGood: false), Plan.Idle));
        Assert.True(Successes(played) <= 3);
        Assert.All(played, commander => Assert.Contains(commander.Run.Lines, line => line.Id == "silent"));
    }

    [Fact]
    public void Pohl_keeps_still_if_the_truce_in_July_was_kept()
    {
        var commander = new Commander(1, With(isGood: true), Plan.Refuse);
        commander.Play(100);
        Assert.Equal("still", commander.Run.Step.Id);
        Assert.True(commander.Press("Bis zwölf"));
        commander.Play(60);
        var ending = commander.Run.Ending!;
        Assert.Equal((Success.Full, LastDay.Unchanged), (ending.Success, ending.Platoon!.LastDay));
        Assert.All(commander.Stage.Squads.SelectMany(squad => squad.Members), man => Assert.True(man.Condition.IsAlive));
    }

    [Fact]
    public void Going_forward_ends_the_quiet()
    {
        var commander = new Commander(1, With(isGood: true), Plan.Refuse);
        commander.Play(100);
        foreach (var man in commander.Stage["Alfa"].Members) commander.Stage.Place(man, new(170, 200 + man.Id % 8 * 2));
        commander.Play(5);
        Assert.Contains(commander.Run.Lines, line => line.Id == "pohl_broken");
        Assert.Equal("stay", commander.Run.Step.Id);
        Assert.False(commander.Press("Bis zwölf"));
    }

    [Fact]
    public void The_valley_knows_where_everybody_was_lost()
    {
        var platoon = Platoon.Create();
        string[] places = ["Oberlauve, 14. März", "Kaltenried, 15. März", "Brückmühl, 3. April", "Höhe 214, 11. Mai", "Höhe 214, 17. Juli", "Kaltenried, 19. September", "Ziegelei bei Kaltenried, 21. November", "Lauveufer, 14. Januar", "Höhe 231, 9. März"];
        var next = 0;
        platoon = platoon with { Squads = [.. platoon.Squads.Select(squad => squad with { Members = [.. squad.Members.Select(member => next < places.Length ? member with { Fate = Fate.Fallen, LastPlace = places[next++] } : member)] })] };
        var losses = Valley.LossesOf(platoon);
        Assert.Equal(places.Length, losses.Sum(place => place.Lost.Count));
        Assert.Equal(2, losses.Single(place => place.Name == "Kaltenried").Lost.Count);
        Assert.Single(losses.Single(place => place.Name == "Ziegelei bei Kaltenried").Lost);
    }

    [Fact]
    public void Afterwards_only_those_are_told_of_who_came_back()
    {
        var platoon = Platoon.Create() with { LastDay = LastDay.Unchanged };
        Assert.Contains(Valley.Afterwards(platoon), line => line.StartsWith("Birgit Kolb"));
        platoon = platoon with { Squads = [.. platoon.Squads.Select(squad => squad with { Members = [.. squad.Members.Select(member => member.Name == Cast.Kolb ? member with { Fate = Fate.Fallen } : member)] })] };
        Assert.DoesNotContain(Valley.Afterwards(platoon), line => line.StartsWith("Birgit Kolb"));
    }

    [Fact]
    public void The_briefing_tells_who_is_there_because_of_the_months_before()
    {
        Assert.Contains("Sievers", string.Join(" ", Last.Mission!.BriefingFor(With(isGood: true))));
        Assert.Contains("Drohnenteam", string.Join(" ", Last.Mission!.BriefingFor(With(isGood: false))));
    }
}
