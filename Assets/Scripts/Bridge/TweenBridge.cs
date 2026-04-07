using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for tweening: holo.tween(id, props, duration, easing?).
/// Smoothly interpolates position/rotation/scale over time.
/// Rotation uses Quaternion.Slerp internally.
/// Props can include relative=true to make rotation relative to current orientation.
/// </summary>
public class TweenBridge : MonoBehaviour
{
    private static TweenBridge _instance;
    public static TweenBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<TweenBridge>();
            return _instance;
        }
    }

    private struct TweenEntry
    {
        public int Handle;
        public Vector3 StartPos, EndPos;
        public Quaternion StartRot, EndRot;
        public Vector3 StartScale, EndScale;
        public bool TweenPos, TweenRot, TweenScale;
        public float Duration;
        public float Elapsed;
        public EaseType Easing;
    }

    private enum EaseType { Linear, EaseIn, EaseOut, EaseInOut, Bounce, Elastic }

    private readonly List<TweenEntry> _tweens = new List<TweenEntry>();

    private void Awake()
    {
        _instance = this;
    }

    public void Register(Script script, Table holo)
    {
        holo["tween"] = (System.Action<int, Table, float, string>)Tween;
        holo["cancel_tween"] = (System.Action<int>)CancelTweensForEntity;
    }

    private void Tween(int handle, Table props, float duration, string easing)
    {
        GameObject go = EntityManager.Instance.Get(handle);
        if (go == null) return;

        var entry = new TweenEntry
        {
            Handle = handle,
            Duration = Mathf.Max(duration, 0.001f),
            Elapsed = 0f,
            Easing = ParseEasing(easing),
            StartPos = go.transform.position,
            StartRot = go.transform.rotation,
            StartScale = go.transform.localScale,
            EndPos = go.transform.position,
            EndRot = go.transform.rotation,
            EndScale = go.transform.localScale
        };

        // Position
        if (props.Get("x").Type == DataType.Number || props.Get("y").Type == DataType.Number || props.Get("z").Type == DataType.Number)
        {
            entry.TweenPos = true;
            entry.EndPos = new Vector3(
                (float)(props.Get("x").CastToNumber() ?? entry.StartPos.x),
                (float)(props.Get("y").CastToNumber() ?? entry.StartPos.y),
                (float)(props.Get("z").CastToNumber() ?? entry.StartPos.z)
            );
        }

        // Rotation
        if (props.Get("rot_x").Type == DataType.Number || props.Get("rot_y").Type == DataType.Number || props.Get("rot_z").Type == DataType.Number)
        {
            entry.TweenRot = true;

            float rx = (float)(props.Get("rot_x").CastToNumber() ?? 0);
            float ry = (float)(props.Get("rot_y").CastToNumber() ?? 0);
            float rz = (float)(props.Get("rot_z").CastToNumber() ?? 0);

            bool relative = props.Get("relative").Type == DataType.Boolean && props.Get("relative").Boolean;
            bool world = props.Get("world").Type == DataType.Boolean && props.Get("world").Boolean;

            if (world)
            {
                // World-space relative: rotate around world axes regardless of current orientation
                Quaternion delta = Quaternion.Euler(rx, ry, rz);
                entry.EndRot = delta * entry.StartRot;
            }
            else if (relative)
            {
                // Local-space relative: rotate around object's local axes
                Quaternion delta = Quaternion.Euler(rx, ry, rz);
                entry.EndRot = entry.StartRot * delta;
            }
            else
            {
                // Absolute: target euler angles directly
                entry.EndRot = Quaternion.Euler(rx, ry, rz);
            }
        }

        // Scale
        if (props.Get("scale").Type == DataType.Number)
        {
            entry.TweenScale = true;
            float s = (float)props.Get("scale").Number;
            entry.EndScale = new Vector3(s, s, s);
        }

        // Cancel any existing tweens on the same entity to prevent conflicts.
        // Snap to their end state first so we don't accumulate rotation drift.
        for (int i = _tweens.Count - 1; i >= 0; i--)
        {
            if (_tweens[i].Handle == handle)
            {
                var old = _tweens[i];
                GameObject existing = EntityManager.Instance.Get(handle);
                if (existing != null)
                {
                    if (old.TweenPos) existing.transform.position = old.EndPos;
                    if (old.TweenRot) existing.transform.rotation = old.EndRot;
                    if (old.TweenScale) existing.transform.localScale = old.EndScale;
                }
                _tweens.RemoveAt(i);
            }
        }

        // Re-capture start state after snapping previous tweens to their targets
        go = EntityManager.Instance.Get(handle);
        if (go == null) return;
        entry.StartPos = go.transform.position;
        entry.StartRot = go.transform.rotation;
        entry.StartScale = go.transform.localScale;

        // Recompute end rotation from the snapped start
        if (entry.TweenRot)
        {
            float rx = (float)(props.Get("rot_x").CastToNumber() ?? 0);
            float ry = (float)(props.Get("rot_y").CastToNumber() ?? 0);
            float rz = (float)(props.Get("rot_z").CastToNumber() ?? 0);
            bool world = props.Get("world").Type == DataType.Boolean && props.Get("world").Boolean;
            bool relative = props.Get("relative").Type == DataType.Boolean && props.Get("relative").Boolean;

            if (world)
                entry.EndRot = Quaternion.Euler(rx, ry, rz) * entry.StartRot;
            else if (relative)
                entry.EndRot = entry.StartRot * Quaternion.Euler(rx, ry, rz);
            else
                entry.EndRot = Quaternion.Euler(rx, ry, rz);
        }

        _tweens.Add(entry);
    }

    public void Tick(float dt)
    {
        for (int i = _tweens.Count - 1; i >= 0; i--)
        {
            var tween = _tweens[i];
            tween.Elapsed += dt;
            float t = Mathf.Clamp01(tween.Elapsed / tween.Duration);
            float eased = ApplyEasing(t, tween.Easing);

            GameObject go = EntityManager.Instance.Get(tween.Handle);
            if (go == null)
            {
                _tweens.RemoveAt(i);
                continue;
            }

            if (tween.TweenPos)
                go.transform.position = Vector3.Lerp(tween.StartPos, tween.EndPos, eased);
            if (tween.TweenRot)
                go.transform.rotation = Quaternion.Slerp(tween.StartRot, tween.EndRot, eased);
            if (tween.TweenScale)
                go.transform.localScale = Vector3.Lerp(tween.StartScale, tween.EndScale, eased);

            if (t >= 1f)
            {
                _tweens.RemoveAt(i);
                continue;
            }

            _tweens[i] = tween;
        }
    }

    public void CancelTweensForEntity(int handle)
    {
        for (int i = _tweens.Count - 1; i >= 0; i--)
        {
            if (_tweens[i].Handle == handle)
                _tweens.RemoveAt(i);
        }
    }

    public void ClearTweens()
    {
        _tweens.Clear();
    }

    private static EaseType ParseEasing(string name)
    {
        if (string.IsNullOrEmpty(name)) return EaseType.Linear;
        switch (name.ToLowerInvariant())
        {
            case "ease_in": return EaseType.EaseIn;
            case "ease_out": return EaseType.EaseOut;
            case "ease_in_out": return EaseType.EaseInOut;
            case "bounce": return EaseType.Bounce;
            case "elastic": return EaseType.Elastic;
            default: return EaseType.Linear;
        }
    }

    private static float ApplyEasing(float t, EaseType type)
    {
        switch (type)
        {
            case EaseType.EaseIn: return t * t;
            case EaseType.EaseOut: return 1f - (1f - t) * (1f - t);
            case EaseType.EaseInOut: return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
            case EaseType.Bounce: return BounceOut(t);
            case EaseType.Elastic:
                if (t <= 0f) return 0f;
                if (t >= 1f) return 1f;
                return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
            default: return t;
        }
    }

    private static float BounceOut(float t)
    {
        if (t < 1f / 2.75f) return 7.5625f * t * t;
        if (t < 2f / 2.75f) { t -= 1.5f / 2.75f; return 7.5625f * t * t + 0.75f; }
        if (t < 2.5f / 2.75f) { t -= 2.25f / 2.75f; return 7.5625f * t * t + 0.9375f; }
        t -= 2.625f / 2.75f;
        return 7.5625f * t * t + 0.984375f;
    }
}
