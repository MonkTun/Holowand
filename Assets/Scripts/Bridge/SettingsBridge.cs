using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for experience-level project settings that affect global engine behavior.
///
///   holo.settings.set("uniform_sides", true)  — all sides show the front camera texture
///   holo.settings.get("uniform_sides")        — returns current value
///
/// Settings are cleared (and defaults restored) on experience reload.
/// New settings can be added by extending ApplySetting().
/// </summary>
public static class SettingsBridge
{
    private static readonly Dictionary<string, DynValue> _settings = new Dictionary<string, DynValue>();

    public static void Register(Script script, Table holo)
    {
        Table settings = new Table(script);

        settings["set"] = DynValue.NewCallback((ctx, args) =>
        {
            string key = args.AsStringUsingMeta(ctx, 0, "settings.set");
            DynValue value = args.Count > 1 ? args[1] : DynValue.Nil;
            Set(key, value);
            return DynValue.Nil;
        });

        settings["get"] = DynValue.NewCallback((ctx, args) =>
        {
            string key = args.AsStringUsingMeta(ctx, 0, "settings.get");
            return Get(key);
        });

        holo["settings"] = settings;
    }

    private static void Set(string key, DynValue value)
    {
        _settings[key] = value;
        ApplySetting(key, value);
    }

    private static DynValue Get(string key)
    {
        return _settings.TryGetValue(key, out var v) ? v : DynValue.Nil;
    }

    private static void ApplySetting(string key, DynValue value)
    {
        switch (key)
        {
            case "uniform_sides":
                bool uniform = value.Type == DataType.Boolean && value.Boolean;
                SideBridge.Instance?.SetUniformSides(uniform);
                if (GameManager.Instance?.InputManager != null)
                    GameManager.Instance.InputManager.UniformSides = uniform;
                break;
            case "flip_sides_y":
                bool flip = value.Type == DataType.Boolean && value.Boolean;
                SideBridge.Instance?.SetFlipSidesY(flip);
                break;
        }
    }

    public static void ClearSettings()
    {
        // Restore defaults before clearing
        if (_settings.ContainsKey("uniform_sides"))
        {
            SideBridge.Instance?.SetUniformSides(false);
            if (GameManager.Instance?.InputManager != null)
                GameManager.Instance.InputManager.UniformSides = false;
        }
        if (_settings.ContainsKey("flip_sides_y"))
        {
            SideBridge.Instance?.SetFlipSidesY(false);
        }
        _settings.Clear();
    }
}
