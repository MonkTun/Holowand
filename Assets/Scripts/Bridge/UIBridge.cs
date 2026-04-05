using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for 3D text UI using the 3DTextGenerator plugin.
/// holo.ui.text(str, {x, y, z, face, spin, size, animate}) → handle
/// holo.ui.update(handle, str) — destroys and recreates with new text
/// holo.ui.remove(handle)
///
/// Requires a template OrderableText in the scene with all character prefabs assigned.
/// </summary>
public class UIBridge : MonoBehaviour
{
    private static UIBridge _instance;
    public static UIBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<UIBridge>();
            return _instance;
        }
    }

    [Tooltip("Template OrderableText with all character prefabs assigned. Will be cloned for each text instance.")]
    [SerializeField] private OrderableText textTemplate;

    private int _nextHandle = 1;
    private readonly Dictionary<int, TextEntry> _textEntries = new Dictionary<int, TextEntry>();

    private struct TextEntry
    {
        public GameObject Root;
        public string Text;
        public float X, Y, Z;
        public float Face;
        public float Spin;
        public float Size;
        public bool Animate;
    }

    private void Awake()
    {
        _instance = this;
        if (textTemplate == null)
            Debug.LogWarning("[UIBridge] No text template assigned. holo.ui.text() will not work.");
        else
            textTemplate.gameObject.SetActive(false);
    }

    public void Register(Script script, Table holo)
    {
        Table ui = new Table(script);
        ui["text"] = DynValue.NewCallback((ctx, args) =>
        {
            string str = args.AsStringUsingMeta(ctx, 0, "ui.text");
            Table opts = args.Count > 1 && args[1].Type == DataType.Table ? args[1].Table : null;
            int handle = CreateText(str, opts);
            return DynValue.NewNumber(handle);
        });
        ui["update"] = DynValue.NewCallback((ctx, args) =>
        {
            int handle = (int)args[0].Number;
            string str = args.AsStringUsingMeta(ctx, 1, "ui.update");
            UpdateText(handle, str);
            return DynValue.Nil;
        });
        ui["remove"] = (System.Action<int>)RemoveElement;
        holo["ui"] = ui;
    }

    private int CreateText(string text, Table opts)
    {
        if (textTemplate == null) return 0;

        // Parse options
        float x = 0, y = 3, z = 5;
        float face = 0;
        float spin = 0;
        float size = 1f;
        bool animate = true;

        if (opts != null)
        {
            var xv = opts.Get("x"); if (xv.Type == DataType.Number) x = (float)xv.Number;
            var yv = opts.Get("y"); if (yv.Type == DataType.Number) y = (float)yv.Number;
            var zv = opts.Get("z"); if (zv.Type == DataType.Number) z = (float)zv.Number;
            var fv = opts.Get("face"); if (fv.Type == DataType.Number) face = (float)fv.Number;
            var sv = opts.Get("spin"); if (sv.Type == DataType.Number) spin = (float)sv.Number;
            var szv = opts.Get("size"); if (szv.Type == DataType.Number) size = (float)szv.Number;
            var av = opts.Get("animate"); if (av.Type == DataType.Boolean) animate = av.Boolean;
        }

        GameObject root = SpawnText(text, x, y, z, face, spin, size, animate);

        int handle = _nextHandle++;
        _textEntries[handle] = new TextEntry
        {
            Root = root,
            Text = text,
            X = x, Y = y, Z = z,
            Face = face, Spin = spin, Size = size, Animate = animate
        };
        return handle;
    }

    private GameObject SpawnText(string text, float x, float y, float z, float face, float spin, float size, bool animate)
    {
        // Create a root pivot for positioning and rotation
        GameObject root = new GameObject("LuaUI_3DText");
        root.transform.position = new Vector3(x, y, z);
        root.transform.rotation = Quaternion.Euler(0, face, 0);
        root.transform.localScale = Vector3.one * size;

        // Clone the template under this root
        OrderableText ot = Instantiate(textTemplate, root.transform);
        ot.gameObject.SetActive(true);
        ot.transform.localPosition = Vector3.zero;
        ot.transform.localRotation = Quaternion.identity;

        // Configure and spawn the text
        ot.Text = text;
        ot.showAtStart = false;

        if (animate)
        {
            ot.InitializeLetterCloud(text);
        }
        else
        {
            // No animation — instant placement (zero duration)
            ot.movementDuration = 0.001f;
            ot.timeBetweenCharMov = 0f;
            ot.arc_Amplitude = 0f;
            ot.spawnSphereRadius = 0f;
            ot.InitializeLetterCloud(text);
        }

        // Add continuous Y-axis rotation if spin is set
        if (spin != 0f)
        {
            var spinner = root.AddComponent<TextSpinner>();
            spinner.degreesPerSecond = spin;
        }

        return root;
    }

    private void UpdateText(int handle, string newText)
    {
        if (!_textEntries.TryGetValue(handle, out TextEntry entry)) return;
        if (entry.Root == null) return;

        // Destroy old root and rebuild with same options but new text
        Destroy(entry.Root);

        GameObject root = SpawnText(newText, entry.X, entry.Y, entry.Z, entry.Face, entry.Spin, entry.Size, entry.Animate);
        entry.Root = root;
        entry.Text = newText;
        _textEntries[handle] = entry;
    }

    private void RemoveElement(int handle)
    {
        if (!_textEntries.TryGetValue(handle, out TextEntry entry)) return;
        _textEntries.Remove(handle);
        if (entry.Root != null) Destroy(entry.Root);
    }

    public void ClearAll()
    {
        foreach (var kvp in _textEntries)
        {
            if (kvp.Value.Root != null)
                Destroy(kvp.Value.Root);
        }
        _textEntries.Clear();
    }
}
