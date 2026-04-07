using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum InputSide { Front, Back, Left, Right }

[RequireComponent(typeof(PlayerInput))]
public class InputManager : MonoBehaviour
{
    public InputSide CurrentSide { get; set; } = InputSide.Front;

    /// <summary>
    /// When true, all sides behave as Front for input mapping (no mirroring, no side-specific rotation).
    /// Used with uniform_sides setting where all display sides show the same camera texture.
    /// </summary>
    public bool UniformSides { get; set; } = false;

    private InputSide EffectiveSide => UniformSides ? InputSide.Front : CurrentSide;

    public Vector3 InputDirection => EffectiveSide switch
    {
        InputSide.Front => Vector3.forward,
        InputSide.Back  => Vector3.back,
        InputSide.Left  => Vector3.left,
        InputSide.Right => Vector3.right,
        _ => Vector3.forward
    };

    // Rotation axes per swing direction, remapped by current side.
    public Vector3 SwingUpRot => EffectiveSide switch
    {
        InputSide.Front => new Vector3(-90, 0, 0),
        InputSide.Right => new Vector3(0, 0, -90),
        InputSide.Back  => new Vector3(90, 0, 0),
        InputSide.Left  => new Vector3(0, 0, 90),
        _ => new Vector3(-90, 0, 0)
    };

    public Vector3 SwingDownRot => EffectiveSide switch
    {
        InputSide.Front => new Vector3(90, 0, 0),
        InputSide.Right => new Vector3(0, 0, 90),
        InputSide.Back  => new Vector3(-90, 0, 0),
        InputSide.Left  => new Vector3(0, 0, -90),
        _ => new Vector3(90, 0, 0)
    };

    public Vector3 SwingLeftRot => EffectiveSide switch
    {
        InputSide.Front => new Vector3(0, 90, 0),
        InputSide.Right => new Vector3(0, 90, 0),
        InputSide.Back  => new Vector3(0, -90, 0),
        InputSide.Left  => new Vector3(0, -90, 0),
        _ => new Vector3(0, 90, 0)
    };

    public Vector3 SwingRightRot => EffectiveSide switch
    {
        InputSide.Front => new Vector3(0, -90, 0),
        InputSide.Right => new Vector3(0, -90, 0),
        InputSide.Back  => new Vector3(0, 90, 0),
        InputSide.Left  => new Vector3(0, 90, 0),
        _ => new Vector3(0, -90, 0)
    };

    public bool isSwinging => swingLeft || swingRight || swingUp || swingDown;
    public bool swingLeft = false;
    public bool swingRight = false;
    public bool swingUp = false;
    public bool swingDown = false;
    public bool swingCircle = false;

    /// <summary>Raw vertical input velocity this frame (mouse delta Y or wand accel Y delta).</summary>
    public float LookY { get; private set; }

    /// <summary>Raw acceleration delta this frame (jerk). For debug visualization.</summary>
    public Vector3 AccelDelta { get; private set; }

