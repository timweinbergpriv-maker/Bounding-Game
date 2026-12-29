using System.Numerics;
using System.Text.RegularExpressions;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays every lesson the way its texts ask for it, so that no lesson can get stuck unnoticed.</summary>
public partial class TutorialTests
{
    private const float FrameSeconds = Simulation.TickSeconds;

    public static TheoryData<string> Lessons => [.. Tutorial.Lessons.Select(lesson => lesson.Id)];

    /// <summary>A player who does what he is told, one step at a time.</summary>
    private sealed class Pupil(Scenario lesson, uint seed)
    {
        private string? _step;
        private int _turn;

        public LocalSession Session { get; private set; } = ScenarioRun.Start(lesson, seed);
        public PlayerView View { get; private set; } = new();
        public ScenarioRun Run => Session.Script!;
        private Stage Stage => Run.Stage;

        public void Play(float seconds, Action? afterEachFrame = null)
        {
            for (var time = 0f; time < seconds && Run.Outcome == Outcome.Open; time += FrameSeconds)
            {
                if (_step != Run.Step.Id) (_step, _turn) = (Run.Step.Id, 0);
                // A person needs a moment, and does one thing after the other.
                if (_turn++ % 20 == 19) Act(_turn / 20);
                if (!View.IsHeld) Session.Advance(FrameSeconds);
                Run.Update(View, FrameSeconds);
                afterEachFrame?.Invoke();
            }
        }

        public void SaveAndLoad()
        {
            using var file = new MemoryStream();
            Session.Save(file, "Test", new DateTime(2026, 12, 28));
            file.Position = 0;
            Session = LocalSession.Load(file).Session;
        }

