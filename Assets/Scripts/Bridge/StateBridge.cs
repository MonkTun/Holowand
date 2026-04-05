using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for game state: holo.set_state(key, val) and holo.get_state(key).
/// Simple key-value store scoped to the current experience.
/// </summary>
public static class StateBridge
{
    private static readonly Dictionary<string, DynValue> _state = new Dictionary<string, DynValue>();

    public static void Register(Script script, Table holo)
    {
        holo["set_state"] = (System.Action<string, DynValue>)SetState;
        holo["get_state"] = DynValue.NewCallback((ctx, args) =>
        {
            string key = args.AsStringUsingMeta(ctx, 0, "get_state");
            return GetState(key);
        });
    }

    private static void SetState(string key, DynValue value)
    {
        _state[key] = value;
    }

    private static DynValue GetState(string key)
    {
        if (_state.TryGetValue(key, out DynValue val))
            return val;
        return DynValue.Nil;
    }

    public static void ClearState()
    {
        _state.Clear();
    }
}
