using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for input: event-driven holo.on("swing_left", fn) and polling holo.input.swing_left.
/// </summary>
public class InputBridge : MonoBehaviour
{
    private static InputBridge _instance;
    public static InputBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<InputBridge>();
            return _instance;
        }
    }

    private readonly Dictionary<string, List<Closure>> _eventHandlers = new Dictionary<string, List<Closure>>();
    private readonly Dictionary<int, List<Closure>> _collisionHandlers = new Dictionary<int, List<Closure>>();

    // Track previous frame state for edge detection
    private bool _prevSwingLeft, _prevSwingRight, _prevSwingUp, _prevSwingDown;

    private void Awake()
    {
        _instance = this;
    }

    public void Register(Script script, Table holo)
    {
        // Polling: holo.input table
        Table input = new Table(script);
        holo["input"] = input;

        // holo.on is registered by HoloAPI (shared across bridges)
    }

    /// <summary>
    /// Updates the holo.input polling table with current swing state.
    /// Called each frame before on_update.
    /// </summary>
    public void UpdateInputTable(Script script, Table holo)
    {
        if (GameManager.Instance?.InputManager == null) return;

        var im = GameManager.Instance.InputManager;
        Table input = holo.Get("input").Table;
        if (input == null) return;

        input["swing_left"] = im.swingLeft;
        input["swing_right"] = im.swingRight;
        input["swing_up"] = im.swingUp;
        input["swing_down"] = im.swingDown;
        input["is_swinging"] = im.isSwinging;
    }

    /// <summary>
    /// Fires event callbacks for swings that just started this frame.
    /// </summary>
    public void FireInputEvents()
    {
        if (GameManager.Instance?.InputManager == null) return;
        var im = GameManager.Instance.InputManager;

        if (im.swingLeft && !_prevSwingLeft) { Debug.Log("[InputBridge] Firing swing_left"); FireEvent("swing_left"); }
        if (im.swingRight && !_prevSwingRight) { Debug.Log("[InputBridge] Firing swing_right"); FireEvent("swing_right"); }
        if (im.swingUp && !_prevSwingUp) { Debug.Log("[InputBridge] Firing swing_up"); FireEvent("swing_up"); }
        if (im.swingDown && !_prevSwingDown) { Debug.Log("[InputBridge] Firing swing_down"); FireEvent("swing_down"); }

        _prevSwingLeft = im.swingLeft;
        _prevSwingRight = im.swingRight;
        _prevSwingUp = im.swingUp;
        _prevSwingDown = im.swingDown;
    }

    public void RegisterHandler(string eventName, Closure callback)
    {
        if (!_eventHandlers.ContainsKey(eventName))
            _eventHandlers[eventName] = new List<Closure>();
        _eventHandlers[eventName].Add(callback);
    }

    public void RegisterCollisionHandler(int handle, Closure callback)
    {
        if (!_collisionHandlers.ContainsKey(handle))
            _collisionHandlers[handle] = new List<Closure>();
        _collisionHandlers[handle].Add(callback);
    }

    public void FireCollisionEvent(int handle, int otherHandle)
    {
        if (!_collisionHandlers.TryGetValue(handle, out var handlers)) return;

        foreach (var handler in handlers)
        {
            try
            {
                handler.Call(DynValue.NewNumber(otherHandle));
            }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[Lua] Collision event error: {ex.DecoratedMessage}");
            }
        }
    }

    public void ClearHandlers()
    {
        _eventHandlers.Clear();
        _collisionHandlers.Clear();
    }

    private void FireEvent(string eventName)
    {
        if (!_eventHandlers.TryGetValue(eventName, out var handlers)) return;

        foreach (var handler in handlers)
        {
            try
            {
                handler.Call();
            }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[Lua] Event '{eventName}' error: {ex.DecoratedMessage}");
            }
        }
    }
}
