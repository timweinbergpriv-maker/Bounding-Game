using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// An enemy squad of a mission: it comes at its time, goes from place to place and gives up when
/// too few of it are left. How it fights on the way, its leader and his men decide themselves.
/// </summary>
internal sealed record Assault(string Name, SquadType Type, int Men, float At, Vector2 Start, Vector2[] Way)
{
    private const float ArrivedWithin = 16;
    private const float MostSecondsPerLeg = 80;
    private const float SecondsAtPlace = 6;
    private const float LeastStrength = 0.4f;
    private const int Gone = 100;

    private string Leg => $"{Name}/Abschnitt";
    private string Since => $"{Name}/seit";

    public bool HasCome(Stage stage) => stage.Has(Name);

    /// <summary>To be called again and again while the mission runs.</summary>
    public void Update(Stage stage)
    {
        if (!HasCome(stage))
        {
            if (stage.Clock < At) return;
            stage.Add(Name, 1 - stage.Player, Type, Start, MathF.PI, Enumerable.Repeat(new Recruit(null, Experience.Settled), Men).ToArray());
            Send(stage, 0);
            return;
        }
        var leg = stage.Note(Leg);
        if (leg == Gone) return;
        var squad = stage[Name];
        if (squad.Fit.Count() < Men * LeastStrength)
        {
            Withdraw(stage);
            return;
        }
        var seconds = stage.Clock - stage.Note(Since);
        if (leg + 1 >= Way.Length || seconds < SecondsAtPlace) return;
        if (Vector2.Distance(squad.Centre, Way[leg]) < ArrivedWithin || seconds > MostSecondsPerLeg) Send(stage, leg + 1);
    }

    /// <summary>Takes the squad back to where it came from.</summary>
    public void Withdraw(Stage stage)
    {
        if (stage.Note(Leg) == Gone) return;
        stage.Note(Leg, Gone);
        stage.Order(Name, new Order(Start, Approach: Approach.Fast));
    }

    private void Send(Stage stage, int leg)
    {
        stage.Note(Leg, leg);
        stage.Note(Since, (int)stage.Clock);
        stage.Order(Name, new Order(Way[leg], Freedom: Freedom.Free));
    }
}
