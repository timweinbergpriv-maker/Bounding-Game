using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Flat roofs that men walk on: how such a house is built, what is seen from up there, and who gets at the men on it.</summary>
public class RoofTerraceTests
{
    private const float Deck = Building.StoreyHeight;

    private static (GameMap Map, Building House) Clay(bool hasFlatRoof = true, int width = 11, float height = 4.5f)
    {
        var map = new GameMap(200, 120);
        var house = Houses.Plan(100, 55, width, 8, height, 1, 0, hasFlatRoof: hasFlatRoof);
        map.AddBuilding(house);
        return (map, house);
    }

    private static Vector3 Above(GameMap map, Vector2 place, float height) => new(place.X, map.HeightAt(place) + height, place.Y);

    /// <summary>The middle of a cell of the parapet on the side that looks along +X, over a window, and of the cell of the roof behind it.</summary>
    private static (Vector2 Post, Vector2 Behind) EastPost(Building house)
    {
        var opening = house.Openings.First(o => o.Storey == 1 && o.X == house.X + house.Width - 1 && house.UpstairsAt(o.X, o.Z) == Terrain.Window);
        return (new(opening.X + 0.5f, opening.Z + 0.5f), new(opening.X - 0.5f, opening.Z + 0.5f));
    }

    [Fact]
    public void A_low_house_with_a_flat_roof_gets_stairs_up_to_it_and_a_parapet_round_it()
    {
        var (_, house) = Clay();
        Assert.True(house.HasTerrace);
        Assert.NotNull(house.Stairs);
        Assert.Equal(Deck + Building.ParapetHeight, house.Height);
        // A place to fire from over every window below, and nowhere else.
        var below = house.Openings.Where(o => o is { Storey: 0, Kind: OpeningKind.Window } && house.Outward(o.X, o.Z) != (0, 0)).Select(o => (o.X, o.Z)).ToHashSet();
        var above = house.Openings.Where(o => o.Storey == 1).Select(o => (o.X, o.Z)).ToHashSet();
        Assert.NotEmpty(above);
        Assert.Equal(below, above);
        // The wall between the rooms ends under the roof: up there it is one floor.
        Assert.NotEmpty(house.InnerWalls);
        Assert.All(house.InnerWalls, wall => Assert.Equal(Terrain.Floor, house.UpstairsAt(wall.X, wall.Z)));
        Assert.Single(house.UpperRooms());
    }

    [Fact]
    public void A_high_house_a_pitched_roof_and_a_house_too_small_for_stairs_stay_as_they_were()
    {
        var (_, high) = Clay(height: 6.5f);
        Assert.False(high.HasTerrace);
        Assert.Equal(6.5f, high.Height);
        Assert.NotNull(high.Stairs);

        var (_, pitched) = Clay(hasFlatRoof: false);
        Assert.False(pitched.HasTerrace);
        Assert.Null(pitched.Stairs);
        Assert.Equal(4.5f, pitched.Height);

        var hut = Houses.Plan(100, 55, 4, 4, 4, 1, 0, hasFlatRoof: true);
        Assert.False(hut.HasTerrace);
        Assert.Null(hut.Stairs);
        Assert.Equal(1, hut.Storeys);
        Assert.Equal(4, hut.Height);
    }

    [Fact]
    public void The_other_half_of_a_mirrored_map_has_the_same_roofs()
    {
        var (_, house) = Clay();
        var turned = Houses.Turned(house, 200, 120);
        Assert.True(turned.HasTerrace);
        Assert.Equal(house.Height, turned.Height);
        Assert.NotNull(turned.Stairs);
    }

    [Fact]
    public void Over_the_parapet_a_man_sees_and_is_seen_and_below_it_he_is_hidden()
    {
        var (map, house) = Clay();
        var (post, _) = EastPost(house);
        var outside = Above(map, new(post.X + 40, post.Y), 1.5f);
        // Kneeling at the parapet he looks over it, and his head shows.
        Assert.True(Trace.Visibility(map, Above(map, post, Deck + 1.0f), outside) > 0.9f);
        Assert.True(Trace.Visibility(map, outside, Above(map, post, Deck + 1.0f)) > 0.9f);
        // What is lower than the parapet nobody on the ground sees or hits.
        Assert.Equal(0, Trace.Visibility(map, outside, Above(map, post, Deck + 0.6f)));
        Assert.True(Trace.Reach(map, outside, Above(map, post, Deck + 0.6f), () => true) < 1);
        // That goes for a man who lies anywhere on the roof.
        var middle = new Vector2(house.X + house.Width / 2 + 0.5f, house.Z + 2.5f);
        Assert.Equal(Terrain.Floor, house.UpstairsAt((int)middle.X, (int)middle.Y));
        Assert.Equal(0, Trace.Visibility(map, outside, Above(map, middle, Deck + 0.4f)));
        // Standing up there he is in plain view, from the side he does not look to as well.
        Assert.True(Trace.Visibility(map, outside, Above(map, middle, Deck + 1.6f)) > 0.9f);
        Assert.True(Trace.Visibility(map, Above(map, new(house.X - 40, post.Y), 1.5f), Above(map, middle, Deck + 1.6f)) > 0.9f);
    }

