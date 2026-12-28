using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What has just happened in the operation, in a line each below the clock. A line fades after a while.</summary>
public partial class NewsLines(IGameSession session) : VBoxContainer
{
    private const int MostLines = 4;
    private const double SecondsShown = 10;
    private const double SecondsFading = 2;

    private readonly List<(Label Line, double Age)> _lines = [];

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
            var (line, age) = _lines[i];
            age += delta;
            _lines[i] = (line, age);
            line.Modulate = new Color(1, 1, 1, (float)Mathf.Clamp((SecondsShown - age) / SecondsFading, 0, 1));
            if (age < SecondsShown) continue;
            line.QueueFree();
            _lines.RemoveAt(i);
        }
    }

    private void Listen(Snapshot snapshot)
    {
        if (snapshot.Operation is not { } operation) return;
        foreach (var news in snapshot.Events.OfType<NewsEvent>())
        {
            var line = MenuStyle.BattleText(OperationText.Of(news, operation), 16, OperationText.IsAlarm(news.News) ? MenuStyle.Alarm : MenuStyle.Light, bold: true);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            AddChild(line);
            _lines.Add((line, 0));
            if (_lines.Count <= MostLines) continue;
            _lines[0].Line.QueueFree();
            _lines.RemoveAt(0);
        }
    }
}