        private void Act(int turn)
        {
            if (Run.WaitsForPlayer && turn >= 3)
            {
                Run.GoOn();
                return;
            }
            var mark = Run.Marks.Select(m => (Vector2?)m.Place).FirstOrDefault();
            switch (_step)
            {
                case "pan": View = View with { Focus = View.Focus + new Vector2(20, 0), IsDragging = turn > 2 }; break;
                case "turn": View = View with { Yaw = View.Yaw + MathF.PI / 2 }; break;
                case "zoom": View = View with { Distance = turn % 2 == 0 ? 20 : 100 }; break;
                case "farm": View = View with { Focus = mark!.Value, Distance = 50 }; break;
                case "chart": View = View with { IsMap = !View.IsMap }; break;
                case "select": Select(Tutorial.Alfa); break;
                case "select_key": Select(Tutorial.Bravo); break;
                case "select_all": Select(Tutorial.Alfa, Tutorial.Bravo, Tutorial.Charlie); break;
                case "group": View = View with { Groups = new() { [4] = View.Selected } }; break;
                case "move" when turn == 1: Send(Tutorial.Alfa, new Order(mark!.Value)); break;
                case "target": Point(Tutorial.Bravo, mark!.Value); break;
                case "facing": Send(Tutorial.Alfa, new Order(new(60, 60), 1)); break;
                case "formation":
                    Session.Send(new ConductCommand([Stage[Tutorial.Alfa].Id], Formation: Formation.Line));
                    Send(Tutorial.Alfa, new Order(new(60, 60), Formation: null));
                    break;
                case "fast": Send(Tutorial.Bravo, new Order(mark!.Value, Approach: Approach.Fast)); break;
                case "stop": Session.Send(new StopCommand([Stage[Tutorial.Bravo].Id])); break;
                case "open":
                    Select(Tutorial.Alfa);
                    View = View with { IsCardOpen = true };
                    break;
                case "approach":
                    View = View with { IsCardOpen = false };
                    Send(Tutorial.Alfa, new Order(mark!.Value, Approach: Approach.Stealthy));
                    break;
                case "fire":
                    Session.Send(new ConductCommand([Stage[Tutorial.Bravo].Id], FireRule: FireRule.Hold));
                    Send(Tutorial.Bravo, new Order(new(50, 90), FireRule: null));
                    break;
                case "keep": Session.Send(new ConductCommand([Stage[Tutorial.Bravo].Id], FireRule: FireRule.Free)); break;
                case "deeds" when turn == 1: Send(Tutorial.Alfa, new Order(PracticeGround.Wall, Approach: Approach.Fast)); break;
                case "deeds" when Run.Goals[0] == GoalState.Met: Do(Tutorial.Alfa, Deed.Smoke, mark!.Value); break;
                case "hold": View = View with { IsHeld = true }; break;
                case "orders":
                    Send(Tutorial.Alfa, new Order(PracticeGround.Wood));
                    Send(Tutorial.Bravo, new Order(PracticeGround.Hedge));
                    Send(Tutorial.Charlie, new Order(PracticeGround.Wall));
                    break;
                case "reach":
                    Select(Tutorial.Charlie);
                    View = View with { ShowsReach = true };
                    break;
                case "plans": View = View with { ShowsPlans = true }; break;
                case "go_on": View = View with { IsHeld = false }; break;
                case "save": View = View with { Saves = View.Saves + 1 }; break;
                case "find" when turn == 1: Send(Tutorial.Charlie, new Order(mark!.Value)); break;
                case "suppress": Do(Tutorial.Charlie, Deed.Suppress, mark!.Value); break;
                case "smoke" when mark is not null: Do(Tutorial.Alfa, Deed.Smoke, mark.Value); break;
                case "storm" when turn % 15 == 1:
                    Do(Tutorial.Charlie, Deed.Suppress, mark!.Value);
                    if (turn == 1) Do(Tutorial.Alfa, Deed.Storm, mark.Value);
                    if (turn == 61) Do(Tutorial.Bravo, Deed.Storm, mark.Value);
                    break;
                case "wounded" when turn == 1: Send(Tutorial.Bravo, new Order(mark!.Value)); break;
                case "retreat": Do(Tutorial.Alfa, Deed.BreakAway, Vector2.Zero); break;
                case "mission_line" when turn == 1:
                    Session.Send(new SetMissionCommand([], 1, MissionKind.HoldLine, [new(60, 54), new(60, 90)]));
                    break;
                case "mission_card": Session.Send(new RemoveMissionCommand(1)); break;
                case "mission_attack" when turn == 1:
                    Session.Send(new SetMissionCommand([], 2, MissionKind.Attack, [mark!.Value]));
                    break;
                case "op_build" when turn == 1:
                    var home = Stage.Base;
                    var free = (from x in Enumerable.Range(-30, 61) from z in Enumerable.Range(-30, 61)
                                let place = home + new Vector2(x, z)
                                where BuildRules.Check(Session.Map, Session.Current, 0, StructureKind.Barracks, place, isTurned: false) == BuildProblem.None
                                orderby Vector2.Distance(place, home)
                                select place).First();
                    Session.Send(new BuildCommand([Stage[Tutorial.Bravo].Id], StructureKind.Barracks, free));
                    break;
                case "op_take" when turn == 1: Send(Tutorial.Alfa, new Order(mark!.Value)); break;
                case "op_recruit" when turn % 5 == 0:
                    if (Session.Current.Operation!.Structures.FirstOrDefault(house => house is { Kind: StructureKind.Barracks, Built: >= 1, Queue.Count: 0 }) is { Built: >= 1 } barracks)
                        Session.Send(new RecruitCommand(barracks.Id, SquadType.Rifle));
                    break;
                case "op_road" when turn % 30 == 10:
                    foreach (var squad in Stage.Squads.Where(squad => squad.Type == SquadType.Rifle))
                        Session.Send(new MoveCommand([squad.Id], new Order(mark!.Value)));
                    break;
                case "house" when turn == 1: Send(Tutorial.Alfa, new Order(mark!.Value)); break;
                case "grenade": Do(Tutorial.Alfa, Deed.Grenade, mark!.Value); break;
                case "clear" when turn == 1: Do(Tutorial.Alfa, Deed.Storm, mark!.Value); break;
                // Now and then the first squad does not get through. Then the second one goes.
                case "clear" when turn == 121: Do(Tutorial.Bravo, Deed.Storm, mark!.Value); break;
                case "dig" when turn == 1:
                    Session.Send(new FortifyCommand([Stage[Tutorial.Bravo].Id], WorkKind.Foxhole, mark!.Value, mark.Value));
                    break;
                case "draw" when turn == 1 && mark is not null:
                    Session.Send(new FortifyCommand([Stage[Tutorial.Bravo].Id], WorkKind.Trench, mark.Value - new Vector2(0, 3), mark.Value + new Vector2(0, 3)));
                    break;
                case "rocket" when turn == 1: Do(Tutorial.Alfa, Deed.Bombard, mark!.Value); break;
                case "board" when turn == 1: Do(Tutorial.Alfa, Deed.Board, mark!.Value); break;
                case "ride" when turn == 1: Send(Tutorial.Bravo, new Order(mark!.Value)); break;
                case "dismount" when turn == 1: Do(Tutorial.Bravo, Deed.Dismount, default); break;
                case "cannon" when turn == 1: Do(Tutorial.Charlie, Deed.Bombard, mark!.Value); break;
                case "wire" when turn == 1: Build(WorkKind.Wire, mark!.Value); break;
                case "nest" when turn == 1: Build(WorkKind.GunNest, mark!.Value); break;
                case "man_nest" when turn == 1: Point(Tutorial.Bravo, mark!.Value); break;
                case "tank_mines" when turn == 1: Build(WorkKind.TankMine, mark!.Value); break;
                case "clear_way" when turn == 1: Point(Tutorial.Alfa, mark!.Value); break;
                case "mortar" when turn == 1: Do(Tutorial.Bravo, Deed.Bombard, mark!.Value); break;
                case "scout" when turn == 1: Do(Tutorial.Alfa, Deed.Scout, mark!.Value); break;
                case "strike" when turn == 1: Do(Tutorial.Alfa, Deed.DroneStrike, mark!.Value); break;
                case "jammer" when turn == 1: Send(Tutorial.Charlie, new Order(mark!.Value)); break;
                case "night_find" when turn == 1: Send(Tutorial.Alfa, new Order(mark!.Value)); break;
                case "night_fire" when turn == 1: Do(Tutorial.Bravo, Deed.Suppress, mark!.Value); break;
                case "battle" when turn == 1:
                    Send(Tutorial.Charlie, new Order(PracticeGround.Hedge + new Vector2(6, -14)));
                    Send(Tutorial.Bravo, new Order(PracticeGround.Hedge));
                    Send(Tutorial.Delta, new Order(PracticeGround.Hedge + new Vector2(4, 16)));
                    Send(Tutorial.Alfa, new Order(PracticeGround.Wood + new Vector2(38, -4)));
                    Send(Tutorial.Echo, new Order(PracticeGround.Wall));
                    break;
                case "battle" when turn >= 70 && turn % 45 == 25:
                    foreach (var squad in new[] { Tutorial.Alfa, Tutorial.Bravo, Tutorial.Delta }) Do(squad, Deed.Storm, PracticeGround.Farm);
                    break;
            }
        }

