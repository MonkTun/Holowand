using System.Collections.Generic;
using MoonSharp.Interpreter;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lua bindings for input side switching and 2D UI on the pepper's ghost display.
///
/// Input side:
///   holo.side.set("front")    — switch active input side (front/back/left/right, or f/b/l/r)
///   holo.side.get()           — returns current side name
///   holo.side.current         — polling: current side name string
///   holo.side.direction       — polling: forward Vector3 as {x, y, z}
///
/// 2D UI (TMP elements spawned into side rects):
///   holo.side.text(side, str, {size, color, duration, anchor_x, anchor_y}) → handle
///   holo.side.remove(handle)
///
/// Each side rect is a parent container on a single Canvas.
/// Elements with a duration auto-destroy after that time.
/// Fires "side_changed" event on switch.
/// </summary>
public class SideBridge : MonoBehaviour
{
    private static SideBridge _instance;
    public static SideBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<SideBridge>();
            return _instance;
        }
    }

    [Header("Side Rects (assign in Inspector)")]
    [SerializeField] private RectTransform frontRect;
    [SerializeField] private RectTransform backRect;
    [SerializeField] private RectTransform leftRect;
    [SerializeField] private RectTransform rightRect;

    [Header("Defaults")]
    [SerializeField] private float defaultFontSize = 36f;
    [SerializeField] private TMP_FontAsset fontAsset;

    private int _nextHandle = 1;
    private readonly Dictionary<int, UIEntry> _entries = new Dictionary<int, UIEntry>();
    private readonly List<int> _removeList = new List<int>();
    private readonly List<int> _tickList = new List<int>();
    private Table _dirTable;
    private Table _swingUpTable, _swingDownTable, _swingLeftTable, _swingRightTable;

    // Uniform sides: cache original textures so we can restore them
    private Texture _origBackTexture, _origLeftTexture, _origRightTexture;
    private bool _origTexturesSaved;

    private struct UIEntry
    {
        public GameObject Go;
        public float Remaining; // <= 0 means no auto-destroy
    }

    private void Awake()
    {
        _instance = this;
    }

    public void Register(Script script, Table holo)
    {
        Table side = new Table(script);

        side["set"] = DynValue.NewCallback((ctx, args) =>
        {
            string name = args.AsStringUsingMeta(ctx, 0, "side.set");
            SetSide(name);
            return DynValue.Nil;
        });

        side["get"] = DynValue.NewCallback((ctx, args) =>
        {
            return DynValue.NewString(GetCurrentSideName());
        });

        side["text"] = DynValue.NewCallback((ctx, args) =>
        {
            string sideName = args.AsStringUsingMeta(ctx, 0, "side.text");
            string text = args.AsStringUsingMeta(ctx, 1, "side.text");
            Table opts = args.Count > 2 && args[2].Type == DataType.Table ? args[2].Table : null;
            int handle = CreateText(sideName, text, opts);
            return DynValue.NewNumber(handle);
        });

        side["remove"] = (System.Action<int>)RemoveElement;

        side["prefab"] = DynValue.NewCallback((ctx, args) =>
        {
            string sideName = args.AsStringUsingMeta(ctx, 0, "side.prefab");
            string prefabName = args.AsStringUsingMeta(ctx, 1, "side.prefab");
            Table opts = args.Count > 2 && args[2].Type == DataType.Table ? args[2].Table : null;
            int handle = CreatePrefab(sideName, prefabName, opts);
            return DynValue.NewNumber(handle);
        });

        side["set_fill"] = DynValue.NewCallback((ctx, args) =>
        {
            int handle = (int)args[0].Number;
            string elementName = args.AsStringUsingMeta(ctx, 1, "side.set_fill");
            float amount = (float)args[2].Number;
            SetFill(handle, elementName, amount);
            return DynValue.Nil;
        });

        side["set_color"] = DynValue.NewCallback((ctx, args) =>
        {
            int handle = (int)args[0].Number;
            string elementName = args.AsStringUsingMeta(ctx, 1, "side.set_color");
            string colorHex = args.AsStringUsingMeta(ctx, 2, "side.set_color");
            SetColor(handle, elementName, colorHex);
            return DynValue.Nil;
        });

        holo["side"] = side;
    }

    public void UpdateSideTable(Script script, Table holo)
    {
        Table side = holo.Get("side").Table;
        if (side == null) return;

        if (GameManager.Instance == null) return;
        var im = GameManager.Instance.InputManager;
        if (im == null) return;

        side["current"] = GetCurrentSideName();

        var dir = im.InputDirection;
        if (_dirTable == null) _dirTable = new Table(script);
        _dirTable["x"] = (double)dir.x;
        _dirTable["y"] = (double)dir.y;
        _dirTable["z"] = (double)dir.z;
        side["direction"] = _dirTable;

        SetVec3Table(ref _swingUpTable, script, im.SwingUpRot);
        SetVec3Table(ref _swingDownTable, script, im.SwingDownRot);
        SetVec3Table(ref _swingLeftTable, script, im.SwingLeftRot);
        SetVec3Table(ref _swingRightTable, script, im.SwingRightRot);
        side["swing_up_rot"] = _swingUpTable;
        side["swing_down_rot"] = _swingDownTable;
        side["swing_left_rot"] = _swingLeftTable;
        side["swing_right_rot"] = _swingRightTable;
    }

    private void SetVec3Table(ref Table t, Script script, Vector3 v)
    {
        if (t == null) t = new Table(script);
        t["rot_x"] = (double)v.x;
        t["rot_y"] = (double)v.y;
        t["rot_z"] = (double)v.z;
    }

    public void Reset()
    {
        if (GameManager.Instance?.InputManager != null)
            GameManager.Instance.InputManager.CurrentSide = InputSide.Front;
        SetUniformSides(false);
        SetFlipSidesY(false);
        ClearAll();
        _dirTable = null;
        _swingUpTable = null;
        _swingDownTable = null;
        _swingLeftTable = null;
        _swingRightTable = null;
    }

    /// <summary>
    /// When true, copies the front RawImage texture onto all other sides
    /// so every viewing angle shows the same image. Restores originals when false.
    /// </summary>
    public void SetUniformSides(bool uniform)
    {
        var frontImage = frontRect != null ? frontRect.GetComponent<RawImage>() : null;
        var backImage  = backRect  != null ? backRect.GetComponent<RawImage>()  : null;
        var leftImage  = leftRect  != null ? leftRect.GetComponent<RawImage>()  : null;
        var rightImage = rightRect != null ? rightRect.GetComponent<RawImage>() : null;

        if (frontImage == null) return;

        // Save original textures on first call so we can restore later
        if (!_origTexturesSaved)
        {
            _origBackTexture  = backImage  != null ? backImage.texture  : null;
            _origLeftTexture  = leftImage  != null ? leftImage.texture  : null;
            _origRightTexture = rightImage != null ? rightImage.texture : null;
            _origTexturesSaved = true;
        }

        if (uniform)
        {
            if (backImage  != null) backImage.texture  = frontImage.texture;
            if (leftImage  != null) leftImage.texture  = frontImage.texture;
            if (rightImage != null) rightImage.texture = frontImage.texture;
        }
        else
        {
            if (backImage  != null) backImage.texture  = _origBackTexture;
            if (leftImage  != null) leftImage.texture  = _origLeftTexture;
            if (rightImage != null) rightImage.texture = _origRightTexture;
        }
    }

    /// <summary>
    /// When true, sets localScale.y = 1 on all side rects (default is -1 for pepper's ghost reflection).
    /// Useful for debugging without the physical display.
    /// </summary>
    public void SetFlipSidesY(bool flip)
    {
        float yScale = flip ? 1f : -1f;
        RectTransform[] rects = { frontRect, backRect, leftRect, rightRect };
        foreach (var rect in rects)
        {
            if (rect == null) continue;
            var s = rect.localScale;
            s.y = yScale;
            rect.localScale = s;
        }
    }

    // --- Input side ---

    private void SetSide(string sideName)
    {
        InputSide newSide;
        switch (sideName.ToLower())
        {
            case "front": case "f": newSide = InputSide.Front; break;
            case "back":  case "b": newSide = InputSide.Back;  break;
            case "left":  case "l": newSide = InputSide.Left;  break;
            case "right": case "r": newSide = InputSide.Right; break;
            default:
                Debug.LogWarning($"[SideBridge] Unknown side: {sideName}");
                return;
        }

        if (GameManager.Instance?.InputManager != null)
            GameManager.Instance.InputManager.CurrentSide = newSide;

        HoloAPI.FireEvent("side_changed");
    }

    private string GetCurrentSideName()
    {
        if (GameManager.Instance?.InputManager == null) return "front";
        return GameManager.Instance.InputManager.CurrentSide.ToString().ToLower();
    }


    // --- 2D UI ---

    private RectTransform GetRect(string sideName)
    {
        switch (sideName.ToLower())
        {
            case "front": case "f": return frontRect;
            case "back":  case "b": return backRect;
            case "left":  case "l": return leftRect;
            case "right": case "r": return rightRect;
            default:
                Debug.LogWarning($"[SideBridge] Unknown side for text: {sideName}");
                return null;
        }
    }

    private int CreateText(string sideName, string text, Table opts)
    {
        RectTransform parent = GetRect(sideName);
        if (parent == null) return 0;

        float fontSize = defaultFontSize;
        float duration = 0f;
        float anchorX = 0.5f;
        float anchorY = 0.5f;
        Color color = Color.white;

        if (opts != null)
        {
            var sv = opts.Get("size"); if (sv.Type == DataType.Number) fontSize = (float)sv.Number;
            var dv = opts.Get("duration"); if (dv.Type == DataType.Number) duration = (float)dv.Number;
            var ax = opts.Get("anchor_x"); if (ax.Type == DataType.Number) anchorX = (float)ax.Number;
            var ay = opts.Get("anchor_y"); if (ay.Type == DataType.Number) anchorY = (float)ay.Number;
            var cv = opts.Get("color");
            if (cv.Type == DataType.String)
            {
                ColorUtility.TryParseHtmlString(cv.String, out color);
            }
        }

        GameObject go = new GameObject("SideUI_Text");
        go.transform.SetParent(parent, false);

        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(anchorX, anchorY);
        rt.anchorMax = new Vector2(anchorX, anchorY);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = parent.rect.size;

        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        if (fontAsset != null) tmp.font = fontAsset;

        int handle = _nextHandle++;
        _entries[handle] = new UIEntry { Go = go, Remaining = duration };
        return handle;
    }

    private int CreatePrefab(string sideName, string prefabName, Table opts)
    {
        RectTransform parent = GetRect(sideName);
        if (parent == null) return 0;

        GameObject prefab = Resources.Load<GameObject>($"UI/{prefabName}");
        if (prefab == null)
        {
            Debug.LogWarning($"[SideBridge] UI prefab not found: Resources/UI/{prefabName}");
            return 0;
        }

        GameObject go = Instantiate(prefab, parent);
        go.name = $"SideUI_{prefabName}";

        var rt = go.GetComponent<RectTransform>();
        if (rt != null && opts != null)
        {
            var ax = opts.Get("anchor_x"); var ay = opts.Get("anchor_y");
            if (ax.Type == DataType.Number || ay.Type == DataType.Number)
            {
                float anchorX = ax.Type == DataType.Number ? (float)ax.Number : 0.5f;
                float anchorY = ay.Type == DataType.Number ? (float)ay.Number : 0.5f;
                rt.anchorMin = new Vector2(anchorX, anchorY);
                rt.anchorMax = new Vector2(anchorX, anchorY);
                rt.anchoredPosition = Vector2.zero;
            }
        }

        int handle = _nextHandle++;
        _entries[handle] = new UIEntry { Go = go, Remaining = 0f };
        return handle;
    }

    private void SetFill(int handle, string elementName, float amount)
    {
        if (!_entries.TryGetValue(handle, out UIEntry entry)) return;
        if (entry.Go == null) return;

        var accessor = entry.Go.GetComponent<UIAccessor>();
        if (accessor == null) return;

        var image = accessor.Get<Image>(elementName);
        if (image != null)
            image.fillAmount = Mathf.Clamp01(amount);
    }

    private void SetColor(int handle, string elementName, string colorHex)
    {
        if (!_entries.TryGetValue(handle, out UIEntry entry)) return;
        if (entry.Go == null) return;

        var accessor = entry.Go.GetComponent<UIAccessor>();
        if (accessor == null) return;

        var image = accessor.Get<Image>(elementName);
        if (image != null && ColorUtility.TryParseHtmlString(colorHex, out Color color))
            image.color = color;
    }

    private void RemoveElement(int handle)
    {
        if (!_entries.TryGetValue(handle, out UIEntry entry)) return;
        _entries.Remove(handle);
        if (entry.Go != null) Destroy(entry.Go);
    }

    private void Update()
    {
        // Collect keys to tick so we don't mutate during iteration
        _tickList.Clear();
        _removeList.Clear();
        foreach (var kvp in _entries)
        {
            if (kvp.Value.Remaining > 0f)
                _tickList.Add(kvp.Key);
        }

        foreach (int key in _tickList)
        {
            var entry = _entries[key];
            entry.Remaining -= Time.deltaTime;
            _entries[key] = entry;

            if (entry.Remaining <= 0f)
                _removeList.Add(key);
        }

        foreach (int handle in _removeList)
            RemoveElement(handle);
    }

    public void ClearAll()
    {
        foreach (var kvp in _entries)
        {
            if (kvp.Value.Go != null)
                Destroy(kvp.Value.Go);
        }
        _entries.Clear();
    }
}
