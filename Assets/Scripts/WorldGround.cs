using System;
using UnityEngine;

/// <summary>
/// Resolves ground height for gameplay scripts. Before a zone exists the function is
/// null and everything falls back to y=0 (old Plane scene still works).
/// </summary>
public static class WorldGround
{
    public static Func<Vector3, float> Fn;

    public static float HeightAt(Vector3 pos)
    {
        var f = Fn;
        return f != null ? f(pos) : 0f;
    }
}