        private void Select(params string[] squads) => View = View with { Selected = [.. squads.Select(name => Stage[name].Id)] };
        private void Send(string squad, Order order) => Session.Send(new MoveCommand([Stage[squad].Id], order));
        private void Point(string squad, Vector2 place)
        {
            var (map, now) = (Session.Map, Session.Current);
            foreach (var command in TargetOrders.For(map, now, 0, [Stage[squad].Id], TargetOrders.At(map, now, place)!.Value, new Order(place))) Session.Send(command);
        }

        private void Build(WorkKind kind, Vector2 place) => Session.Send(new FortifyCommand([Stage[Tutorial.Alfa].Id], kind, place, place));

        private void Do(string squad, Deed deed, Vector2 target) => Session.Send(new ActCommand([Stage[squad].Id], deed, target));
    }

    [Theory]
    [MemberData(nameof(Lessons))]
    public void Whoever_does_what_the_texts_say_finishes_the_lesson(string id)
    {
        const int runs = 60;
        var lesson = ScenarioCatalog.Find(id)!;
        var results = new System.Collections.Concurrent.ConcurrentBag<string>();
        var visited = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        Parallel.For(1, runs + 1, seed =>
        {
            var pupil = new Pupil(lesson, (uint)seed);
            // The longest lesson ends with digging, which takes a while.
            pupil.Play(600, () => visited[pupil.Run.Step.Id] = true);
            results.Add($"{pupil.Run.Outcome} {pupil.Run.Step.Id}");
        });
        var won = results.Count(result => result.StartsWith("Won", StringComparison.Ordinal));
        var summary = string.Join(", ", results.GroupBy(r => r).Select(r => $"{r.Count()} {r.Key}"));
        Console.WriteLine($"{id}: {summary}");
        Assert.True(won >= 0.9 * runs, summary);
        // Only what happens when a man was not helped in time may stay unseen.
        Assert.Empty(lesson.Steps.Select(step => step.Id).Except(visited.Keys).Except(["bled"]));
    }