    private PlayerInput playerInput;
    private InputAction lookAction;

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
    }

    private void Start()
    {
        if (playerInput != null && playerInput.actions != null)
        {
            lookAction = playerInput.actions.FindAction("Look");
            if (lookAction != null)
            {
                lookAction.Enable();
                lookAction.performed += OnLookPerformed;
                lookAction.canceled += OnLookCanceled;
            }

            playerInput.onActionTriggered += OnActionTriggered;
        }

        // Create debug accel indicator
        if (debugMoveCursor)
        {
            var canvasGo = new GameObject("AccelDebugCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;
            canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();

            var dotGo = new GameObject("AccelDot");
            dotGo.transform.SetParent(canvasGo.transform, false);
            var img = dotGo.AddComponent<UnityEngine.UI.Image>();
            img.color = Color.red;
            _debugIndicator = dotGo.GetComponent<RectTransform>();
            _debugIndicator.sizeDelta = new Vector2(20, 20);
            _debugIndicator.anchoredPosition = Vector2.zero;
        }
    }

    private void OnDestroy()
    {
        if (lookAction != null)
        {
            lookAction.performed -= OnLookPerformed;
            lookAction.canceled -= OnLookCanceled;
        }

        if (playerInput != null)
        {
            playerInput.onActionTriggered -= OnActionTriggered;
        }
    }

    private void OnActionTriggered(InputAction.CallbackContext context)
    {
        Debug.Log($"Action triggered: {context.action.name} - phase: {context.phase}");
    }

    // --- Sensor Fusion Swing Detection (Accel + Gyro) ---
    [Header("Wand: Accel Swing Detection")]
    [SerializeField] [Tooltip("Accel delta magnitude (g×100) that equals 'full strength' for normalization")]
    private float accelSwingThreshold = 80f;

    [Header("Wand: Gyro Swing Detection")]
    [SerializeField] [Tooltip("Accumulated gyro magnitude over lookback that equals 'full strength'")]
    private float gyroSwingThreshold = 50f;
    [SerializeField] [Range(0f, 1f)] [Tooltip("0 = accel only, 1 = gyro only, 0.5 = equal blend")]
    private float gyroWeight = 0.5f;
    [SerializeField] [Tooltip("Invert gyro horizontal axis if direction is flipped")]
    private bool invertGyroH;
    [SerializeField] [Tooltip("Invert gyro vertical axis if direction is flipped")]
    private bool invertGyroV;

    [Header("Wand: IMU Axis Mapping")]
    private int horizontalAxis = 1;
    private int verticalAxis = 2;

    [Header("Debug: Swing Visualizer")]
    [SerializeField] [Tooltip("Show on-screen dot that moves with fused swing signal")]
    private bool debugMoveCursor = true;
    [SerializeField] private float cursorSensitivity = 0.5f;
    private RectTransform _debugIndicator;

    // --- Mouse Fallback ---
    [Header("Mouse: Fallback Swing Detection")]
    [SerializeField] [Tooltip("Minimum mouse delta to register a swing")]
    private float mouseSwingThreshold = 10f;

    // --- Button Debounce ---
    [Header("Button Debounce")]
    [SerializeField] [Tooltip("Ignore swing input for this long after button press")]
    private float buttonDebounceTime = 0.1f;
    private float _buttonDebounceTimer;
    private bool _prevButtonPressed;

    // --- Cooldowns ---
    [Header("Cooldowns")]
    [SerializeField] private float swingCooldown = 0.3f;
    [SerializeField] [Tooltip("Suppress opposite direction after swing to block rebound/deceleration")]
    private float reboundSuppression = 0.25f;

    // When true, left/right swings are mirrored when the user is behind the display
    [SerializeField] private bool mirrorWhenBehind = true;

    // Per-direction cooldowns
    private float _cooldownUp, _cooldownDown, _cooldownLeft, _cooldownRight;

    // Acceleration macro-delta: compare current accel to accel N seconds ago
    private struct AccelRecord { public float time; public Vector3 accel; }
    private readonly Queue<AccelRecord> _accelHistory = new Queue<AccelRecord>();
    [Header("Lookback Window")]
    [SerializeField] [Tooltip("How far back to compare acceleration / accumulate gyro (seconds)")]
    private float accelLookbackTime = 0.1f;

    // EMA smoothing on raw acceleration to dampen single-frame sensor spikes
    [Header("Accel Smoothing")]
    [SerializeField] [Tooltip("EMA factor (0-1). Lower = smoother but laggier")]
    private float accelSmoothFactor = 0.4f;
    private Vector3 _smoothedAccel;
    private bool _smoothedAccelInitialized;

    // Gyro accumulation over lookback window (ROT is consumed each frame, so we sum)
    private struct GyroRecord { public float time; public Vector2 rot; }
    private readonly Queue<GyroRecord> _gyroHistory = new Queue<GyroRecord>();

    // Confirmation: require N consecutive frames above threshold in same direction
    [Header("Swing Confirmation")]
    [SerializeField] [Tooltip("Consecutive frames above threshold before firing")]
    private int confirmationFrames = 2;
    private SwingDir _candidateDir = SwingDir.None;
    private int _candidateCount;

    // Circle detection
    [Header("Circle Gesture")]
    [SerializeField] private float circleTimeWindow = 2.0f;
    private bool _circleHitUp, _circleHitDown, _circleHitLeft, _circleHitRight;
    private float _circleTimer;
    private bool _circleCooldown;
    private float _circleCooldownTimer;

    private enum SwingDir { None, Up, Down, Left, Right }

    private void Update()
    {
        swingLeft = false;
        swingRight = false;
        swingUp = false;
        swingDown = false;
        swingCircle = false;

        if (playerInput == null || playerInput.actions == null) return;

        // Tick cooldowns
        float dt = Time.deltaTime;
        _cooldownUp    = Mathf.Max(0f, _cooldownUp - dt);
        _cooldownDown  = Mathf.Max(0f, _cooldownDown - dt);
        _cooldownLeft  = Mathf.Max(0f, _cooldownLeft - dt);
        _cooldownRight = Mathf.Max(0f, _cooldownRight - dt);

        // Mirror logic
        bool mirror = mirrorWhenBehind
            && WandConnection.Instance != null
            && WandConnection.Instance.IsCalibrated
            && WandConnection.Instance.Facing == WandConnection.FacingSide.Back;

        if (EffectiveSide == InputSide.Back || EffectiveSide == InputSide.Left)
            mirror = !mirror;

        // Determine input source
        bool isWand = WandConnection.Instance != null
            && WandConnection.Instance.State == WandConnection.ConnectionState.Connected;

        // --- Button Debounce + Edge Reset ---
        if (isWand)
        {
            bool buttonNow = WandConnection.Instance.ButtonPressed;
            // Clear all history + smoothing on both press and release edges
            if (buttonNow != _prevButtonPressed)
            {
                _accelHistory.Clear();
                _gyroHistory.Clear();
                _smoothedAccelInitialized = false;
                _candidateDir = SwingDir.None;
                _candidateCount = 0;
                if (buttonNow) _buttonDebounceTimer = buttonDebounceTime;
            }
            _prevButtonPressed = buttonNow;

            // No swing detection when button not held
            if (!buttonNow)
            {
                UpdateCircleDetection(false, false, false, false);
                return;
            }
        }
        if (_buttonDebounceTimer > 0f)
        {
            _buttonDebounceTimer -= dt;
            _accelHistory.Clear();
            _gyroHistory.Clear();
            _smoothedAccelInitialized = false;
            _candidateDir = SwingDir.None;
            _candidateCount = 0;
            UpdateCircleDetection(false, false, false, false);
            return;
        }

        SwingDir detected = SwingDir.None;

        if (isWand)
        {
            // --- Sensor Fusion: Accel macro-delta + Gyro accumulation ---
            float now = Time.time;
            Vector3 rawAccel = WandConnection.Instance.Acceleration;
            Vector2 rawGyro = WandConnection.Instance.Rotation; // consumed each frame

            // ── Accel: EMA smoothing + macro-delta ──
            if (!_smoothedAccelInitialized)
            {
                _smoothedAccel = rawAccel;
                _smoothedAccelInitialized = true;
            }
            else
            {
                _smoothedAccel = Vector3.Lerp(_smoothedAccel, rawAccel, accelSmoothFactor);
            }
            Vector3 currentAccel = _smoothedAccel;

            _accelHistory.Enqueue(new AccelRecord { time = now, accel = currentAccel });

            // Check lookback guard BEFORE pruning
            float oldestAge = now - _accelHistory.Peek().time;
            bool windowReady = oldestAge >= accelLookbackTime;

            while (_accelHistory.Count > 1 && now - _accelHistory.Peek().time > accelLookbackTime)
                _accelHistory.Dequeue();

            Vector3 macroDelta = currentAccel - _accelHistory.Peek().accel;
            AccelDelta = macroDelta;

            // ── Gyro: accumulate over lookback window ──
            // ROT is consumed per frame, so each value is incremental rotation.
            // Sum over the window = total rotation during the lookback period.
            _gyroHistory.Enqueue(new GyroRecord { time = now, rot = rawGyro });
            while (_gyroHistory.Count > 1 && now - _gyroHistory.Peek().time > accelLookbackTime)
                _gyroHistory.Dequeue();

            Vector2 gyroSum = Vector2.zero;
            foreach (var rec in _gyroHistory)
                gyroSum += rec.rot;
            // gyroSum.x = rotX = -gz*3 → horizontal swing (Z-axis gyro)
            // gyroSum.y = rotY = gy*3  → vertical swing (Y-axis gyro)

            // ── Fuse: normalize both signals, blend with weights ──
            float accelWeight = 1f - gyroWeight;

            // Accel component (from macro-delta mapped axes)
            float accelH = macroDelta[horizontalAxis] / accelSwingThreshold;
            float accelV = macroDelta[verticalAxis] / accelSwingThreshold;

            // Gyro component (from accumulated rotation)
            float gyroH = (invertGyroH ? -1f : 1f) * gyroSum.x / gyroSwingThreshold;
            float gyroV = (invertGyroV ? -1f : 1f) * gyroSum.y / gyroSwingThreshold;

            // Fused signal (in normalized space: 1.0 = threshold)
            float fusedH = accelWeight * accelH + gyroWeight * gyroH;
            float fusedV = accelWeight * accelV + gyroWeight * gyroV;

            LookY = fusedV;

            // Debug: show fused signal as dot position
            if (debugMoveCursor && _debugIndicator != null)
            {
                _debugIndicator.anchoredPosition = new Vector2(
                    fusedH * cursorSensitivity * accelSwingThreshold,
                    fusedV * cursorSensitivity * accelSwingThreshold);
            }

            // Minimum lookback guard: don't fire swings until window is fully populated
            if (!windowReady)
            {
                UpdateCircleDetection(false, false, false, false);
                return;
            }

            float absH = Mathf.Abs(fusedH);
            float absV = Mathf.Abs(fusedV);
            float dominant = Mathf.Max(absH, absV);

            if (dominant > 1.0f) // 1.0 = combined threshold in normalized space
            {
                SwingDir dir;
                if (absH > absV)
                {
                    bool goingLeft = fusedH < 0f;
                    if (mirror) goingLeft = !goingLeft;
                    dir = goingLeft ? SwingDir.Left : SwingDir.Right;
                }
                else
                {
                    dir = fusedV > 0f ? SwingDir.Up : SwingDir.Down;
                }

                // Confirmation: require consecutive frames in same direction
                if (dir == _candidateDir)
                {
                    _candidateCount++;
                }
                else
                {
                    _candidateDir = dir;
                    _candidateCount = 1;
                }

                if (_candidateCount >= confirmationFrames)
                {
                    detected = dir;
                    // Clear history + confirmation state after firing
                    _accelHistory.Clear();
                    _gyroHistory.Clear();
                    _smoothedAccel = rawAccel;
                    _candidateDir = SwingDir.None;
                    _candidateCount = 0;

                    string label = detected == SwingDir.Up ? "DOWN" : detected == SwingDir.Down ? "UP" : detected.ToString();
                    Debug.Log($"[Swing] fused=({fusedH:F2},{fusedV:F2}) accel=({accelH:F2},{accelV:F2}) gyro=({gyroH:F2},{gyroV:F2}) → {label}");
                }
            }
            else
            {
                // Below threshold — reset confirmation
                _candidateDir = SwingDir.None;
                _candidateCount = 0;
            }
        }
        else
        {
            // --- Mouse fallback (same as original gyro-based approach) ---
            InputAction look = playerInput.actions.FindAction("Look");
            if (look != null)
            {
                Vector2 mouseDelta = look.ReadValue<Vector2>();
                LookY = mouseDelta.y;

                float absX = Mathf.Abs(mouseDelta.x);
                float absY = Mathf.Abs(mouseDelta.y);
                float dominant = Mathf.Max(absX, absY);

                if (dominant > mouseSwingThreshold)
                {
                    if (absX > absY)
                    {
                        bool goingLeft = mouseDelta.x < 0f;
                        if (mirror) goingLeft = !goingLeft;
                        detected = goingLeft ? SwingDir.Left : SwingDir.Right;
                    }
                    else
                    {
                        detected = mouseDelta.y > 0f ? SwingDir.Up : SwingDir.Down;
                    }
                }
            }
        }

        // Feed into circle detection
        UpdateCircleDetection(
            detected == SwingDir.Up, detected == SwingDir.Down,
            detected == SwingDir.Left, detected == SwingDir.Right);

        // Fire swing with cooldown + rebound suppression
        if (detected != SwingDir.None)
        {
            switch (detected)
            {
                case SwingDir.Up when _cooldownUp <= 0f:
                    swingUp = true; _cooldownUp = swingCooldown;
                    _cooldownDown = Mathf.Max(_cooldownDown, reboundSuppression);
                    Debug.Log("[Swing FIRED] UP");
                    break;
                case SwingDir.Down when _cooldownDown <= 0f:
                    swingDown = true; _cooldownDown = swingCooldown;
                    _cooldownUp = Mathf.Max(_cooldownUp, reboundSuppression);
                    Debug.Log("[Swing FIRED] DOWN");
                    break;
                case SwingDir.Left when _cooldownLeft <= 0f:
                    swingLeft = true; _cooldownLeft = swingCooldown;
                    _cooldownRight = Mathf.Max(_cooldownRight, reboundSuppression);
                    Debug.Log("[Swing FIRED] LEFT");
                    break;
                case SwingDir.Right when _cooldownRight <= 0f:
                    swingRight = true; _cooldownRight = swingCooldown;
                    _cooldownLeft = Mathf.Max(_cooldownLeft, reboundSuppression);
                    Debug.Log("[Swing FIRED] RIGHT");
                    break;
            }
        }
    }

    private void UpdateCircleDetection(bool candUp, bool candDown, bool candLeft, bool candRight)
    {
        if (_circleCooldown)
        {
            _circleCooldownTimer -= Time.deltaTime;
            if (_circleCooldownTimer <= 0f) _circleCooldown = false;
            return;
        }

        if (candUp) _circleHitUp = true;
        if (candDown) _circleHitDown = true;
        if (candLeft) _circleHitLeft = true;
        if (candRight) _circleHitRight = true;

        if (_circleHitUp || _circleHitDown || _circleHitLeft || _circleHitRight)
            _circleTimer += Time.deltaTime;

        if (_circleHitUp && _circleHitDown && _circleHitLeft && _circleHitRight)
        {
            swingCircle = true;
            ResetCircleState();
            _circleCooldown = true;
            _circleCooldownTimer = 1.0f;
            return;
        }

        if (_circleTimer > circleTimeWindow)
        {
            ResetCircleState();
        }
    }

    private void ResetCircleState()
    {
        _circleHitUp = false;
        _circleHitDown = false;
        _circleHitLeft = false;
        _circleHitRight = false;
        _circleTimer = 0f;
    }

    private void OnLookPerformed(InputAction.CallbackContext context)
    {
        // Mouse look callback — kept for debugging
    }

    private void OnLookCanceled(InputAction.CallbackContext context)
    {
    }
}
