using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for entity operations: spawn, move, rotate, scale, destroy, get_position, get_name.
/// </summary>
public static class EntityBridge
{
    private static Script _script;

    public static void Register(Script script, Table holo)
    {
        _script = script;
        holo["spawn"] = (System.Func<string, Table, int>)Spawn;
        holo["destroy"] = (System.Action<int>)DestroyEntity;
        holo["move"] = (System.Action<int, Table>)Move;
        holo["rotate"] = (System.Action<int, Table>)Rotate;
        holo["rotate_quat"] = (System.Action<int, Table>)RotateQuat;
        holo["scale"] = (System.Action<int, DynValue>)Scale;
        holo["get_position"] = (System.Func<int, Table>)GetPosition;
        holo["get_name"] = (System.Func<int, string>)GetName;
        holo["get_bounds"] = (System.Func<int, Table>)GetBounds;
    }

    private static int Spawn(string prefabName, Table pos)
    {
        GameObject prefab = PrefabRegistry.Instance.Get(prefabName);
        if (prefab == null)
        {
            Debug.LogWarning($"[Lua] holo.spawn: unknown prefab '{prefabName}'");
            return 0;
        }

        float x = (float)(pos.Get("x").CastToNumber() ?? 0);
        float y = (float)(pos.Get("y").CastToNumber() ?? 0);
        float z = (float)(pos.Get("z").CastToNumber() ?? 0);

        GameObject go = Object.Instantiate(prefab, new Vector3(x, y, z), Quaternion.identity);
        go.name = prefabName;
        go.SetActive(true);
        return EntityManager.Instance.Register(go);
    }

    private static void DestroyEntity(int handle)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;
        EntityManager.Instance.Remove(handle);
        Object.Destroy(go);
    }

    private static void Move(int handle, Table pos)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        float x = (float)(pos.Get("x").CastToNumber() ?? go.transform.position.x);
        float y = (float)(pos.Get("y").CastToNumber() ?? go.transform.position.y);
        float z = (float)(pos.Get("z").CastToNumber() ?? go.transform.position.z);

        go.transform.position = new Vector3(x, y, z);
    }

    private static void Rotate(int handle, Table rot)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        float x = (float)(rot.Get("x").CastToNumber() ?? 0);
        float y = (float)(rot.Get("y").CastToNumber() ?? 0);
        float z = (float)(rot.Get("z").CastToNumber() ?? 0);

        go.transform.eulerAngles = new Vector3(x, y, z);
    }

    private static void RotateQuat(int handle, Table q)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        float x = (float)(q.Get("x").CastToNumber() ?? 0);
        float y = (float)(q.Get("y").CastToNumber() ?? 0);
        float z = (float)(q.Get("z").CastToNumber() ?? 0);
        float w = (float)(q.Get("w").CastToNumber() ?? 1);

        go.transform.rotation = new Quaternion(x, y, z, w);
    }

    private static void Scale(int handle, DynValue factor)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        if (factor.Type == DataType.Number)
        {
            float s = (float)factor.Number;
            go.transform.localScale = new Vector3(s, s, s);
        }
        else if (factor.Type == DataType.Table)
        {
            Table t = factor.Table;
            float x = (float)(t.Get("x").CastToNumber() ?? 1);
            float y = (float)(t.Get("y").CastToNumber() ?? 1);
            float z = (float)(t.Get("z").CastToNumber() ?? 1);
            go.transform.localScale = new Vector3(x, y, z);
        }
    }

    private static Table GetPosition(int handle)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return null;

        var pos = go.transform.position;
        Table t = new Table(_script);
        t["x"] = (double)pos.x;
        t["y"] = (double)pos.y;
        t["z"] = (double)pos.z;
        return t;
    }

    private static string GetName(int handle)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        return go != null ? go.name : "";
    }

    /// <summary>
    /// Returns the world-space axis-aligned bounding box of an entity.
    /// { min_x, min_y, min_z, max_x, max_y, max_z, size_x, size_y, size_z }
    /// </summary>
    private static Table GetBounds(int handle)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return null;

        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer == null) return null;

        Bounds b = renderer.bounds;
        Table t = new Table(_script);
        t["min_x"] = (double)b.min.x;
        t["min_y"] = (double)b.min.y;
        t["min_z"] = (double)b.min.z;
        t["max_x"] = (double)b.max.x;
        t["max_y"] = (double)b.max.y;
        t["max_z"] = (double)b.max.z;
        t["size_x"] = (double)b.size.x;
        t["size_y"] = (double)b.size.y;
        t["size_z"] = (double)b.size.z;
        return t;
    }
}
