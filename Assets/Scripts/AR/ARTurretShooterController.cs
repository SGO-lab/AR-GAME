using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ARGame.WebAR
{
    /// <summary>
    /// Handles cockpit turret aiming, tap/hold laser beam firing, weak-point bonus damage,
    /// segmented energy bar drain/recharge, enemy HP bar, and score tracking.
    /// </summary>
    public sealed class ARTurretShooterController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private ARPlacementController placementController;
        [SerializeField] private GameObject gameBoardObject;
        [SerializeField] private ARTargetShip targetShip;

        [Header("Turret Rig")]
        [SerializeField] private Transform turretRoot;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private LineRenderer laserBeam;
        [SerializeField] private GameObject muzzleFlash;
        [SerializeField] private float laserMaxDistance = 12f;
        [SerializeField] private float recoilDistance = 0.045f;

        [Header("Combat Tuning")]
        [SerializeField] private float hullDamagePerSecond = 28f;
        [SerializeField] private float weakPointDamageMultiplier = 2.6f;
        [SerializeField] private float energyDrainPerSecond = 32f;
        [SerializeField] private float energyRegenPerSecond = 24f;
        [SerializeField] private float scorePerSecondHull = 120f;
        [SerializeField] private float scorePerSecondWeakPoint = 320f;
        [SerializeField] private int shipDestroyedBonus = 1000;

        [Header("Combat HUD")]
        [SerializeField] private GameObject combatHudPanel;
        [SerializeField] private Image reticleImage;
        [SerializeField] private Image enemyHealthFill;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text waveText;
        [SerializeField] private Image[] energySegments;

        [Header("Reticle Colors")]
        [SerializeField] private Color idleReticleColor = new Color(0.95f, 0.25f, 0.22f, 0.72f);
        [SerializeField] private Color lockedReticleColor = new Color(1f, 0.18f, 0.12f, 1f);
        [SerializeField] private Color energyActiveColor = new Color(0.18f, 0.85f, 1f, 1f);
        [SerializeField] private Color energyEmptyColor = new Color(0.18f, 0.85f, 1f, 0.14f);

        private float _energy = 100f;
        private float _scoreAccumulator;
        private int _score;
        private bool _isFiring;
        private bool _overheated;
        private Vector3 _turretBaseLocalPos;
        private bool _hasTurretBasePos;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
            if (turretRoot != null)
            {
                _turretBaseLocalPos = turretRoot.localPosition;
                _hasTurretBasePos = true;
            }
            if (laserBeam != null)
            {
                laserBeam.enabled = false;
                laserBeam.useWorldSpace = true;
            }
            if (muzzleFlash != null)
            {
                muzzleFlash.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (targetShip != null)
            {
                targetShip.HealthChanged += HandleHealthChanged;
                targetShip.ShipDestroyed += HandleShipDestroyed;
            }
            if (placementController != null)
            {
                placementController.StateChanged += HandleARStateChanged;
            }
            RefreshCombatVisibility();
            RefreshScoreUI();
            RefreshEnergyUI();
        }

        private void OnDisable()
        {
            if (targetShip != null)
            {
                targetShip.HealthChanged -= HandleHealthChanged;
                targetShip.ShipDestroyed -= HandleShipDestroyed;
            }
            if (placementController != null)
            {
                placementController.StateChanged -= HandleARStateChanged;
            }
        }

        private void Update()
        {
            bool combatActive = IsCombatActive();
            if (combatHudPanel != null && combatHudPanel.activeSelf != combatActive)
            {
                combatHudPanel.SetActive(combatActive);
            }
            if (turretRoot != null && turretRoot.gameObject.activeSelf != combatActive)
            {
                turretRoot.gameObject.SetActive(combatActive);
            }

            if (!combatActive || targetCamera == null)
            {
                StopLaser();
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            Ray aimRay = targetCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool hitAny = Physics.Raycast(aimRay, out RaycastHit hit, laserMaxDistance);
            bool hitWeakPoint = hitAny && hit.collider.name.StartsWith("WeakPoint");
            bool hitShip = hitAny && (hitWeakPoint || (targetShip != null && hit.collider.transform.IsChildOf(targetShip.transform)));

            if (reticleImage != null)
            {
                reticleImage.color = hitShip ? lockedReticleColor : idleReticleColor;
                float targetScale = hitWeakPoint ? 1.18f : (hitShip ? 1.06f : 0.94f);
                float currentScale = reticleImage.rectTransform.localScale.x;
                float nextScale = Mathf.Lerp(currentScale, targetScale, 1f - Mathf.Exp(-14f * dt));
                reticleImage.rectTransform.localScale = Vector3.one * nextScale;
            }

            bool wantsFire = IsFireInputHeld();
            if (_overheated && _energy >= 25f)
            {
                _overheated = false;
            }

            _isFiring = wantsFire && !_overheated && _energy > 0.5f;

            if (_isFiring)
            {
                _energy = Mathf.Max(0f, _energy - energyDrainPerSecond * dt);
                if (_energy <= 0.1f)
                {
                    _overheated = true;
                }

                Vector3 beamEnd = hitAny ? hit.point : aimRay.GetPoint(laserMaxDistance);
                UpdateLaserVisual(beamEnd);

                if (hitShip && targetShip != null && targetShip.IsAlive)
                {
                    float dmgMult = hitWeakPoint ? weakPointDamageMultiplier : 1f;
                    targetShip.ApplyDamage(hullDamagePerSecond * dmgMult * dt);

                    _scoreAccumulator += (hitWeakPoint ? scorePerSecondWeakPoint : scorePerSecondHull) * dt;
                    if (_scoreAccumulator >= 10f)
                    {
                        int add = Mathf.FloorToInt(_scoreAccumulator / 10f) * 10;
                        _scoreAccumulator -= add;
                        _score += add;
                        RefreshScoreUI();
                    }
                }
            }
            else
            {
                _energy = Mathf.Min(100f, _energy + energyRegenPerSecond * dt);
                StopLaser();
            }

            UpdateTurretRecoil(dt);
            RefreshEnergyUI();
        }

        private bool IsCombatActive()
        {
            if (gameBoardObject == null || !gameBoardObject.activeInHierarchy)
            {
                return false;
            }
            if (placementController != null && placementController.State == ARGameState.WaitingToStart)
            {
                return false;
            }
            return true;
        }

        private void RefreshCombatVisibility()
        {
            bool active = IsCombatActive();
            if (combatHudPanel != null)
            {
                combatHudPanel.SetActive(active);
            }
            if (turretRoot != null)
            {
                turretRoot.gameObject.SetActive(active);
            }
        }

        private void HandleARStateChanged(ARGameState state)
        {
            RefreshCombatVisibility();
            if (state == ARGameState.Placed && targetShip != null)
            {
                HandleHealthChanged(targetShip.CurrentHealth, targetShip.MaxHealth, targetShip.Wave);
            }
        }

        private void HandleHealthChanged(float current, float max, int wave)
        {
            if (enemyHealthFill != null)
            {
                enemyHealthFill.fillAmount = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            }
            if (waveText != null)
            {
                waveText.text = $"WAVE {wave}";
            }
        }

        private void HandleShipDestroyed(int wave)
        {
            _score += shipDestroyedBonus;
            RefreshScoreUI();
        }

        private void RefreshScoreUI()
        {
            if (scoreText != null)
            {
                scoreText.text = _score.ToString("N0");
            }
        }

        private void RefreshEnergyUI()
        {
            if (energySegments == null || energySegments.Length == 0)
            {
                return;
            }

            int litCount = Mathf.RoundToInt((_energy / 100f) * energySegments.Length);
            Color fillCol = _overheated ? new Color(1f, 0.35f, 0.25f, 1f) : energyActiveColor;
            for (int i = 0; i < energySegments.Length; i++)
            {
                if (energySegments[i] != null)
                {
                    energySegments[i].color = i < litCount ? fillCol : energyEmptyColor;
                }
            }
        }

        private void UpdateLaserVisual(Vector3 endPoint)
        {
            Vector3 startPoint = muzzlePoint != null ? muzzlePoint.position : turretRoot.position;
            if (laserBeam != null)
            {
                laserBeam.enabled = true;
                laserBeam.SetPosition(0, startPoint);
                laserBeam.SetPosition(1, endPoint);
            }
            if (muzzleFlash != null)
            {
                muzzleFlash.SetActive(true);
                float pulse = 0.85f + Mathf.Sin(Time.time * 60f) * 0.25f;
                muzzleFlash.transform.localScale = Vector3.one * (0.08f * pulse);
            }
        }

        private void StopLaser()
        {
            if (laserBeam != null && laserBeam.enabled)
            {
                laserBeam.enabled = false;
            }
            if (muzzleFlash != null && muzzleFlash.activeSelf)
            {
                muzzleFlash.SetActive(false);
            }
        }

        private void UpdateTurretRecoil(float dt)
        {
            if (turretRoot == null || !_hasTurretBasePos)
            {
                return;
            }

            Vector3 targetPos = _turretBaseLocalPos;
            if (_isFiring)
            {
                float shake = Mathf.Sin(Time.time * 55f) * 0.008f;
                targetPos.z -= recoilDistance + shake;
                targetPos.y += shake * 0.5f;
            }
            turretRoot.localPosition = Vector3.Lerp(turretRoot.localPosition, targetPos, 1f - Mathf.Exp(-20f * dt));
        }

        private static bool IsFireInputHeld()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null || !pointer.press.isPressed)
            {
                return false;
            }

            return !IsPointerOverUI();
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
