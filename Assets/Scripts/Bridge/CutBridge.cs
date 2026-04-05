using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for mesh cutting: holo.cut(handle, opts)
/// Slices an entity along a plane, returning handles for the two resulting pieces.
/// </summary>
public static class CutBridge
{
    private static Script _script;

    public static void Register(Script script, Table holo)
    {
        _script = script;
        holo["cut"] = (System.Func<int, Table, DynValue>)Cut;
    }

    /// <summary>
    /// holo.cut(handle, { nx=, ny=, nz=, px=, py=, pz= })
    /// Cuts entity along a plane with the given normal direction.
    /// If px/py/pz are provided, the plane passes through that world-space point.
    /// Otherwise the plane passes through the object's center.
    /// Returns { pos = handle, neg = handle } or nil on failure.
    /// </summary>
    private static DynValue Cut(int handle, Table opts)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null)
        {
            Debug.LogWarning("[Lua] holo.cut: entity not found");
            return DynValue.Nil;
        }

        // Parse plane normal (default: vertical cut along X)
        float nx = 1f, ny = 0f, nz = 0f;
        if (opts != null)
        {
            nx = (float)(opts.Get("nx").CastToNumber() ?? 1.0);
            ny = (float)(opts.Get("ny").CastToNumber() ?? 0.0);
            nz = (float)(opts.Get("nz").CastToNumber() ?? 0.0);
        }

        Vector3 normal = new Vector3(nx, ny, nz).normalized;
        if (normal.sqrMagnitude < 0.001f)
            normal = Vector3.right;

        // Plane point: use px/py/pz if provided, otherwise object center
        Vector3 planePoint = go.transform.position;
        if (opts != null && opts.Get("px").Type == DataType.Number)
        {
            planePoint = new Vector3(
                (float)(opts.Get("px").CastToNumber() ?? planePoint.x),
                (float)(opts.Get("py").CastToNumber() ?? planePoint.y),
                (float)(opts.Get("pz").CastToNumber() ?? planePoint.z)
            );
        }

        Plane plane = new Plane(normal, planePoint);

        // Unregister original before slicing (Slice destroys it)
        EntityManager.Instance.Remove(handle);

        // Perform the slice
        var (posGo, negGo) = MeshSlicer.Slice(go, plane);

        if (posGo == null || negGo == null)
        {
            Debug.LogWarning("[Lua] holo.cut: slice failed (plane may not intersect mesh)");
            return DynValue.Nil;
        }

        // Register the two new pieces
        int posHandle = EntityManager.Instance.Register(posGo);
        int negHandle = EntityManager.Instance.Register(negGo);

        // Return table with both handles
        Table result = new Table(_script);
        result["pos"] = (double)posHandle;
        result["neg"] = (double)negHandle;
        return DynValue.NewTable(result);
    }
}
