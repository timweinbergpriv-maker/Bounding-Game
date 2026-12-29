using System.Collections.Concurrent;
using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// How far a simple defender gets against the waves of a defence. Checks nothing, only runs when asked for:
/// <c>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.DefenceLab --logger "console;verbosity=detailed"</c>.
/// </summary>
public class DefenceLab(ITestOutputHelper output)
{
    internal static readonly string[] Maps =
    [
        "village", "gen4-400-hilly-0.1.4-0.1-8.medium-medium-medium-1", "gen4-400-flat-1.2.3-1.1-8.medium-medium-medium-7",
        "gen4-600-hilly-0.3.4-0.2-14.medium-medium-medium-3",
    ];

    [Fact]
    public void How_many_waves_a_simple_defender_beats_off()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        var seeds = int.Parse(Environment.GetEnvironmentVariable("BOUNDING_SEEDS") ?? "4");
        var waves = int.Parse(Environment.GetEnvironmentVariable("BOUNDING_WAVES") ?? "8");
        var level = Enum.Parse<BotLevel>(Environment.GetEnvironmentVariable("BOUNDING_LEVEL") ?? "Normal");
        var isIdle = Environment.GetEnvironmentVariable("BOUNDING_IDLE") is not null;
        var lines = new ConcurrentDictionary<(int, int), string>();
        Parallel.ForEach(Enumerable.Range(0, Maps.Length).SelectMany(map => Enumerable.Range(1, seeds).Select(seed => (map, seed))), game =>
        {
            var simulation = Create(Maps[game.map], (uint)game.seed, new DefenceOptions(waves, level));
            IBot[] bots = isIdle ? [new WaveBot(1, simulation.Map)] : [new Sentry().On(simulation.Map), new WaveBot(1, simulation.Map)];
            var log = new System.Text.StringBuilder();
            int wave = 0, began = 0;
            var phase = WavePhase.Lull;
            while (simulation.TakeSnapshot(0).Operation is { Winner: < 0, Defence: { } now } && simulation.Tick < 5400 * Simulation.TicksPerSecond)
            {
                if (now.Wave != wave || now.Phase != phase)
                {
                    if (now.Phase == WavePhase.Assault)
                    {
                        began = simulation.Tick;
                        log.Append($" W{now.Wave}:{Fit(1)}v{Fit(0)}");
                    }
                    else if (began > 0) log.Append($"={(simulation.Tick - began) / 20}s/{Fit(0)}");
                    (wave, phase) = (now.Wave, now.Phase);
                }
                foreach (var bot in bots)
                    if (bot.IsDue(simulation.Tick))
                        foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
                simulation.Step();
            }
            var end = simulation.TakeSnapshot(0).Operation!;
            lines[game] = $"{Maps[game.map][..Math.Min(14, Maps[game.map].Length)]} {game.seed}: {end.Ending} nach {simulation.Tick / 1200} min in Welle {end.Defence!.Wave}, gefallen {simulation.Soldiers.Count(man => man.Squad.Player == 0 && !man.Condition.IsConscious)} zu {end.Defence.Fallen}.{log}";
            int Fit(int player) => simulation.Soldiers.Count(man => man.Squad.Player == player && man.Condition is { IsConscious: true, Wound: < Wound.Severe });
        });
        foreach (var (_, line) in lines.OrderBy(line => line.Key)) output.WriteLine(line);
    }

    internal static Simulation Create(string map, uint seed, DefenceOptions? options = null)
    {
        var simulation = new Simulation(map == "village" ? VillageMatch.CreateMap() : MapGenerator.Create(MapSettings.FromCode(map)!), seed);
        simulation.BeginDefence(options);
        return simulation;
    }

    /// <summary>A defender of few ideas: squads on a ring around the base, more of them towards the expected attack, and new ones for all the supply there is.</summary>
    internal sealed class Sentry : IBot
    {
        private static readonly SquadType[] Wishes = [SquadType.Rifle, SquadType.MachineGun, SquadType.Rifle, SquadType.AntiTank];
        private readonly Dictionary<int, Vector2> _posts = [];
        private int _wished;

        public int Player => 0;
        public bool IsDue(int tick) => tick % 40 == 3;

        public IEnumerable<Command> Think(Snapshot snapshot)
        {
            if (snapshot.Operation is not { Defence: { } defence } state) yield break;
            var own = state.Structures.Where(structure => structure.Player == 0).ToList();
            var home = own.First(structure => structure.Kind == StructureKind.Base);
            var centre = new Vector2(home.X + home.Width / 2f, home.Z + home.Depth / 2f);
            var engineers = snapshot.Squads.Where(squad => squad.Player == 0 && squad.Type == SquadType.Engineer).Select(squad => squad.Id).ToArray();

            if (!own.Exists(structure => structure.Kind == StructureKind.Armoury))
            {
                for (var turn = 0; turn < 40 && state.Supply >= 120; turn++)
                {
                    var place = centre + Formations.Direction(turn * 0.7f) * (12 + turn % 5 * 4);
                    if (BuildRules.Check(_map!, snapshot, 0, StructureKind.Armoury, place, false) != BuildProblem.None) continue;
                    yield return new BuildCommand(engineers, StructureKind.Armoury, place);
                    break;
                }
            }
            else
            {
                var wish = Wishes[_wished % Wishes.Length];
                var values = Balance.Default.Operation.Squads[wish];
                var from = own.Find(structure => structure.Kind == values.From);
                if (from.Built >= 1 && from.Queue.Count < 1 && state.Supply >= values.Cost && state.Men + Balance.Default.Squads[wish].Size <= state.MenLimit)
                {
                    _wished++;
                    yield return new RecruitCommand(from.Id, wish);
                }
            }

            var towards = Formations.Facing(defence.Axes[0] - centre);
            var number = 0;
            foreach (var squad in snapshot.Squads.Where(squad => squad.Player == 0 && squad.Type.IsFighting() && squad.Type != SquadType.Engineer))
            {
                // The first three towards the attack, the next to the sides and the rear.
                var angle = towards + (number % 2 == 0 ? 1 : -1) * ((number + 1) / 2) * 0.75f;
                var post = centre + Formations.Direction(angle) * 28;
                number++;
                if (_posts.TryGetValue(squad.Id, out var old) && (Vector2.Distance(old, post) < 5 || defence.Phase == WavePhase.Assault)) continue;
                _posts[squad.Id] = post;
                yield return new FortifyCommand([squad.Id], WorkKind.Foxhole, post, post);
            }
        }

        private GameMap? _map;
        public Sentry On(GameMap map) { _map = map; return this; }
    }
}
