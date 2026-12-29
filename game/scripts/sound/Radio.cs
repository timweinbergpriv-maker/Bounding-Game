using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Plays what the squads report. It is one channel, so messages come one after the other, and it
/// is live: how the sender sounds and what is heard around him depend on his situation while he
/// speaks, not on when the report was made.
/// </summary>
public partial class Radio(IGameSession session) : Node
{
    private const float KeyToVoice = 0.17f;
    private const float BetweenSentences = 0.11f;
    private const float LeastBetweenMessages = 0.6f;
    private const float MostBetweenMessages = 1.4f;

    /// <summary>After this time a report is no longer worth sending. The log has it anyway.</summary>
    private const float SecondsWorthSending = 9;
    private const float SecondsRoutineIsWorthSending = 3;

    /// <summary>For this long nobody repeats what another squad has just reported. The log counts him in.</summary>
    private const float SecondsWithoutRepeat = 15;

    /// <summary>Whose call was on the air within this time is still being listened for by those who answer him.</summary>
    private const float SecondsAwaitingAnswer = 15;

    private const float SecondsUnderFire = 5;
    private const float SecondsInFight = 20;
    private const float NearMiss = 14;
    private const float EnemyClose = 90;

    /// <summary>As far as the microphone of the sender picks up a shot, in metres.</summary>
    private const float MicrophoneRange = 90;
    private const float VoiceVolume = 4;

    /// <summary>In place of a soldier: someone whose surroundings are not heard.</summary>
    private const int NobodyOnMap = -1;
    private const float ShotVolume = -8;
    private const float ImpactVolume = -6;
    private const float SpeedOfSound = 343;

    private readonly AudioStreamPlayer _voice = new() { Bus = "Radio", VolumeDb = VoiceVolume };
    private readonly AudioStreamPlayer _key = new() { Bus = "Radio" };
    private readonly AudioStreamPlayer _hiss = new() { Bus = "Radio" };
    private readonly AudioStreamPlayer[] _surroundings = new AudioStreamPlayer[10];
    private readonly SquadNames _callSigns = new(session);
    private readonly List<Message> _waiting = [];
    private readonly List<Pending> _pending = [];
    private readonly Queue<AudioStream> _sentences = [];
    private readonly Dictionary<int, double> _underFire = [];
    private readonly Dictionary<int, double> _inFight = [];
    private readonly Dictionary<string, (double Time, int Squad)> _sent = [];
    private readonly Dictionary<int, double> _heard = [];
    private Task _loading = Task.CompletedTask;
    private int? _sender;
    private AudioStream? _announcement;

    /// <summary>What is said next, still being loaded. Meanwhile the key is down and the line hisses.</summary>
    private Task<List<AudioStream>>? _coming;
    private int _nextPlayer;
    private float _wait;
    private double _time;

    private sealed record Message(int SoldierId, int SquadId, int? To, double Time, List<string> Sentences)
    {
        public string Text => string.Join(". ", Sentences);
        public RadioWeight Weight => Sentences.Max(RadioWeights.OfSentence);
    }

    /// <summary>A sound on its way to the microphone.</summary>
    private sealed record Pending(Sound Sound, float Volume)
    {
        public float Wait { get; set; }
    }

    public override void _Ready()
    {
        AddChild(_voice);
        AddChild(_key);
        AddChild(_hiss);
        for (var i = 0; i < _surroundings.Length; i++) AddChild(_surroundings[i] = new AudioStreamPlayer { Bus = "Radio" });
        _hiss.Stream = RadioVoices.Hiss;
        session.Ticked += Listen;
        _loading = Task.Run(RadioVoices.LoadSurroundings);
    }

    public override void _ExitTree()
    {
        session.Ticked -= Listen;
        // Nothing may still be loading when the game itself goes.
        _coming?.Wait();
        _loading.Wait();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        foreach (var sound in _pending)
        {
            sound.Wait -= (float)delta;
            if (sound.Wait <= 0 && _sender is not null) PlayAround(sound);
        }
        _pending.RemoveAll(sound => sound.Wait <= 0);

        _wait -= (float)delta;
        if (_wait > 0) return;
        if (_coming is { } coming)
        {
            if (!coming.IsCompleted) return;
            _coming = null;
            foreach (var recording in coming.Result) _sentences.Enqueue(recording);
        }
        if (_sender is null) StartNext();
        else if (_sentences.TryDequeue(out var sentence)) Speak(sentence);
        else Finish();
    }

