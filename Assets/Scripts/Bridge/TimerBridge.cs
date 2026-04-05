using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for timers: holo.after(sec, fn) and holo.every(sec, fn).
/// </summary>
public class TimerBridge : MonoBehaviour
{
    private static TimerBridge _instance;
    public static TimerBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<TimerBridge>();
            return _instance;
        }
    }

    private struct TimerEntry
    {
        public float Remaining;
        public float Interval; // 0 = one-shot (after), >0 = repeating (every)
        public Closure Callback;
    }

    private readonly List<TimerEntry> _timers = new List<TimerEntry>();

    private void Awake()
    {
        _instance = this;
    }

    public void Register(Script script, Table holo)
    {
        holo["after"] = (System.Action<float, Closure>)After;
        holo["every"] = (System.Action<float, Closure>)Every;
    }

    private void After(float seconds, Closure callback)
    {
        _timers.Add(new TimerEntry
        {
            Remaining = seconds,
            Interval = 0,
            Callback = callback
        });
    }

    private void Every(float seconds, Closure callback)
    {
        _timers.Add(new TimerEntry
        {
            Remaining = seconds,
            Interval = seconds,
            Callback = callback
        });
    }

    public void Tick(float dt)
    {
        for (int i = _timers.Count - 1; i >= 0; i--)
        {
            var timer = _timers[i];
            timer.Remaining -= dt;

            if (timer.Remaining <= 0f)
            {
                try
                {
                    timer.Callback.Call();
                }
                catch (ScriptRuntimeException ex)
                {
                    Debug.LogError($"[Lua] Timer error: {ex.DecoratedMessage}");
                }

                if (timer.Interval > 0)
                {
                    timer.Remaining += timer.Interval;
                    _timers[i] = timer;
                }
                else
                {
                    _timers.RemoveAt(i);
                    continue;
                }
            }

            _timers[i] = timer;
        }
    }

    public void ClearTimers()
    {
        _timers.Clear();
    }
}
