using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What only some kinds of houses have: beams, logs, towers, stepped gables and flat roofs.</summary>
public partial class HouseModel
{
    private static readonly Color Beams = new("4a372b");

    /// <summary>Lets something upright begin and end at the cuts where the house can be opened.</summary>
    private void Upright(float low, float high, Action<MeshSketch, float, float> build)
    {
        while (low < high - 0.01f)
        {
            var end = high;
            if (layout is not null)
                foreach (var cut in new[] { CutHeight, UpperFloor, UpperCut })
                    if (cut > low + 0.001f && cut < end) end = cut;
            build(SliceAt(low).Wood, low, end);
            low = end;
        }
    }

    /// <summary>What lies on the outside of a wall. The place of the sketches is the wall already.</summary>
    private void DressWall(float width, Opening[] openings)
    {
        if (style.Look == HouseLook.Timbered) AddFrame(width, openings);
        else if (style.Look == HouseLook.Cabin) AddLogs(width, openings);
        else if (style.Look == HouseLook.Adobe) AddBeamEnds(width);
        else if (style.Look is HouseLook.TownHall or HouseLook.Townhouse or HouseLook.Church) AddCornice(width);
    }

    /// <summary>Posts, rails and braces between the panels. Every second house has a ground floor of stone.</summary>
    private void AddFrame(float width, Opening[] openings)
    {
        const float wide = 0.17f, proud = 0.05f;
        var foot = seed % 2 == 0 ? 0.15f : UpperFloor - 0.35f;
        var isStone = foot > 1;
        var head = wallHeight - 0.1f;
        var posts = new SortedSet<float> { wide / 2, width - wide / 2 };
        foreach (var o in openings)
        {
            if (o.Top <= foot || o.IsBreach) continue;
            posts.Add(Mathf.Clamp(o.Left - 0.1f, wide / 2, width - wide / 2));
            posts.Add(Mathf.Clamp(o.Right + 0.1f, wide / 2, width - wide / 2));
        }
        float[] fixedPosts = [.. posts];
        for (var i = 0; i + 1 < fixedPosts.Length; i++)
        {
            var gap = fixedPosts[i + 1] - fixedPosts[i];
            if (IsAcrossOpening(fixedPosts[i], fixedPosts[i + 1], foot, head)) continue;
            var parts = Mathf.CeilToInt(gap / 1.25f);
            for (var part = 1; part < parts; part++) posts.Add(fixedPosts[i] + gap * part / parts);
        }
        float[] xs = [.. posts];
        foreach (var x in xs)
            Upright(foot, head, (wood, low, high) =>
            {
                if (IsBroken(x, low, high)) return;
                Tint(wood);
                wood.Box(new Vector3(x, (low + high) / 2, 0), new Vector3(wide, high - low, proud * 2));
            });
        foreach (var y in isStone ? new[] { foot, head } : [foot, UpperFloor - 0.25f, head]) Rail(0, width, y, 0.2f);
        for (var i = 0; i + 1 < xs.Length; i++)
        {
            foreach (var (low, high) in isStone ? new[] { (foot, head) } : [(foot, UpperFloor - 0.25f), (UpperFloor - 0.25f, head)])
            {
                if (IsAcrossOpening(xs[i], xs[i + 1], low, high)) continue;
                var isEdge = i == 0 || i + 2 == xs.Length;
                if (isEdge) Brace(xs[i], xs[i + 1], low, high, i == 0);
                else Rail(xs[i], xs[i + 1], (low + high) / 2, 0.13f);
            }
        }

        void Tint(MeshSketch wood) => wood.Paint = Beams.Lightened(_random.NextSingle() * 0.08f);

        void Rail(float from, float to, float y, float thick)
        {
            // Never through a door or a window.
            var at = from;
            foreach (var o in Array.FindAll(openings, o => o.Bottom < y + thick / 2 && o.Top > y - thick / 2 && o.Right > from && o.Left < to))
            {
                Piece(at, o.Left);
                at = o.Right;
            }
            Piece(at, to);

            void Piece(float left, float right)
            {
                if (right - left < 0.1f) return;
                var wood = SliceAt(y - thick / 2).Wood;
                Tint(wood);
                wood.Box(new Vector3((left + right) / 2, y, 0), new Vector3(right - left, thick, proud * 1.8f));
            }
        }

        void Brace(float left, float right, float low, float high, bool leansRight)
        {
            var (from, to) = leansRight ? (right, left) : (left, right);
            Upright(low, high, (wood, bottom, top) =>
            {
                Tint(wood);
                float At(float y) => Mathf.Lerp(to, from, (high - y) / (high - low));
                wood.Beam(new Vector3(At(bottom), bottom, 0), new Vector3(At(top), top, 0), proud * 1.6f, 0.14f);
            });
        }

        bool IsAcrossOpening(float left, float right, float low, float high) =>
            Array.Exists(openings, o => o.Left < right - 0.02f && o.Right > left + 0.02f && o.Bottom < high && o.Top > low);
        bool IsBroken(float x, float low, float high) => Array.Exists(openings, o => o.IsBreach && x > o.Left && x < o.Right && low < o.Top);
    }

