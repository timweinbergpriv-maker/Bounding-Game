using System.Runtime.CompilerServices;
using Bounding.Sim;

namespace Bounding.Tests
{
    /// <summary>
    /// Matches from earlier versions of the game have to go on in this one. The folder Saves holds some, each written by the
    /// version it is named after. If a test here fails after a change to src/Sim, the message says which field needs what.
    /// </summary>
    public class OldSaveTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        public static TheoryData<string> Files => FilesLike("*.bounding");
        public static TheoryData<string> Campaigns => FilesLike("*.json");
        public static TheoryData<string> Recordings => FilesLike("*.replay");

        private static TheoryData<string> FilesLike(string pattern) => [.. Directory.GetFiles(Folder(), pattern).Select(file => Path.GetFileName(file)).Order()];

        private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Saves");

        [Theory, MemberData(nameof(Files))]
        public void This_version_has_an_answer_to_everything_that_changed(string name)
        {
            using var file = File.OpenRead(Path.Combine(Folder(), name));
            var problems = SavedMatch.ReadLayout(file).Problems();
            Assert.True(problems.Count == 0, "Ältere Spielstände ließen sich nicht mehr laden:\n" + string.Join('\n', problems));
        }

        [Theory, MemberData(nameof(Files))]
        public void A_match_from_an_earlier_version_goes_on(string name)
        {
            using var file = File.OpenRead(Path.Combine(Folder(), name));
            var (session, info) = LocalSession.Load(file);
            Assert.Equal(info.Tick, session.Current.Tick);
            Assert.Equal(info.Men, session.Current.Soldiers.Count(soldier => soldier.Player == session.Player));

            for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++)
            {
                session.Advance(Simulation.TickSeconds);
                session.Script?.Update(new PlayerView(), Simulation.TickSeconds);
            }
            Assert.Equal(info.Tick + 40 * Simulation.TicksPerSecond, session.Current.Tick);

            // What came into the game later can be used in it.
            var middle = new System.Numerics.Vector2(session.Map.Width / 2f, session.Map.Depth / 2f);
            session.Map.Mark((int)middle.X, (int)middle.Y, MineKind.Men, 0, isThere: true);
            Assert.True(session.Map.IsMineKnown(session.Map.CellOf(middle), MineKind.Men, 0));

