using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Maps integer handles to GameObjects. Lua scripts only see handles, never raw GameObjects.
/// </summary>
public class EntityManager : MonoBehaviour
{
    private static EntityManager _instance;
    public static EntityManager Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<EntityManager>();
            return _instance;
        }
    }

    private int _nextHandle = 1;
    private readonly Dictionary<int, GameObject> _entities = new Dictionary<int, GameObject>();
    private readonly Dictionary<GameObject, int> _reverseMap = new Dictionary<GameObject, int>();

    private void Awake()
    {
        _instance = this;
    }

    public int Register(GameObject go)
    {
        if (_reverseMap.TryGetValue(go, out int existing))
            return existing;

        int handle = _nextHandle++;
        _entities[handle] = go;
        _reverseMap[go] = handle;
        return handle;
    }

    public GameObject Get(int handle)
    {
        _entities.TryGetValue(handle, out GameObject go);
        return go;
    }

    public int GetHandle(GameObject go)
    {
        _reverseMap.TryGetValue(go, out int handle);
        return handle;
    }

    public bool Remove(int handle)
    {
        if (_entities.TryGetValue(handle, out GameObject go))
        {
            _reverseMap.Remove(go);
            _entities.Remove(handle);
            return true;
        }
        return false;
    }

    public List<int> FindAll(string tag)
    {
        var result = new List<int>();
        foreach (var kvp in _entities)
        {
            if (kvp.Value != null && kvp.Value.CompareTag(tag))
                result.Add(kvp.Key);
        }
        return result;
    }

    public void DestroyAll()
    {
        foreach (var kvp in _entities)
        {
            if (kvp.Value != null)
                Destroy(kvp.Value);
        }
        _entities.Clear();
        _reverseMap.Clear();
    }
}
