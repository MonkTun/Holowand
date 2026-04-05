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

    [SerializeField] private float swingThreshold = 2f;

    // Wand input scaling — converts raw gyro ROT values to the same range as mouse deltas
    [SerializeField] private float wandSensitivity = 0.05f;

    // When true, left/right swings are mirrored when the user is behind the display
    [SerializeField] private bool mirrorWhenBehind = true;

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
                lookInput = wandRot;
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

        // Pick only the dominant axis, ignore if below threshold
        if (absX > absY)
        {
            if (absX > swingThreshold)
            {
                bool goingLeft = lookInput.x < 0f;
                if (mirror) goingLeft = !goingLeft;
                swingLeft = goingLeft;
                swingRight = !goingLeft;
            }
        }
        else
        {
            if (absY > swingThreshold)
            {
                swingUp = lookInput.y > 0f;
                swingDown = lookInput.y < 0f;
            }
        }

        // Circle gesture detection
        UpdateCircleDetection();
    }

    private void UpdateCircleDetection()
    {
        // Cooldown after firing
        if (_circleCooldown)
        {
            _circleCooldownTimer -= Time.deltaTime;
            if (_circleCooldownTimer <= 0f) _circleCooldown = false;
            return;
        }

        // Record which directions have been hit
        if (swingUp) _circleHitUp = true;
        if (swingDown) _circleHitDown = true;
        if (swingLeft) _circleHitLeft = true;
        if (swingRight) _circleHitRight = true;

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
