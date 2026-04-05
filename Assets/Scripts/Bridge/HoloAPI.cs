using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Central registration point for the "holo" API table exposed to Lua scripts.
/// Owns event handler storage directly — no dependency on MonoBehaviour singletons for registration.
/// </summary>
public static class HoloAPI
{
    private static readonly Dictionary<string, List<Closure>> _eventHandlers = new Dictionary<string, List<Closure>>();
    private static readonly Dictionary<int, List<Closure>> _collisionHandlers = new Dictionary<int, List<Closure>>();

    public static Table Register(Script script)
    {
        Table holo = new Table(script);

        // holo.on(event, callback) or holo.on(event, entityId, callback)
        holo["on"] = DynValue.NewCallback((ctx, args) =>
        {
            string eventName = args.AsStringUsingMeta(ctx, 0, "on");
            DynValue arg2 = args.Count > 1 ? args[1] : DynValue.Nil;
            DynValue arg3 = args.Count > 2 ? args[2] : DynValue.Nil;
            OnEvent(eventName, arg2, arg3);
            return DynValue.Nil;
        });

        // Input polling table
        holo["input"] = new Table(script);

        // Register bridge functions
        EntityBridge.Register(script, holo);
        TimerBridge.Instance?.Register(script, holo);
        TweenBridge.Instance?.Register(script, holo);
        PhysicsBridge.Register(script, holo);
        StateBridge.Register(script, holo);
        AudioBridge.Instance?.Register(script, holo);
        UIBridge.Instance?.Register(script, holo);
        VFXBridge.Register(script, holo);
        SceneBridge.Register(script, holo);
        WandBridge.Register(script, holo);
        SideBridge.Instance?.Register(script, holo);
        SettingsBridge.Register(script, holo);
        CutBridge.Register(script, holo);

        script.Globals["holo"] = holo;
        return holo;
    }

    private static void OnEvent(string eventName, DynValue arg2, DynValue arg3)
    {
        if (eventName == "collision" && arg3.Type == DataType.Function)
        {
            int handle = (int)arg2.Number;
            if (!_collisionHandlers.ContainsKey(handle))
                _collisionHandlers[handle] = new List<Closure>();
            _collisionHandlers[handle].Add(arg3.Function);
        }
        else if (arg2.Type == DataType.Function)
        {
            if (!_eventHandlers.ContainsKey(eventName))
                _eventHandlers[eventName] = new List<Closure>();
            _eventHandlers[eventName].Add(arg2.Function);
        }
    }

    public static void FireEvent(string eventName)
    {
        if (!_eventHandlers.TryGetValue(eventName, out var handlers)) return;

        foreach (var handler in handlers)
        {
            try { handler.Call(); }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[Lua] Event '{eventName}' error: {ex.DecoratedMessage}");
            }
        }
    }

    public static void FireCollisionEvent(int handle, int otherHandle)
    {
        if (!_collisionHandlers.TryGetValue(handle, out var handlers)) return;

        foreach (var handler in handlers)
        {
            try { handler.Call(DynValue.NewNumber(otherHandle)); }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[Lua] Collision event error: {ex.DecoratedMessage}");
            }
        }
    }

    public static void ClearHandlers()
    {
        _eventHandlers.Clear();
        _collisionHandlers.Clear();
    }
}
