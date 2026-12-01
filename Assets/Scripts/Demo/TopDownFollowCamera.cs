using UnityEngine;

namespace GoapSystem.Demo
{
    // A top-down camera that smoothly follows a target from a fixed height and angle. The angle
    // never changes, so world-space labels that face the camera stay steady and readable.
    public class TopDownFollowCamera : MonoBehaviour
    {
        [SerializeField] Transform target;

        [Tooltip("Distance from the target to the camera.")]
        [SerializeField] float distance = 38f;

        [Tooltip("Pitch in degrees. 90 = straight down.")]
        [Range(30f, 90f)]
        [SerializeField] float pitch = 65f;

        [Tooltip("Seconds the camera takes to catch up with the target.")]
        [SerializeField] float smoothTime = 0.35f;

        Vector3 velocity;

        public Transform Target
        {
            get => target;
            set => target = value;
        }

        void Start() => SnapToTarget();

        void LateUpdate()
        {
            if (target == null) return;

            transform.rotation = DesiredRotation;
            transform.position = Vector3.SmoothDamp(transform.position, DesiredPosition, ref velocity, smoothTime);
        }

        public void SnapToTarget()
        {
            if (target == null) return;

            transform.rotation = DesiredRotation;
            transform.position = DesiredPosition;
            velocity = Vector3.zero;
        }

        Quaternion DesiredRotation => Quaternion.Euler(pitch, 0f, 0f);
        Vector3 DesiredPosition => target.position - DesiredRotation * Vector3.forward * distance;

        void OnValidate()
        {
            if (!Application.isPlaying) SnapToTarget();
        }
    }
}
