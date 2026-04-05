using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for physics: holo.add_physics, holo.push, holo.raycast.
/// Collision events are registered via holo.on("collision", id, fn).
/// </summary>
public static class PhysicsBridge
{
    private static Script _script;

    public static void Register(Script script, Table holo)
    {
        _script = script;
        holo["add_physics"] = (System.Action<int, Table>)AddPhysics;
        holo["push"] = (System.Action<int, Table>)Push;
        holo["raycast"] = (System.Func<Table, Table, float, DynValue>)Raycast;
    }

    private static void AddPhysics(int handle, Table options)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        Rigidbody rb = go.GetComponent<Rigidbody>();
        if (rb == null)
            rb = go.AddComponent<Rigidbody>();

        if (options != null)
        {
            double? mass = options.Get("mass").CastToNumber();
            if (mass.HasValue) rb.mass = (float)mass.Value;

            DynValue gravity = options.Get("gravity");
            if (gravity.Type == DataType.Boolean)
                rb.useGravity = gravity.Boolean;
        }

        // Add collision reporter if not present
        if (go.GetComponent<LuaCollisionReporter>() == null)
            go.AddComponent<LuaCollisionReporter>().Handle = handle;

        // Ensure a collider exists
        if (go.GetComponent<Collider>() == null)
            go.AddComponent<BoxCollider>();
    }

    private static void Push(int handle, Table force)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        Rigidbody rb = go.GetComponent<Rigidbody>();
        if (rb == null) return;

        float x = (float)(force.Get("x").CastToNumber() ?? 0);
        float y = (float)(force.Get("y").CastToNumber() ?? 0);
        float z = (float)(force.Get("z").CastToNumber() ?? 0);

        rb.AddForce(new Vector3(x, y, z), ForceMode.Impulse);
    }

    private static DynValue Raycast(Table origin, Table direction, float maxDist)
    {
        float ox = (float)(origin.Get("x").CastToNumber() ?? 0);
        float oy = (float)(origin.Get("y").CastToNumber() ?? 0);
        float oz = (float)(origin.Get("z").CastToNumber() ?? 0);

        float dx = (float)(direction.Get("x").CastToNumber() ?? 0);
        float dy = (float)(direction.Get("y").CastToNumber() ?? 0);
        float dz = (float)(direction.Get("z").CastToNumber() ?? 0);

        if (Physics.Raycast(new Vector3(ox, oy, oz), new Vector3(dx, dy, dz), out RaycastHit hit, maxDist))
        {
            int handle = EntityManager.Instance.GetHandle(hit.collider.gameObject);
            if (handle == 0)
                handle = EntityManager.Instance.GetHandle(hit.collider.transform.root.gameObject);

            Table result = new Table(_script);
            result["entity"] = handle;
            result["x"] = (double)hit.point.x;
            result["y"] = (double)hit.point.y;
            result["z"] = (double)hit.point.z;
            result["distance"] = (double)hit.distance;
            return DynValue.NewTable(result);
        }

        return DynValue.Nil;
    }
}
