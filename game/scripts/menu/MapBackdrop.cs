using System;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A map drawn in lines on which small battles play themselves. Every start and every battle
/// shows another piece of the map, turned another way.
/// </summary>
public partial class MapBackdrop : Control
{
    private const double FadeSeconds = 1.6;

    /// <summary>Where on the screen the battle takes place: to the right of the menu.</summary>
    private static readonly Vector2 Focus = new(0.69f, 0.54f);

    private Task<Skirmish> _next = Prepare();
    private Stage? _stage;
    private bool _isLeaving;

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), MenuStyle.Paper);

    public override void _Process(double delta)
    {
        if (_stage is null)
        {
            if (_next.IsCompleted) Enter(_next.Result);
        }
        else if (_stage.IsOver && !_isLeaving)
        {
            _isLeaving = true;
            var fade = CreateTween();
            fade.TweenProperty(_stage, "modulate:a", 0, FadeSeconds);
            fade.TweenCallback(Callable.From(() =>
            {
                _stage.QueueFree();
                _stage = null;
                _isLeaving = false;
            }));
        }
    }

    private void Enter(Skirmish skirmish)
    {
        _next = Prepare();
        _stage = new Stage(skirmish) { Modulate = Colors.Transparent };
        AddChild(_stage);
        _stage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        CreateTween().TweenProperty(_stage, "modulate", Colors.White, FadeSeconds);
    }

    /// <summary>Setting up a battle takes a moment, so it happens beside the menu.</summary>
    private static Task<Skirmish> Prepare()
    {
        var seed = (uint)Random.Shared.Next();
        return Task.Run(() => new Skirmish(seed));
    }

    /// <summary>One battle with the land it takes place on.</summary>
    private partial class Stage(Skirmish skirmish) : Control
    {
        private const float MetresAcross = 165;
        private const float MetresDown = 93;

        private readonly int _quarterTurns = Random.Shared.Next(4);
        private MapLand _land = null!;
        private MapTroops _troops = null!;
        private Houses _houses = null!;

        public bool IsOver => skirmish.IsOver;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            _land = new MapLand(skirmish.Simulation.Map, showsHouses: false);
            _troops = new MapTroops(skirmish);
            AddChild(_land);
            AddChild(_troops);
            // Haze behind the name and the menu keeps them readable without a box.
            AddHaze(new Vector2(1020, 470), MenuStyle.Fade(MenuStyle.Paper, [0, 0.86f, 1], [0.95f, 0.92f, 0], Vector2.Zero, Vector2.Right, radial: true));
            AddHaze(new Vector2(660, 0), MenuStyle.Fade(MenuStyle.Paper, [0, 0.5f, 1], [0.95f, 0.88f, 0], Vector2.Zero, Vector2.Right));
            _houses = new Houses(skirmish.Simulation.Map);
            AddChild(_houses);
            _houses.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Resized += Place;
            Place();
        }

        private void Place()
        {
            if (Size.X <= 0 || Size.Y <= 0) return;
            var scale = Mathf.Max(Size.X / MetresAcross, Size.Y / MetresDown);
            var view = new Transform2D(_quarterTurns * Mathf.Pi / 2, Vector2.One * scale, 0, Vector2.Zero);
            view.Origin = Size * Focus - view * new Vector2(skirmish.Centre.X, skirmish.Centre.Y);
            _land.Show(view);
            _troops.Show(view);
            _houses.Show(view);
        }

        /// <summary>Lays haze over the upper left corner; without a height it reaches the lower edge.</summary>
        private void AddHaze(Vector2 size, TextureRect haze)
        {
            AddChild(haze);
            haze.SetAnchorsAndOffsetsPreset(size.Y > 0 ? LayoutPreset.TopLeft : LayoutPreset.LeftWide);
            haze.OffsetRight = size.X;
            if (size.Y > 0) haze.OffsetBottom = size.Y;
        }
    }

    /// <summary>The houses lie above the haze, because a black block that fades away within itself looks like a mistake.</summary>
    private partial class Houses(GameMap map) : Control
    {
        private const float FaintInk = 0.07f;

        /// <summary>Where the name and the menu stand. A house that reaches in there is faint as a whole.</summary>
        private static readonly Rect2[] Quiet = [new(0, 0, 940, 320), new(0, 320, 470, 4000)];

        private Transform2D _view;

        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

        public void Show(Transform2D view)
        {
            _view = view;
            QueueRedraw();
        }

        public override void _Draw()
        {
            foreach (var house in map.Buildings)
            {
                var place = _view * new Rect2(house.X, house.Z, house.Width, house.Depth);
                var isInTheWay = System.Array.Exists(Quiet, area => area.Intersects(place));
                DrawRect(place, isInTheWay ? new Color(MenuStyle.Ink, FaintInk) : MenuStyle.Ink);
            }
        }
    }
}
