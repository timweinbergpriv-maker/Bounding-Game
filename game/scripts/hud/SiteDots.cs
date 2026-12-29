using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A small square for every site of an operation in the colour of its owner. A square that fills up is being taken.</summary>
public partial class SiteDots : Control
{
    private const float Side = 13;
    private const float Gap = 7;

    private readonly int _player;
    private SiteState[] _sites = [];

    public SiteDots(int player)
    {
        _player = player;
        MouseFilter = MouseFilterEnum.Stop;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        this.Explain("Jedes Kästchen ist ein Ort: blau gehört er dir, rot dem Gegner, leer noch niemandem. Wird ein Ort gerade eingenommen, füllt sich das Kästchen.");
    }

    public void Show(SiteState[] sites)
    {
        // Own ones first, those of the enemy last, as with the bars above them.
        _sites = [.. sites.OrderBy(site => site.Owner < 0 ? 1 : site.Owner == _player ? 0 : 2)];
        CustomMinimumSize = new Vector2(_sites.Length * (Side + Gap) - Gap, Side);
        QueueRedraw();
    }

    public override void _Draw()
    {
        for (var i = 0; i < _sites.Length; i++)
        {
            var site = _sites[i];
            var place = new Rect2(i * (Side + Gap), 0, Side, Side);
            if (site.Owner >= 0) DrawRect(place, ColorOf(site.Owner));
            else DrawRect(place.Grow(-0.75f), MenuStyle.FaintLight, false, 1.5f);
            if (site.Taker < 0 || site.Progress is <= 0.01f or >= 1) continue;
            var height = Side * site.Progress;
            DrawRect(new Rect2(place.Position + new Vector2(0, Side - height), Side, height), ColorOf(site.Taker));
        }
    }

    private Color ColorOf(int player) => player == _player ? TacticalSign.Own : TacticalSign.Enemy;
}
