using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Flexible UI element accessor. Add to any UI GameObject and assign named references
/// to child components (Images, RectTransforms, etc.) via the Inspector.
/// Other scripts use Get("fill"), Get&lt;Image&gt;("background"), etc. to access them by name.
///
/// Example: A gauge bar with "background" and "fill" entries lets any script do:
///   var fill = gaugeBar.Get&lt;Image&gt;("fill");
///   fill.fillAmount = 0.75f;
/// </summary>
public class UIAccessor : MonoBehaviour
{
    [System.Serializable]
    public struct UIElement
    {
        public string name;
        public Component reference;
    }

    [SerializeField] private List<UIElement> elements = new List<UIElement>();

    private Dictionary<string, Component> _map;

    private void Awake()
    {
        BuildMap();
    }

    private void BuildMap()
    {
        _map = new Dictionary<string, Component>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var e in elements)
        {
            if (!string.IsNullOrEmpty(e.name) && e.reference != null)
                _map[e.name] = e.reference;
        }
    }

    /// <summary>Returns the component by name, or null if not found.</summary>
    public Component Get(string name)
    {
        if (_map == null) BuildMap();
        _map.TryGetValue(name, out Component c);
        return c;
    }

    /// <summary>Returns the component cast to T, or null if not found / wrong type.</summary>
    public T Get<T>(string name) where T : Component
    {
        return Get(name) as T;
    }
}
