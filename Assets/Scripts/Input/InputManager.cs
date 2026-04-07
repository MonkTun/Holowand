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
    // Front: up/down = X rot, left/right = Y rot
    // Right: up/down = Z rot, left/right = Y rot
    // Back:  up/down = X rot, left/right = Y rot (flipped)
    // Left:  up/down = Z rot, left/right = Y rot (flipped)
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

    /// <summary>Raw vertical input velocity this frame (mouse delta Y or wand gyro Y).</summary>
    public float LookY { get; private set; }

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
                
                Debug.Log("Successfully bound Look action!");
            }
            else
            {
                Debug.LogError("Could not find 'Look' action in PlayerInput!");
            }
            
            playerInput.onActionTriggered += OnActionTriggered;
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

    // --- Layer 1: EMA Low-Pass Filter ---
    [Header("Layer 1: EMA Smoothing")]
    [SerializeField] [Tooltip("EMA coefficient (0 = max smooth, 1 = no filter)")]
    private float emaAlpha = 0.5f;
    private Vector2 _smoothedInput;

    // --- Layer 2: Button-Press Debounce ---
    [Header("Layer 2: Button Debounce")]
    [SerializeField] [Tooltip("Ignore swing input for this long after button press")]
    private float buttonDebounceTime = 0.1f;
    private float _buttonDebounceTimer;
    private bool _prevButtonPressed;

    // --- Layer 3: Intent Buffering ---
    [Header("Layer 3: Intent Buffer")]
    [SerializeField] [Tooltip("Minimum magnitude to start buffering")]
    private float entryThreshold = 5f;
    [SerializeField] [Tooltip("Peak magnitude required to confirm swing")]
    private float swingThreshold = 18f;
    [SerializeField] [Tooltip("How long to collect samples before deciding")]
    private float intentBufferTime = 0.1f;
    [SerializeField] [Tooltip("Fraction of samples that must agree on direction")]
    private float consistencyRatio = 0.6f;
    [SerializeField] [Tooltip("Minimum non-zero samples in buffer to confirm")]
    private int minSamples = 3;

    // Cooldown in seconds after a swing fires before the same direction can fire again
    [Header("General")]
    [SerializeField] private float swingCooldown = 0.3f;

    // Wand input scaling — converts raw gyro ROT values to the same range as mouse deltas
    [SerializeField] private float wandSensitivity = 0.05f;

    // When true, left/right swings are mirrored when the user is behind the display
    [SerializeField] private bool mirrorWhenBehind = true;

    // Intent buffer state
    private enum SwingDir { None, Up, Down, Left, Right }
    private bool _buffering;
    private float _bufferStart;
    private float _bufferPeak;
    private int _sampleCount;
    private int[] _dirCounts = new int[5]; // indexed by SwingDir

    // Per-direction cooldowns
    private float _cooldownUp, _cooldownDown, _cooldownLeft, _cooldownRight;

    // Circle detection — fires when all 4 swing directions are hit within a time window
    [SerializeField] private float circleTimeWindow = 2.0f;
    private bool _circleHitUp, _circleHitDown, _circleHitLeft, _circleHitRight;
    private float _circleTimer;
    private bool _circleCooldown;
    private float _circleCooldownTimer;

    private void Update()
    {
        swingLeft = false;
        swingRight = false;
        swingUp = false;
        swingDown = false;
        swingCircle = false;

        if (playerInput == null || playerInput.actions == null) return;

        InputAction lookAction = playerInput.actions.FindAction("Look");
        if (lookAction == null) return;

        Vector2 rawInput = lookAction.ReadValue<Vector2>();
        bool isWand = false;

        // Blend in wand rotation when connected (wand takes priority)
        if (WandConnection.Instance != null &&
            WandConnection.Instance.State == WandConnection.ConnectionState.Connected)
        {
            Vector2 wandRot = WandConnection.Instance.Rotation * wandSensitivity;
            if (wandRot.sqrMagnitude > 0.001f)
            {
                rawInput = wandRot;
                isWand = true;
            }
        }

        // --- Layer 1: EMA Low-Pass Filter ---
        _smoothedInput = _smoothedInput * (1f - emaAlpha) + rawInput * emaAlpha;
        Vector2 lookInput = _smoothedInput;

        LookY = lookInput.y;

        // --- Layer 2: Button-Press Debounce ---
        if (isWand)
        {
            bool buttonNow = WandConnection.Instance.ButtonPressed;
            if (buttonNow && !_prevButtonPressed)
                _buttonDebounceTimer = buttonDebounceTime;
            _prevButtonPressed = buttonNow;
        }
        if (_buttonDebounceTimer > 0f)
        {
            _buttonDebounceTimer -= Time.deltaTime;
            ResetBuffer();
            UpdateCircleDetection(false, false, false, false);
            return;
        }

        // Mirror horizontal input when user is behind the display (wand-based)
        bool mirror = mirrorWhenBehind
            && WandConnection.Instance != null
            && WandConnection.Instance.IsCalibrated
            && WandConnection.Instance.Facing == WandConnection.FacingSide.Back;

        if (EffectiveSide == InputSide.Back || EffectiveSide == InputSide.Left)
            mirror = !mirror;

        // Tick cooldowns
        float dt = Time.deltaTime;
        _cooldownUp    = Mathf.Max(0f, _cooldownUp - dt);
        _cooldownDown  = Mathf.Max(0f, _cooldownDown - dt);
        _cooldownLeft  = Mathf.Max(0f, _cooldownLeft - dt);
        _cooldownRight = Mathf.Max(0f, _cooldownRight - dt);

        // --- Layer 3: Intent Buffering ---
        float absX = Mathf.Abs(lookInput.x);
        float absY = Mathf.Abs(lookInput.y);
        float magnitude = Mathf.Max(absX, absY);

        // Classify this frame's direction
        SwingDir frameDir = SwingDir.None;
        if (magnitude > entryThreshold)
        {
            if (absX > absY)
            {
                bool goingLeft = lookInput.x < 0f;
                if (mirror) goingLeft = !goingLeft;
                frameDir = goingLeft ? SwingDir.Left : SwingDir.Right;
            }
            else
            {
                frameDir = lookInput.y > 0f ? SwingDir.Up : SwingDir.Down;
            }
        }

        // Feed into circle detection (uses entry threshold, not full confirmation)
        UpdateCircleDetection(
            frameDir == SwingDir.Up, frameDir == SwingDir.Down,
            frameDir == SwingDir.Left, frameDir == SwingDir.Right);

        if (!_buffering)
        {
            // Start buffering when input exceeds entry threshold
            if (frameDir != SwingDir.None)
            {
                _buffering = true;
                _bufferStart = Time.time;
                _bufferPeak = 0f;
                _sampleCount = 0;
                for (int i = 0; i < _dirCounts.Length; i++) _dirCounts[i] = 0;
            }
            else
            {
                return; // nothing happening
            }
        }

        // Accumulate sample into buffer
        if (frameDir != SwingDir.None)
        {
            _dirCounts[(int)frameDir]++;
            _sampleCount++;
            if (magnitude > _bufferPeak) _bufferPeak = magnitude;
        }

        // Check if buffer window has elapsed
        float elapsed = Time.time - _bufferStart;
        if (elapsed < intentBufferTime) return; // still collecting

        // --- Evaluate buffer ---
        SwingDir bestDir = SwingDir.None;
        int bestCount = 0;
        for (int i = 1; i < _dirCounts.Length; i++)
        {
            if (_dirCounts[i] > bestCount)
            {
                bestCount = _dirCounts[i];
                bestDir = (SwingDir)i;
            }
        }

        bool confirmed = _sampleCount >= minSamples
            && _bufferPeak >= swingThreshold
            && bestDir != SwingDir.None
            && (float)bestCount / _sampleCount >= consistencyRatio;

        if (confirmed)
        {
            switch (bestDir)
            {
                case SwingDir.Up when _cooldownUp <= 0f:
                    swingUp = true; _cooldownUp = swingCooldown;
                    Debug.Log($"[Swing FIRED] UP (peak={_bufferPeak:F1} samples={_sampleCount} consistency={bestCount}/{_sampleCount})");
                    break;
                case SwingDir.Down when _cooldownDown <= 0f:
                    swingDown = true; _cooldownDown = swingCooldown;
                    Debug.Log($"[Swing FIRED] DOWN (peak={_bufferPeak:F1} samples={_sampleCount} consistency={bestCount}/{_sampleCount})");
                    break;
                case SwingDir.Left when _cooldownLeft <= 0f:
                    swingLeft = true; _cooldownLeft = swingCooldown;
                    Debug.Log($"[Swing FIRED] LEFT (peak={_bufferPeak:F1} samples={_sampleCount} consistency={bestCount}/{_sampleCount})");
                    break;
                case SwingDir.Right when _cooldownRight <= 0f:
                    swingRight = true; _cooldownRight = swingCooldown;
                    Debug.Log($"[Swing FIRED] RIGHT (peak={_bufferPeak:F1} samples={_sampleCount} consistency={bestCount}/{_sampleCount})");
                    break;
            }
        }

        ResetBuffer();
    }

    private void ResetBuffer()
    {
        _buffering = false;
        _bufferPeak = 0f;
        _sampleCount = 0;
        for (int i = 0; i < _dirCounts.Length; i++) _dirCounts[i] = 0;
    }

    private void UpdateCircleDetection(bool candUp, bool candDown, bool candLeft, bool candRight)
    {
        // Cooldown after firing
        if (_circleCooldown)
        {
            _circleCooldownTimer -= Time.deltaTime;
            if (_circleCooldownTimer <= 0f) _circleCooldown = false;
            return;
        }

        // Record which directions have been hit (raw candidates, not confirmed swings)
        if (candUp) _circleHitUp = true;
        if (candDown) _circleHitDown = true;
        if (candLeft) _circleHitLeft = true;
        if (candRight) _circleHitRight = true;

        // Start the timer once any direction is hit
        if (_circleHitUp || _circleHitDown || _circleHitLeft || _circleHitRight)
            _circleTimer += Time.deltaTime;

        // All 4 directions hit = circle
        if (_circleHitUp && _circleHitDown && _circleHitLeft && _circleHitRight)
        {
            swingCircle = true;
            ResetCircleState();
            _circleCooldown = true;
            _circleCooldownTimer = 1.0f;
            return;
        }

        // Reset if taking too long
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
        Debug.Log($"on look performed! ");

        Vector2 lookDelta = context.ReadValue<Vector2>();

        if (lookDelta.x < -0.1f)
        {
            Debug.Log($"Mouse moved Left! Delta X: {lookDelta.x}");
        }
        else if (lookDelta.x > 0.1f)
        {
            Debug.Log($"Mouse moved Right! Delta X: {lookDelta.x}");
        }
    }

    private void OnLookCanceled(InputAction.CallbackContext context)
    {
        // Add logic for when the mouse stops moving
    }
}
