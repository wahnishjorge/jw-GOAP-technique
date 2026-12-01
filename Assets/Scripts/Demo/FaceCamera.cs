using UnityEngine;

namespace GoapSystem.Demo
{
    // Keeps world-space text (location signs, the NPC's status label) readable by rotating it to
    // match the camera every frame, so it never appears mirrored or edge-on.
    public class FaceCamera : MonoBehaviour
    {
        [Tooltip("Leave empty to use Camera.main.")]
        [SerializeField] Camera targetCamera;

        void LateUpdate()
        {
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;

            transform.rotation = cam.transform.rotation;
        }
    }
}