    private void AddLogs(float width, Opening[] openings)
    {
        const float thick = 0.25f;
        for (var y = 0.35f; y < wallHeight; y += thick * 0.96f)
        {
            // The ends reach over the corners.
            var at = -0.22f;
            foreach (var o in Array.FindAll(openings, o => o.Bottom < y + 0.08f && o.Top > y - 0.08f))
            {
                Log(at, o.Left);
                at = o.Right;
            }
            Log(at, width + 0.22f);

            void Log(float from, float to)
            {
                if (to - from < 0.1f) return;
                var wood = SliceAt(y - thick / 2).Wood;
                wood.Paint = style.Plaster.Lightened(0.05f + _random.NextSingle() * 0.14f);
                wood.Rod(new Vector3(from, y, 0), new Vector3(to, y, 0), thick / 2, 6);
            }
        }
        var stones = _low.Walls;
        stones.Paint = new Color("8b877d");
        stones.Box(new Vector3(width / 2, -0.3f, 0.02f), new Vector3(width + 0.3f, 1.1f, 0.3f));
        stones.Paint = style.Plaster;
    }

    /// <summary>The ceiling beams of a clay house show in its walls.</summary>
    private void AddBeamEnds(float width)
    {
        for (var x = 0.7f; x < width - 0.4f; x += 0.95f)
        {
            _top.Wood.Paint = style.Frames.Lightened(_random.NextSingle() * 0.15f);
            _top.Wood.Rod(new Vector3(x, wallHeight - 0.35f, -0.1f), new Vector3(x, wallHeight - 0.35f, 0.32f), 0.07f, 6);
        }
    }

    private void AddCornice(float width)
    {
        var stone = _top.Wood;
        stone.Paint = style.Plaster.Lightened(0.25f);
        stone.Box(new Vector3(width / 2, wallHeight - 0.12f, 0.02f), new Vector3(width, 0.2f, 0.16f));
        if (style.Look == HouseLook.Church) return;
        // A band between the floors.
        SliceAt(UpperFloor - 0.2f).Wood.Paint = style.Plaster.Lightened(0.25f);
        SliceAt(UpperFloor - 0.2f).Wood.Box(new Vector3(width / 2, UpperFloor - 0.15f, 0), new Vector3(width, 0.14f, 0.1f));
    }

