using System;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Controls the hovering capital-ship AR target: HP, weak points, debris orbit,
    /// hit flash, destruction burst, and wave respawn scaling.
    /// </summary>
    public sealed class ARTargetShip : MonoBehaviour
    {
        [Header("Ship Parts")]
        [SerializeField] private Transform shipBody;
        [SerializeField] private Transform debrisRing;
        [SerializeField] private Renderer[] flashRenderers;
        [SerializeField] private GameObject explosionFlash;

        [Header("Motion")]
        [SerializeField] private float hoverAmplitude = 0.045f;
        [SerializeField] private float hoverFrequency = 1.4f;
        [SerializeField] private float bankAngle = 5f;
        [SerializeField] private float debrisOrbitSpeed = 18f;

        [Header("Health & Waves")]
        [SerializeField] private float baseMaxHealth = 100f;
        [SerializeField] private float healthPerWave = 35f;
        [SerializeField] private float respawnDelay = 1.4f;

        public int Wave { get; private set; } = 1;
        public float MaxHealth { get; private set; }
        public float CurrentHealth { get; private set; }
        public bool IsAlive { get; private set; } = true;

        public event Action<float, float, int> HealthChanged;
        public event Action<int> ShipDestroyed;

        private Vector3 _bodyBaseLocalPos;
        private Quaternion _bodyBaseLocalRot;
        private bool _hasBaseTransform;
        private float _flashTimer;
        private float _respawnTimer;
        private Color[] _baseColors;
        private MaterialPropertyBlock _mpb;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            CacheBaseTransform();
            CacheRendererColors();
            ResetForWave(1);
        }

        private void OnEnable()
        {
            CacheBaseTransform();
            if (explosionFlash != null)
            {
                explosionFlash.SetActive(false);
            }
        }

        private void CacheBaseTransform()
        {
            if (shipBody != null && !_hasBaseTransform)
            {
                _bodyBaseLocalPos = shipBody.localPosition;
                _bodyBaseLocalRot = shipBody.localRotation;
                _hasBaseTransform = true;
            }
        }

        private void CacheRendererColors()
        {
            if (flashRenderers == null)
            {
                return;
            }

            _baseColors = new Color[flashRenderers.Length];
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                Renderer r = flashRenderers[i];
                if (r != null && r.sharedMaterial != null)
                {
                    _baseColors[i] = r.sharedMaterial.HasProperty("_BaseColor")
                        ? r.sharedMaterial.GetColor("_BaseColor")
                        : r.sharedMaterial.color;
                }
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            if (!IsAlive)
            {
                _respawnTimer -= dt;
                if (explosionFlash != null && explosionFlash.activeSelf)
                {
                    explosionFlash.transform.localScale += Vector3.one * (dt * 2.2f);
                    if (_respawnTimer < respawnDelay * 0.55f)
                    {
                        explosionFlash.SetActive(false);
                    }
                }

                if (_respawnTimer <= 0f)
                {
                    ResetForWave(Wave + 1);
                }
                return;
            }

            if (shipBody != null)
            {
                float waveSpeedMult = 1f + (Wave - 1) * 0.08f;
                float t = Time.time * hoverFrequency * waveSpeedMult;
                Vector3 pos = _bodyBaseLocalPos;
                pos.y += Mathf.Sin(t) * hoverAmplitude;
                pos.x += Mathf.Sin(t * 0.6f) * (hoverAmplitude * 1.1f);
                shipBody.localPosition = pos;
                shipBody.localRotation = _bodyBaseLocalRot * Quaternion.Euler(0f, Mathf.Sin(t * 0.45f) * bankAngle, Mathf.Cos(t * 0.7f) * (bankAngle * 0.6f));
            }

            if (debrisRing != null)
            {
                debrisRing.Rotate(Vector3.up, debrisOrbitSpeed * dt, Space.Self);
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= dt;
                if (_flashTimer <= 0f)
                {
                    ApplyFlash(false);
                }
            }
        }

        public void ApplyDamage(float amount)
        {
            if (!IsAlive || amount <= 0f)
            {
                return;
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            _flashTimer = 0.07f;
            ApplyFlash(true);
            HealthChanged?.Invoke(CurrentHealth, MaxHealth, Wave);

            if (CurrentHealth <= 0f)
            {
                IsAlive = false;
                _respawnTimer = respawnDelay;
                if (shipBody != null)
                {
                    shipBody.gameObject.SetActive(false);
                }
                if (explosionFlash != null)
                {
                    explosionFlash.transform.localScale = Vector3.one * 0.25f;
                    explosionFlash.SetActive(true);
                }
                ShipDestroyed?.Invoke(Wave);
            }
        }

        public void ResetForWave(int waveNumber)
        {
            Wave = Mathf.Max(1, waveNumber);
            MaxHealth = baseMaxHealth + (Wave - 1) * healthPerWave;
            CurrentHealth = MaxHealth;
            IsAlive = true;
            _flashTimer = 0f;
            ApplyFlash(false);

            if (shipBody != null)
            {
                shipBody.gameObject.SetActive(true);
            }
            if (explosionFlash != null)
            {
                explosionFlash.SetActive(false);
            }

            HealthChanged?.Invoke(CurrentHealth, MaxHealth, Wave);
        }

        private void ApplyFlash(bool flashing)
        {
            if (flashRenderers == null || _baseColors == null)
            {
                return;
            }

            for (int i = 0; i < flashRenderers.Length; i++)
            {
                Renderer r = flashRenderers[i];
                if (r == null)
                {
                    continue;
                }

                r.GetPropertyBlock(_mpb);
                Color col = flashing ? new Color(1f, 0.55f, 0.25f, 1f) : _baseColors[i];
                _mpb.SetColor("_BaseColor", col);
                _mpb.SetColor("_Color", col);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
