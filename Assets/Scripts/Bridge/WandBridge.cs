using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for wand state:
///   holo.wand.connected       — bool
///   holo.wand.button          — bool
///   holo.wand.roll / pitch / yaw — degrees
///   holo.wand.facing          — "front" / "back" / "left" / "right"
///   holo.wand.relative_yaw    — degrees relative to calibrated front (-180 to 180)
///   holo.wand.calibrate()     — set current direction as front
///   holo.wand.connect()       — start scanning
///   holo.wand.disconnect()    — disconnect
/// </summary>
public static class WandBridge
{
    public static void Register(Script script, Table holo)
    {
        Table wand = new Table(script);
        holo["wand"] = wand;

        wand["connect"] = DynValue.NewCallback((ctx, args) =>
        {
            WandConnection.Instance?.Connect();
            return DynValue.Nil;
        });

        wand["disconnect"] = DynValue.NewCallback((ctx, args) =>
        {
            WandConnection.Instance?.Disconnect();
            return DynValue.Nil;
        });

        wand["calibrate"] = DynValue.NewCallback((ctx, args) =>
        {
            WandConnection.Instance?.Calibrate();
            return DynValue.Nil;
        });
    }

    /// <summary>Updates the holo.wand polling table each frame.</summary>
    public static void UpdateWandTable(Table holo)
    {
        Table wand = holo.Get("wand").Table;
        if (wand == null) return;

        var conn = WandConnection.Instance;
        if (conn == null)
        {
            wand["connected"] = false;
            wand["button"] = false;
            return;
        }

        wand["connected"] = conn.State == WandConnection.ConnectionState.Connected;
        wand["button"] = conn.ButtonPressed;

        // Orientation
        wand["roll"]  = conn.Roll;
        wand["pitch"] = conn.Pitch;
        wand["yaw"]   = conn.Yaw;

        // Unity-ready quaternion (uses relative yaw, no wrapping jumps)
        var q = conn.OrientationQuat;
        wand["ori_x"] = (double)q.x;
        wand["ori_y"] = (double)q.y;
        wand["ori_z"] = (double)q.z;
        wand["ori_w"] = (double)q.w;

        // Facing
        wand["relative_yaw"] = conn.RelativeYaw;
        wand["facing"] = conn.Facing.ToString().ToLower();
    }
}
