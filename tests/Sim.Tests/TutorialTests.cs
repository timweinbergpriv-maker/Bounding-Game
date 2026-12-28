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
                case "facing": Send(Tutorial.Alfa, new Order(new(60, 60), 1)); break;
                case "formation":
                    View = View with { Formation = Formation.Line };
                    Send(Tutorial.Alfa, new Order(new(60, 60), Formation: Formation.Line));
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
                case "fire": Send(Tutorial.Bravo, new Order(new(50, 90), FireRule: FireRule.Hold)); break;
                case "deeds" when turn == 1: Send(Tutorial.Alfa, new Order(PracticeGround.Wall, Approach: Approach.Fast)); break;
                case "deeds" when Run.Goals[0] == GoalState.Met: Do(Tutorial.Alfa, Deed.Smoke, mark!.Value); break;
                case "hold": View = View with { IsHeld = true }; break;
                case "orders":
                    Send(Tutorial.Alfa, new Order(PracticeGround.Wood));
                    Send(Tutorial.Bravo, new Order(PracticeGround.Hedge));
                    Send(Tutorial.Charlie, new Order(PracticeGround.Wall));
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
            pupil.Play(420, () => visited[pupil.Run.Step.Id] = true);
            results.Add($"{pupil.Run.Outcome} {pupil.Run.Step.Id}");
        });
        var won = results.Count(result => result.StartsWith("Won", StringComparison.Ordinal));
        var summary = string.Join(", ", results.GroupBy(r => r).Select(r => $"{r.Count()} {r.Key}"));
        Console.WriteLine($"{id}: {summary}");
        Assert.True(won >= 0.9 * runs, summary);
        // Only what happens when a man was not helped in time may stay unseen.
        Assert.Empty(lesson.Steps.Select(step => step.Id).Except(visited.Keys).Except(["bled"]));
    }
}