    /// <summary>True while an announced recording still waits for the channel to be free.</summary>
    public bool IsAnnouncing => _announcement is not null;

    /// <summary>Puts a recording on the air as the next message, before all reports of the squads. It is not bound to anyone on the map.</summary>
    public void Announce(AudioStream recording) => _announcement = recording;

    private void Listen(Snapshot snapshot)
    {
        foreach (var shot in snapshot.Events.OfType<ShotEvent>()) Notice(snapshot, shot);
        foreach (var report in snapshot.Events.OfType<RadioEvent>())
        {
            if (Find(snapshot, report.SoldierId) is not { } soldier || Allies.NameOf(session, soldier.SquadId) is not null) continue;
            var sentences = report.Text.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            // Whoever has more to say does not let go of the key in between.
            if (_waiting.Find(message => message.SoldierId == soldier.Id && message.To == report.ToSquad && _time - message.Time < 1) is { } same)
                same.Sentences.AddRange(sentences.Except(same.Sentences));
            else
                _waiting.Add(new Message(soldier.Id, soldier.SquadId, report.ToSquad, _time, [.. sentences]));
        }
    }

    private static SoldierState? Find(Snapshot snapshot, int id)
    {
        foreach (var soldier in snapshot.Soldiers)
            if (soldier.Id == id) return soldier;
        return null;
    }

    /// <summary>Remembers who is in a fight, and lets the listener hear it if that squad is on the air.</summary>
    private void Notice(Snapshot snapshot, ShotEvent shot)
    {
        var (from, to) = (new SimVector(shot.From.X, shot.From.Z), new SimVector(shot.To.X, shot.To.Z));
        var isOwn = Find(snapshot, shot.SoldierId) is { } shooter && shooter.Player == session.Player;
        foreach (var soldier in snapshot.Soldiers)
        {
            if (soldier.Player != session.Player) continue;
            if (soldier.Id == shot.SoldierId) _inFight[soldier.SquadId] = _time;
            if (!isOwn && SimVector.Distance(soldier.Position, to) < NearMiss)
                _underFire[soldier.SquadId] = _inFight[soldier.SquadId] = _time;
        }

        if (_sender is not { } id || Find(snapshot, id) is not { } sender) return;
        // Where an unseen enemy shoots from is not known, so only what arrives is heard.
        if (shot.SoldierId >= 0)
            Hear(shot.Weapon == WeaponType.MachineGun ? RadioVoices.MachineGun : RadioVoices.Rifle,
                SimVector.Distance(sender.Position, from), ShotVolume, reach: 7);
        var miss = SimVector.Distance(sender.Position, to);
        if (isOwn || miss > NearMiss * 2) return;
        Hear(RadioVoices.Crack, miss, ImpactVolume, reach: 5);
        var isHard = session.Map.TerrainAt(to) is Terrain.Building or Terrain.Window or Terrain.Door or Terrain.Breach or Terrain.Rubble or Terrain.Stump or Terrain.LowWall or Terrain.Road;
        Hear(isHard ? RadioVoices.HitStone : RadioVoices.HitGround, miss, ImpactVolume, reach: 5);
    }

    private void Hear(Sound sound, float distance, float volume, float reach)
    {
        if (distance > MicrophoneRange) return;
        var faintness = Mathf.LinearToDb(Mathf.Max(1, distance / reach));
        _pending.Add(new Pending(sound, volume - faintness) { Wait = distance / SpeedOfSound + GD.Randf() * 0.045f });
    }

    private void PlayAround(Pending sound)
    {
        var player = _surroundings[_nextPlayer];
        _nextPlayer = (_nextPlayer + 1) % _surroundings.Length;
        player.Stream = sound.Sound.Stream;
        player.VolumeDb = sound.Volume;
        player.Play();
    }

