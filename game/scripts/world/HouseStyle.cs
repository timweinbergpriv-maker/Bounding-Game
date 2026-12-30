using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What sets the houses of one kind apart: the slope of the roof, the colours and what their walls are made of.</summary>
public sealed record HouseStyle(HouseLook Look, Color Plaster)
{
    /// <summary>Metres that the roof rises for every metre towards the ridge. A flat roof has none.</summary>
    public float Pitch { get; private init; } = 0.84f;

    /// <summary>How far the roof reaches over the walls at the gables, in metres. Houses in a row must not reach into each other.</summary>
    public float GableOverhang { get; private init; } = 0.35f;

    public Color Tiles { get; private init; } = new("a75f43");
    public Color PaleTiles { get; private init; } = new("b7775a");
    public Color Frames { get; private init; } = new("6d5a45");

    /// <summary>Empty for a house without shutters.</summary>
    public Color? Shutters { get; private init; } = new Color("5f6a52");

    /// <summary>Whether the bricks of the walls show everywhere.</summary>
    public bool IsBrick { get; private init; }

    public bool HasChimney { get; private init; } = true;
    public bool IsFlat => Pitch == 0;

    private static readonly Color[] Lime = [new("d8cfba"), new("d3c8ae"), new("cbbfa6")];

    /// <summary>The muted colours of an old town: ochre, brick rose, sage, grey blue, sand, chalk.</summary>
    private static readonly Color[] Town = [new("d2b98a"), new("c79f88"), new("b4b79a"), new("a9b3b5"), new("d9cdb0"), new("cfc9bb"), new("c9ab72"), new("bd8f78")];
    private static readonly Color[] TownShutters = [new("5f6a52"), new("4f5f66"), new("6b4d3c"), new("7d7867")];
    private static readonly Color[] Clay = [new("c2a27a"), new("b89670"), new("cbae88"), new("bfa280")];

    /// <summary>No two roofs next to each other have quite the same age.</summary>
    public static HouseStyle Of(HouseLook look, int number)
    {
        var style = Plain(look, number);
        var age = number * 7 % 5 * 0.07f;
        return style with { Tiles = style.Tiles.Darkened(age), PaleTiles = style.PaleTiles.Darkened(age) };
    }

    private static HouseStyle Plain(HouseLook look, int number) => look switch
    {
        HouseLook.Townhouse => new(look, Town[number * 5 % Town.Length])
        {
            Pitch = 1.05f + number % 3 * 0.1f,
            GableOverhang = 0.06f,
            Frames = new Color("c9c2b2"),
            Shutters = number % 3 == 0 ? null : TownShutters[number % TownShutters.Length],
        },
        HouseLook.Timbered => new(look, new Color("d9d0bc"))
        {
            Pitch = 1.15f,
            GableOverhang = 0.12f,
            Tiles = new Color("96533c"),
            PaleTiles = new Color("a86a50"),
            Shutters = number % 2 == 0 ? new Color("5b4334") : null,
        },
        HouseLook.Church => new(look, new Color("d6cfbf")) { Pitch = 1.3f, GableOverhang = 0.1f, Tiles = new Color("5c5f63"), PaleTiles = new Color("707377"), Shutters = null, HasChimney = false },
        HouseLook.TownHall => new(look, new Color("d5bb8c")) { Pitch = 1.2f, GableOverhang = -0.3f, Frames = new Color("d3ccbc"), Shutters = null },
        HouseLook.Tower => new(look, new Color("b3a88f")) { Pitch = 0.6f, GableOverhang = -0.3f, Shutters = null, HasChimney = false },
        HouseLook.Hall => new(look, new Color("8b6f60")) { Pitch = 0.45f, GableOverhang = 0.15f, IsBrick = true, Tiles = new Color("6c6864"), PaleTiles = new Color("7d7872"), Frames = new Color("4b5250"), Shutters = null },
        HouseLook.Cabin => new(look, new Color("5a4636")) { Pitch = 0.75f, GableOverhang = 0.7f, Tiles = new Color("5d5147"), PaleTiles = new Color("73675b"), Frames = new Color("8a6f52"), Shutters = new Color("6d3f34") },
        HouseLook.Adobe => new(look, Clay[number % Clay.Length]) { Pitch = 0, Frames = new Color("6b5742"), Shutters = number % 3 == 0 ? new Color("54767a") : null, HasChimney = false },
        _ => new(look, Lime[number % Lime.Length]),
    };

    public float RidgeOver(float span) => span / 2 * Pitch;

    /// <summary>
    /// How high the walls are. Bullets stop at the height of the building, which is a little above the eaves.
    /// Where men walk about upstairs they need a ceiling above their heads, and on a roof a parapet in front of them.
    /// </summary>
    public float WallHeight(Building building, float span) => building.HasTerrace ? Building.StoreyHeight + Building.ParapetHeight
        : building.Stairs is not null ? HouseModel.WallsOverUpperFloor
        : Mathf.Max(2.7f, building.Height - span / 2 * Math.Min(Pitch, 0.84f) * 0.35f);
}