    private void AddFlatRoof()
    {
        const float parapet = 0.55f, thick = 0.34f;
        var clay = _top.Walls;
        _top.Wood.Paint = style.Plaster.Darkened(0.04f + seed % 4 * 0.04f);
        _top.Wood.Box(new Vector3(0, wallHeight - 0.02f, 0), new Vector3(length - 0.1f, 0.16f, span - 0.1f));
        clay.Paint = style.Plaster;
        // Worn unevenly, and with a gap where the rain runs off.
        foreach (var side in new[] { -1, 1 })
        {
            Edge(new Vector3(-length / 2, 0, side * (span / 2 - thick / 2)), new Vector3(length / 2, 0, side * (span / 2 - thick / 2)));
            Edge(new Vector3(side * (length / 2 - thick / 2), 0, -span / 2), new Vector3(side * (length / 2 - thick / 2), 0, span / 2));
        }
        // A little room over the stairs, seen on most roofs of such towns.
        if (seed % 3 == 0 && length > 7)
        {
            var side = seed % 2 == 0 ? 1 : -1;
            clay.Box(new Vector3(side * (length / 2 - 1.5f), wallHeight + 0.95f, -span / 2 + 1.5f), new Vector3(2.6f, 1.9f, 2.6f));
            _top.Wood.Paint = Dark;
            _top.Wood.Box(new Vector3(side * (length / 2 - 1.5f), wallHeight + 0.85f, -span / 2 + 2.81f), new Vector3(0.8f, 1.5f, 0.04f));
        }

        void Edge(Vector3 from, Vector3 to)
        {
            var steps = Mathf.CeilToInt(from.DistanceTo(to) / 1.6f);
            for (var i = 0; i < steps; i++)
            {
                var high = parapet - _random.NextSingle() * 0.12f;
                if (_random.NextSingle() < damage) high *= 0.4f;
                Vector3 a = from.Lerp(to, (float)i / steps), b = from.Lerp(to, (float)(i + 1) / steps);
                var size = (b - a).Abs() + new Vector3(a.X == b.X ? thick : 0, high, a.Z == b.Z ? thick : 0);
                clay.Box((a + b) / 2 + Vector3.Up * (wallHeight + high / 2), size);
            }
        }
    }

    /// <summary>What only one house in town has on its roof.</summary>
    private void AddTower()
    {
        if (style.Look == HouseLook.Tower) Turret(new Vector3(0, wallHeight - 0.3f, 0), span - 0.05f, RidgeHeight + 1.6f, 4.6f, isClock: false);
        else if (style.Look == HouseLook.Hall && length > 25) AddStack();
        else if (style.Look == HouseLook.TownHall)
        {
            foreach (var side in new[] { -1, 1 }) AddSteps(side);
            // A turret with the bell, in the middle of the ridge.
            Turret(new Vector3(0, wallHeight + RidgeHeight - 0.9f, 0), 1.7f, 3.2f, 2.6f, isClock: length > 14);
        }
        else if (style.Look == HouseLook.Church)
        {
            var side = Mathf.Min(span * 0.5f, 6);
            Turret(new Vector3(-length / 2 + side / 2 + 0.05f, wallHeight - 0.3f, 0), side, RidgeHeight + 4.5f, 8.5f, isClock: true);
        }
    }

    private void Turret(Vector3 foot, float wide, float tall, float spire, bool isClock)
    {
        var (walls, wood) = (_top.Walls, _top.Wood);
        walls.Paint = style.Plaster;
        walls.Box(foot + Vector3.Up * tall / 2, new Vector3(wide, tall, wide));
        wood.Paint = style.Plaster.Lightened(0.25f);
        wood.Box(foot + Vector3.Up * tall, new Vector3(wide + 0.3f, 0.22f, wide + 0.3f));
        var bell = Mathf.Min(1.7f, tall * 0.4f);
        for (var i = 0; i < 4; i++)
        {
            var turn = new Transform3D(new Basis(Vector3.Up, i * Mathf.Pi / 2), foot);
            wood.Place = turn;
            wood.Paint = Dark;
            foreach (var x in wide > 3 ? new[] { -wide * 0.18f, wide * 0.18f } : [0f])
                wood.Box(new Vector3(x, tall - bell * 0.65f - 0.15f, wide / 2 + 0.01f), new Vector3(wide * 0.22f, bell, 0.05f));
            if (!isClock || wide < 3) continue;
            wood.Paint = new Color("e3dcc8");
            wood.Rod(new Vector3(0, tall - bell - 1.6f, wide / 2), new Vector3(0, tall - bell - 1.6f, wide / 2 + 0.08f), 0.8f, 20);
            wood.Paint = Dark;
            wood.Beam(new Vector3(0, tall - bell - 1.6f, wide / 2 + 0.1f), new Vector3(0, tall - bell - 1.0f, wide / 2 + 0.1f), 0.07f, 0.04f);
            wood.Beam(new Vector3(0, tall - bell - 1.6f, wide / 2 + 0.1f), new Vector3(0.36f, tall - bell - 1.75f, wide / 2 + 0.1f), 0.07f, 0.04f);
        }
        wood.Place = Transform3D.Identity;
        // The spire: eight sides, bent outwards at the foot.
        var sides = style.Look == HouseLook.Tower ? 4 : 8;
        wood.Paint = style.Look == HouseLook.Church ? new Color("4f5a57") : style.Look == HouseLook.Tower ? style.Tiles : new Color("5f7a6d");
        var eaves = wide * (sides == 4 ? 0.8f : 0.72f);
        var top = foot + Vector3.Up * (tall + spire);
        Vector3 Corner(int i, float radius, float above) => foot + new Vector3(Mathf.Cos((i + 0.5f) * Mathf.Tau / sides) * radius, tall + above, Mathf.Sin((i + 0.5f) * Mathf.Tau / sides) * radius);
        for (var i = 0; i < sides; i++)
        {
            Vector3 a = Corner(i, eaves, 0.1f), b = Corner(i + 1, eaves, 0.1f), c = Corner(i, eaves * 0.6f, spire * 0.24f), d = Corner(i + 1, eaves * 0.6f, spire * 0.24f);
            wood.Quad(a, b, d, c);
            wood.Triangle(top, c, d);
        }
        wood.Paint = new Color("a08a4a");
        wood.Rod(top + Vector3.Down * 0.2f, top + Vector3.Up * 1.1f, 0.05f, 6);
        wood.Beam(top + new Vector3(-0.35f, 0.7f, 0), top + new Vector3(0.35f, 0.7f, 0), 0.08f, 0.08f);
    }

