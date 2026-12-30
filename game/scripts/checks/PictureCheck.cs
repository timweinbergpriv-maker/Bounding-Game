using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Tries out what the tests of the simulation cannot see: that nothing which happens to one man or vehicle stops the
/// picture of the others, and that the sound cannot bring the game down. Runs without a window, tells what went wrong and ends with 1 then:
/// "godot --headless --path game res://scenes/PictureCheck.tscn".
/// </summary>
public partial class PictureCheck : Node3D
{
    private const double FrameSeconds = 1 / 60.0;

    private readonly List<string> _wrong = [];

    public override void _Ready()
    {
        RunLog.Start(GetTree());
        SoundGuard.Start(GetTree());
        // Not before this node is in the tree, or its children would not become ready.
        Callable.From(Run).CallDeferred();
    }

    private async void Run()
    {
        try
        {
            await VehicleGone(goesIn: true);
            await VehicleGone(goesIn: false);
            await BrokenMan();
            await BusySound();
        }
        catch (Exception problem)
        {
            _wrong.Add(problem.ToString());
        }
        foreach (var line in _wrong) GD.PrintErr($"FEHLER: {line}");
        GD.Print(_wrong.Count == 0 ? "Alles in Ordnung" : $"{_wrong.Count} Fehler");
        GetTree().Quit(_wrong.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// The carrier goes out of the picture while men are on its ramp. In a match between two people this
    /// once froze all soldiers for the rest of the match.
    /// </summary>
    private async Task VehicleGone(bool goesIn)
    {
        var name = goesIn ? "Fahrzeug weg beim Einsteigen" : "Fahrzeug weg beim Aussteigen";
        var stage = new Stage(this);
        stage.Match.Submit(0, new ActCommand([stage.Riders.Id], Deed.Board, stage.CarrierPlace));
        bool IsAboard() => stage.Current.Soldiers.Any(man => man.SquadId == stage.Riders.Id && man.IsAboard);
        var hasBegun = await stage.PlayUntil(IsAboard, 60);
        if (hasBegun && !goesIn)
        {
            await stage.Play(8);
            stage.Match.Submit(0, new ActCommand([stage.Riders.Id], Deed.Dismount, default));
            hasBegun = await stage.PlayUntil(() => stage.Current.Soldiers.Any(man => man.SquadId == stage.Riders.Id && !man.IsAboard), 20);
        }
        if (!hasBegun) _wrong.Add($"{name}: Niemand ist über die Rampe gegangen, die Probe taugt nichts mehr.");
        await stage.Play(0.2f);
        stage.Edit = snapshot => snapshot with { Vehicles = [] };
        await stage.Play(1);
        Compare(name, stage, stage.Walkers.Id);
        if (stage.Failures > 0) _wrong.Add($"{name}: {stage.Failures} Fehler im Protokoll.");
        stage.Close();
    }

    /// <summary>A man of whom nobody knows where he belongs stands for every error that nobody has thought of.</summary>
    private async Task BrokenMan()
    {
        var stage = new Stage(this);
        await stage.Play(1);
        var broken = stage.Current.Soldiers[0].Id;
        stage.Edit = snapshot => snapshot with { Soldiers = [.. snapshot.Soldiers.Select(man => man.Id == broken ? man with { SquadId = 999 } : man)] };
        await stage.Play(2);
        Compare("Ein fehlerhafter Soldat", stage, stage.Walkers.Id);
        if (stage.Failures is 0 or > 5) _wrong.Add($"Ein fehlerhafter Soldat: {stage.Failures} Fehler im Protokoll, erwartet sind wenige, damit er auffällt und es nicht vollläuft.");
        stage.Close();
    }

    /// <summary>
    /// No picture may go by while the sound is being mixed, or Godot frees volumes that are still being read. See
    /// <see cref="SoundGuard"/>.
    /// </summary>
    private async Task BusySound()
    {
        using ManualResetEventSlim isMixing = new();
        var isDone = false;
        var mix = Task.Run(() =>
        {
            AudioServer.Lock();
            isMixing.Set();
            Thread.Sleep(300);
            Volatile.Write(ref isDone, true);
            AudioServer.Unlock();
        });
        isMixing.Wait();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!Volatile.Read(ref isDone)) _wrong.Add("Ton: Ein Bild ist vergangen, während der Ton noch gemischt wurde.");
        await mix;
    }

    /// <summary>The squad has been on the march all the time and must be shown where it is.</summary>
    private void Compare(string name, Stage stage, int squad)
    {
        foreach (var man in stage.Current.Soldiers.Where(man => man.SquadId == squad))
        {
            var off = SimVector.Distance(stage.Army.PlaceOf(man).ToSim(), man.Position);
            if (off > 0.6f) _wrong.Add($"{name}: Soldat {man.Id} steht im Bild {off:0.0} m neben seinem Platz.");
        }
    }

    /// <summary>A match with its picture, in which the check can change what is reported.</summary>
    private sealed class Stage : IGameSession
    {
        private readonly Node3D _root = new();
        private readonly VehicleView _vehicles;
        private readonly int _failuresBefore = RunLog.Failures;
        private double _sinceStep;

        public Stage(Node parent)
        {
            Match = new Simulation(new GameMap(120, 80), 1);
            Carrier = Match.AddSquad(0, SquadType.Carrier, new SimVector(60, 40), 0);
            Riders = Match.AddSquad(0, SquadType.Rifle, new SimVector(45, 40), 0);
            Walkers = Match.AddSquad(0, SquadType.Rifle, new SimVector(20, 65), 0);
            Match.Submit(0, new MoveCommand([Walkers.Id], new Order(new SimVector(110, 65))));
            Previous = Current = Match.TakePicture(0);
            var earthworks = new Earthworks(this);
            Army = new ArmyView(this, earthworks);
            Army.Vehicles = _vehicles = new VehicleView(this, Army);
            parent.AddChild(_root);
            foreach (var part in new Node[] { earthworks, Army, _vehicles })
            {
                _root.AddChild(part);
                // Only the check lets time pass.
                part.ProcessMode = ProcessModeEnum.Disabled;
            }
        }

        public event Action<Snapshot>? Ticked;

        public Simulation Match { get; }
        public Squad Carrier { get; }
        public Squad Riders { get; }
        public Squad Walkers { get; }
        public ArmyView Army { get; }
        public Func<Snapshot, Snapshot> Edit { get; set; } = snapshot => snapshot;
        public int Failures => RunLog.Failures - _failuresBefore;
        public SimVector CarrierPlace => Current.Vehicles[0].Position;

        public int Player => 0;
        public GameMap Map => Match.Map;
        public Snapshot Previous { get; private set; }
        public Snapshot Current { get; private set; }
        public float Blend => (float)(_sinceStep / Simulation.TickSeconds);

        public void Send(Command command) => Match.Submit(0, command);

        public void Advance(double seconds)
        {
            _sinceStep += seconds;
            if (_sinceStep < Simulation.TickSeconds) return;
            _sinceStep -= Simulation.TickSeconds;
            Match.Step();
            (Previous, Current) = (Current, Edit(Match.TakePicture(0)));
            Ticked?.Invoke(Current);
        }

        public Task Play(double seconds) => PlayUntil(() => false, seconds);

        /// <summary>False when it has not come to that within the time.</summary>
        public async Task<bool> PlayUntil(Func<bool> isReached, double seconds)
        {
            for (var gone = 0.0; gone < seconds; gone += FrameSeconds)
            {
                Advance(FrameSeconds);
                // As the engine calls them: an error ends the call, is logged, and the next picture comes all the same.
                _vehicles.Call(Node.MethodName._Process, FrameSeconds);
                Army.Call(Node.MethodName._Process, FrameSeconds);
                // Only between two pictures the engine really takes away what has gone.
                await _root.ToSignal(_root.GetTree(), SceneTree.SignalName.ProcessFrame);
                if (isReached()) return true;
            }
            return false;
        }

        public void Close() => _root.Free();
    }
}