            // And from then on it is a match of this version.
            using var again = new MemoryStream();
            session.Save(again, "Test", DateTime.Now);
            again.Position = 0;
            Assert.False(LocalSession.Load(again).Info.IsFromOtherVersion);
        }

        /// <summary>How far somebody has come in the campaign, which lies in a file of its own.</summary>
        [Theory, MemberData(nameof(Campaigns))]
        public void A_campaign_from_an_earlier_version_goes_on(string name)
        {
            var campaign = Campaign.FromJson(File.ReadAllText(Path.Combine(Folder(), name)));
            Assert.NotNull(campaign);
            Assert.Equal(Campaign.FromJson(campaign.ToJson())!.ToJson(), campaign.ToJson());
            for (var mission = 0; mission < campaign.Next; mission++)
            {
                var session = ScenarioRun.Start(Campaign.Missions[mission], 1, platoon: campaign.Stations[mission]);
                Assert.Contains(session.Current.Soldiers, man => man.Player == session.Player);
            }
        }

        /// <summary>A recording may end early when the rules have changed since, but it always opens.</summary>
        [Theory, MemberData(nameof(Recordings))]
        public void A_recording_from_an_earlier_version_opens(string name)
        {
            using var file = File.OpenRead(Path.Combine(Folder(), name));
            var recording = MatchRecording.Read(file);
            Assert.NotEmpty(recording.Commands);
            using var reel = new ReplayReel(recording);
            Assert.True(SpinWait.SpinUntil(() => reel.HasParted || reel.Reached == recording.Info.LastTick, TimeSpan.FromMinutes(2)));
            var replay = reel.Open(reel.FirstTick);
            Assert.NotEmpty(replay.Current.Soldiers);
            for (var tick = 0; tick < 5 * Simulation.TicksPerSecond; tick++) replay.Advance(Simulation.TickSeconds);
            Assert.Equal(Math.Min(reel.LastTick, reel.FirstTick + 5 * Simulation.TicksPerSecond), replay.Current.Tick);
        }

        /// <summary>
        /// Writes the files for this version: BOUNDING_WRITE_SAVES=2027-01-15 dotnet test tests/Sim.Tests -c Release --filter Write_saves.
        /// To be done for every version that is given to players. Files of earlier versions stay. What the files contain is up to
        /// <see cref="SaveSamples"/>; with --logger "console;verbosity=detailed" the test names the classes that none of them has an object of.
        /// </summary>
        [Fact]
        public void Write_saves()
        {
            if (Environment.GetEnvironmentVariable("BOUNDING_WRITE_SAVES") is not { Length: > 0 } version) return;
            var missing = StateSchema.Match.Types.Where(type => type is { IsClass: true, IsAbstract: false, IsArray: false } && !type.IsAssignableTo(typeof(SimEvent)) && !type.IsAssignableTo(typeof(Command)) && type.Assembly == typeof(Simulation).Assembly).ToHashSet();
            foreach (var (name, play) in SaveSamples.All)
            {
                var session = play();
                var captured = SaveSamples.BestMoment(session, name, missing);
                using var file = File.Create(Path.Combine(Folder(), $"{version}-{name}.bounding"));
                captured.WriteSmall(file);
                output.WriteLine($"{name}: Tick {captured.Info.Tick}, {captured.Info.Fit} von {captured.Info.Men} einsatzfähig {session.Script?.Outcome} {session.Script?.Step.Id}");
            }
            using (var replay = File.Create(Path.Combine(Folder(), $"{version}-kurz.replay"))) SaveSamples.Recording().Write(replay);
            File.WriteAllText(Path.Combine(Folder(), $"{version}-kampagne.json"), SaveSamples.Campaign().ToJson());
            output.WriteLine("In keinem der Spielstände vorhanden: " + string.Join(", ", missing.Select(type => type.Name).Order()));
        }

        [Fact]
        public void Everything_that_still_exists_is_taken_over()
        {
            var old = new Before.Match
            {
                Tick = 7,
                Speed = 3,
                Mood = Before.Mood.Calm,
                Marks = [Before.Mood.Calm, Before.Mood.Angry],
                Gone = new Before.Relic { Keeper = new Before.Man { Name = "Alfa" } },
                Deeds = [new Before.Walk { Steps = 4 }, new Before.Dance(), new Before.Walk { Steps = 5 }],
            };
            old.Men.Add(old.Gone.Keeper);
            old.Leader = old.Gone.Keeper;
            old.Leader.Doing = new Before.Dance();

            var (now, layout) = Carry<Before.Match, After.Match>(old);

            Assert.Equal(7, now.Ticks);
            Assert.Equal(3f, now.Speed);
            Assert.Equal(After.Mood.Quiet, now.Mood);
            Assert.Equal([After.Mood.Quiet, After.Mood.Angry], now.Marks);
            // First mentioned in something that is gone, and still one and the same man.
            Assert.Same(now.Leader, Assert.Single(now.Men));
            Assert.Equal("Alfa", now.Leader!.Name);
            Assert.Null(now.Leader.Doing);
            Assert.Equal([4, 5], now.Deeds.Select(deed => ((After.Walk)deed).Steps));
            // What is new gets the value it should have.
            Assert.Equal(100, now.Leader.Health);
            Assert.Equal("Alfa!", now.Leader.Call);
            Assert.Empty(now.Leader.Friends);
            Assert.Empty(now.Leader.Places);

            // Only the two types that are gone are left to answer for.
            Assert.Equal(["Bounding.Tests.Before.Dance", "Bounding.Tests.Before.Relic"], layout.Problems().Select(problem => problem.Split(' ')[0]).Order());
        }

        [Fact]
        public void What_cannot_be_guessed_is_named_and_refused()
        {
            var old = new Before.Match { Leader = new Before.Man() };
            var problem = Assert.Throws<SaveException>(() => Carry<Before.Match, Careless.Match>(old));
            Assert.Equal(SaveProblem.OtherVersion, problem.Problem);

            using var file = new MemoryStream();
            StateLayout.Of(new StateSchema(typeof(Before.Match))).Write(new BinaryWriter(file));
            file.Position = 0;
            var problems = StateLayout.Read(new BinaryReader(file), new StateSchema(typeof(Careless.Match))).Problems();
            Assert.Contains(problems, text => text.Contains("Careless.Man.Health") && text.Contains("Konstruktor"));
            Assert.Contains(problems, text => text.Contains("Careless.Man.Weapon") && text.Contains("nicht leer"));
            Assert.Contains(problems, text => text.Contains("Careless.Match.Age") && text.Contains("Umbenannt"));
        }

        private static (TAfter Match, StateLayout Layout) Carry<TBefore, TAfter>(TBefore match) where TBefore : class where TAfter : class
        {
            var before = new StateSchema(typeof(TBefore));
            using var file = new MemoryStream();
            var output = new BinaryWriter(file);
            before.Layout.Write(output);
            new StateWriter(output, before).Write(match, typeof(TBefore));
            file.Position = 0;

            var input = new BinaryReader(file);
            var layout = StateLayout.Read(input, new StateSchema(typeof(TAfter)));
            var reader = new StateReader(input, layout);
            var loaded = (TAfter)reader.ReadRoot(StateSchema.NameOf(typeof(TBefore)), typeof(TAfter))!;
            reader.Complete();
            return (loaded, layout);
        }
    }
}