    [Theory]
    [MemberData(nameof(Lessons))]
    public void A_lesson_can_be_saved_and_loaded_at_every_step(string id)
    {
        var pupil = new Pupil(ScenarioCatalog.Find(id)!, 1);
        var step = "";
        pupil.Play(420, () =>
        {
            if (pupil.Run.Step.Id == step || pupil.Run.Outcome != Outcome.Open) return;
            step = pupil.Run.Step.Id;
            var goals = pupil.Run.Goals.ToArray();
            pupil.SaveAndLoad();
            Assert.Equal(id, pupil.Run.Scenario.Id);
            Assert.Equal(step, pupil.Run.Step.Id);
            Assert.Equal(goals, pupil.Run.Goals);
        });
        Assert.Equal(Outcome.Won, pupil.Run.Outcome);
    }

    [Fact]
    public void What_a_script_reports_is_heard_over_the_radio()
    {
        var session = ScenarioRun.Start(ScenarioCatalog.Find("tutorial_wounded")!, 1);
        var heard = 0;
        session.Ticked += snapshot => heard += snapshot.Events.OfType<RadioEvent>().Count();
        session.Advance(FrameSeconds);
        Assert.Equal(1, heard);
    }

    [Fact]
    public void Nobody_fights_while_the_briefing_is_read()
    {
        var session = ScenarioRun.Start(ScenarioCatalog.Find("tutorial_battle")!, 1);
        session.Advance(FrameSeconds);
        Assert.Equal(0, session.Current.Tick);
        session.Script!.GoOn();
        session.Advance(FrameSeconds);
        Assert.Equal(1, session.Current.Tick);
    }

    [Fact]
    public void Texts_name_only_keys_that_exist()
    {
        var controls = File.ReadAllText(Path.Combine(FindRepository(), "game", "scripts", "Controls.cs"));
        foreach (var scenario in ScenarioCatalog.All)
        foreach (var text in scenario.Steps.SelectMany(step => step.Goals.Select(goal => goal.Text).Append(step.Text).Append(step.Hint ?? "")))
        foreach (Match token in KeyToken().Matches(text))
        {
            var key = token.Groups[1].Value;
            // The nine keys for squads are made in a loop.
            if (SquadKey().IsMatch(key)) continue;
            Assert.True(controls.Contains($"(\"{key}\"", StringComparison.Ordinal), $"{scenario.Id} names the unknown key {key}.");
        }
    }

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "game", "scripts")))
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The repository was not found.");
        return folder.FullName;
    }

    [GeneratedRegex(@"\{key:(\w+)\}")]
    private static partial Regex KeyToken();

    [GeneratedRegex("^squad_[1-9]$")]
    private static partial Regex SquadKey();
}
