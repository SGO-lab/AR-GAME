using System.Runtime.InteropServices;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Tracks the physical QR code inside the live browser camera feed (3DoF fallback mode)
    /// using planar 4-corner 6DoF homography pose estimation + adaptive One-Euro filtering.
    /// Runs in LateUpdate (after camera rotation) and pauses automatically during native WebXR ARCore.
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
        [SerializeField] private bool use6DoFHomographyPose = true;
        [Tooltip("If enabled, tilts the board flush to angled posters/tables; off keeps the board upright facing the player.")]
        [SerializeField] private bool alignToSurfaceNormal = false;
        [SerializeField] private float minDistance = 0.30f;
        [SerializeField] private float maxDistance = 3.5f;

        [Header("One-Euro Adaptive Smoothing")]
        [SerializeField] private float posMinCutoff = 1.4f;
        [SerializeField] private float posBeta = 0.35f;
        [SerializeField] private float rotMinCutoff = 1.6f;
        [SerializeField] private float rotBeta = 0.15f;

        public bool IsQRLocked { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int WebAR_GetQRAnchor(float[] outValues);

        // [u, v, sizeFraction, rollDeg, timestamp, tlU, tlV, trU, trV, brU, brV, blU, blV]
        private readonly float[] _qrBuffer = new float[13];
        private OneEuroVector3Filter _posFilter;
        private OneEuroQuaternionFilter _rotFilter;
        private float _lastTimestamp;
        private Vector3 _latestTargetPos;
        private Quaternion _latestTargetRot = Quaternion.identity;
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
#if UNITY_WEBGL && !UNITY_EDITOR
            _posFilter = new OneEuroVector3Filter(posMinCutoff, posBeta, 1.0f);
            _rotFilter = new OneEuroQuaternionFilter(rotMinCutoff, rotBeta, 1.0f);
#endif
        }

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

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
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
                    bool solved6DoF = false;

                    if (use6DoFHomographyPose)
                    {
                        Vector2 tl = new Vector2(_qrBuffer[5], _qrBuffer[6]);
                        Vector2 tr = new Vector2(_qrBuffer[7], _qrBuffer[8]);
                        Vector2 br = new Vector2(_qrBuffer[9], _qrBuffer[10]);
                        Vector2 bl = new Vector2(_qrBuffer[11], _qrBuffer[12]);

                        if (PlanarHomographyPoseSolver.TrySolve(
                            tl, tr, br, bl,
                            printedQRSizeMeters,
                            targetCamera.fieldOfView,
                            targetCamera.aspect,
                            out Vector3 camLocalPos,
                            out Quaternion camLocalRot))
                        {
                            float dist = Mathf.Clamp(camLocalPos.magnitude, minDistance, maxDistance);
                            camLocalPos = camLocalPos.normalized * dist;
                            _latestTargetPos = targetCamera.transform.TransformPoint(camLocalPos);
                            _latestTargetRot = alignToSurfaceNormal
                                ? targetCamera.transform.rotation * camLocalRot
                                : ComputeFacingRotation(_latestTargetPos);
                            solved6DoF = true;
                        }
                    }

                    if (!solved6DoF)
                    {
                        float focalFraction = 0.5f / Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                        float dist = Mathf.Clamp((printedQRSizeMeters * focalFraction) / sizeFraction, minDistance, maxDistance);
                        Ray ray = targetCamera.ViewportPointToRay(new Vector3(u, v, 0f));
                        _latestTargetPos = ray.GetPoint(dist);
                        _latestTargetRot = ComputeFacingRotation(_latestTargetPos);
                    }

                    _hasPose = true;
                }
            }
            else
            {
                IsQRLocked = false;
            }

            if (_hasPose && IsQRLocked && gameBoardObject.activeInHierarchy)
            {
                gameBoardObject.transform.position = _posFilter != null
                    ? _posFilter.Filter(_latestTargetPos, dt)
                    : _latestTargetPos;

                gameBoardObject.transform.rotation = _rotFilter != null
                    ? _rotFilter.Filter(_latestTargetRot, dt)
                    : _latestTargetRot;
            }
#endif
        }

        private Quaternion ComputeFacingRotation(Vector3 boardPos)
        {
            Vector3 toCamera = targetCamera.transform.position - boardPos;
            toCamera.y = 0f;
            return toCamera.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(toCamera.normalized, Vector3.up)
                : gameBoardObject.transform.rotation;
        }
    }
}
