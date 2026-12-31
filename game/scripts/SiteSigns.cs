using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// A small sign at every position that lies unfinished and that nobody works on any more, on the battlefield and
/// on the map. One click on it has the work go on. At a building of a base the button stands below its name.
/// </summary>
public partial class SiteSigns(IGameSession session, BattleViews views, ArmyView army, Planning planning) : CanvasLayer
{
    /// <summary>Above the ground, so that the tape below can still be seen.</summary>
    private const float SignHeight = 2.4f;

    /// <summary>So long after a click the sign is gone, although the order may still be on its way.</summary>
    private const double AnswerSeconds = 2;

    private readonly Dictionary<(bool IsBuilding, int Id), Sign> _signs = [];
    private double _now;

    /// <summary>True while a click belongs to something else, such as the choice of a place for a building.</summary>
    public Func<bool> IsClickTaken { get; set; } = () => false;

    /// <summary>Where the overlay lies on the screen. No sign stands there.</summary>
    public Func<IReadOnlyList<Rect2>> Overlay { get; set; } = () => [];

    // Above both pictures of the battle, below the overlay.
    public override void _Ready() => Layer = 0;

    public override void _Process(double delta)
    {
        _now += BattleSpeed.Real(delta);
        var wanted = session.CanCommand && !IsClickTaken() ? Sites().ToDictionary(site => site.Key) : [];
        foreach (var key in _signs.Keys.Where(key => !wanted.ContainsKey(key)).ToList())
        {
            // A sign that has been clicked is remembered until the order has arrived.
            if (_signs[key].HiddenUntil > _now) _signs[key].Visible = false;
            else if (_signs.Remove(key, out var old)) old.QueueFree();
        }
        foreach (var site in wanted.Values) Show(site);
    }

    private readonly record struct Site((bool IsBuilding, int Id) Key, string Title, Vector3 Place, OrderTarget Target, bool IsIdle = true);

    private IEnumerable<Site> Sites()
    {
        var waiting = session.Waiting.Select(QueueCommand.Plain).ToList();
        foreach (var plan in session.Current.Planned.Where(work => work.IsIdle).GroupBy(work => work.Plan))
        {
            // During a pause the order stands already, only nobody has heard it yet.
            if (waiting.Exists(command => command is FortifyCommand { Joins: true, From: var at } && plan.Any(work => SimVector.Distance(MiddleOf(work), at) < 0.1f)
                || command is DropWorkCommand drop && plan.Any(work => SimVector.Distance(MiddleOf(work), drop.Place) < 3))) continue;
            var centre = plan.Aggregate(SimVector.Zero, (sum, work) => sum + MiddleOf(work)) / plan.Count();
            // On a piece of it, also where the line runs around a bend.
            var piece = plan.MinBy(work => SimVector.DistanceSquared(MiddleOf(work), centre));
            yield return new Site((false, plan.Key), Words.Of($"Unfertig: {NameOf(piece.Kind)}"), session.Map.ToWorld(MiddleOf(piece)) + Vector3.Up * SignHeight,
                new OrderTarget(TargetKind.WorkSite, MiddleOf(piece)));
        }
        // What goes on at a bridge has no other sign than this, so it stays while they work.
        foreach (var work in session.Current.Bridges.Where(work => work.Progress > 0))
        {
            var bridge = session.Map.Bridges[work.Bridge];
            if (waiting.Exists(command => command is ActCommand { Deed: Deed.Demolish or Deed.Mend } act && act.Target == bridge.Centre)) continue;
            var name = work.Deed == Deed.Mend ? "Behelfsbrücke" : "Sprengladungen";
            var ground = new Vector3(bridge.Centre.X, session.Map.WaterLevel + Bridge.DeckHeight + SignHeight, bridge.Centre.Y);
            yield return new Site((false, -1 - work.Bridge), work.IsIdle ? Words.Of($"Unfertig: {name} {work.Progress * 100:0} %") : Words.Of($"{name} {work.Progress * 100:0} %"),
                ground, new OrderTarget(TargetKind.Bridge, bridge.Centre), work.IsIdle);
        }
        foreach (var structure in session.Current.Operation?.Structures ?? [])
        {
            // One that nobody has begun yet only waits its turn.
            if (!structure.IsWaiting || structure.Built <= 0 || structure.Player != session.Player || TargetOrders.Of(structure) is not { } target) continue;
            if (waiting.Exists(command => command is MoveCommand { Order.Target: var goal } && goal == target.Place)) continue;
            var ground = StructureView.GroundOf(session.Map, structure.X, structure.Z, structure.Width, structure.Depth);
            yield return new Site((true, structure.Id), "", ground + Vector3.Up * (views.IsMap ? 0 : Balance.Default.Operation.Structures[structure.Kind].Height + 1.2f), target);
        }
    }