    private void StartNext()
    {
        if (_announcement is { } announcement)
        {
            _announcement = null;
            _sentences.Enqueue(announcement);
            PressKey(NobodyOnMap, pitch: 1);
            return;
        }

        _waiting.RemoveAll(message => _time - message.Time > (message.Weight == RadioWeight.Routine && !IsAwaited(message) ? SecondsRoutineIsWorthSending : SecondsWorthSending)
            || IsRepeat(message));
        // A call and its answer belong together. Otherwise the weightiest comes first, and of those the oldest.
        if ((_waiting.Find(IsAwaited) ?? _waiting.MaxBy(message => message.Weight)) is not { } next) return;
        _waiting.Remove(next);
        // Whoever went down in the meantime says nothing any more.
        if (Find(session.Current, next.SoldierId) is not { IsFit: true } sender) return;

        // A name with nothing behind it would only puzzle. The log shows the words all the same.
        if (!next.Sentences.Exists(sentence => RadioVoices.Has(sentence, sender.Id))) return;
        List<string> spoken = [];
        // To one squad it is "Alfa von Bravo", to all only the own name.
        if (next.To is { } to && _callSigns.TryGetValue(to, out var other)) spoken.AddRange([other, RadioVoices.From]);
        if (_callSigns.TryGetValue(next.SquadId, out var name)) spoken.Add(name);
        spoken.AddRange(next.Sentences);
        var mood = MoodOf(sender);
        _coming = Task.Run(() => RadioVoices.Of(spoken, sender.Id, mood));

        _sent[next.Text] = (_time, next.SquadId);
        _heard[next.SquadId] = _time;
        PressKey(sender.Id, Shouts.PitchOf(sender.Id));
    }

    private void PressKey(int sender, float pitch)
    {
        _sender = sender;
        _voice.PitchScale = pitch;
        _key.Stream = RadioVoices.KeyDown;
        _key.Play();
        _hiss.Play();
        _wait = KeyToVoice;
    }

    /// <summary>True for an answer to a squad that has just been heard.</summary>
    private bool IsAwaited(Message message) => message.To is { } to && IsWithin(_heard, to, SecondsAwaitingAnswer);

    /// <summary>True when another squad has just said the same. Answers, also those to the player, are meant for somebody and always count.</summary>
    private bool IsRepeat(Message message) => message.To is null && !message.Sentences.Contains("Verstanden")
        && _sent.TryGetValue(message.Text, out var last) && last.Squad != message.SquadId && _time - last.Time < SecondsWithoutRepeat;

    private Mood MoodOf(in SoldierState sender)
    {
        if (IsWithin(_underFire, sender.SquadId, SecondsUnderFire) || sender.Details?.Pressure >= Pressure.Pinned) return Mood.Shouting;
        if (IsWithin(_inFight, sender.SquadId, SecondsInFight)) return Mood.Tense;
        var place = sender.Position;
        var isEnemyClose = session.Current.Soldiers.Any(soldier => soldier.Player != session.Player
                && soldier.IsFit && SimVector.Distance(soldier.Position, place) < EnemyClose)
            || session.Current.Suspicions.Any(suspicion => SimVector.Distance(suspicion.Position, place) < EnemyClose);
        return isEnemyClose ? Mood.Tense : Mood.Calm;
    }

    private bool IsWithin(Dictionary<int, double> times, int squad, float seconds) =>
        times.TryGetValue(squad, out var time) && _time - time < seconds;

    private void Speak(AudioStream sentence)
    {
        _voice.Stream = sentence;
        _voice.Play();
        _wait = (float)sentence.GetLength() / _voice.PitchScale + BetweenSentences;
    }

    private void Finish()
    {
        _sender = null;
        _hiss.Stop();
        foreach (var player in _surroundings) player.Stop();
        _pending.Clear();
        _key.Stream = RadioVoices.KeyUp;
        _key.Play();
        _wait = (float)GD.RandRange(LeastBetweenMessages, MostBetweenMessages);
    }
}
