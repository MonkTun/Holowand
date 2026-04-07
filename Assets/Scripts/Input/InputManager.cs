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

    [SerializeField] private float swingThreshold = 10f;

    // Time window: direction must be seen this many times within the window to confirm
    [SerializeField] private int swingConfirmHits = 2;
    [SerializeField] private float swingConfirmWindow = 0.15f;  // seconds

    // Cooldown in seconds after a swing fires before the same direction can fire again
    [SerializeField] private float swingCooldown = 0.3f;

    // Wand input scaling — converts raw gyro ROT values to the same range as mouse deltas
    [SerializeField] private float wandSensitivity = 0.05f;

    // When true, left/right swings are mirrored when the user is behind the display
    [SerializeField] private bool mirrorWhenBehind = true;

    // Swing confirmation state — hit count and time of first hit in current window
    private int _confirmUp, _confirmDown, _confirmLeft, _confirmRight;
    private float _windowUp, _windowDown, _windowLeft, _windowRight;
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

        Vector2 lookInput = lookAction.ReadValue<Vector2>();

        // Blend in wand rotation when connected (wand takes priority)
        if (WandConnection.Instance != null &&
            WandConnection.Instance.State == WandConnection.ConnectionState.Connected)
        {
            Vector2 wandRot = WandConnection.Instance.Rotation * wandSensitivity;
            if (wandRot.sqrMagnitude > 0.001f)
            {
                lookInput = wandRot;
                Debug.Log($"[Wand Input] raw={WandConnection.Instance.Rotation} scaled={wandRot} threshold={swingThreshold}");
            }
        }

        LookY = lookInput.y;

        float absX = Mathf.Abs(lookInput.x);
        float absY = Mathf.Abs(lookInput.y);

        // Mirror horizontal input when user is behind the display (wand-based)
        bool mirror = mirrorWhenBehind
            && WandConnection.Instance != null
            && WandConnection.Instance.IsCalibrated
            && WandConnection.Instance.Facing == WandConnection.FacingSide.Back;

        // Also mirror when the active input side faces the opposite direction
        if (EffectiveSide == InputSide.Back || EffectiveSide == InputSide.Left)
            mirror = !mirror;

        // Tick cooldowns
        float dt = Time.deltaTime;
        _cooldownUp = Mathf.Max(0f, _cooldownUp - dt);
        _cooldownDown = Mathf.Max(0f, _cooldownDown - dt);
        _cooldownLeft = Mathf.Max(0f, _cooldownLeft - dt);
        _cooldownRight = Mathf.Max(0f, _cooldownRight - dt);

        // Determine candidate direction (dominant axis, above threshold)
        bool candidateUp = false, candidateDown = false, candidateLeft = false, candidateRight = false;

        if (absX > absY)
        {
            if (absX > swingThreshold)
            {
                bool goingLeft = lookInput.x < 0f;
                if (mirror) goingLeft = !goingLeft;
                candidateLeft = goingLeft;
                candidateRight = !goingLeft;
            }
        }
        else
        {
            if (absY > swingThreshold)
            {
                candidateUp = lookInput.y > 0f;
                candidateDown = lookInput.y < 0f;
            }
        }

        // Time-window confirmation: count hits within window, allow gaps between BLE packets
        float now = Time.time;
        UpdateConfirm(candidateUp,    ref _confirmUp,    ref _windowUp,    now);
        UpdateConfirm(candidateDown,  ref _confirmDown,  ref _windowDown,  now);
        UpdateConfirm(candidateLeft,  ref _confirmLeft,  ref _windowLeft,  now);
        UpdateConfirm(candidateRight, ref _confirmRight, ref _windowRight, now);

        if (candidateUp || candidateDown || candidateLeft || candidateRight)
            Debug.Log($"[Swing Confirm] U={_confirmUp} D={_confirmDown} L={_confirmLeft} R={_confirmRight} need={swingConfirmHits} cdU={_cooldownUp:F2} cdD={_cooldownDown:F2}");

        // Fire swing when enough hits accumulated within the window
        if (_confirmUp >= swingConfirmHits && _cooldownUp <= 0f)
        {
            swingUp = true;
            _confirmUp = 0;
            _cooldownUp = swingCooldown;
            Debug.Log("[Swing FIRED] UP");
        }
        if (_confirmDown >= swingConfirmHits && _cooldownDown <= 0f)
        {
            swingDown = true;
            _confirmDown = 0;
            _cooldownDown = swingCooldown;
            Debug.Log("[Swing FIRED] DOWN");
        }
        if (_confirmLeft >= swingConfirmHits && _cooldownLeft <= 0f)
        {
            swingLeft = true;
            _confirmLeft = 0;
            _cooldownLeft = swingCooldown;
            Debug.Log("[Swing FIRED] LEFT");
        }
        if (_confirmRight >= swingConfirmHits && _cooldownRight <= 0f)
        {
            swingRight = true;
            _confirmRight = 0;
            _cooldownRight = swingCooldown;
            Debug.Log("[Swing FIRED] RIGHT");
        }

        // Circle gesture detection — use raw candidates (not confirmed swings)
        // so the circle doesn't need each direction to fully confirm
        UpdateCircleDetection(candidateUp, candidateDown, candidateLeft, candidateRight);
    }

    private void UpdateConfirm(bool candidate, ref int count, ref float windowStart, float now)
    {
        if (candidate)
        {
            if (count == 0)
                windowStart = now;  // start new window

            // if still within the window, increment; otherwise reset and start fresh
            if (now - windowStart <= swingConfirmWindow)
            {
                count++;
            }
            else
            {
                count = 1;
                windowStart = now;
            }
        }
        else if (count > 0 && now - windowStart > swingConfirmWindow)
        {
            // window expired with no new hit — reset stale counts
            count = 0;
        }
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
