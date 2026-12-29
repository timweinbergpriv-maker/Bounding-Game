using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The radio to read along: who said what, the latest at the bottom. It goes on when the radio
/// is muted. The head sets how loud it is. What stands here when much comes in is up to <see cref="RadioDigest"/>.
/// </summary>
public partial class RadioLog : HudPlate
{
    private const double SecondsUntilFaint = 12;
    private const float FaintShare = 0.55f;
    private const float Width = 290;

    private readonly IGameSession _session;
    private readonly Action<int> _pick;
    private readonly SquadNames _names;
    private readonly RadioDigest _digest = new();
    private readonly Dictionary<RadioEntry, RadioLine> _lines = [];
    private readonly VBoxContainer _list = new();
    private int _said;
    private readonly DashRow _volume;
    private readonly IconButton _mute;

    /// <summary>What the people of a mission say. They need not be on the map.</summary>
    private IReadOnlyList<SpokenLine>? Said => (_session as LocalSession)?.Script?.Lines;

    /// <summary>A click on a message picks the squad that sent it.</summary>
    public RadioLog(IGameSession session, Action<int> pick) : base(10, 5)
    {
        (_session, _pick) = (session, pick);
        _names = new SquadNames(session);
        _said = Said?.Count ?? 0;
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(MiniMap.Side - 20, 0) };
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        rows.AddThemeConstantOverride("separation", 4);
        AddChild(rows);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 6);
        var heading = MenuStyle.Caption("Funk", 12);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(heading);
        _volume = new DashRow(GameSettings.RadioVolume, ChangeVolume, isSmall: true);
        head.AddChild(_volume);
        _mute = new IconButton(Glyph.Sound, ToggleMute, height: 20) { FocusMode = FocusModeEnum.None }.Explain("Schaltet den Funk stumm oder wieder ein. Mitlesen kannst du ihn trotzdem.");
        head.AddChild(_mute);
        head.AddChild(new FoldButton(Fold.Radio, isLow: true, () =>
        {
            _list.Visible = _volume.Visible = !Fold.Radio.IsShut;
            rows.CustomMinimumSize = new Vector2(Fold.Radio.IsShut ? MiniMap.Side - 20 : Width - 20, 0);
        }));
        rows.AddChild(head);

        _list.MouseFilter = MouseFilterEnum.Ignore;
        _list.AddThemeConstantOverride("separation", 0);
        rows.AddChild(_list);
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
            _digest.Add(snapshot.Tick * Simulation.TickSeconds, sender.SquadId, name, message.ToSquad, message.Text, RadioWeights.Of(message.Text));
        }
        for (; Said is { } said && _said < said.Count; _said++)
        {
            // A squad goes by its call sign here, whoever speaks for it, so that it is found in the list of squads.
            var line = said[_said];
            var name = line.SquadId is { } squad && _names.TryGetValue(squad, out var callSign) ? callSign : line.Speaker;
            _digest.Add(line.Tick * Simulation.TickSeconds, line.SquadId, name, null, line.Text, RadioWeight.Story);
        }
        ShowEntries(snapshot.Tick * Simulation.TickSeconds);
    }

    private void ShowEntries(double time)
    {
        foreach (var (entry, line) in _lines.Where(line => !_digest.Entries.Contains(line.Key)).ToList())
        {
            _lines.Remove(entry);
            line.QueueFree();
        }
        foreach (var entry in _digest.Entries)
        {
            if (!_lines.TryGetValue(entry, out var line))
            {
                // What one squad answers another names the squad it is meant for.
                var text = entry.To is { } to && _names.TryGetValue(to, out var other) ? Words.Of($"An {other}: {entry.Text}") : entry.Text;
                _list.AddChild(line = _lines[entry] = new RadioLine(entry, text, _pick));
            }
            line.Update();
            line.Modulate = new Color(1, 1, 1, time - entry.Time > SecondsUntilFaint ? FaintShare : 1);
        }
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
        var isMuted = GameSettings.RadioSound.Pick(false, true);
        _mute.Glyph = isMuted ? Glyph.Muted : Glyph.Sound;
        _volume.Modulate = new Color(1, 1, 1, isMuted ? 0.4f : 1);
        _volume.QueueRedraw();
    }
}
