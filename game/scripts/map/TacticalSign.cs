using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The kind of sign, told by the frame: a unit, a single man on foot or an enemy who is only suspected.</summary>
public enum SignFrame
{
    Unit,
    Man,
    Suspected,
}

public enum SignSize
{
    None,
    Team,
    Squad,
}

public enum SignContent
{
    None,
    Infantry,
    Engineer,
    Medic,
    Rifle,
    MachineGun,
    Bandage,
    AntiTank,
    Drone,
    Jammer,
    Mortar,
    Marksman,
    Carrier,
    Tank,
    FightingVehicle,
    AntiAir,
}

/// <summary>
/// A military map symbol after the NATO standard APP-6: own troops in a blue rectangle, enemies in a
/// red diamond, single men in a hexagon. Shapes and proportions follow the standard, where 100 units
/// are the height of a rectangle. The bar below tells how much of the unit can still fight.
/// </summary>
/// <param name="IsLed">
/// False for a unit of the own side that somebody else leads: the other player on that side, or an ally in a mission.
/// It is drawn the other way round, a dark body with frame and content in the colour of the side. Light and dark tell
/// the two apart, whatever colours the sides have and however well someone sees colours.
/// </param>
public readonly record struct TacticalSign(bool IsOwn, SignFrame Frame, SignContent Content, SignSize Size = SignSize.None, float? Strength = null, bool IsLed = true)
{
    public static readonly Color Own = Color.Color8(128, 224, 255);
    public static readonly Color Enemy = Color.Color8(255, 128, 128);

    private static readonly Vector2[] Rectangle = [new(-75, -50), new(75, -50), new(75, 50), new(-75, 50)];
    private static readonly Vector2[] Diamond = [new(0, -72), new(72, 0), new(0, 72), new(-72, 0)];
    private static readonly Vector2[] Hexagon = [new(0, -55), new(55, -30), new(55, 30), new(0, 55), new(-55, 30), new(-55, -30)];

    private static readonly Vector2[][] EngineerLines = [[new(-40, 18), new(-40, -17), new(40, -17), new(40, 18)], [new(0, -17), new(0, 10)]];
    private static readonly Vector2[][] RifleLines = [[new(0, -40), new(0, 40)], [new(-15, -25), new(0, -40), new(15, -25)]];
    private static readonly Vector2[][] MachineGunLines = [.. RifleLines, [new(-20, 40), new(20, 40)], [new(-15, 0), new(15, 0)]];
    private static readonly Vector2[][] LauncherLines = [[new(-18, 34), new(0, -34), new(18, 34)]];
    /// <summary>The wing that stands for aircraft without a crew.</summary>
    private static readonly Vector2[] WingShape = [new(-52, -20), new(0, 4), new(52, -20), new(52, -8), new(0, 26), new(-52, -8)];

    /// <summary>The letters EW for electronic warfare.</summary>
    private static readonly Vector2[][] JammerLines =
        [[new(-10, -24), new(-42, -24), new(-42, 24), new(-10, 24)], [new(-42, 0), new(-16, 0)], [new(4, -24), new(14, 24), new(24, -12), new(34, 24), new(44, -24)]];
    private static readonly Vector2[][] MarksmanLines = [[new(-34, -16), new(-7, -16)], [new(7, -16), new(34, -16)], [new(0, -8), new(0, 26)]];
    private static readonly Vector2[][] MortarLines = [[new(0, 12), new(0, -36)], [new(-13, -22), new(0, -36), new(13, -22)]];
    /// <summary>The rounded box that stands for armour: a track seen from the side.</summary>
    private static readonly Vector2[] TrackLine = [.. Enumerable.Range(0, 25).Select(i =>
    {
        var turn = i * Mathf.Tau / 24;
        return new Vector2(Mathf.Cos(turn) * 20 + (Mathf.Cos(turn) >= 0 ? 22 : -22), Mathf.Sin(turn) * 20);
    }), new(42, 0)];
    /// <summary>A flat arch so wide to either side, from its foot up.</summary>
    private static Vector2[] DomeOf(float wide, float foot, float high) =>
        [.. Enumerable.Range(0, 17).Select(i => new Vector2(-Mathf.Cos(i * Mathf.Pi / 16) * wide, foot - Mathf.Sin(i * Mathf.Pi / 16) * high))];

    private static readonly Vector2[] BandageShape =
        [new(-7, -17), new(7, -17), new(7, -7), new(17, -7), new(17, 7), new(7, 7), new(7, 17), new(-7, 17), new(-7, 7), new(-17, 7), new(-17, -7), new(-7, -7)];

    public static TacticalSign OfSquad(SquadType type, float? strength = null) =>
        new(true, SignFrame.Unit, ContentOf(type), Balance.Default.Squads[type].Size > 5 ? SignSize.Squad : SignSize.Team, strength);

    public static TacticalSign OfEnemies(EnemyGroup group) =>
        new(false, group.IsSeen ? SignFrame.Unit : SignFrame.Suspected, group.IsTypeKnown ? ContentOf(group.Type) : SignContent.None);

    /// <summary>A single man of an own squad.</summary>
    public static TacticalSign OfMan(in SoldierState man, SquadType type) => new(true, SignFrame.Man,
        man.Gear == GearType.Launcher ? SignContent.AntiTank : man.Gear == GearType.Mortar ? SignContent.Mortar : man.Weapon == WeaponType.Marksman ? SignContent.Marksman : man.Weapon == WeaponType.MachineGun ? SignContent.MachineGun : type == SquadType.Medic ? SignContent.Bandage : SignContent.Rifle);

    private static SignContent ContentOf(SquadType type) => type switch
    {
        SquadType.MachineGun => SignContent.MachineGun,
        SquadType.Engineer => SignContent.Engineer,
        SquadType.Medic => SignContent.Medic,
        SquadType.AntiTank => SignContent.AntiTank,
        SquadType.Drone => SignContent.Drone,
        SquadType.Jammer => SignContent.Jammer,
        SquadType.Mortar => SignContent.Mortar,
        SquadType.Marksman => SignContent.Marksman,
        SquadType.Carrier => SignContent.Carrier,
        SquadType.Tank => SignContent.Tank,
        SquadType.FightingVehicle => SignContent.FightingVehicle,
        SquadType.AntiAir => SignContent.AntiAir,
        _ => SignContent.Infantry,
    };

    private Vector2[] Outline => !IsOwn ? Diamond : Frame == SignFrame.Man ? Hexagon : Rectangle;

    /// <summary>The room that the sign takes around its middle, at that height of a rectangle.</summary>
    public Rect2 Bounds(float height)
    {
        var corner = new Vector2(Outline.Max(point => point.X), Outline.Max(point => point.Y));
        float above = Size == SignSize.None ? 0 : 40, below = Strength is null ? 0 : 30;
        var scale = height / 100;
        return new Rect2(new Vector2(-corner.X, -corner.Y - above) * scale, new Vector2(corner.X * 2, corner.Y * 2 + above + below) * scale);
    }

    /// <summary>Draws the sign around a place. The halo is a wide edge that marks a selected unit.</summary>
    public void Draw(CanvasItem canvas, Vector2 place, float height, float alpha = 1, Color? halo = null)
    {
        // Functions inside of a struct cannot reach it by themselves.
        var sign = this;
        var scale = height / 100;
        var dark = new Color(MenuStyle.Ink, alpha);
        // What somebody else leads has its colours the other way round.
        var isHollow = IsOwn && !IsLed;
        var ink = isHollow ? new Color(Own, alpha) : dark;
        float frameLine = Mathf.Max(1.3f, 4 * scale), line = Mathf.Max(1.1f, 3.4f * scale);
        var outline = Move(Outline);
        Vector2[] closed = [.. outline, outline[0]];

        if (halo is { } edge) canvas.DrawPolyline([.. closed, outline[1]], new Color(edge, edge.A * alpha), frameLine + 5, true);
        canvas.DrawColoredPolygon(outline, isHollow ? new Color(MenuStyle.Ink.Lerp(Own, 0.22f), alpha * 0.92f) : new Color(IsOwn ? Own : Enemy, alpha * (Frame == SignFrame.Suspected ? 0.55f : 1)));
        if (Frame == SignFrame.Suspected)
        {
            for (var i = 0; i < outline.Length; i++) canvas.DrawDashedLine(closed[i], closed[i + 1], ink, frameLine, Mathf.Max(2.5f, 12 * scale), true, true);
        }
        else canvas.DrawPolyline([.. closed, outline[1]], ink, frameLine, true);

        DrawContent();
        DrawSize();
        if (Strength is { } strength) DrawStrength(strength);

        Vector2[] Move(Vector2[] shape) => Array.ConvertAll(shape, point => place + point * scale);

        void Lines(params Vector2[][] lines)
        {
            foreach (var points in lines) canvas.DrawPolyline(Move(points), ink, line, true);
        }

        void DrawContent()
        {
            switch (sign.Content)
            {
                case SignContent.Infantry when sign.IsOwn:
                    Lines([new(-75, -50), new(75, 50)], [new(-75, 50), new(75, -50)]);
                    break;
                case SignContent.Infantry:
                    Lines([new(-40, -30), new(40, 30)], [new(-40, 30), new(40, -30)]);
                    break;
                case SignContent.Medic:
                    var (wide, high) = sign.IsOwn ? (75, 50) : (72, 72);
                    Lines([new(0, -high), new(0, high)], [new(-wide, 0), new(wide, 0)]);
                    break;
                case SignContent.Engineer:
                    Lines(EngineerLines);
                    break;
                case SignContent.Rifle:
                    Lines(RifleLines);
                    break;
                case SignContent.MachineGun:
                    Lines(MachineGunLines);
                    break;
                case SignContent.AntiTank when sign.Frame == SignFrame.Man:
                    Lines(LauncherLines);
                    break;
                case SignContent.AntiTank:
                    // From the lower corners to the middle of the upper edge. In a diamond the lines end on its lower sides.
                    var (foot, low, top) = sign.IsOwn ? (75, 50, -50) : (36, 36, -72);
                    Lines([[new(-foot, low), new(0, top), new(foot, low)]]);
                    break;
                case SignContent.Drone:
                    canvas.DrawColoredPolygon(Move(WingShape), ink);
                    break;
                case SignContent.Jammer:
                    Lines(JammerLines);
                    break;
                case SignContent.Marksman:
                    Lines(MarksmanLines);
                    break;
                case SignContent.Mortar:
                    // An arrow that goes up from a circle.
                    Lines(MortarLines);
                    canvas.DrawArc(place + new Vector2(0, 24) * scale, 12 * scale, 0, Mathf.Tau, 20, ink, line, true);
                    break;
                case SignContent.Carrier or SignContent.FightingVehicle:
                    // Infantry in armour.
                    Lines(TrackLine);
                    Lines(sign.IsOwn ? [[new(-75, -50), new(75, 50)], [new(-75, 50), new(75, -50)]] : [[new(-36, -36), new(36, 36)], [new(-36, 36), new(36, -36)]]);
                    // The line on the left stands for the gun.
                    if (sign.Content == SignContent.FightingVehicle) Lines(sign.IsOwn ? [[new(-58, -50), new(-58, 50)]] : [[new(-50, -22), new(-50, 22)]]);
                    break;
                case SignContent.Tank:
                    Lines(TrackLine);
                    break;
                case SignContent.AntiAir:
                    // The dome over whatever it guards, with the box for armour above it.
                    Lines([.. TrackLine.Select(point => point * 0.8f + new Vector2(0, -12))]);
                    Lines([DomeOf(sign.IsOwn ? 75 : 40, sign.IsOwn ? 50 : 32, sign.IsOwn ? 34 : 20)]);
                    break;
                case SignContent.Bandage:
                    canvas.DrawColoredPolygon(Move(BandageShape), ink);
                    break;
            }
        }

        // A crossed circle stands for a team, a dot for a squad.
        void DrawSize()
        {
            if (sign.Size == SignSize.None) return;
            var middle = new Vector2(place.X, outline.Min(point => point.Y) - 20 * scale);
            // On the battlefield the marks stand on no paper, so they get a light edge.
            var light = new Color(MenuStyle.Paper, 0.75f * alpha);
            if (sign.Size == SignSize.Squad)
            {
                var dot = Mathf.Max(2.2f, 7.5f * scale);
                canvas.DrawCircle(middle, dot + 1.2f, light, true, -1, true);
                canvas.DrawCircle(middle, dot, dark, true, -1, true);
                return;
            }
            var radius = Mathf.Max(3, 14 * scale);
            var slash = new Vector2(radius * 1.35f, -radius * 0.68f);
            foreach (var (color, width) in new[] { (light, line + 2), (dark, line) })
            {
                canvas.DrawArc(middle, radius, 0, Mathf.Tau, 20, color, width, true);
                canvas.DrawLine(middle - slash, middle + slash, color, width, true);
            }
        }

        void DrawStrength(float share)
        {
            var bar = new Rect2(outline[0].X, outline.Max(point => point.Y) + 5 * scale, outline[1].X - outline[0].X, Mathf.Max(3, 18 * scale));
            var color = share > 0.75f ? new Color("3fc15a") : share > 0.4f ? new Color("ffd83d") : new Color("ff3b30");
            canvas.DrawRect(bar, dark);
            canvas.DrawRect(bar.Grow(-1), new Color(color, alpha));
        }
    }
}
