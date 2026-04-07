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

    // --- Wand Acceleration-Based Swing Detection ---
    [Header("Wand: Acceleration Swing Detection")]
    [SerializeField] [Tooltip("Minimum accel delta magnitude (g×100) to register a swing")]
    private float accelSwingThreshold = 80f;

    [Header("Wand: IMU Axis Mapping")]
    private int horizontalAxis = 1;
    private int verticalAxis = 2;

    [Header("Debug: Accel Visualizer")]
    [SerializeField] [Tooltip("Show on-screen dot that moves with wand acceleration")]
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
    // This telescopes the sum of all frame deltas into a single subtraction,
    // absorbing pre-swing wind-up and deceleration spikes.
    private struct AccelRecord { public float time; public Vector3 accel; }
    private readonly Queue<AccelRecord> _accelHistory = new Queue<AccelRecord>();
    [Header("Accel Lookback Window")]
    [SerializeField] [Tooltip("How far back to compare acceleration (seconds)")]
    private float accelLookbackTime = 0.1f;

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
            // Clear accel history on both press and release edges
            if (buttonNow != _prevButtonPressed)
            {
                _accelHistory.Clear();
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
            UpdateCircleDetection(false, false, false, false);
            return;
        }

        SwingDir detected = SwingDir.None;

        if (isWand)
        {
            // --- Acceleration macro-delta: current vs lookbackTime ago ---
            float now = Time.time;
            Vector3 currentAccel = WandConnection.Instance.Acceleration;

            // Record current frame
            _accelHistory.Enqueue(new AccelRecord { time = now, accel = currentAccel });

            // Prune entries older than lookback window
            while (_accelHistory.Count > 1 && now - _accelHistory.Peek().time > accelLookbackTime)
                _accelHistory.Dequeue();

            // Macro-delta: net acceleration change over the lookback window
            // Telescopes sum of all frame deltas into a single subtraction
            Vector3 macroDelta = currentAccel - _accelHistory.Peek().accel;
            AccelDelta = macroDelta;

            // Extract mapped axes
            float hVal = macroDelta[horizontalAxis];
            float vVal = -macroDelta[verticalAxis];

            LookY = vVal;

            // Debug: show macro-delta as dot position
            if (debugMoveCursor && _debugIndicator != null)
            {
                _debugIndicator.anchoredPosition = new Vector2(
                    hVal * cursorSensitivity,
                    vVal * cursorSensitivity);
            }

            float absH = Mathf.Abs(hVal);
            float absV = Mathf.Abs(vVal);
            float dominant = Mathf.Max(absH, absV);

            if (dominant > accelSwingThreshold)
            {
                if (absH > absV)
                {
                    bool goingLeft = hVal < 0f;
                    if (mirror) goingLeft = !goingLeft;
                    detected = goingLeft ? SwingDir.Left : SwingDir.Right;
                }
                else
                {
                    detected = vVal > 0f ? SwingDir.Up : SwingDir.Down;
                }

                // Clear history after firing to prevent re-triggering on same motion
                _accelHistory.Clear();

                string label = detected == SwingDir.Up ? "DOWN" : detected == SwingDir.Down ? "UP" : detected.ToString();
                Debug.Log($"[Accel Swing] macro=({macroDelta.x:F0},{macroDelta.y:F0},{macroDelta.z:F0}) h={hVal:F0} v={vVal:F0} → {label}");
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
