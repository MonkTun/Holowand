using UnityEngine;

public class Skull : MonoBehaviour
{
    [SerializeField] private float swingCooldown = 0.5f;
    [SerializeField] private float rotationSpeed = 10f;
    private float _lastSwingTime = 0f;
    private Quaternion _targetRotation;

    void Start()
    {
        _targetRotation = transform.rotation;
    }

    void Update()
    {
        if (swingCooldown + _lastSwingTime < Time.time && GameManager.Instance.InputManager.isSwinging)
        {
            _lastSwingTime = Time.time;

            // Update target rotation by 90 degrees depending on the direction of the swing
            // Applying in world space by multiplying the rotation change on the left
            if (GameManager.Instance.InputManager.swingLeft)
            {                
                _targetRotation = Quaternion.Euler(0, 90, 0) * _targetRotation;
            }
            if (GameManager.Instance.InputManager.swingRight)
            {                
                _targetRotation = Quaternion.Euler(0, -90, 0) * _targetRotation;
            }
            if (GameManager.Instance.InputManager.swingUp)
            {                
                _targetRotation = Quaternion.Euler(90, 0, 0) * _targetRotation;
            }
            if (GameManager.Instance.InputManager.swingDown)
            {                
                _targetRotation = Quaternion.Euler(-90, 0, 0) * _targetRotation;   
            }
        }

        // Smoothly interpolate towards the target rotation
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRotation, Time.deltaTime * rotationSpeed);
    }
}
