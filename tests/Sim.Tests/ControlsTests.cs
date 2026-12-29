using System.Reflection;
using System.Text.RegularExpressions;
using Bounding.Game;
using Key = Godot.Key;
using Shortcut = Bounding.Game.Shortcut;

namespace Bounding.Sim.Tests;

/// <summary>Every shortcut has a key and stands in the settings, or a text that names it shows a gap instead of the key.</summary>
public sealed partial class ControlsTests : IDisposable
{
    public ControlsTests() => Controls.Reset();

    public void Dispose() => Controls.Reset();

    [Fact]
    public void Every_shortcut_stands_in_the_settings()
    {
        var made = typeof(Controls).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(Shortcut)).Select(field => (Shortcut)field.GetValue(null)!).ToList();

        Assert.NotEmpty(made);
        Assert.Empty(made.Except(Controls.All).Select(shortcut => shortcut.Id));
        Assert.Equal(Controls.All.Count(), Controls.All.Select(shortcut => shortcut.Id).Distinct().Count());
    }

    [Fact]
    public void Standard_keys_are_there_and_do_not_collide() => AssertEveryoneHasTheirOwnKey();

    [Fact]
    public void Texts_name_only_keys_that_exist()
    {
        foreach (var scenario in ScenarioCatalog.All)
        foreach (var text in scenario.Steps.SelectMany(step => step.Goals.Select(goal => goal.Text).Append(step.Text).Append(step.Hint ?? "")))
        foreach (Match token in KeyToken().Matches(text))
            Assert.True(Controls.Find(token.Groups[1].Value) is not null, $"{scenario.Id} names the unknown key {token.Groups[1].Value}.");
    }

    [Fact]
    public void Taking_a_key_from_another_shortcut_swaps_the_two()
    {
        var other = Controls.Assign(Controls.Stop, Controls.Build.Standard);

        Assert.Same(Controls.Build, other);
        Assert.Equal(Controls.Build.Standard, Controls.Stop.Key);
        Assert.Equal(Controls.Stop.Standard, Controls.Build.Key);
        AssertEveryoneHasTheirOwnKey();
    }

    [Fact]
    public void Nobody_gets_a_key_with_a_fixed_meaning_in_return()
    {
        Controls.Assign(Controls.Chat, Controls.Stop.Standard);

        Assert.True(Controls.IsAllowed(Controls.Stop.Key));
        AssertEveryoneHasTheirOwnKey();
    }

    [Fact]
    public void Old_settings_keep_the_chosen_keys_and_leave_no_shortcut_without_one()
    {
        // The player once put "Stop" on a key that a newer shortcut uses, and an earlier version stored a gap.
        Controls.Restore(new Dictionary<string, Key>
        {
            [Controls.Stop.Id] = Controls.Artillery.Standard,
            [Controls.Recruit.Id] = Key.None,
            [Controls.Build.Id] = Key.None,
            [Controls.ShowPlans.Id] = Controls.Build.Standard,
        });

        Assert.Equal(Controls.Artillery.Standard, Controls.Stop.Key);
        Assert.Equal(Controls.Build.Standard, Controls.ShowPlans.Key);
        Assert.Equal(Controls.Recruit.Standard, Controls.Recruit.Key);
        AssertEveryoneHasTheirOwnKey();
    }

    [Fact]
    public void There_are_spare_keys_even_if_the_player_takes_every_standard_key_of_others()
    {
        foreach (var place in Controls.All.GroupBy(shortcut => shortcut.Place))
        {
            var shortcuts = place.ToList();
            var half = shortcuts.Count / 2;
            Controls.Restore(Enumerable.Range(0, half).Where(i => Controls.IsAllowed(shortcuts[i + half].Standard))
                .ToDictionary(i => shortcuts[i].Id, i => shortcuts[i + half].Standard));
            AssertEveryoneHasTheirOwnKey();
        }
    }

    private static void AssertEveryoneHasTheirOwnKey()
    {
        Assert.Empty(Controls.All.Where(shortcut => shortcut.Key == Key.None).Select(shortcut => shortcut.Id));
        Assert.Empty(Controls.All.GroupBy(shortcut => (shortcut.Place, shortcut.Key)).Where(group => group.Count() > 1)
            .Select(group => string.Join(", ", group.Select(shortcut => shortcut.Id))));
    }

    [GeneratedRegex(@"\{key:(\w+)\}")]
    private static partial Regex KeyToken();
}
