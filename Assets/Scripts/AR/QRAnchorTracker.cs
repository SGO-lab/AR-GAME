using System.Runtime.InteropServices;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Continuously tracks the physical QR code inside the live browser camera feed (3DoF fallback mode)
    /// and locks the game board in LateUpdate (after camera rotation) with a single fast follow stage
    /// to eliminate execution-order jitter and cascading smoothing lag.
    /// </summary>
    public sealed class QRAnchorTracker : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private GameObject gameBoardObject;
        [SerializeField] private WebXRHybridSurfaceProvider hybridProvider;
        [SerializeField] private ARPlacementController placementController;

        [Header("QR Physical Calibration")]
        [Tooltip("Width of the printed/displayed QR code (black outer border to border) in meters.")]
        [SerializeField] private float printedQRSizeMeters = 0.12f;
        [SerializeField] private float minDistance = 0.30f;
        [SerializeField] private float maxDistance = 3.5f;

        [Header("Responsiveness (Single-Stage Smoothing)")]
        [SerializeField] private float followSpeed = 18f;
        [SerializeField] private float distanceSmoothSpeed = 4f;
        [SerializeField] private float rotationSmoothSpeed = 14f;

        public bool IsQRLocked { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int WebAR_GetQRAnchor(float[] outValues);

        private readonly float[] _qrBuffer = new float[5];
        private float _lastTimestamp;
        private Vector2 _targetUV;
        private float _smoothedDistance;
        private bool _hasPose;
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
            if (placementController == null)
            {
                placementController = GetComponent<ARPlacementController>();
            }
        }

        // LateUpdate guarantees BrowserARSurfaceProvider has already rotated targetCamera for this frame.
        private void LateUpdate()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (targetCamera == null || gameBoardObject == null)
            {
                IsQRLocked = false;
                return;
            }

            if (hybridProvider != null && hybridProvider.IsUsingWebXR)
            {
                IsQRLocked = false;
                return;
            }

            if (placementController != null && placementController.State == ARGameState.WaitingToStart)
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

                if (!gameBoardObject.activeSelf && sizeFraction > 0.015f)
                {
                    gameBoardObject.SetActive(true);
                }

                if (timestamp > _lastTimestamp && sizeFraction > 0.015f)
                {
                    _lastTimestamp = timestamp;
                    float focalFraction = 0.5f / Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    float rawDistance = Mathf.Clamp((printedQRSizeMeters * focalFraction) / sizeFraction, minDistance, maxDistance);

                    _targetUV = new Vector2(u, v);
                    if (!_hasPose)
                    {
                        _smoothedDistance = rawDistance;
                        _hasPose = true;
                    }
                    else
                    {
                        float distT = 1f - Mathf.Exp(-distanceSmoothSpeed * Mathf.Min(Time.deltaTime, 0.05f));
                        _smoothedDistance = Mathf.Lerp(_smoothedDistance, rawDistance, distT);
                    }
                }
            }
            else
            {
                IsQRLocked = false;
            }

            if (_hasPose && IsQRLocked && gameBoardObject.activeInHierarchy)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                Ray ray = targetCamera.ViewportPointToRay(new Vector3(_targetUV.x, _targetUV.y, 0f));
                Vector3 targetPos = ray.GetPoint(_smoothedDistance);
                float posT = 1f - Mathf.Exp(-followSpeed * dt);
                gameBoardObject.transform.position = Vector3.Lerp(gameBoardObject.transform.position, targetPos, posT);

                Vector3 toCamera = targetCamera.transform.position - targetPos;
                toCamera.y = 0f;
                if (toCamera.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
                    float rotT = 1f - Mathf.Exp(-rotationSmoothSpeed * dt);
                    gameBoardObject.transform.rotation = Quaternion.Slerp(gameBoardObject.transform.rotation, targetRot, rotT);
                }
            }
#endif
        }
    }
}
