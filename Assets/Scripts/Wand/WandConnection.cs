using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Manages BLE connection to the MagicWand via the native CoreBluetooth plugin.
/// Polls the native plugin each frame and exposes wand state:
///   - Connection state, button, rotation (gyro)
///   - Orientation (roll, pitch, yaw) and facing detection relative to a calibrated front direction.
///
/// Add this component to a persistent GameObject (e.g. GameManager).
/// Call Calibrate() while the user faces the front of the display to set the reference direction.
/// </summary>
public class WandConnection : MonoBehaviour
{
    public enum ConnectionState { Disconnected = 0, Scanning = 1, Connecting = 2, Connected = 3 }

    public enum FacingSide { Front, Right, Back, Left }

    public static WandConnection Instance { get; private set; }

    // ── Connection ───────────────────────────────────────────────────────
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public bool ButtonPressed { get; private set; }

    /// <summary>Raw wand rotation this frame (gyro). Resets each frame.</summary>
    public Vector2 Rotation { get; private set; }

    /// <summary>Raw wand acceleration this frame (hundredths of g). Resets each frame.</summary>
    public Vector3 Acceleration { get; private set; }

    // ── Orientation ──────────────────────────────────────────────────────
    /// <summary>Roll in degrees (-180 to 180).</summary>
    public float Roll { get; private set; }
    /// <summary>Pitch in degrees (-90 to 90).</summary>
    public float Pitch { get; private set; }
    /// <summary>Yaw (compass heading) in degrees (-180 to 180).</summary>
    public float Yaw { get; private set; }

    /// <summary>Yaw relative to the calibrated front direction (-180 to 180).
    /// 0 = front, ±180 = back, +90 = right, -90 = left.</summary>
    public float RelativeYaw { get; private set; }

    /// <summary>
    /// Unity-ready quaternion rotation using relative yaw. No wrapping discontinuities.
    /// </summary>
    public Quaternion OrientationQuat { get; private set; } = Quaternion.identity;

    /// <summary>Which side of the display the user is on.</summary>
    public FacingSide Facing { get; private set; } = FacingSide.Front;

    /// <summary>True after Calibrate() has been called at least once.</summary>
    public bool IsCalibrated { get; private set; }

    [SerializeField] private bool autoConnect = true;
    [SerializeField] private bool autoCalibrate = true;
    [SerializeField, Range(1f, 30f)] private float smoothingSpeed = 10f;

    private float _calibrationYaw;
    private float _smoothYaw;
    private bool _smoothInitialized;

    // IMU settling — delay auto-calibration until yaw readings stabilize
    private float _lastRawYaw;
    private int _stableFrameCount;
    private bool _imuSettled;
    private const int RequiredStableFrames = 15;    // ~1.5s at 10 Hz ORI rate
    private const float StabilityThreshold = 3f;    // degrees

    // ── Native plugin bindings (macOS only) ──────────────────────────────
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
    [DllImport("WandBLE")] private static extern void WandBLE_Initialize();
    [DllImport("WandBLE")] private static extern void WandBLE_StartScan();
    [DllImport("WandBLE")] private static extern void WandBLE_StopScan();
    [DllImport("WandBLE")] private static extern void WandBLE_Disconnect();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetState();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetButton();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetRotX();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetRotY();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetRoll();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetPitch();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetYaw();
    [DllImport("WandBLE")] private static extern void WandBLE_ConsumeRotation();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetAccX();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetAccY();
    [DllImport("WandBLE")] private static extern int  WandBLE_GetAccZ();
    [DllImport("WandBLE")] private static extern void WandBLE_ConsumeAcceleration();
    [DllImport("WandBLE")] private static extern void WandBLE_Shutdown();
#endif

    private bool _initialized;
    private ConnectionState _prevState;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        try
        {
            WandBLE_Initialize();
            _initialized = true;
            Debug.Log("[Wand] Native BLE plugin initialized");

            if (autoConnect)
                Connect();
        }
        catch (DllNotFoundException)
        {
            Debug.LogError("[Wand] WandBLE.bundle not found in Plugins. Run build_plugin.sh.");
        }
        catch (EntryPointNotFoundException ex)
        {
            Debug.LogError($"[Wand] Plugin entry point missing: {ex.Message}");
        }
#else
        Debug.LogWarning("[Wand] BLE wand is only supported on macOS");
#endif
    }

    public void Connect()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        if (!_initialized) return;
        WandBLE_StartScan();
#endif
    }

    public void Disconnect()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        if (!_initialized) return;
        WandBLE_Disconnect();
