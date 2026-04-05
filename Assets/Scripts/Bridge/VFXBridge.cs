using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for particle effects:
///   holo.vfx(name, {x, y, z})        — spawn VFX at world position, auto-destroy when done
///   holo.vfx(name, entityHandle)      — attach VFX to an entity
///
/// Loads particle prefabs from Resources/VFX/ by name.
/// </summary>
public static class VFXBridge
{
    private static readonly Dictionary<string, GameObject> _prefabCache = new Dictionary<string, GameObject>();

    public static void Register(Script script, Table holo)
    {
        holo["vfx"] = DynValue.NewCallback((ctx, args) =>
        {
            string name = args.AsStringUsingMeta(ctx, 0, "vfx");
            DynValue arg2 = args.Count > 1 ? args[1] : DynValue.Nil;
            SpawnVFX(name, arg2);
            return DynValue.Nil;
        });
    }

    private static GameObject LoadPrefab(string name)
    {
        string key = name.ToLowerInvariant();
        if (_prefabCache.TryGetValue(key, out GameObject cached))
            return cached;

        GameObject prefab = Resources.Load<GameObject>("VFX/" + name);
        if (prefab == null)
        {
            Debug.LogWarning($"[Lua] holo.vfx: prefab not found at Resources/VFX/{name}");
            return null;
        }

        _prefabCache[key] = prefab;
        return prefab;
    }

    private static void SpawnVFX(string prefabName, DynValue target)
    {
        GameObject prefab = LoadPrefab(prefabName);
        if (prefab == null) return;

        GameObject instance;

        float scale = 1f;

        if (target.Type == DataType.Number)
        {
            // Attach to entity
            int handle = (int)target.Number;
            GameObject entity = EntityManager.Instance.Get(handle);
            if (entity == null) return;

            instance = Object.Instantiate(prefab, entity.transform.position, Quaternion.identity, entity.transform);
        }
        else if (target.Type == DataType.Table)
        {
            Table t = target.Table;
            float x = (float)(t.Get("x").CastToNumber() ?? 0);
            float y = (float)(t.Get("y").CastToNumber() ?? 0);
            float z = (float)(t.Get("z").CastToNumber() ?? 0);

            var sv = t.Get("scale");
            if (sv.Type == DataType.Number) scale = (float)sv.Number;

            instance = Object.Instantiate(prefab, new Vector3(x, y, z), Quaternion.identity);
        }
        else
        {
            instance = Object.Instantiate(prefab);
        }

        instance.transform.localScale = Vector3.one * scale;

        // Play the particle system and schedule auto-destroy
        var ps = instance.GetComponent<ParticleSystem>();
        if (ps != null)
        {
            var main = ps.main;
            main.stopAction = ParticleSystemStopAction.Destroy;
            if (!main.loop)
            {
                float lifetime = main.duration + main.startLifetime.constantMax;
                Object.Destroy(instance, lifetime + 0.5f);
            }
            ps.Play();
        }
        else
        {
            Debug.LogWarning($"[Lua] holo.vfx: prefab '{prefabName}' has no ParticleSystem");
            Object.Destroy(instance, 5f);
        }
    }
}
