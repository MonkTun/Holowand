using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Loads prefabs by name from Resources/Prefabs/ at startup (case-insensitive).
/// Falls back to creating Unity primitives (cube, sphere, cylinder, plane, capsule, quad)
/// if no prefab asset is found. No manual inspector list needed.
/// </summary>
public class PrefabRegistry : MonoBehaviour
{
    private static PrefabRegistry _instance;
    public static PrefabRegistry Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<PrefabRegistry>();
            return _instance;
        }
    }

    private readonly Dictionary<string, GameObject> _cache = new Dictionary<string, GameObject>();

    private static readonly Dictionary<string, PrimitiveType> _primitives = new Dictionary<string, PrimitiveType>
    {
        { "cube",     PrimitiveType.Cube },
        { "sphere",   PrimitiveType.Sphere },
        { "cylinder", PrimitiveType.Cylinder },
        { "plane",    PrimitiveType.Plane },
        { "capsule",  PrimitiveType.Capsule },
        { "quad",     PrimitiveType.Quad },
    };

    private void Awake()
    {
        _instance = this;
        PreloadAll();
    }

    /// <summary>
    /// Loads all prefabs from Resources/Prefabs/ and indexes them by lowercase name.
    /// </summary>
    private void PreloadAll()
    {
        var all = Resources.LoadAll<GameObject>("Prefabs");
        foreach (var prefab in all)
        {
            _cache[prefab.name.ToLower()] = prefab;
        }
    }

    public GameObject Get(string name)
    {
        string key = name.ToLower();

        if (_cache.TryGetValue(key, out GameObject cached))
            return cached;

        // Fall back to Unity primitive
        if (_primitives.TryGetValue(key, out PrimitiveType primitiveType))
        {
            GameObject template = GameObject.CreatePrimitive(primitiveType);
            template.name = $"_template_{name}";
            template.SetActive(false);
            template.transform.SetParent(transform);
            _cache[key] = template;
            return template;
        }

        return null;
    }

    public bool Has(string name)
    {
        return Get(name) != null;
    }
}
