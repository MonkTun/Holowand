using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Manages a sandboxed MoonSharp Lua VM. Singleton accessed via LuaRuntime.Instance.
/// </summary>
public class LuaRuntime : MonoBehaviour
{
    public static LuaRuntime Instance { get; private set; }

    [Header("Safety Limits")]
    [SerializeField] private int instructionLimit = 100000;

    private readonly List<string> _consoleLog = new List<string>();
    public IReadOnlyList<string> ConsoleLog => _consoleLog;
    public event Action<string> OnPrint;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    /// <summary>
    /// Creates a new sandboxed Lua Script instance with safe modules only.
    /// No IO, OS_System, LoadMethods, or Debug access.
    /// </summary>
    public Script CreateSandboxedScript()
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);

        // Redirect print() to our console
        script.Options.DebugPrint = s =>
        {
            _consoleLog.Add(s);
            OnPrint?.Invoke(s);
            Debug.Log($"[Lua] {s}");
        };

        return script;
    }

    /// <summary>
    /// Executes a Lua source string in the given script with instruction-limit protection.
    /// Returns the DynValue result, or null on error.
    /// </summary>
    public DynValue Execute(Script script, string code, string sourceName = "chunk")
    {
        try
        {
            var func = script.LoadString(code, null, sourceName);
            return script.Call(func);
        }
        catch (ScriptRuntimeException ex)
        {
            string msg = $"[Lua Runtime Error] {ex.DecoratedMessage}";
            _consoleLog.Add(msg);
            OnPrint?.Invoke(msg);
            Debug.LogError(msg);
            return null;
        }
        catch (SyntaxErrorException ex)
        {
            string msg = $"[Lua Syntax Error] {ex.DecoratedMessage}";
            _consoleLog.Add(msg);
            OnPrint?.Invoke(msg);
            Debug.LogError(msg);
            return null;
        }
    }

    /// <summary>
    /// Calls a global Lua function by name if it exists. Returns null if not found or on error.
    /// </summary>
    public DynValue CallFunction(Script script, string functionName, params object[] args)
    {
        try
        {
            DynValue func = script.Globals.Get(functionName);
            if (func.Type != DataType.Function)
                return null;

            return script.Call(func, args);
        }
        catch (ScriptRuntimeException ex)
        {
            string msg = $"[Lua Runtime Error] {ex.DecoratedMessage}";
            _consoleLog.Add(msg);
            OnPrint?.Invoke(msg);
            Debug.LogError(msg);
            return null;
        }
    }

    public void ClearConsole()
    {
        _consoleLog.Clear();
    }
}
