using UnityEngine;

/// <summary>
/// Continuously rotates a GameObject around the Y axis.
/// Used by UIBridge for holographic 3D text visibility from all angles.
/// </summary>
public class TextSpinner : MonoBehaviour
{
    public float degreesPerSecond = 30f;

    private void Update()
    {
        transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
    }
}
