using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The radio to read along: who said what, the latest at the bottom. It goes on when the radio
/// is muted, which is up to the settings. What stands here when much comes in is up to <see cref="RadioDigest"/>.
/// </summary>
public partial class RadioLog : HudPlate
{
    private const double SecondsUntilFaint = 12;
    private const float FaintShare = 0.55f;
    private const float Width = 290;

    private readonly IGameSession _session;
    private readonly Action<int> _pick;
    private readonly Action<NewsEvent> _show;
    private readonly SquadNames _names;
    private readonly RadioDigest _digest = new();
    private readonly Dictionary<RadioEntry, RadioLine> _lines = [];
    private readonly VBoxContainer _list = new();
    private int _said;

    /// <summary>How high the messages may get. The oldest ones make room.</summary>
    public float Room { get; set; } = float.MaxValue;

    /// <summary>Where the plate ends, and what it needs without a message.</summary>
    public float End => GlobalPosition.Y + Size.Y;

    public float HeadHeight => GetCombinedMinimumSize().Y - (_list.Visible ? _list.GetCombinedMinimumSize().Y : 0);

    /// <summary>What the people of a mission say. They need not be on the map.</summary>
    private IReadOnlyList<SpokenLine>? Said => (_session as LocalSession)?.Script?.Lines;

    /// <summary>A click on a message picks the squad that sent it, or shows the place it is about.</summary>
    public RadioLog(IGameSession session, Action<int> pick, Action<NewsEvent> show) : base(10, 5)
    {
        (_session, _pick, _show) = (session, pick, show);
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
        head.AddChild(new FoldButton(Fold.Radio, isLow: true, () =>
        {
            _list.Visible = !Fold.Radio.IsShut;
            rows.CustomMinimumSize = new Vector2(Fold.Radio.IsShut ? MiniMap.Side - 20 : Width - 20, 0);
        }));
        rows.AddChild(head);

        _list.MouseFilter = MouseFilterEnum.Ignore;
        _list.AddThemeConstantOverride("separation", 0);
        rows.AddChild(_list);
    }

    public override void _Ready() => _session.Ticked += Listen;

    public override void _ExitTree() => _session.Ticked -= Listen;

    private void Listen(Snapshot snapshot)
    {
        foreach (var message in snapshot.Events.OfType<RadioEvent>())
        {
            var sender = snapshot.Soldiers.FirstOrDefault(soldier => soldier.Id == message.SoldierId);
            if (sender.Id != message.SoldierId || !_names.TryGetValue(sender.SquadId, out var name) || Allies.NameOf(_session, sender.SquadId) is not null) continue;
            var isToSquad = message.ToSquad is not null;
            if (!RadioWeights.IsWorthReading(message.Text, isToSquad)) continue;
            var text = RadioWeights.ToRead(message.Text);
            _digest.Add(snapshot.Tick * Simulation.TickSeconds, sender.SquadId, name, message.ToSquad, text, RadioWeights.Of(text, isToSquad));
        }
        if (snapshot.Operation is { } operation)
            foreach (var news in snapshot.Events.OfType<NewsEvent>().Where(news => OperationText.IsUrgent(news.News)))
                _digest.Add(snapshot.Tick * Simulation.TickSeconds, null, "Lage", null, OperationText.InShort(news, operation), RadioWeight.Urgent, news);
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
                _list.AddChild(line = _lines[entry] = new RadioLine(entry, text, _pick, _show));
            }
            line.Update();
            line.Modulate = new Color(1, 1, 1, time - entry.Time > (entry.Weight == RadioWeight.Urgent ? RadioDigest.SecondsToRead(entry.Weight) : SecondsUntilFaint) ? FaintShare : 1);
        }
        var lines = _digest.Entries.Select(entry => _lines[entry]).ToList();
        // What is said again after a while comes down to the latest.
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].GetIndex() != i) _list.MoveChild(lines[i], i);
        var fitting = LeftEdge.Fitting([.. lines.Select(line => line.GetCombinedMinimumSize().Y)], Room);
        for (var i = 0; i < lines.Count; i++) lines[i].Visible = i >= lines.Count - fitting;
    }
}
