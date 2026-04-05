using UnityEngine;

/// <summary>
/// Attached to physics-enabled entities to report collisions back to InputBridge event system.
/// </summary>
public class LuaCollisionReporter : MonoBehaviour
{
    public int Handle { get; set; }

    private void OnCollisionEnter(Collision collision)
    {
        int otherHandle = EntityManager.Instance.GetHandle(collision.gameObject);
        if (otherHandle == 0)
            otherHandle = EntityManager.Instance.GetHandle(collision.transform.root.gameObject);

        HoloAPI.FireCollisionEvent(Handle, otherHandle);
    }
}
