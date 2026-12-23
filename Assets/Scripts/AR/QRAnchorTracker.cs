using System.Runtime.InteropServices;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Continuously tracks the physical QR code inside the live browser camera feed (3DoF fallback mode)
    /// and smoothly repositions the game board onto the QR code's estimated 3D position to eliminate drift.
    /// Automatically pauses when native WebXR 6DoF ARCore tracking is active.
    /// </summary>
    public sealed class QRAnchorTracker : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private GameObject gameBoardObject;
        [SerializeField] private WebXRHybridSurfaceProvider hybridProvider;

        [Header("QR Physical Calibration")]
        [Tooltip("Width of the printed/displayed QR code (black outer border to border) in meters.")]
        [SerializeField] private float printedQRSizeMeters = 0.12f;
        [SerializeField] private float minDistance = 0.25f;
        [SerializeField] private float maxDistance = 4.0f;

        [Header("Smoothing")]
        [SerializeField] private float positionSmoothSpeed = 10f;
        [SerializeField] private float rotationSmoothSpeed = 10f;
        [Tooltip("Minimum move distance (meters) before updating board position to avoid micro-jitter.")]
        [SerializeField] private float positionDeadzone = 0.01f;

        public bool IsQRLocked { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int WebAR_GetQRAnchor(float[] outValues);

        private readonly float[] _qrBuffer = new float[5];
        private float _lastTimestamp;
        private Vector3 _targetPosition;
        private Quaternion _targetRotation;
        private bool _hasTargetPose;
#endif

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
            if (hybridProvider == null)
            {
                hybridProvider = GetComponent<WebXRHybridSurfaceProvider>();
            }
        }

        private void Update()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (targetCamera == null || gameBoardObject == null || !gameBoardObject.activeInHierarchy)
            {
                IsQRLocked = false;
                return;
            }

            // Native WebXR 6DoF ARCore manages camera tracking directly
            if (hybridProvider != null && hybridProvider.IsUsingWebXR)
            {
                IsQRLocked = false;
                return;
            }

            int found = WebAR_GetQRAnchor(_qrBuffer);
            if (found == 1)
            {
                IsQRLocked = true;
                float u = _qrBuffer[0];
                float v = _qrBuffer[1];
                float sizeFraction = _qrBuffer[2];
                float timestamp = _qrBuffer[4];

                if (timestamp > _lastTimestamp && sizeFraction > 0.015f)
                {
                    _lastTimestamp = timestamp;
                    float focalFraction = 0.5f / Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    float estimatedDistance = Mathf.Clamp((printedQRSizeMeters * focalFraction) / sizeFraction, minDistance, maxDistance);

                    Ray ray = targetCamera.ViewportPointToRay(new Vector3(u, v, 0f));
                    Vector3 newPos = ray.GetPoint(estimatedDistance);

                    Vector3 toCamera = targetCamera.transform.position - newPos;
                    toCamera.y = 0f;
                    Quaternion newRot = toCamera.sqrMagnitude > 0.001f
                        ? Quaternion.LookRotation(toCamera.normalized, Vector3.up)
                        : gameBoardObject.transform.rotation;

                    if (!_hasTargetPose || Vector3.Distance(_targetPosition, newPos) >= positionDeadzone)
                    {
                        _targetPosition = newPos;
                        _targetRotation = newRot;
                        _hasTargetPose = true;
                    }
                }
            }
            else
            {
                IsQRLocked = false;
            }

            if (_hasTargetPose && IsQRLocked)
            {
                float posT = 1f - Mathf.Exp(-positionSmoothSpeed * Time.deltaTime);
                float rotT = 1f - Mathf.Exp(-rotationSmoothSpeed * Time.deltaTime);
                gameBoardObject.transform.position = Vector3.Lerp(gameBoardObject.transform.position, _targetPosition, posT);
                gameBoardObject.transform.rotation = Quaternion.Slerp(gameBoardObject.transform.rotation, _targetRotation, rotT);
            }
#endif
        }
    }
}
