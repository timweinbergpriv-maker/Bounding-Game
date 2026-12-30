using System.Numerics;
using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>Which clicks are taken as the same order given twice.</summary>
public class RepeatGuardTests
{
    private readonly RepeatGuard _guard = new();

    private static MoveCommand Move(float x, Approach? approach = null, params int[] squads) => new(squads.Length > 0 ? squads : [1], new Order(new Vector2(x, 20), Approach: approach));

    [Fact]
    public void The_same_building_clicked_again_and_again_is_ordered_once()
    {
        var sent = Enumerable.Range(0, 6).Count(i => !_guard.IsRepeat(new BuildCommand([2], StructureKind.Barracks, new Vector2(7, 190 + 0.1f * i)), 0.35 * i));

        Assert.Equal(1, sent);
    }

    [Fact]
    public void After_a_while_the_same_order_counts_again()
    {
        Assert.False(_guard.IsRepeat(new StopCommand([1, 2]), 0));
        Assert.True(_guard.IsRepeat(new StopCommand([2, 1]), 0.5));
        Assert.False(_guard.IsRepeat(new StopCommand([1, 2]), 0.5 + RepeatGuard.Seconds));
    }

    [Fact]
    public void The_second_click_that_makes_them_run_counts_and_a_third_does_not_slow_them_down()
    {
        Assert.False(_guard.IsRepeat(Move(50), 0));
        Assert.False(_guard.IsRepeat(Move(50, Approach.Fast), 0.2));
        Assert.True(_guard.IsRepeat(Move(50), 0.4));
        Assert.False(_guard.IsRepeat(Move(50, Approach.Stealthy), 0.6));
    }

    [Fact]
    public void The_same_attack_in_another_way_is_another_order()
    {
        var order = new Order(new Vector2(50, 20), null, null, null, null, null);

        Assert.False(_guard.IsRepeat(new AttackCommand([1], order), 0));
        Assert.True(_guard.IsRepeat(new AttackCommand([1], order), 0.2));
        Assert.False(_guard.IsRepeat(new AttackCommand([1], order, AttackWay.Storm), 0.4));
        Assert.False(_guard.IsRepeat(new AttackCommand([1], order, AttackWay.Fire), 0.6));
        Assert.True(_guard.IsRepeat(new AttackCommand([1], order, AttackWay.Fire), 0.8));
    }

    [Fact]
    public void An_attack_that_waits_in_a_row_of_orders_tells_its_way()
    {
        var order = new Order(new Vector2(50, 20));

        Assert.All(Enum.GetValues<AttackWay>(), way =>
            Assert.Equal(new QueuedStep(StepKind.Attack, (byte)way, order.Target), QueuedSteps.Of(new AttackCommand([1], order, way), order.Target)));
    }

    [Fact]
    public void Another_place_another_squad_and_another_time_are_other_orders()
    {
        Command[] orders = [Move(50), Move(56), Move(56, null, 1, 2), QueueCommand.Of(Move(56, null, 1, 2)), QueueCommand.Of(Move(70, null, 1, 2)), new StopCommand([1, 2])];

        Assert.All(orders, order => Assert.False(_guard.IsRepeat(order, 0)));
        Assert.False(_guard.IsRepeat(QueueCommand.Of(Move(70)), 0.1));
        Assert.True(_guard.IsRepeat(QueueCommand.Of(Move(70)), 0.2));
    }

    [Fact]
    public void What_may_be_wanted_twice_is_never_held_back()
    {
        Command[] wanted = [new RecruitCommand(3, SquadType.Rifle), new ActCommand([1], Deed.Grenade, new Vector2(9, 9)), new ActCommand([1], Deed.Smoke, new Vector2(9, 9))];

        foreach (var command in wanted)
            for (var i = 0; i < 3; i++) Assert.False(_guard.IsRepeat(command, 0.1 * i));
    }
}