    /// <summary>The smokestack of a factory.</summary>
    private void AddStack()
    {
        var foot = new Vector3(length * 0.3f, wallHeight, -span * 0.2f);
        var sketch = new MeshSketch { Paint = style.Plaster };
        const float tall = 17;
        sketch.Tube([foot, foot + Vector3.Up * tall, foot + Vector3.Up * (tall + 0.5f), foot + Vector3.Up * (tall + 0.9f)], [1.15f, 0.75f, 0.92f, 0.92f], 14);
        _top.Node.AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Plaster(1.6f, seed)) });
        _top.Wood.Paint = Dark.Darkened(0.5f);
        _top.Wood.Rod(foot + Vector3.Up * (tall + 0.85f), foot + Vector3.Up * (tall + 0.93f), 0.7f, 14);
    }

    /// <summary>A gable that rises over the roof in steps.</summary>
    private void AddSteps(int side)
    {
        const int steps = 5;
        var walls = _top.Walls;
        walls.Paint = style.Plaster;
        for (var i = 0; i < steps; i++)
        {
            var half = span / 2 * (1 - (float)i / steps);
            var low = wallHeight + RidgeHeight * i / steps;
            var high = wallHeight + RidgeHeight * (i + 1) / steps + 0.5f;
            var centre = new Vector3(side * (length / 2 - Thickness / 2 + 0.02f), (low + high) / 2, 0);
            walls.Box(centre, new Vector3(Thickness + 0.04f, high - low, half * 2));
            _top.Wood.Paint = style.Plaster.Lightened(0.25f);
            foreach (var z in new[] { -1, 1 })
                _top.Wood.Box(new Vector3(centre.X, high + 0.05f, z * (half - span / steps / 4)), new Vector3(Thickness + 0.16f, 0.1f, span / steps / 2 + 0.1f));
        }
    }

    /// <summary>The beams of a timbered gable.</summary>
    private void DressGable(float x, float side)
    {
        if (style.Look != HouseLook.Timbered) return;
        var wood = _top.Wood;
        wood.Paint = Beams;
        for (var y = 0.05f; y < RidgeHeight - 0.8f; y += 1.35f)
        {
            var half = (1 - y / RidgeHeight) * span / 2;
            wood.Box(new Vector3(x + side * 0.02f, wallHeight + y, 0), new Vector3(0.1f, 0.18f, half * 2));
        }
        for (var z = -span / 2 + 1.1f; z < span / 2 - 0.5f; z += 1.1f)
        {
            if (Mathf.Abs(z) < 0.5f) continue;
            var high = (1 - Mathf.Abs(z) / (span / 2)) * RidgeHeight;
            wood.Box(new Vector3(x + side * 0.01f, wallHeight + high / 2, z), new Vector3(0.09f, high, 0.15f));
        }
    }
}
