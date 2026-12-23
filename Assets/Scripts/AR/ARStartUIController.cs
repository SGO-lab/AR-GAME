using UnityEngine;
using UnityEngine.UI;

namespace ARGame.WebAR
{
    /// <summary>
    /// Manages the overlay UI for the browser AR flow: Start AR user-gesture gate,
    /// surface-scanning hint, Reposition button, and QR query-parameter badge.
    /// </summary>
    public sealed class ARStartUIController : MonoBehaviour
    {
        [Header("Controllers")]
        [SerializeField] private ARPlacementController placementController;
        [SerializeField] private BrowserARSurfaceProvider browserSurfaceProvider;
        [SerializeField] private WebXRHybridSurfaceProvider webxrSurfaceProvider;

        [Header("UI Elements")]
        [SerializeField] private GameObject startPanel;
        [SerializeField] private Text startSubtitleText;
        [SerializeField] private Button startButton;
        [SerializeField] private GameObject scanningPanel;
        [SerializeField] private Text scanningHintText;
        [SerializeField] private GameObject placedPanel;
        [SerializeField] private Button repositionButton;
        [SerializeField] private Text targetBadgeText;

        private void Awake()
        {
            if (startButton != null)
            {
                startButton.onClick.AddListener(OnStartClicked);
            }

            if (repositionButton != null)
            {
                repositionButton.onClick.AddListener(OnRepositionClicked);
            }

            UpdateTargetBadge();
        }

        private void OnEnable()
        {
            if (placementController != null)
            {
                placementController.StateChanged += RefreshUI;
                RefreshUI(placementController.State);
            }

            if (browserSurfaceProvider != null)
            {
                browserSurfaceProvider.SessionError += HandleSessionError;
            }

            if (webxrSurfaceProvider != null)
            {
                webxrSurfaceProvider.SessionError += HandleSessionError;
            }
        }

        private void OnDisable()
        {
            if (placementController != null)
            {
                placementController.StateChanged -= RefreshUI;
            }

            if (browserSurfaceProvider != null)
            {
                browserSurfaceProvider.SessionError -= HandleSessionError;
            }

            if (webxrSurfaceProvider != null)
            {
                webxrSurfaceProvider.SessionError -= HandleSessionError;
            }
        }

        private void HandleSessionError(string errorMessage)
        {
            if (startSubtitleText != null && !string.IsNullOrEmpty(errorMessage))
            {
                startSubtitleText.text = errorMessage;
                startSubtitleText.color = new Color(0.98f, 0.45f, 0.45f, 1f);
            }
        }

        private void OnDestroy()
        {
            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartClicked);
            }

            if (repositionButton != null)
            {
                repositionButton.onClick.RemoveListener(OnRepositionClicked);
            }
        }

        private void OnStartClicked()
        {
            placementController?.StartARExperience();
        }

        private void OnRepositionClicked()
        {
            placementController?.RepositionBoard();
        }

        private void RefreshUI(ARGameState state)
        {
            if (startPanel != null)
            {
                startPanel.SetActive(state == ARGameState.WaitingToStart);
            }

            if (scanningPanel != null)
            {
                scanningPanel.SetActive(state == ARGameState.ScanningSurface);
            }

            if (placedPanel != null)
            {
                placedPanel.SetActive(state == ARGameState.Placed);
            }

            if (scanningHintText != null && state == ARGameState.ScanningSurface)
            {
                scanningHintText.text = "Aim at a flat surface and tap to place the game board";
            }
        }

        private void UpdateTargetBadge()
        {
            if (targetBadgeText == null)
            {
                return;
            }

            string targetId = WebGLUrlParams.Get("target");
            if (string.IsNullOrEmpty(targetId))
            {
                targetBadgeText.gameObject.SetActive(false);
                return;
            }

            targetBadgeText.gameObject.SetActive(true);
            targetBadgeText.text = $"QR Target: {targetId}";
        }
    }
}
