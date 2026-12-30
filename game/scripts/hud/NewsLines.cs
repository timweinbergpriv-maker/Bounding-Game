using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What has just happened in the operation, in a line each below the clock. A line fades after a while. A click on one shows the place.</summary>
/// <param name="show">Takes the player to the place something urgent has happened at.</param>
public partial class NewsLines(IGameSession session, Action<NewsEvent> show) : VBoxContainer
{
    private const int MostLines = 2;
    private const double SecondsShown = 10;
    private const double SecondsUrgent = 20;
    private const double SecondsFading = 2;

    private readonly List<Line> _lines = [];

    private sealed record Line(Label Label, double Seconds)
    {
        public double Age { get; set; }
        public bool IsUrgent => Seconds > SecondsShown;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 2);
        session.Ticked += Listen;
    }

    public override void _ExitTree() => session.Ticked -= Listen;

    public override void _Process(double delta)
    {
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            var line = _lines[i];
            line.Age += delta;
            line.Label.Modulate = new Color(1, 1, 1, (float)Mathf.Clamp((line.Seconds - line.Age) / SecondsFading, 0, 1));
            if (line.Age >= line.Seconds) Remove(line);
        }
    }

    private void Listen(Snapshot snapshot)
    {
        if (snapshot.Operation is not { } operation) return;
        foreach (var news in snapshot.Events.OfType<NewsEvent>())
            Tell(OperationText.Of(news, operation), OperationText.IsAlarm(news.News), OperationText.IsUrgent(news.News) ? news : null);
    }

    /// <summary>Adds a line of news. It need not come from the match itself, but may tell what the other player did.</summary>
    /// <param name="urgent">Set when the player has to look at the place.</param>
    public void Tell(string text, bool isAlarm = false, NewsEvent? urgent = null)
    {
        var label = MenuStyle.BattleText(text, 14, isAlarm ? MenuStyle.Alarm : MenuStyle.Light, bold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        (label.LabelSettings.OutlineSize, label.LabelSettings.OutlineColor) = (8, new Color(MenuStyle.Night, 0.8f));
        if (urgent is not null) label.OnClick(() => show(urgent));
        AddChild(label);
        _lines.Add(new Line(label, urgent is null ? SecondsShown : SecondsUrgent));
        // What is urgent does not go for what is not.
        if (_lines.Count > MostLines) Remove(_lines.Find(line => !line.IsUrgent) ?? _lines[0]);
    }

    private void Remove(Line line)
    {
        line.Label.QueueFree();
        _lines.Remove(line);
    }
}
