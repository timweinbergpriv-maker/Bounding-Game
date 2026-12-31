using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the eighth mission: over the frozen river to the drone team and back.</summary>
public class LauveuferTests
{
    private static readonly Scenario January = Campaign.Missions[7];

    /// <summary>Looks for the team with the drone, crosses in the nearer wood with three squads, fetches the scouts and goes back.</summary>
    internal sealed class Commander(uint seed, Platoon platoon, bool commands = true, bool fetches = true, float? straight = null)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(January, seed, platoon: platoon);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;

        private readonly Dictionary<string, List<Vector2>> _ways = [];
        private readonly Dictionary<string, (Vector2 Goal, float Clock)> _sent = [];
        private int _looked;
        private bool _isGoingBack;

        public void Play(float seconds, Func<bool>? until = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open && until?.Invoke() != true; tick++)
            {
                if (tick % (4 * Simulation.TicksPerSecond) == 0 && commands) Act();
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        private void Act()
        {
            var clock = Stage.Clock;
            if (Stage.Note("Gefunden seit") == 0)
            {
                if (clock > 4 + _looked * 110)
                    Session.Send(new ActCommand([Stage["Hotel"].Id], Deed.Scout, LauveuferGround.Hideouts[_looked++ % LauveuferGround.Hideouts.Length]));
                return;
            }
            var yard = LauveuferGround.Hideouts[Stage.Note("Versteck")];
            var crossing = straight ?? LauveuferGround.Crossings.MinBy(z => MathF.Abs(z - yard.Y));
            if (_ways.Count == 0)
            {
                foreach (var name in new[] { "Alfa", "Echo", "Golf" }) _ways[name] = [new(172, crossing), new(250, crossing), new(yard.X - 10, yard.Y + MathF.Sign(crossing - yard.Y) * 34), yard];
                foreach (var name in new[] { "Bravo", "Charlie", "Foxtrot", "Delta" }) _ways[name] = [new(168, crossing + (name == "Foxtrot" ? 8 : name == "Charlie" ? 0 : -8))];
            }
            else if (!_isGoingBack && (Stage.Note("Ausgeschaltet seit") != 0 || clock > 850))
            {
                _isGoingBack = true;
                foreach (var name in new[] { "Alfa", "Echo", "Golf" }) _ways[name] = [new(246, crossing), new(160, crossing)];
                if (fetches && clock < 760) _ways["Alfa"] = [LauveuferGround.Thicket, new(246, LauveuferGround.Crossings[0]), new(160, LauveuferGround.Crossings[0])];
            }
            if (_isGoingBack && Run.Actions.FirstOrDefault() is { } end && Run.DoubtAbout(end) is null)
            {
                Run.Do(end);
                return;
            }
            foreach (var (name, way) in _ways)
            {
                if (way.Count == 0 || !Stage.Has(name) || !Stage[name].Fit.Any()) continue;
                if (Vector2.Distance(Stage[name].Centre, way[0]) < 13)
                {
                    way.RemoveAt(0);
                    if (way.Count == 0) continue;
                }
                if (_sent.TryGetValue(name, out var last) && last.Goal == way[0] && clock < last.Clock + 45) continue;
                _sent[name] = (way[0], clock);
                Session.Send(new MoveCommand([Stage[name].Id], new Order(way[0], 0, Formation.Column, Approach.Careful, FireRule: null)));
            }
        }
    }

    internal static Platoon With(bool outpost) => Platoon.Create().Join(1, Cast.Harms, 5) with { VillageTaken = outpost ? 3 : 0, HoldsOutpost = outpost };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(1300);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, Hof {each.Stage.Note("Versteck")}, Spähtrupp {each.Stage.Note("Spähtrupp zurück")}, einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, "
                + $"{string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    private static int Successes(List<Commander> played) => played.Count(commander => commander.Run.Ending?.Success == Success.Full);

    [Fact]
    public void With_sensible_orders_the_team_is_mostly_silenced() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(outpost: true)))) >= 4);

    [Fact]
    public void Without_the_outpost_it_is_harder_but_can_be_done() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(outpost: false)))) >= 2);

    [Fact]
    public void Over_the_open_ice_in_the_middle_it_mostly_goes_wrong()
    {
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(outpost: true), straight: 215))) <= 2);
    }

    [Fact]
    public void Without_orders_the_team_goes_on_flying()
    {
        var idle = new Commander(1, With(outpost: true), commands: false);
        idle.Play(1300);
        Assert.Equal(Success.Partial, idle.Run.Ending!.Success);
        Assert.False(idle.Run.Ending.Platoon!.SilencedDrones);
        Assert.Contains(idle.Run.Lines, line => line.Id == "ended");
    }

    [Fact]
    public void Whoever_is_still_over_there_in_the_morning_is_missing()
    {
        var late = new Commander(1, With(outpost: true), commands: false);
        late.Play(20);
        foreach (var man in late.Stage["Alfa"].Members) late.Stage.Place(man, LauveuferGround.Thicket + new Vector2(man.Id % 4, 30));
        late.Play(1300);
        var alfa = late.Stage["Alfa"].Members.Where(man => man.Condition.IsConscious).Select(man => man.Name).ToHashSet();
        Assert.NotEmpty(alfa);
        Assert.All(late.Run.Ending!.Platoon!.Members.Where(member => alfa.Contains(member.Name)), member => Assert.Equal(Fate.Missing, member.Fate));
    }

    [Fact]
    public void The_scouts_follow_whoever_comes_for_them()
    {
        var commander = new Commander(1, With(outpost: true), commands: false);
        commander.Play(20);
        foreach (var man in commander.Stage["Alfa"].Members) commander.Stage.Place(man, LauveuferGround.Thicket + new Vector2(-6, man.Id % 5 * 2));
        commander.Play(3);
        commander.Session.Send(new MoveCommand([commander.Stage["Alfa"].Id], new Order(new(170, 122), 0, Formation.Column, Approach.Fast, FireRule: null)));
        commander.Play(400, () => commander.Stage.Note("Spähtrupp zurück") > 0);
        Assert.True(commander.Stage.Note("Spähtrupp zurück") > 0);
    }

    [Fact]
    public void Harms_flies_the_drone_and_is_only_there_once()
    {
        var commander = new Commander(1, With(outpost: true), commands: false);
        Assert.Contains(commander.Stage["Hotel"].Members, man => man.Name == Cast.Harms);
        Assert.Single(commander.Stage.Squads.SelectMany(squad => squad.Members), man => man.Name == Cast.Harms);
    }

    [Fact]
    public void Whoever_held_the_outpost_knows_one_farm_less()
    {
        for (uint seed = 1; seed < 20; seed++) Assert.NotEqual(2, new Commander(seed, With(outpost: true), commands: false).Stage.Note("Versteck"));
        Assert.Contains("In der Gärtnerei ist niemand", string.Join(" ", January.Mission!.BriefingFor(With(outpost: true))));
        Assert.Contains("auf jedem der drei Höfe", string.Join(" ", January.Mission!.BriefingFor(With(outpost: false))));
    }
}
