using System.Collections;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// MonoBehaviour that loads a .lua file and calls on_start(), on_update(dt), on_destroy().
/// Registers the full holo.* API before running the script.
/// </summary>
public class LuaScriptBehaviour : MonoBehaviour
{
    [Tooltip("Path relative to StreamingAssets, e.g. experiences/hello_world/main.lua")]
    [SerializeField] private string luaFilePath;

    private Script _script;
    private Table _holoTable;
    private bool _isLoaded;
    private Dictionary<string, DynValue> _moduleCache = new Dictionary<string, DynValue>();

    private static LuaScriptBehaviour _instance;
    public static LuaScriptBehaviour Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<LuaScriptBehaviour>();
            return _instance;
        }
    }

    public Script LuaScript => _script;
    public string FilePath => luaFilePath;

    private IEnumerator Start()
    {
        _instance = this;
        // Wait one frame so all Awake() calls (singletons) have completed
        yield return null;
        LoadAndRun();
    }

    public void LoadAndRun()
    {
        _isLoaded = false;

        if (LuaRuntime.Instance == null)
        {
            Debug.LogError("LuaScriptBehaviour: LuaRuntime.Instance not found. Add LuaRuntime to your scene.");
            return;
        }

        string fullPath = Path.Combine(Application.streamingAssetsPath, luaFilePath);
        if (!File.Exists(fullPath))
        {
            Debug.LogError($"LuaScriptBehaviour: File not found: {fullPath}");
            return;
        }

        string luaCode = File.ReadAllText(fullPath);

        _script = LuaRuntime.Instance.CreateSandboxedScript();
        _moduleCache.Clear();

        // Register the holo.* API before executing the script
        _holoTable = HoloAPI.Register(_script);

        // Register require() for loading shared libraries from StreamingAssets/lib/
        RegisterRequire();

        LuaRuntime.Instance.Execute(_script, luaCode, luaFilePath);
        _isLoaded = true;

        LuaRuntime.Instance.CallFunction(_script, "on_start");
    }

    /// <summary>
    /// Tears down the current script and reloads from disk. Used by hot-reload.
    /// </summary>
    public void Reload()
    {
        if (_isLoaded)
        {
            LuaRuntime.Instance.CallFunction(_script, "on_destroy");
            // Clean up event handlers and timers for this script
            HoloAPI.ClearHandlers();
            TimerBridge.Instance?.ClearTimers();
            TweenBridge.Instance?.ClearTweens();
            AudioBridge.Instance?.StopAll();
            UIBridge.Instance?.ClearAll();
            SideBridge.Instance?.Reset();
            SettingsBridge.ClearSettings();
            StateBridge.ClearState();
            EntityManager.Instance?.DestroyAll();
        }
        LoadAndRun();
        Debug.Log($"[Lua] Reloaded: {luaFilePath}");
    }

    /// <summary>
    /// Loads a different experience by name (e.g. "skull_demo" loads experiences/skull_demo/main.lua).
    /// Tears down the current experience first.
    /// </summary>
    public void LoadExperience(string experienceName, string entry = "main.lua")
    {
        luaFilePath = $"experiences/{experienceName}/{entry}";
        Reload();
    }

    private void Update()
    {
        if (!_isLoaded) return;

        // Update polling input state
        UpdateInputTable();
        WandBridge.UpdateWandTable(_holoTable);
        SideBridge.Instance?.UpdateSideTable(_script, _holoTable);

        // Fire edge-triggered input events
        FireInputEvents();

        // Tick timers and tweens
        TimerBridge.Instance?.Tick(Time.deltaTime);
        TweenBridge.Instance?.Tick(Time.deltaTime);

        // Call Lua on_update
        LuaRuntime.Instance.CallFunction(_script, "on_update", Time.deltaTime);
    }

    private void OnDestroy()
    {
        if (!_isLoaded) return;
        LuaRuntime.Instance.CallFunction(_script, "on_destroy");
    }

    // --- Module loading ---

    /// <summary>
    /// Registers a global require() function that loads Lua modules.
    /// Search order: experience-local folder first, then shared StreamingAssets/lib/.
    /// Modules are cached per script lifecycle — calling require("x") twice returns the same table.
    /// </summary>
    private void RegisterRequire()
    {
        // Resolve the experience folder so local modules can be loaded from it
        string experienceDir = Path.GetDirectoryName(Path.Combine(Application.streamingAssetsPath, luaFilePath));

        _script.Globals["require"] = DynValue.NewCallback((ctx, args) =>
        {
            string moduleName = args.AsStringUsingMeta(ctx, 0, "require");

            if (_moduleCache.TryGetValue(moduleName, out DynValue cached))
                return cached;

            // Search order: experience-local folder first, then shared lib/
            string localPath = Path.Combine(experienceDir, moduleName + ".lua");
            string libPath = Path.Combine(Application.streamingAssetsPath, "lib", moduleName + ".lua");

            string resolvedPath = null;
            string sourceName = null;

            if (File.Exists(localPath))
            {
                resolvedPath = localPath;
                // Build a relative source name for error messages
                string relDir = Path.GetDirectoryName(luaFilePath);
                sourceName = Path.Combine(relDir, moduleName + ".lua");
            }
            else if (File.Exists(libPath))
            {
                resolvedPath = libPath;
                sourceName = "lib/" + moduleName;
            }

            if (resolvedPath == null)
                throw new ScriptRuntimeException(
                    $"module '{moduleName}' not found (searched: {Path.GetDirectoryName(luaFilePath)}/, lib/)");

            string code = File.ReadAllText(resolvedPath);
            DynValue result = LuaRuntime.Instance.Execute(_script, code, sourceName);

            if (result == null || result.IsNil())
                result = DynValue.True;

            _moduleCache[moduleName] = result;
            return result;
        });
    }

    // --- Input handling ---

    private bool _prevSwingLeft, _prevSwingRight, _prevSwingUp, _prevSwingDown, _prevSwingCircle;
    private bool _prevButton;

    private void UpdateInputTable()
    {
        if (GameManager.Instance?.InputManager == null) return;

        var im = GameManager.Instance.InputManager;
        Table input = _holoTable.Get("input").Table;
        if (input == null) return;

        input["swing_left"] = im.swingLeft;
        input["swing_right"] = im.swingRight;
        input["swing_up"] = im.swingUp;
        input["swing_down"] = im.swingDown;
        input["is_swinging"] = im.isSwinging;
        input["swing_circle"] = im.swingCircle;
        input["look_y"] = (double)im.LookY;
    }

    private void FireInputEvents()
    {
        if (GameManager.Instance?.InputManager == null) return;
        var im = GameManager.Instance.InputManager;

        // Fire on rising edge only
        if (im.swingLeft && !_prevSwingLeft) HoloAPI.FireEvent("swing_left");
        if (im.swingRight && !_prevSwingRight) HoloAPI.FireEvent("swing_right");
        if (im.swingUp && !_prevSwingUp) HoloAPI.FireEvent("swing_up");
        if (im.swingDown && !_prevSwingDown) HoloAPI.FireEvent("swing_down");
        if (im.swingCircle && !_prevSwingCircle) HoloAPI.FireEvent("swing_circle");

        // Button press: wand button OR mouse left click
        bool button = Mouse.current != null && Mouse.current.leftButton.isPressed;
        if (WandConnection.Instance != null)
            button = button || WandConnection.Instance.ButtonPressed;
        if (button && !_prevButton) HoloAPI.FireEvent("button_press");
        _prevButton = button;

        _prevSwingLeft = im.swingLeft;
        _prevSwingRight = im.swingRight;
        _prevSwingUp = im.swingUp;
        _prevSwingDown = im.swingDown;
        _prevSwingCircle = im.swingCircle;
    }
}
