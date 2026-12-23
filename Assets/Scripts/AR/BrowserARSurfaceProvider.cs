using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Cross-platform browser AR surface provider for Android Chrome and iOS Safari.
    /// In WebGL builds, opens the rear camera and tracks phone gyroscope orientation via WebARBridge.
    /// In Unity Editor / non-WebGL builds, falls back cleanly to virtual horizontal plane preview.
    /// </summary>
    public sealed class BrowserARSurfaceProvider : MonoBehaviour, IWebARSurfaceProvider
    {
        [Header("Camera & Surface Plane")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float planeHeightY = 0f;
        [SerializeField] private float maxRaycastDistance = 12f;
        [SerializeField] private float fallbackDistance = 2.0f;

        [Header("WebGL Standing Height")]
        [Tooltip("Assumed phone height above the floor plane in browser 3DoF AR mode (meters).")]
        [SerializeField] private float standingCameraHeight = 1.35f;

        [Header("IMU / Gyro Smoothing")]
        [Tooltip("Ignore micro-jitter smaller than this angle (degrees) when holding the phone still.")]
        [SerializeField] private float gyroDeadbandDegrees = 0.18f;
        [Tooltip("Smoothing speed for small hand tremor (lower = steadier).")]
        [SerializeField] private float gyroSlowSmoothSpeed = 7f;
        [Tooltip("Smoothing speed for fast pans (higher = less lag).")]
        [SerializeField] private float gyroFastSmoothSpeed = 22f;
        [Tooltip("Angle (degrees) at which smoothing reaches full fast speed.")]
        [SerializeField] private float gyroFastAngleThreshold = 10f;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void WebAR_StartSession(string callbackObjectName);

        [DllImport("__Internal")]
        private static extern int WebAR_GetOrientation(float[] outValues);

        private readonly float[] _orientationBuffer = new float[4];
        private bool _hasSmoothedRotation;
        private Quaternion _smoothedRotation = Quaternion.identity;
#endif

        public bool IsSessionReady { get; private set; }
        public string LastError { get; private set; }

        public event Action SessionStarted;
        public event Action<string> SessionError;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        public void StartSession()
        {
            if (IsSessionReady)
            {
                return;
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            if (targetCamera != null)
            {
                targetCamera.transform.position = new Vector3(0f, planeHeightY + standingCameraHeight, 0f);
            }
            WebAR_StartSession(gameObject.name);
#else
            IsSessionReady = true;
            SessionStarted?.Invoke();
#endif
        }

        // Invoked from WebARBridge JS via SendMessage
        public void OnWebARSessionStarted(string _)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (targetCamera != null)
            {
                targetCamera.transform.position = new Vector3(0f, planeHeightY + standingCameraHeight, 0f);
            }
            _hasSmoothedRotation = false;
#endif
            LastError = string.Empty;
            IsSessionReady = true;
            SessionStarted?.Invoke();
        }

        // Invoked from WebARBridge JS via SendMessage
        public void OnWebARSessionError(string errorMessage)
        {
            LastError = errorMessage;
            Debug.LogWarning($"[BrowserARSurfaceProvider] {errorMessage}");
            SessionError?.Invoke(errorMessage);
        }

        private void Update()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!IsSessionReady || targetCamera == null)
            {
                return;
            }

            if (WebAR_GetOrientation(_orientationBuffer) == 1)
            {
                Quaternion rawRotation = ConvertBrowserOrientationToUnity(
                    _orientationBuffer[0],
                    _orientationBuffer[1],
                    _orientationBuffer[2],
                    _orientationBuffer[3]);

                if (!_hasSmoothedRotation)
                {
                    _smoothedRotation = rawRotation;
                    _hasSmoothedRotation = true;
                    targetCamera.transform.rotation = _smoothedRotation;
                    return;
                }

                float angleDelta = Quaternion.Angle(_smoothedRotation, rawRotation);
                if (angleDelta < gyroDeadbandDegrees)
                {
                    return;
                }

                float speedFactor = Mathf.Clamp01(angleDelta / Mathf.Max(0.1f, gyroFastAngleThreshold));
                float smoothSpeed = Mathf.Lerp(gyroSlowSmoothSpeed, gyroFastSmoothSpeed, speedFactor);
                float t = 1f - Mathf.Exp(-smoothSpeed * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
                _smoothedRotation = Quaternion.Slerp(_smoothedRotation, rawRotation, t);
                targetCamera.transform.rotation = _smoothedRotation;
            }
#endif
        }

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
            if (groundPlane.Raycast(centerRay, out float enter) && enter > 0.25f && enter <= maxRaycastDistance)
            {
                hitPoint = centerRay.GetPoint(enter);
            }
            else
            {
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
        }

        /// <summary>
        /// Converts W3C DeviceOrientationEvent angles (alpha, beta, gamma, screenAngle in degrees)
        /// into Unity's left-handed world-space camera rotation.
        /// </summary>
        public static Quaternion ConvertBrowserOrientationToUnity(float alphaDeg, float betaDeg, float gammaDeg, float screenAngleDeg)
        {
            // Browser/Three.js right-handed basis: YXZ Euler(beta, alpha, -gamma), camera -Z offset (-90 X), screen roll (-screenAngle Z)
            Quaternion qAlpha = Quaternion.AngleAxis(alphaDeg, Vector3.up);
            Quaternion qBeta = Quaternion.AngleAxis(betaDeg, Vector3.right);
            Quaternion qGamma = Quaternion.AngleAxis(-gammaDeg, Vector3.forward);
            Quaternion qCamMount = Quaternion.AngleAxis(-90f, Vector3.right);
            Quaternion qScreen = Quaternion.AngleAxis(-screenAngleDeg, Vector3.forward);

            Quaternion qRightHanded = qAlpha * qBeta * qGamma * qCamMount * qScreen;

            // Mirror Z from right-handed to Unity left-handed coordinates
            return new Quaternion(-qRightHanded.x, -qRightHanded.y, qRightHanded.z, qRightHanded.w);
        }
    }
}
