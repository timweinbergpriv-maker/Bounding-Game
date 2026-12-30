using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>What is heard of men who dig, build and lay mines.</summary>
public partial class BattleSound
{
    /// <summary>In a round of wiring the coil is pulled apart from here on.</summary>
    private const float WirePull = 0.14f;

    /// <summary>While a mine is laid: the hole is dug, the mine set in, its fuse screwed in, and the earth goes back.</summary>
    private const float MineDug = 0.35f, MineSet = 0.52f, MineArmed = 0.70f;

    /// <summary>The part of a round in which the fuse of a found mine is screwed out.</summary>
    private const float FuseFrom = 0.5f, FuseTo = 0.93f;

    private readonly Dictionary<int, double> _strokes = [];
    private readonly Dictionary<int, (Handwork Kind, float Share)> _rounds = [];

    /// <summary>Blows and pulls are heard in the moment in which they are seen.</summary>
    private void HearHandwork()
    {
        foreach (var soldier in session.Current.Soldiers)
        {
            if (soldier.Gesture != Gesture.Digging || army.HandworkOf(soldier.Id) is not { } work)
            {
                _rounds.Remove(soldier.Id);
                continue;
            }
            HearHandwork(soldier, work);
        }
    }

    private void HearHandwork(in SoldierState man, (Handwork Kind, float Share) work)
    {
        var id = man.Id;
        var place = session.Map.ToWorld(man.Position);
        switch (work.Kind)
        {
            case Handwork.Wiring:
                if (HasPassed(WirePull)) Send(_men, Sounds.Wire, place);
                if (BodyPose.WiringBlows.Any(HasPassed)) Send(_men, Sounds.Hammer, place + Vector3.Up);
                break;
            case Handwork.Hammering:
                if (HasPassed(BodyPose.HammeringBlow)) Send(_men, Sounds.Hammer, place + Vector3.Up);
                break;
            case Handwork.LayingMine:
                HearMine(work.Share is >= MineSet and < MineArmed, work.Share is < MineDug or >= MineArmed);
                break;
            case Handwork.Disarming:
                var isFuse = work.Share is >= FuseFrom and < FuseTo;
                HearMine(isFuse, !isFuse);
                break;
        }
        _rounds[id] = work;

        bool HasPassed(float moment)
        {
            if (!_rounds.TryGetValue(id, out var last) || last.Kind != work.Kind) return false;
            return work.Share >= last.Share ? last.Share < moment && moment <= work.Share : last.Share < moment || moment <= work.Share;
        }

        void HearMine(bool isFuse, bool isEarth)
        {
            if (isFuse && IsDue(id, 2, 0.8f)) Send(_men, Sounds.Fuse, place);
            if (isEarth && IsDue(id, 1.1f, 0.7f)) Send(_men, Sounds.Scoop, place);
        }
    }

    /// <summary>The same for spade and sandbags, and for all work that is just out of the picture.</summary>
    private void HearDigging(Snapshot snapshot, in SoldierState soldier)
    {
        if (army.HandworkOf(soldier.Id) is not null) return;
        var place = soldier.Position;
        var site = snapshot.Works.Where(work => work.Progress < 1)
            .OrderBy(work => SimVector.DistanceSquared(place, new SimVector(work.X + 0.5f, work.Z + 0.5f))).FirstOrDefault();
        var (sound, seconds) = site.Kind switch
        {
            WorkKind.Sandbags => (Sounds.Sandbag, 3.2f),
            WorkKind.Wire or WorkKind.TankTrap or WorkKind.DroneNet => (Sounds.Hammer, 1.6f),
            WorkKind.Mine or WorkKind.TankMine => (Sounds.Scoop, 1.3f),
            _ => (Sounds.Dig, 2.1f),
        };
        if (IsDue(soldier.Id, seconds, 1.1f)) Send(_men, sound, session.Map.ToWorld(place));
    }

    /// <summary>Everyone keeps his own pace, and nobody works like a machine.</summary>
    private bool IsDue(int soldier, float seconds, float disorder)
    {
        var isDue = _strokes.TryGetValue(soldier, out var next) && _time >= next;
        if (isDue) _strokes[soldier] = _time + seconds + GD.Randf() * disorder;
        else if (next == 0) _strokes[soldier] = _time + GD.Randf() * 1.5f;
        return isDue;
    }
}
