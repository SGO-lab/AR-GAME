using System;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Editor and preview surface provider that raycasts onto a virtual horizontal plane.
    /// Replace or swap this component with a concrete WebAR SDK adapter (Zappar / Imagine WebAR)
    /// when ready to deploy to mobile browsers.
    /// </summary>
    public sealed class FallbackPlaneSurfaceProvider : MonoBehaviour, IWebARSurfaceProvider
    {
        [Header("Camera & Fallback Plane")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float planeHeightY = 0f;
        [SerializeField] private float maxRaycastDistance = 12f;
        [SerializeField] private float fallbackDistance = 2.0f;

        public bool IsSessionReady { get; private set; }

        public event Action SessionStarted;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        /// <summary>
        /// Immediately marks the preview session ready.
        /// In a real WebAR SDK adapter, request camera/motion permissions and start SLAM here.
        /// </summary>
        public void StartSession()
        {
            if (IsSessionReady)
            {
                return;
            }

            IsSessionReady = true;
            SessionStarted?.Invoke();
        }

        /// <summary>
        /// Projects a ray from the viewport center onto a horizontal plane at <see cref="planeHeightY"/>.
        /// </summary>
        public bool TryGetSurfacePose(out Pose pose)
        {
            if (!IsSessionReady || targetCamera == null)
            {
                pose = default;
                return false;
            }

            Ray centerRay = targetCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, planeHeightY, 0f));

            Vector3 hitPoint;
            if (groundPlane.Raycast(centerRay, out float enter) && enter > 0.1f && enter <= maxRaycastDistance)
            {
                hitPoint = centerRay.GetPoint(enter);
            }
            else
            {
                // Keep reticle usable at a fixed forward distance if camera looks above the horizon.
                Vector3 forwardFlat = Vector3.ProjectOnPlane(targetCamera.transform.forward, Vector3.up);
                if (forwardFlat.sqrMagnitude < 0.001f)
                {
                    forwardFlat = Vector3.forward;
                }
                hitPoint = targetCamera.transform.position + forwardFlat.normalized * fallbackDistance;
                hitPoint.y = planeHeightY;
            }

            Vector3 toCamera = targetCamera.transform.position - hitPoint;
            toCamera.y = 0f;
            Quaternion facing = toCamera.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(toCamera.normalized, Vector3.up)
                : Quaternion.identity;

            pose = new Pose(hitPoint, facing);
            return true;
        }

        /// <summary>
        /// Moves the board transform to the chosen surface pose.
        /// In a real WebAR SDK adapter, attach/sync the board to the SDK's world anchor here.
        /// </summary>
        public void AnchorGameBoard(Transform boardRoot, Pose pose)
        {
            if (boardRoot == null)
            {
                return;
            }

            boardRoot.SetPositionAndRotation(pose.position, pose.rotation);
        }

        public void ResetAnchor()
        {
            // No persistent native/JS anchor to clear in fallback mode.
        }
    }
}