#endif
        State = ConnectionState.Disconnected;
        ButtonPressed = false;
        Rotation = Vector2.zero;
        Acceleration = Vector3.zero;
        _imuSettled = false;
        _stableFrameCount = 0;
        _smoothInitialized = false;
        IsCalibrated = false;
    }

    /// <summary>
    /// Sets the current yaw as the "front" reference direction.
    /// Call this while the user faces the front of the display.
    /// </summary>
    public void Calibrate()
    {
        // Ignore if we don't have real orientation data yet
        if (State != ConnectionState.Connected || (Roll == 0f && Pitch == 0f && Yaw == 0f))
        {
            _pendingCalibrate = true;
            return;
        }
        _pendingCalibrate = false;
        _calibrationYaw = Yaw;
        IsCalibrated = true;
        Debug.Log($"[Wand] Calibrated front direction at yaw {_calibrationYaw:F1}°");
    }

    private bool _pendingCalibrate;

    private void Update()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        if (!_initialized) return;

        // Poll native state
        State = (ConnectionState)WandBLE_GetState();
        ButtonPressed = WandBLE_GetButton() != 0;
        // Negate vertical axes to match Unity coordinate system
        // (same convention as Roll/Yaw negation below)
        Rotation = new Vector2(WandBLE_GetRotX(), -WandBLE_GetRotY());
        WandBLE_ConsumeRotation();
        // Don't consume acceleration — let atomics hold last value until next BLE packet.
        // This is critical for delta-based detection: if Unity runs faster than BLE,
        // current == prev → delta = 0 (correct). Consuming would create phantom deltas.
        Acceleration = new Vector3(WandBLE_GetAccX(), WandBLE_GetAccY(), -WandBLE_GetAccZ());

        // Orientation (firmware sends degrees × 10 with ×360 scaling, normalize to ±180)
        Roll  = NormalizeAngle(-WandBLE_GetRoll() / 10f);
        Pitch = NormalizeAngle(WandBLE_GetPitch() / 10f);
        float rawYaw = NormalizeAngle(-WandBLE_GetYaw() / 10f);

        // Smooth yaw to reduce overshoot from IMU's Kalman filter settling
        if (!_smoothInitialized)
        {
            _smoothYaw = rawYaw;
            _smoothInitialized = true;
        }
        else
        {
            // Use shortest-path angular interpolation to avoid jumps at ±180°
            float delta = NormalizeAngle(rawYaw - _smoothYaw);
            _smoothYaw = NormalizeAngle(_smoothYaw + delta * Mathf.Min(1f, smoothingSpeed * Time.deltaTime));
        }
        Yaw = _smoothYaw;

        // Track IMU settling — yaw must be stable for several consecutive frames
        bool hasData = Roll != 0f || Pitch != 0f || Yaw != 0f;
        if (hasData && !_imuSettled)
        {
            float yawDelta = Mathf.Abs(NormalizeAngle(rawYaw - _lastRawYaw));
            _lastRawYaw = rawYaw;
            if (yawDelta < StabilityThreshold)
                _stableFrameCount++;
            else
                _stableFrameCount = 0;

            if (_stableFrameCount >= RequiredStableFrames)
            {
                _imuSettled = true;
                Debug.Log("[Wand] IMU settled");
            }
        }

        // Auto-calibrate or fulfill pending calibrate once IMU has settled
        if (hasData && _imuSettled && State == ConnectionState.Connected)
        {
            if (_pendingCalibrate || (autoCalibrate && !IsCalibrated))
            {
                _pendingCalibrate = false;
                _calibrationYaw = Yaw;
                IsCalibrated = true;
                Debug.Log($"[Wand] Calibrated front direction at yaw {_calibrationYaw:F1}°");
            }
        }

        // Compute relative yaw and facing side
        if (IsCalibrated)
        {
            RelativeYaw = NormalizeAngle(Yaw - _calibrationYaw);
            Facing = ClassifyFacing(RelativeYaw);

            // Build quaternion from IMU angles — no wrapping discontinuities
            OrientationQuat = Quaternion.Euler(Pitch, RelativeYaw, Roll);
        }

        // Log state transitions
        if (State != _prevState)
        {
            Debug.Log($"[Wand] {_prevState} → {State}");
            _prevState = State;
        }
#endif
    }

    /// <summary>Normalizes an angle to the range (-180, 180].</summary>
    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f)  angle -= 360f;
        while (angle <= -180f) angle += 360f;
        return angle;
    }

    /// <summary>Classifies a relative yaw into front/right/back/left quadrants.</summary>
    private static FacingSide ClassifyFacing(float relYaw)
    {
        float abs = Mathf.Abs(relYaw);
        if (abs <= 45f)  return FacingSide.Front;
        if (abs >= 135f) return FacingSide.Back;
        return relYaw > 0f ? FacingSide.Right : FacingSide.Left;
    }

    private void OnDestroy()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        if (_initialized) WandBLE_Shutdown();
        _initialized = false;
#endif
    }

    private void OnApplicationQuit()
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        if (_initialized) WandBLE_Shutdown();
        _initialized = false;
#endif
    }
}
