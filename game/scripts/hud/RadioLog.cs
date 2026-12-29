using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The radio to read along: who said what, the latest at the bottom. It goes on when the radio
/// is muted. The head sets how loud it is.
/// </summary>
public partial class RadioLog : VBoxContainer
{
    private const int MostLines = 6;
    private const double SecondsUntilFaint = 12;
    private const float FaintShare = 0.55f;

    private readonly IGameSession _session;
    private readonly Action<int> _pick;
    private readonly SquadNames _names;
    private readonly Queue<(RadioLine Line, int Tick)> _lines = [];
    private readonly VBoxContainer _list = new();
    private int _said;
    private readonly DashRow _volume;
    private readonly ChoiceEntry _mute;

    /// <summary>What the people of a mission say. They need not be on the map.</summary>
    private IReadOnlyList<SpokenLine>? Said => (_session as LocalSession)?.Script?.Lines;

    /// <summary>A click on a message picks the squad that sent it.</summary>
    public RadioLog(IGameSession session, Action<int> pick)
    {
        (_session, _pick) = (session, pick);
        _names = new SquadNames(session);
        _said = Said?.Count ?? 0;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 16);
        head.AddChild(MenuStyle.BattleText("Funk", 14, MenuStyle.Light, bold: true));
        _volume = new DashRow(GameSettings.RadioVolume, ChangeVolume, isSmall: true);
        head.AddChild(_volume);
        _mute = new ChoiceEntry("", 14, ToggleMute, isLight: true) { FocusMode = FocusModeEnum.None }.Explain("Schaltet den Funk stumm oder wieder ein. Mitlesen kannst du ihn trotzdem.");
        head.AddChild(_mute);
        AddChild(head);

        _list.MouseFilter = MouseFilterEnum.Ignore;
        _list.AddThemeConstantOverride("separation", 0);
        AddChild(_list);
    }

    public override void _Ready()
    {
        ShowSettings();
        GameSettings.Changed += ShowSettings;
        _session.Ticked += Listen;
    }

    public override void _ExitTree()
    {
        GameSettings.Changed -= ShowSettings;
        _session.Ticked -= Listen;
    }

    private void Listen(Snapshot snapshot)
    {
        foreach (var message in snapshot.Events.OfType<RadioEvent>())
        {
            var sender = snapshot.Soldiers.FirstOrDefault(soldier => soldier.Id == message.SoldierId);
            if (sender.Id != message.SoldierId || !_names.TryGetValue(sender.SquadId, out var name)) continue;
            // What one squad answers another names the squad it is meant for.
            var text = message.ToSquad is { } to && _names.TryGetValue(to, out var other) ? Words.Of($"An {other}: {message.Text}") : message.Text;
            Add(snapshot.Tick, name, text, sender.SquadId);
        }
        for (; Said is { } said && _said < said.Count; _said++)
            Add(said[_said].Tick, said[_said].Speaker, said[_said].Text, said[_said].SquadId);
        foreach (var (line, tick) in _lines)
            line.Modulate = new Color(1, 1, 1, (snapshot.Tick - tick) * Simulation.TickSeconds > SecondsUntilFaint ? FaintShare : 1);
    }

    private void Add(int tick, string name, string text, int? squad)
    {
        var seconds = (int)(tick * Simulation.TickSeconds);
        var line = new RadioLine($"{seconds / 60}:{seconds % 60:00}", name, text, () =>
        {
            if (squad is { } id) _pick(id);
        });
        _list.AddChild(line);
        _lines.Enqueue((line, tick));
        if (_lines.Count > MostLines) _lines.Dequeue().Line.QueueFree();
    }

    private void ChangeVolume(int volume)
    {
        // Whoever turns the volume up wants to hear something.
        if (volume > 0) GameSettings.RadioSound.Choice = 0;
        GameSettings.Change(GetWindow(), GameSettings.RadioVolume, volume);
    }

    private void ToggleMute() => GameSettings.Change(GetWindow(), GameSettings.RadioSound, 1 - GameSettings.RadioSound.Choice);

    private void ShowSettings()
    {
        Visible = GameSettings.RadioText.Pick(true, false);
        var isMuted = GameSettings.RadioSound.Pick(false, true);
        _mute.Text = isMuted ? "Stumm" : "Stumm schalten";
        _mute.Chosen = isMuted;
        _volume.Modulate = new Color(1, 1, 1, isMuted ? 0.4f : 1);
        _volume.QueueRedraw();
    }
}
