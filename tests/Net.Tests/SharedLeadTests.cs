using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

/// <summary>Two people on one side share out its squads between them.</summary>
public class SharedLeadTests
{
    private static Table Operation() => new(mode: GameMode.Operation, together: true, opponents: simulation => [new OperationBot(1, simulation.Map)]);

    private static Table Defence() => new(mode: GameMode.Defence, together: true, opponents: simulation => [new WaveBot(1, simulation.Map)]);

    private static Vector2 CentreOf(Table table, int squad) => table.Host.Simulation.Squads.Single(other => other.Id == squad).Centre;

    private static int MenOf(Table table, IEnumerable<int> squads) => table.Host.Simulation.TakeSnapshot(0).Soldiers.Count(soldier => soldier.Player == 0 && squads.Contains(soldier.SquadId));

    [Fact]
    public void Every_squad_follows_exactly_one_of_the_two()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        Assert.True(table.Host.IsShared);
        Assert.True(client.IsShared);
        var all = table.SquadsOf(0);
        Assert.All(all, squad => Assert.NotEqual(table.Host.Leads(squad), client.Leads(squad)));
        var (hosts, guests) = (all.Where(table.Host.Leads).ToList(), all.Where(client.Leads).ToList());
        Assert.NotEmpty(hosts);
        Assert.NotEmpty(guests);
        // About as many men each, whatever the squads are.
        Assert.InRange(MenOf(table, hosts) - MenOf(table, guests), -8, 8);
    }

    [Fact]
    public void In_an_operation_the_guest_starts_with_the_riflemen_and_the_host_with_the_engineers()
    {
        using var table = Operation();
        var client = table.Join();
        table.Run(2);
        var squads = table.Host.Simulation.Squads.Where(squad => squad.Player == 0).ToList();
        Assert.True(client.Leads(squads.Single(squad => squad.Type == SquadType.Rifle).Id));
        Assert.True(table.Host.Leads(squads.Single(squad => squad.Type == SquadType.Engineer).Id));
    }

    [Fact]
    public void Nobody_can_send_the_squads_of_the_other()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        var all = table.SquadsOf(0);
        var (hosts, guests) = (all.First(table.Host.Leads), all.First(client.Leads));
        var (hostsPlace, guestsPlace) = (CentreOf(table, hosts), CentreOf(table, guests));

        // Each tries to send both. Only his own goes.
        client.Send(new MoveCommand([hosts], new Order(hostsPlace + new Vector2(0, 40))));
        table.Host.Send(new MoveCommand([guests, hosts], new Order(hostsPlace + new Vector2(40, 0))));
        table.Run(8);
        Assert.True(Vector2.Distance(CentreOf(table, guests), guestsPlace) < 3, "The squad of the guest followed the host.");
        var moved = CentreOf(table, hosts) - hostsPlace;
        Assert.True(moved.X > 5, "The squad of the host did not follow him.");
        Assert.True(MathF.Abs(moved.Y) < moved.X, "The squad of the host followed the guest.");

        client.Send(new MoveCommand([guests], new Order(guestsPlace + new Vector2(0, 40))));
        table.Run(8);
        Assert.True(CentreOf(table, guests).Y - guestsPlace.Y > 5, "The squad of the guest did not follow him.");
    }

    [Fact]
    public void A_squad_that_is_handed_over_follows_the_other_from_then_on()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        var (changesAtHost, changesAtClient) = (0, 0);
        table.Host.LeadChanged += () => changesAtHost++;
        client.LeadChanged += () => changesAtClient++;
        var all = table.SquadsOf(0);
        var given = all.First(client.Leads);
        var place = CentreOf(table, given);

        // The host cannot give away what is not his.
        table.Host.HandOver([given]);
        table.Run(0.5);
        Assert.True(client.Leads(given));
        Assert.Equal(0, changesAtHost);

        client.HandOver([given, all.First(table.Host.Leads)]);
        table.Run(0.5);
        Assert.True(table.Host.Leads(given));
        Assert.False(client.Leads(given));
        Assert.All(all, squad => Assert.NotEqual(table.Host.Leads(squad), client.Leads(squad)));
        Assert.Equal(1, changesAtHost);
        Assert.Equal(1, changesAtClient);

        table.Host.Send(new MoveCommand([given], new Order(place + new Vector2(40, 0))));
        client.Send(new MoveCommand([given], new Order(place + new Vector2(0, 40))));
        table.Run(8);
        var moved = CentreOf(table, given) - place;
        Assert.True(moved.X > 5 && MathF.Abs(moved.Y) < moved.X, $"The squad went {moved} after it was handed to the host.");

        // And back again.
        table.Host.HandOver([given]);
        table.Run(0.5);
        Assert.True(client.Leads(given));
    }

    [Fact]
    public void A_new_squad_follows_who_ordered_it()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        var before = table.SquadsOf(0);
        var barracks = client.Current.Operation!.Structures.Single(structure => structure.Kind == StructureKind.Barracks && structure.Player == 0);
        var seconds = Balance.Default.Operation.Squads[SquadType.Rifle].Seconds;

        client.Send(new RecruitCommand(barracks.Id, SquadType.Rifle));
        table.Run(0.5);
        table.Host.Send(new RecruitCommand(barracks.Id, SquadType.Rifle));
        table.Run(seconds + 2);
        var first = Assert.Single(table.SquadsOf(0).Except(before));
        Assert.True(client.Leads(first), "The squad the guest ordered follows the host.");
        Assert.False(table.Host.Leads(first));

        table.Run(seconds + 2);
        var second = Assert.Single(table.SquadsOf(0).Except(before).Except([first]));
        Assert.True(table.Host.Leads(second), "The squad the host ordered follows the guest.");
        Assert.False(client.Leads(second));
    }

    [Fact]
    public void Either_may_set_up_a_building_site()
    {
        using var table = Operation();
        var client = table.Join();
        table.Run(2);
        var engineers = table.Host.Simulation.Squads.Single(squad => squad is { Player: 0, Type: SquadType.Engineer });
        Assert.False(client.Leads(engineers.Id));
        var home = client.Current.Operation!.Structures.Single(structure => structure.Kind == StructureKind.Base && structure.Player == 0);
        var place = engineers.Centre;

        // The guest marks the site. The engineers of the host do not go by themselves.
        for (var east = 14; east < 60 && client.Current.Operation!.Structures.Length == table.Host.Current.Operation!.Structures.Length && table.Host.Current.Operation.Structures.Count(structure => structure.Player == 0) == 1; east += 6)
        {
            client.Send(new BuildCommand([engineers.Id], StructureKind.Barracks, new Vector2(home.X + home.Width + east, home.Z)));
            table.Run(0.5);
        }
        Assert.Contains(table.Host.Current.Operation!.Structures, structure => structure.Kind == StructureKind.Barracks && structure.Player == 0);
        table.Run(3);
        Assert.True(Vector2.Distance(table.Host.Simulation.Squads.Single(squad => squad.Id == engineers.Id).Centre, place) < 3, "The engineers of the host followed the guest.");
    }

    [Fact]
    public void Alone_the_host_leads_everything_and_the_guest_gets_his_share_when_he_comes()
    {
        using var table = Defence();
        table.Host.PlaysAlone = true;
        table.Run(3);
        var all = table.SquadsOf(0);
        Assert.False(table.Host.IsShared);
        Assert.All(all, squad => Assert.True(table.Host.Leads(squad)));
        var place = CentreOf(table, all[0]);
        table.Host.Send(new MoveCommand(all, new Order(place + new Vector2(30, 0))));
        table.Run(3);
        Assert.True(CentreOf(table, all[0]).X - place.X > 3);

        var client = table.Join();
        table.Run(2);
        Assert.True(table.Host.IsShared);
        var guests = all.Where(client.Leads).ToList();
        Assert.NotEmpty(guests);
        Assert.All(all, squad => Assert.NotEqual(table.Host.Leads(squad), client.Leads(squad)));

        // He goes, and the host has all of them again. He comes back and finds his own as they were.
        client.Dispose();
        table.Clients.Clear();
        table.Run(2);
        Assert.False(table.Host.IsShared);
        Assert.All(all, squad => Assert.True(table.Host.Leads(squad)));

        var again = table.Join();
        table.Run(2);
        Assert.Equal(guests, all.Where(again.Leads));
        Assert.All(guests, squad => Assert.False(table.Host.Leads(squad)));
    }

    [Fact]
    public void After_a_broken_line_the_guest_still_knows_his_squads()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        var guests = table.SquadsOf(0).Where(client.Leads).ToList();
        table.Cut(client);
        table.Run(2);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.True(client.IsShared);
        Assert.Equal(guests, table.SquadsOf(0).Where(client.Leads));
    }

    [Fact]
    public void A_rematch_shares_out_the_new_squads()
    {
        using var table = Defence();
        var client = table.Join();
        table.Run(2);
        client.HandOver(table.SquadsOf(0));
        table.Run(1);
        // Who gives everything away has nothing left to lead, until he is given something back.
        Assert.DoesNotContain(table.SquadsOf(0), client.Leads);
        Assert.All(table.SquadsOf(0), squad => Assert.True(table.Host.Leads(squad)));

        client.AskForRematch();
        table.Host.AskForRematch();
        table.Run(3);
        var all = table.SquadsOf(0);
        Assert.True(client.IsShared);
        Assert.Contains(all, client.Leads);
        Assert.Contains(all, table.Host.Leads);
        Assert.All(all, squad => Assert.NotEqual(table.Host.Leads(squad), client.Leads(squad)));
    }

    [Fact]
    public void Against_each_other_everyone_leads_his_whole_side()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(2);
        Assert.False(table.Host.IsShared);
        Assert.False(client.IsShared);
        Assert.All(table.SquadsOf(0), squad => Assert.True(table.Host.Leads(squad)));
        Assert.All(table.SquadsOf(1), squad => Assert.True(client.Leads(squad)));
        // Handing over means nothing here.
        client.HandOver(table.SquadsOf(1));
        table.Run(1);
        Assert.Equal(ClientState.Joined, client.State);
        var squad = table.SquadsOf(1)[0];
        var place = CentreOf(table, squad);
        client.Send(new MoveCommand([squad], new Order(place + new Vector2(-30, 0))));
        table.Run(6);
        Assert.True(Vector2.Distance(CentreOf(table, squad), place) > 3);
    }
}