    private static string NameOf(WorkKind kind) => kind == WorkKind.Foxhole ? "Deckungslöcher" : OrderCard.NameOf(kind);

    private void Show(Site site)
    {
        if (!_signs.TryGetValue(site.Key, out var sign))
        {
            _signs[site.Key] = sign = new Sign();
            sign.Button.Pressed += () => GoOn(site.Key);
            AddChild(sign);
        }
        sign.Target = site.Target;
        sign.Button.Visible = site.IsIdle;
        if (sign.SaysUntil <= _now) sign.Say(site.Title);
        sign.Visible = sign.HiddenUntil <= _now && !views.IsBehind(site.Place);
        if (!sign.Visible) return;
        var foot = views.ToScreen(site.Place);
        var size = sign.GetCombinedMinimumSize();
        // At a building the name stands above this place already.
        var area = new Rect2((foot - new Vector2(size.X / 2, site.Title.Length > 0 ? size.Y : -7)).Round(), size);
        sign.Visible = GetViewport().GetVisibleRect().Intersects(area) && !Overlay().Any(part => part.Intersects(area));
        (sign.Position, sign.Size) = (area.Position, size);
    }

    private void GoOn((bool IsBuilding, int Id) key)
    {
        var sign = _signs[key];
        var own = session.Current.Squads.Where(squad => squad.Player == session.Player && Allies.NameOf(session, squad.Id) is null
            && (session is not ISharedLead { IsShared: true } lead || lead.Leads(squad.Id))).Select(squad => squad.Id).ToHashSet();
        var commands = TargetOrders.GoOn(session.Map, session.Current, session.Player, army.Selected, own, sign.Target);
        if (commands.Length == 0)
        {
            sign.Say(key.IsBuilding || sign.Target.Kind == TargetKind.Bridge ? "Dafür brauchst du Pioniere" : "Kein Trupp kann hier bauen");
            sign.SaysUntil = _now + AnswerSeconds;
            return;
        }
        foreach (var command in commands) planning.Send(command);
        sign.HiddenUntil = _now + AnswerSeconds;
    }

    private static SimVector MiddleOf(PlannedWork work) => new(work.X + 0.5f, work.Z + 0.5f);

    /// <summary>What is unfinished and the button to go on with it.</summary>
    private sealed partial class Sign : PanelContainer
    {
        private readonly Label _title = MenuStyle.BattleText("", 14, MenuStyle.Light, bold: true);
        private bool _hasPlate = true;

        public KeyButton Button { get; } = new KeyButton(new Shortcut("", "", "", Key.None), ["Weiterbauen"]) { Air = 3, IsFramed = true, IsCentred = true }
            .Explain("Die ausgewählten Trupps bauen hier weiter. Können sie das nicht oder ist keiner ausgewählt, übernimmt es der nächste freie Trupp.");

        public OrderTarget Target { get; set; }
        public double HiddenUntil { get; set; }

        /// <summary>So long the title tells why nothing came of a click.</summary>
        public double SaysUntil { get; set; }

        public void Say(string title)
        {
            if (_title.Text != title) _title.Text = title;
            var hasPlate = title.Length > 0;
            if (hasPlate == _hasPlate) return;
            _title.Visible = _hasPlate = hasPlate;
            Dress();
        }

        private void Dress() => AddThemeStyleboxOverride("panel", _hasPlate ? MenuStyle.Plate(MenuStyle.Panel, across: 8, down: 5) : new StyleBoxEmpty());

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            var lines = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            lines.AddThemeConstantOverride("separation", 4);
            _title.HorizontalAlignment = HorizontalAlignment.Center;
            _title.MouseFilter = MouseFilterEnum.Ignore;
            Button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            lines.AddChild(_title);
            lines.AddChild(Button);
            AddChild(lines);
            Dress();
        }
    }
}
