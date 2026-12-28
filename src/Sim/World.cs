namespace Bounding.Sim;

/// <summary>The parts of a running match that soldiers and their actions work with.</summary>
internal sealed class World
{
    public World(GameMap map)
    {
        Map = map;
        Cover = new CoverMap(map);
        Places = new Places(map);
        Navigation = new Navigation(map);
        Perception = new Perception(this);
        Combat = new Combat(this);
    }

    public GameMap Map { get; }
    public CoverMap Cover { get; }
    public Places Places { get; }
    public Navigation Navigation { get; }
    public Perception Perception { get; }
    public Combat Combat { get; }
    public List<Squad> Squads { get; } = [];
    public List<Soldier> Soldiers { get; } = [];

    /// <summary>What happened during the current tick.</summary>
    public List<SimEvent> Events { get; } = [];

    public int Tick { get; set; }

    public static int Ticks(float seconds) => (int)MathF.Round(seconds * Simulation.TicksPerSecond);
}
