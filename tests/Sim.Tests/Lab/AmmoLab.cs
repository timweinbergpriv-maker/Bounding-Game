using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// Where the ammunition goes: what is fired at whom, what is thrown away, what lies with the fallen, and who runs dry when.
/// Checks nothing, only runs when asked for:
/// <c>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.AmmoLab --logger "console;verbosity=detailed"</c>.
/// </summary>
public class AmmoLab(ITestOutputHelper output)
{
    private static readonly int Seeds = int.Parse(Environment.GetEnvironmentVariable("BOUNDING_SEEDS") ?? "8");

    [Fact]
    public void Mission()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        Run("Mission 1, vier Wagen", seed =>
        {
            Ledger? ledger = null;
            var commander = new MissionTests.Commander(seed, 4);
            commander.Play(1100, simulation => (ledger ??= Begin(simulation)).Note());
            return (ledger!, commander.Run.Outcome.ToString());
        });
        Run("Mission 1, sechs Wagen", seed =>
        {
            Ledger? ledger = null;
            var commander = new MissionTests.Commander(seed, 6);
            commander.Play(1100, simulation => (ledger ??= Begin(simulation)).Note());
            return (ledger!, commander.Run.Outcome.ToString());
        });
    }

    [Fact]
    public void Operation()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        Run("Operation, Computer gegen Computer, 30 min", seed =>
        {
            var simulation = new Simulation(MapGenerator.Create(MapSettings.FromCode(DefenceLab.Maps[1 + seed % 3])!), seed);
            simulation.BeginOperation();
            IBot[] bots = [new OperationBot(0, simulation.Map), new OperationBot(1, simulation.Map)];
            var ledger = new Ledger(simulation, 0);
            Play(simulation, bots, 1800, ledger);
            return (ledger, "");
        });
    }

    [Fact]
    public void Defence()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        Run("Verteidigung, einfacher Verteidiger", seed =>
        {
            var simulation = DefenceLab.Create(DefenceLab.Maps[seed % 4], seed, new DefenceOptions(8, BotLevel.Normal));
            IBot[] bots = [new DefenceLab.Sentry().On(simulation.Map), new WaveBot(1, simulation.Map)];
            var ledger = new Ledger(simulation, 0);
            Play(simulation, bots, 2400, ledger);
            return (ledger, "");
        });
    }

    private static Ledger Begin(Simulation simulation)
    {
        // As long as the mission itself has no crates: some behind the village.
        if (Environment.GetEnvironmentVariable("BOUNDING_DUMP") is { } magazines) simulation.World.Ammunition.PutDown(0, new(214, 206), int.Parse(magazines));
        return new Ledger(simulation, 0);
    }

    private static void Play(Simulation simulation, IBot[] bots, float seconds, Ledger ledger)
    {
        while (simulation.Tick < seconds * Simulation.TicksPerSecond && simulation.World.Operation!.Winner < 0)
        {
            foreach (var bot in bots)
                if (bot.IsDue(simulation.Tick))
                    foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
            simulation.Step();
            ledger.Note();
        }
    }

    private void Run(string name, Func<uint, (Ledger Ledger, string Outcome)> play)
    {
        var results = new ConcurrentBag<(Ledger Ledger, string Outcome)>();
        Parallel.For(1, Seeds + 1, seed => results.Add(play((uint)seed)));
        output.WriteLine($"== {name}, {Seeds} Partien {string.Join(' ', results.GroupBy(r => r.Outcome).Select(g => $"{g.Key} {g.Count()}"))}");
        foreach (var line in Ledger.Sum([.. results.Select(r => r.Ledger)])) output.WriteLine(line);
    }

    /// <summary>Watches one side from outside, tick by tick.</summary>
    internal sealed class Ledger(Simulation simulation, int player)
    {
        private readonly Dictionary<int, (int Rounds, int Spare)> _before = [];
        private readonly Dictionary<string, int> _fired = [];
        private readonly Dictionary<string, int> _hits = [];
        private readonly Dictionary<int, int> _dry = [];
        private readonly HashSet<int> _firedAtAll = [];
        private readonly List<(int Men, int Low, int Dry, float Share, float? Gunners)> _minutes = [];
        private readonly Dictionary<int, int> _loose = [];
        private readonly HashSet<int> _running = [];
        private int _thrownAway, _reloads, _seconds, _runs;

        public void Note()
        {
            foreach (var man in simulation.Soldiers)
            {
                if (man.Squad.Player != player || man.Vehicle is not null) continue;
                if (man.Duty is FetchAmmunitionDuty && _running.Add(man.Id)) _runs++;
                if (man.Duty is null) _running.Remove(man.Id);
                var now = (man.Weapon.Rounds, man.Weapon.SpareMagazines);
                var loose = man.Weapon.Loose;
                if (_before.TryGetValue(man.Id, out var old))
                {
                    if (now.Rounds < old.Rounds)
                    {
                        var kind = $"{man.Weapon.Type} {Kind(man)}";
                        _fired[kind] = _fired.GetValueOrDefault(kind) + old.Rounds - now.Rounds;
                        _firedAtAll.Add(man.Id);
                    }
                    else if (now.Rounds > old.Rounds)
                    {
                        _reloads++;
                        _thrownAway += Math.Max(0, old.Rounds - Math.Max(0, loose - _loose.GetValueOrDefault(man.Id)));
                    }
                }
                _before[man.Id] = now;
                _loose[man.Id] = loose;
            }
            if (simulation.Tick % Simulation.TicksPerSecond != 0) return;
            _seconds++;
            var fit = simulation.Soldiers.Where(man => man.Squad.Player == player && man.Vehicle is null && man.Condition is { IsConscious: true, Wound: < Wound.Severe }).ToList();
            foreach (var man in fit.Where(man => man.Weapon.Total == 0)) _dry.TryAdd(man.Id, _seconds);
            if (_seconds % 60 != 0) return;
            _minutes.Add((fit.Count, fit.Count(man => man.Weapon.Total <= 2 * man.Weapon.Values.Magazine), fit.Count(man => man.Weapon.Total == 0),
                fit.Count == 0 ? 0 : fit.Average(man => man.Weapon.Share),
                fit.Where(man => man.Weapon.Type == WeaponType.MachineGun).Select(man => (float?)man.Weapon.Share).Average()));
        }

        private static string Kind(Soldier man) => man.Action switch
        {
            SuppressPlaceAction => "auf Stelle (Befehl/Feuerschutz)",
            FireAction { Kind: ActionKind.SuppressiveFire } fire => man.Knowledge.About(fire.TargetId) is { } contact
                ? contact.Uncertainty > 3 ? "auf Vermutung, ungenau (>3 m)" : "auf Vermutung, genau" : "auf Vermutung, vergessen",
            FireAction => Vector2.Distance(man.Position, man.Knowledge.About(((FireAction)man.Action).TargetId)?.Position ?? man.Position) > 150 ? "gezielt, über 150 m" : "gezielt, unter 150 m",
            { Kind: var kind } => kind.ToString(),
            null => "?",
        };

        public static IEnumerable<string> Sum(List<Ledger> all)
        {
            var culture = CultureInfo.InvariantCulture;
            var total = all.Sum(one => one._fired.Values.Sum());
            var men = all.Sum(one => one._before.Count);
            yield return string.Create(culture, $"  {men} Mann, {total} Schuss, {total / (float)men:0} je Mann, {all.Average(one => one._seconds) / 60:0.0} min");
            foreach (var kind in all.SelectMany(one => one._fired.Keys).Distinct().OrderByDescending(kind => all.Sum(one => one._fired.GetValueOrDefault(kind))))
                yield return string.Create(culture, $"    {all.Sum(one => one._fired.GetValueOrDefault(kind)) * 100f / total,5:0.0} %  {kind}");
            yield return string.Create(culture, $"  Beim Nachladen weggeworfen: {all.Sum(one => one._thrownAway)} Schuss in {all.Sum(one => one._reloads)} Wechseln, {all.Sum(one => one._thrownAway) * 100f / (total + all.Sum(one => one._thrownAway)):0} % des Verbrauchs");
            var own = all.SelectMany(one => one.Own()).ToList();
            var down = own.Where(man => !man.Condition.IsConscious).ToList();
            yield return string.Create(culture, $"  Bei Ausgefallenen liegen {down.Sum(Left)} Schuss ({down.Count} Mann), bei den übrigen {own.Where(man => man.Condition.IsConscious).Sum(Left)}");
            var enemies = all.Sum(one => one.Enemies().Count(man => !man.Condition.IsConscious));
            yield return string.Create(culture, $"  Gegner ausgefallen {enemies}, {total / (float)Math.Max(1, enemies):0} Schuss je Gegner");
            yield return $"  Läufer losgeschickt: {all.Sum(one => one._runs)}";
            yield return $"  Einmal ganz leer: {all.Sum(one => one._dry.Count)} Mann, frühester nach {(all.Exists(one => one._dry.Count > 0) ? all.Where(one => one._dry.Count > 0).Min(one => one._dry.Values.Min()) : 0)} s";
            for (var minute = 0; minute < all.Max(one => one._minutes.Count); minute += 2)
            {
                var there = all.Where(one => one._minutes.Count > minute).Select(one => one._minutes[minute]).ToList();
                var fit = Math.Max(1, there.Sum(one => one.Men));
                yield return string.Create(culture, $"    {minute + 1,2} min: {there.Count} Partien, einsatzfähig {there.Average(one => one.Men):0.0}, höchstens 1 Magazin {there.Sum(one => one.Low) * 100 / fit} %, leer {there.Sum(one => one.Dry) * 100 / fit} %, Vorrat {there.Average(one => one.Share) * 100:0} %, am MG {there.Average(one => one.Gunners) * 100:0} %");
            }
        }

        private static int Left(Soldier man) => man.Weapon.Total;
        private IEnumerable<Soldier> Own() => simulation.Soldiers.Where(man => man.Squad.Player == player && man.Vehicle is null);
        private IEnumerable<Soldier> Enemies() => simulation.Soldiers.Where(man => man.Squad.Player != player);
    }
}
