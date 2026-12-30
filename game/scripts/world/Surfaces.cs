using System;
using Godot;
using Godot.Collections;

namespace Bounding.Game;

/// <summary>
/// Gives shapes to a mesh, and this is the only place that does. Godot only borrows the lists it is given. If nobody here held on
/// to them, the garbage collector could free them while Godot still reads them, and the game would crash or lose a part of a house.
/// </summary>
public static class Surfaces
{
    // Left out, Godot makes empty ones for every call, and those could be freed too early just the same.
    private static readonly Array<Godot.Collections.Array> NoBlendShapes = [];
    private static readonly Dictionary NoLods = [];

    public static void AddSurface(this ArrayMesh mesh, Mesh.PrimitiveType kind, Godot.Collections.Array arrays)
    {
        mesh.AddSurfaceFromArrays(kind, arrays, NoBlendShapes, NoLods);
        GC.KeepAlive(arrays);
    }
}