    [Fact]
    public void Nothing_is_over_the_roof_and_the_roof_is_over_the_rooms()
    {
        var (map, house) = Clay();
        var middle = new Vector2(house.X + house.Width / 2 + 0.5f, house.Z + 2.5f);
        // From higher up, as from a window across the street or from a drone, a man lying on the roof is seen.
        var high = Above(map, new(middle.X + 25, middle.Y), 9);
        Assert.True(Trace.Visibility(map, high, Above(map, middle, Deck + 0.3f)) > 0.9f);
        // The room below stays closed to it, and to the man on the roof.
        Assert.Equal(0, Trace.Visibility(map, high, Above(map, middle, 1)));
        Assert.Equal(0, Trace.Visibility(map, Above(map, middle, Deck + 1), Above(map, middle + new Vector2(1, 1), 1)));

        // Under the roof of a house that has none to walk on nobody is seen from above.
        var (plain, _) = Clay(hasFlatRoof: false);
        Assert.Equal(0, Trace.Visibility(plain, high, Above(plain, middle, 1)));
    }

    [Fact]
    public void A_squad_that_holds_the_house_mans_the_parapet_and_nobody_kneels_in_the_open_behind_it()
    {
        var (map, house) = Clay();
        var simulation = new Simulation(map, 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(80, 59), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(105.5f, 59.5f))));
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++) simulation.Step();

        var up = squad.Members.Where(man => man.Storey > 0).ToList();
        Assert.NotEmpty(up);
        Assert.All(up, man =>
        {
            Assert.Equal(Deck, man.Lift, 0.05f);
            Assert.Equal(Terrain.Window, house.UpstairsAt((int)MathF.Floor(man.Position.X), (int)MathF.Floor(man.Position.Y)));
        });
        Assert.Contains(squad.Members, man => man.Storey == 0 && map.HouseAt(man.Position) == house);
    }

    [Fact]
    public void In_a_fight_the_men_cross_the_roof_bent_double_below_the_parapet()
    {
        var (map, house) = Clay();
        var simulation = new Simulation(map, 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(80, 59), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(105.5f, 59.5f))));
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++) simulation.Step();
        var up = squad.Members.Where(man => man.Storey > 0).ToList();
        var places = up.ToDictionary(man => man.Id, man => man.Position);

        // Told to look the other way under fire, they change sides up there.
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(105.5f, 59.5f), MathF.PI)));
        var crossing = 0;
        for (var i = 0; i < 40 * Simulation.TicksPerSecond; i++)
        {
            squad.LastUnderFireTick = simulation.World.Tick;
            simulation.Step();
            foreach (var man in squad.Members.Where(man => man is { Storey: > 0, Climbed: null } && man.Velocity.Length() > 0.3f))
            {
                if (house.UpstairsAt((int)MathF.Floor(man.Position.X), (int)MathF.Floor(man.Position.Y)) != Terrain.Floor) continue;
                crossing++;
                Assert.True(man.TopHeight < Building.ParapetHeight, $"{man.Stance} {man.TopHeight}");
            }
        }
        Assert.True(crossing > 0);
        Assert.Contains(up, man => Vector2.Distance(man.Position, places[man.Id]) > 3);
    }

    [Fact]
    public void What_is_fired_at_the_men_a_storey_higher_or_lower_hardly_holds_a_man_down()
    {
        float Pressed(bool isUp, float aimHeight, bool hasFlatRoof = true)
        {
            var (map, house) = Clay(hasFlatRoof, height: hasFlatRoof ? 4.5f : 6.5f);
            var simulation = new Simulation(map, 1);
            var (post, _) = EastPost(house);
            var man = simulation.AddSquad(1, SquadType.Rifle, new(60, 100), 0).Members[1];
            (man.Position, man.Storey) = (post, isUp ? 1 : 0);
            var shooter = simulation.AddSquad(0, SquadType.Rifle, new(post.X + 60, post.Y), MathF.PI).Members[1];
            for (var round = 0; round < 4; round++) simulation.World.Combat.Fire(shooter, Above(map, post, aimHeight), 0);
            return man.Condition.Suppression;
        }

        // The man at the window below: rounds for the parapet over him against rounds for his window.
        var (own, over) = (Pressed(isUp: false, aimHeight: 1.0f), Pressed(isUp: false, aimHeight: Deck + 1.0f));
        Assert.True(own > 0);
        Assert.True(over < 0.3f * own, $"Unten: auf sein Fenster {own}, auf die Brüstung über ihm {over}.");
        // The man at the parapet: rounds for the window under him against rounds for him.
        var (atHim, under) = (Pressed(isUp: true, aimHeight: Deck + 1.0f), Pressed(isUp: true, aimHeight: 1.0f));
        Assert.True(atHim > 0);
        Assert.True(under < 0.3f * atHim, $"Oben: auf ihn {atHim}, auf das Fenster unter ihm {under}.");
        // The same holds between the two storeys of a high house.
        var (lower, higher) = (Pressed(isUp: false, aimHeight: 1.0f, hasFlatRoof: false), Pressed(isUp: false, aimHeight: Deck + 1.0f, hasFlatRoof: false));
        Assert.True(higher < 0.3f * lower, $"Hohes Haus unten: auf sein Fenster {lower}, auf das Fenster über ihm {higher}.");
    }

    [Fact]
    public void A_drone_sees_the_men_on_the_roof_and_not_those_under_it()
    {
        var (map, house) = Clay();
        var simulation = new Simulation(map, 5);
        var middle = new Vector2(house.X + house.Width / 2 + 0.5f, house.Z + 2.5f);
        Assert.True(simulation.World.Drones.Openness(middle, storey: 1) > 0.9f);
        Assert.Equal(0, simulation.World.Drones.Openness(middle));

        var (plain, _) = Clay(height: 6.5f);
        Assert.Equal(0, new Simulation(plain, 5).World.Drones.Openness(middle, storey: 1));
    }
}