// Three versions of the same small match.
#pragma warning disable CS0649, CS0414
namespace Bounding.Tests.Before
{
    internal enum Mood : byte { Angry, Calm }

    internal sealed class Match
    {
        public int Tick;
        public int Speed;
        public Mood Mood;
        public Mood[] Marks = [];
        public Relic? Gone;
        public List<Man> Men = [];
        public Man? Leader;
        public List<Deed> Deeds = [];
    }

    internal sealed class Man
    {
        public string Name = "";
        public Deed? Doing;
    }

    internal sealed class Relic { public Man? Keeper; }

    internal abstract class Deed;
    internal sealed class Walk : Deed { public int Steps; }
    internal sealed class Dance : Deed;
}

namespace Bounding.Tests.After
{
    [FormerName("Bounding.Tests.Before.Mood")]
    internal enum Mood : byte { None, [FormerName("Calm")] Quiet, Angry }

    [FormerName("Bounding.Tests.Before.Match")]
    internal sealed class Match
    {
        [field: FormerName("Tick")] public int Ticks { get; set; }
        public float Speed;
        public Mood Mood;
        public Mood[] Marks = [];
        public List<Man> Men = [];
        public Man? Leader;
        public List<Deed> Deeds = [];
    }

    [FormerName("Bounding.Tests.Before.Man")]
    internal sealed class Man
    {
        public string Name = "";
        public Deed? Doing;
        [IfMissing(100)] public int Health = 100;
        [IfMissing(From = nameof(Shout))] public string Call = "";
        public List<Man> Friends = [];
        [IfMissing] public IReadOnlyList<int> Places = [];

        private string Shout() => Name + "!";
    }

    [FormerName("Bounding.Tests.Before.Deed")]
    internal abstract class Deed;
    [FormerName("Bounding.Tests.Before.Walk")]
    internal sealed class Walk : Deed { public int Steps; }
}

namespace Bounding.Tests.Careless
{
    [FormerName("Bounding.Tests.Before.Match")]
    internal sealed class Match
    {
        public int Age;
        public Man? Leader;
    }

    [FormerName("Bounding.Tests.Before.Man")]
    internal sealed class Man
    {
        public int Health = 100;
        public Rifle Weapon = new();
    }

    internal sealed class Rifle;
}
