using System;
using UnityEngine;
using WebXR;

namespace ARGame.WebAR
{
    /// <summary>
    /// Hybrid browser AR provider:
    /// - Uses De-Panther WebXR (immersive-ar + ARCore 6DoF hit-test) on Android Chrome and compatible browsers.
    /// - Automatically falls back to BrowserARSurfaceProvider (live rear camera + gyroscope 3DoF) on iOS Safari and desktop.
    /// </summary>
    public sealed class WebXRHybridSurfaceProvider : MonoBehaviour, IWebARSurfaceProvider
    {
        [Header("Fallback Provider (iOS Safari / Editor / Non-WebXR)")]
        [SerializeField] private BrowserARSurfaceProvider fallbackProvider;

        private bool _usingWebXR;
        private bool _hasWebXRHitPose;
        private Pose _latestWebXRPose;
        private bool _pendingSelectTap;
        private bool _prevTriggerPressed;

        public bool IsSessionReady { get; private set; }
        public bool IsUsingWebXR => _usingWebXR;

        public event Action SessionStarted;
        public event Action<string> SessionError;

        private void Awake()
        {
            if (fallbackProvider == null)
            {
                fallbackProvider = GetComponent<BrowserARSurfaceProvider>();
            }
        }

        private void OnEnable()
        {
            WebXRManager.OnXRChange += HandleXRChange;
            WebXRManager.OnViewerHitTestUpdate += HandleViewerHitTestUpdate;
            WebXRManager.OnControllerUpdate += HandleControllerUpdate;

            if (fallbackProvider != null)
            {
                fallbackProvider.SessionStarted += HandleFallbackStarted;
                fallbackProvider.SessionError += HandleFallbackError;
            }
        }

        private void OnDisable()
        {
            WebXRManager.OnXRChange -= HandleXRChange;
            WebXRManager.OnViewerHitTestUpdate -= HandleViewerHitTestUpdate;
            WebXRManager.OnControllerUpdate -= HandleControllerUpdate;

            if (fallbackProvider != null)
            {
                fallbackProvider.SessionStarted -= HandleFallbackStarted;
                fallbackProvider.SessionError -= HandleFallbackError;
            }
        }

        public void StartSession()
        {
            if (IsSessionReady)
            {
                return;
            }

            _pendingSelectTap = false;
            _prevTriggerPressed = false;

#if UNITY_WEBGL && !UNITY_EDITOR
            if (WebXRManager.Instance != null && WebXRManager.Instance.isSupportedAR)
            {
                _usingWebXR = true;
                _hasWebXRHitPose = false;
                WebXRManager.Instance.ToggleAR();
                return;
            }
#endif
            _usingWebXR = false;
            if (fallbackProvider != null)
            {
                fallbackProvider.StartSession();
            }
            else
            {
                SessionError?.Invoke("No AR fallback provider assigned.");
            }
        }

        public bool TryGetSurfacePose(out Pose pose)
        {
            if (_usingWebXR)
            {
                pose = _latestWebXRPose;
                return IsSessionReady && _hasWebXRHitPose;
            }

            if (fallbackProvider != null)
            {
                return fallbackProvider.TryGetSurfacePose(out pose);
            }

            pose = default;
            return false;
        }

        /// <summary>
        /// Consumes a WebXR screen-tap (select) event captured during an immersive-ar session.
        /// </summary>
        public bool ConsumeWebXRTap()
        {
            if (!_pendingSelectTap)
            {
                return false;
            }

            _pendingSelectTap = false;
            return true;
        }

        public void AnchorGameBoard(Transform boardRoot, Pose pose)
        {
            if (boardRoot == null)
            {
                return;
            }

            boardRoot.SetPositionAndRotation(pose.position, pose.rotation);
            if (_usingWebXR && WebXRManager.Instance != null)
            {
                WebXRManager.Instance.StopViewerHitTest();
            }
        }

        public void ResetAnchor()
        {
            _pendingSelectTap = false;
            _hasWebXRHitPose = false;

            if (_usingWebXR && WebXRManager.Instance != null && WebXRManager.Instance.XRState == WebXRState.AR)
            {
                WebXRManager.Instance.StartViewerHitTest();
                return;
            }

            fallbackProvider?.ResetAnchor();
        }

        private void HandleXRChange(WebXRState state, int viewsCount, Rect leftRect, Rect rightRect)
        {
            if (state == WebXRState.AR)
            {
                _usingWebXR = true;
                _hasWebXRHitPose = false;
                _pendingSelectTap = false;
                IsSessionReady = true;
                WebXRManager.Instance?.StartViewerHitTest();
                SessionStarted?.Invoke();
            }
            else if (_usingWebXR)
            {
                _usingWebXR = false;
                _hasWebXRHitPose = false;
                _pendingSelectTap = false;
                IsSessionReady = false;
            }
        }

        private void HandleViewerHitTestUpdate(WebXRHitPoseData hitPoseData)
        {
            if (!_usingWebXR || hitPoseData == null)
            {
                return;
            }

            _hasWebXRHitPose = hitPoseData.available;
            if (hitPoseData.available)
            {
                _latestWebXRPose = new Pose(hitPoseData.position, hitPoseData.rotation);
            }
        }

        private void HandleControllerUpdate(WebXRControllerData controllerData)
        {
            if (!_usingWebXR || controllerData == null || !controllerData.enabled)
            {
                return;
            }

            bool pressed = controllerData.trigger > 0.5f;
            if (pressed && !_prevTriggerPressed)
            {
                _pendingSelectTap = true;
            }
            _prevTriggerPressed = pressed;
        }

        private void HandleFallbackStarted()
        {
            _usingWebXR = false;
            IsSessionReady = true;
            SessionStarted?.Invoke();
        }

        private void HandleFallbackError(string message)
        {
            SessionError?.Invoke(message);
        }
    }
}
