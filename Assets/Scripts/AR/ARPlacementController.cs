using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ARGame.WebAR
{
    public enum ARGameState
    {
        WaitingToStart = 0,
        ScanningSurface = 1,
        Placed = 2
    }

    /// <summary>
    /// Coordinates the browser AR flow: user-gesture start gate -> surface scanning reticle ->
    /// tap-to-place game board anchoring.
    /// </summary>
    public sealed class ARPlacementController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private MonoBehaviour surfaceProviderBehaviour;
        [SerializeField] private GameObject reticleObject;
        [SerializeField] private GameObject gameBoardObject;

        [Header("Reticle Animation")]
        [SerializeField] private float reticleSmoothSpeed = 12f;
        [SerializeField] private float reticlePositionDeadband = 0.004f;
        [SerializeField] private float reticleAngleDeadband = 0.5f;

        private IWebARSurfaceProvider _surfaceProvider;
        private Pose _latestPose;
        private bool _hasValidPose;
        private bool _reticleNeedsSnap = true;
        private float _sessionStartTime;

        public ARGameState State { get; private set; } = ARGameState.WaitingToStart;

        public event Action<ARGameState> StateChanged;

        private void Awake()
        {
            _surfaceProvider = surfaceProviderBehaviour as IWebARSurfaceProvider;
            if (_surfaceProvider == null)
            {
                _surfaceProvider = GetComponent<IWebARSurfaceProvider>();
            }

            if (reticleObject != null)
            {
                reticleObject.SetActive(false);
            }

            if (gameBoardObject != null)
            {
                gameBoardObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (_surfaceProvider != null)
            {
                _surfaceProvider.SessionStarted += HandleSessionStarted;
            }
        }

        private void OnDisable()
        {
            if (_surfaceProvider != null)
            {
                _surfaceProvider.SessionStarted -= HandleSessionStarted;
            }
        }

        /// <summary>
        /// Triggers AR camera/tracking startup from a UI tap (required on iOS Safari).
        /// </summary>
        public void StartARExperience()
        {
            if (_surfaceProvider == null)
            {
                Debug.LogError("ARPlacementController requires an IWebARSurfaceProvider component.", this);
                return;
            }

            if (_surfaceProvider.IsSessionReady)
            {
                HandleSessionStarted();
                return;
            }

            _surfaceProvider.StartSession();
        }

        /// <summary>
        /// Unlocks placement so the player can scan another surface and reposition the board.
        /// </summary>
        public void RepositionBoard()
        {
            if (_surfaceProvider == null || !_surfaceProvider.IsSessionReady)
            {
                return;
            }

            _surfaceProvider.ResetAnchor();
            if (gameBoardObject != null)
            {
                gameBoardObject.SetActive(false);
            }

            _sessionStartTime = Time.unscaledTime;
            SetState(ARGameState.ScanningSurface);
        }

        private void HandleSessionStarted()
        {
            _sessionStartTime = Time.unscaledTime;
            SetState(ARGameState.ScanningSurface);
        }

        private void Update()
        {
            if (State != ARGameState.ScanningSurface || _surfaceProvider == null)
            {
                return;
            }

            UpdateReticle();
            CheckTapToPlace();
        }

        private void UpdateReticle()
        {
            _hasValidPose = _surfaceProvider.TryGetSurfacePose(out _latestPose);
            if (reticleObject == null)
            {
                return;
            }

            if (reticleObject.activeSelf != _hasValidPose)
            {
                reticleObject.SetActive(_hasValidPose);
                if (_hasValidPose)
                {
                    _reticleNeedsSnap = true;
                }
            }

            if (!_hasValidPose)
            {
                return;
            }

            if (_reticleNeedsSnap)
            {
                reticleObject.transform.SetPositionAndRotation(_latestPose.position, _latestPose.rotation);
                _reticleNeedsSnap = false;
                return;
            }

            float posDelta = Vector3.Distance(reticleObject.transform.position, _latestPose.position);
            float angDelta = Quaternion.Angle(reticleObject.transform.rotation, _latestPose.rotation);
            if (posDelta < reticlePositionDeadband && angDelta < reticleAngleDeadband)
            {
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float speed = posDelta > 0.25f ? reticleSmoothSpeed * 1.8f : reticleSmoothSpeed;
            float t = 1f - Mathf.Exp(-speed * dt);
            reticleObject.transform.position = Vector3.Lerp(reticleObject.transform.position, _latestPose.position, t);
            reticleObject.transform.rotation = Quaternion.Slerp(reticleObject.transform.rotation, _latestPose.rotation, t);
        }

        private void CheckTapToPlace()
        {
            // Ignore the same tap frame that dismissed the Start AR button.
            if (!_hasValidPose || Time.unscaledTime - _sessionStartTime < 0.15f)
            {
                return;
            }

            if (_surfaceProvider is WebXRHybridSurfaceProvider webxrProvider && webxrProvider.ConsumeWebXRTap())
            {
                PlaceBoard(_latestPose);
                return;
            }

            Pointer pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame)
            {
                return;
            }

            if (IsPointerOverUI())
            {
                return;
            }

            PlaceBoard(_latestPose);
        }

        private void PlaceBoard(Pose pose)
        {
            if (gameBoardObject != null)
            {
                gameBoardObject.SetActive(true);
                _surfaceProvider.AnchorGameBoard(gameBoardObject.transform, pose);
            }

            if (reticleObject != null)
            {
                reticleObject.SetActive(false);
            }

            SetState(ARGameState.Placed);
        }

        private void SetState(ARGameState nextState)
        {
            if (State == nextState)
            {
                return;
            }

            State = nextState;
            StateChanged?.Invoke(State);
        }

        private static bool IsPointerOverUI()
        {
            if (EventSystem.current == null)
            {
                return false;
            }

            if (EventSystem.current.IsPointerOverGameObject())
            {
                return true;
            }

            Touchscreen touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                int touchId = touch.primaryTouch.touchId.ReadValue();
                if (EventSystem.current.IsPointerOverGameObject(touchId))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
