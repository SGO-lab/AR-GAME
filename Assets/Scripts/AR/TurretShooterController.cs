using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARGame.WebAR
{
    /// <summary>
    /// Controls alternating twin-barrel firing, recoil animation, muzzle flashes,
    /// pooled bullets, pooled impact spark bursts, and lightweight synthesized shot audio.
    /// </summary>
    public sealed class TurretShooterController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Transform turretHead;
        [SerializeField] private Transform barrelLeft;
        [SerializeField] private Transform barrelRight;
        [SerializeField] private Transform muzzleLeft;
        [SerializeField] private Transform muzzleRight;
        [SerializeField] private GameObject muzzleFlashLeft;
        [SerializeField] private GameObject muzzleFlashRight;

        [Header("Prefabs & Pooling")]
        [SerializeField] private TurretBullet bulletPrefab;
        [SerializeField] private ParticleSystem impactVfxPrefab;
        [SerializeField] private int bulletPoolSize = 18;
        [SerializeField] private int impactPoolSize = 8;

        [Header("Firing Settings")]
        [SerializeField] private float fireRate = 6.5f;
        [SerializeField] private float bulletSpeed = 32f;
        [SerializeField] private bool shootAlongLocalForward = false;
        [SerializeField] private float aimMaxDistance = 18f;
        [SerializeField] private LayerMask hitMask = ~0;

        [Header("Juice (Recoil & Flash)")]
        [SerializeField] private float barrelRecoilDistance = 0.32f;
        [SerializeField] private float barrelReturnSpeed = 16f;
        [SerializeField] private float headKickDegrees = 1.6f;
        [SerializeField] private float headReturnSpeed = 12f;
        [SerializeField] private float muzzleFlashDuration = 0.055f;

        [Header("Synthesized Audio")]
        [SerializeField] private bool enableShotAudio = true;
        [SerializeField, Range(0f, 1f)] private float shotVolume = 0.25f;

        private readonly Queue<TurretBullet> _bulletPool = new Queue<TurretBullet>();
        private ParticleSystem[] _impactPool;
        private int _impactIndex;

        private Vector3 _barrelLeftRestLocalPos;
        private Vector3 _barrelRightRestLocalPos;
        private Quaternion _headRestLocalRot;
        private float _barrelLeftOffset;
        private float _barrelRightOffset;
        private float _headKickCurrent;
        private float _flashLeftTimer;
        private float _flashRightTimer;
        private float _nextFireTime;
        private bool _fireLeftNext = true;
        private bool _isHoldingFire;

        private AudioSource _audioSource;
        private AudioClip _shotClip;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (barrelLeft != null) _barrelLeftRestLocalPos = barrelLeft.localPosition;
            if (barrelRight != null) _barrelRightRestLocalPos = barrelRight.localPosition;
            if (turretHead != null) _headRestLocalRot = turretHead.localRotation;

            if (muzzleFlashLeft != null) muzzleFlashLeft.SetActive(false);
            if (muzzleFlashRight != null) muzzleFlashRight.SetActive(false);

            PrewarmPools();
            SetupAudio();
        }

        private void PrewarmPools()
        {
            if (bulletPrefab != null)
            {
                for (int i = 0; i < bulletPoolSize; i++)
                {
                    TurretBullet b = Instantiate(bulletPrefab);
                    b.gameObject.SetActive(false);
                    _bulletPool.Enqueue(b);
                }
            }

            if (impactVfxPrefab != null && impactPoolSize > 0)
            {
                _impactPool = new ParticleSystem[impactPoolSize];
                for (int i = 0; i < impactPoolSize; i++)
                {
                    ParticleSystem ps = Instantiate(impactVfxPrefab);
                    ps.gameObject.SetActive(false);
                    _impactPool[i] = ps;
                }
            }
        }

        private void SetupAudio()
        {
            if (!enableShotAudio)
            {
                return;
            }

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = shotVolume;

            // Synthesize a short punchy sci-fi blaster chirp (no external WAV asset required)
            const int sampleRate = 22050;
            const float duration = 0.085f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float freq = Mathf.Lerp(640f, 140f, t * t);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float env = (1f - t) * (1f - t);
                float tone = Mathf.Sin(phase) * 0.7f + (UnityEngine.Random.value * 2f - 1f) * 0.25f;
                data[i] = tone * env;
            }

            _shotClip = AudioClip.Create("TurretShot", samples, 1, sampleRate, false);
            _shotClip.SetData(data, 0);
        }

        public void SetFireHeld(bool held)
        {
            _isHoldingFire = held;
            if (held)
            {
                TryFire();
            }
        }

        public void FireOnce()
        {
            TryFire();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.spaceKey.isPressed)
            {
                TryFire();
            }
#endif
            if (_isHoldingFire)
            {
                TryFire();
            }

            UpdateRecoilAndFlashes(dt);
        }

        private void TryFire()
        {
            if (Time.unscaledTime < _nextFireTime || targetCamera == null || bulletPrefab == null)
            {
                return;
            }

            _nextFireTime = Time.unscaledTime + (1f / Mathf.Max(0.5f, fireRate));

            bool useLeft = _fireLeftNext;
            _fireLeftNext = !_fireLeftNext;

            Transform muzzle = useLeft ? muzzleLeft : muzzleRight;
            GameObject flash = useLeft ? muzzleFlashLeft : muzzleFlashRight;

            Vector3 spawnPos = muzzle != null ? muzzle.position : targetCamera.transform.position + targetCamera.transform.forward * 0.8f;
            Vector3 shotDir;
            if (shootAlongLocalForward)
            {
                Transform dirSource = muzzle != null ? muzzle : (turretHead != null ? turretHead : transform);
                shotDir = dirSource.forward;
            }
            else
            {
                Vector3 aimPoint = GetAimPoint();
                shotDir = aimPoint - spawnPos;
            }

            if (shotDir.sqrMagnitude < 0.001f)
            {
                shotDir = transform.forward;
            }
            shotDir.Normalize();

            SpawnBullet(spawnPos, shotDir);

            // Apply recoil & flash
            if (useLeft)
            {
                _barrelLeftOffset = barrelRecoilDistance;
                _flashLeftTimer = muzzleFlashDuration;
            }
            else
            {
                _barrelRightOffset = barrelRecoilDistance;
                _flashRightTimer = muzzleFlashDuration;
            }

            _headKickCurrent = Mathf.Min(_headKickCurrent + headKickDegrees, headKickDegrees * 1.6f);

            if (flash != null)
            {
                flash.SetActive(true);
                float randScale = UnityEngine.Random.Range(0.85f, 1.35f);
                flash.transform.localScale = Vector3.one * randScale;
                flash.transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            }

            if (_audioSource != null && _shotClip != null)
            {
                _audioSource.pitch = UnityEngine.Random.Range(0.94f, 1.08f);
                _audioSource.PlayOneShot(_shotClip, shotVolume);
            }
        }

        private Vector3 GetAimPoint()
        {
            Ray centerRay = targetCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Physics.Raycast(centerRay, out RaycastHit hit, aimMaxDistance, hitMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }

            return centerRay.GetPoint(aimMaxDistance);
        }

        private void SpawnBullet(Vector3 origin, Vector3 direction)
        {
            TurretBullet bullet = _bulletPool.Count > 0 ? _bulletPool.Dequeue() : Instantiate(bulletPrefab);
            bullet.Launch(origin, direction, bulletSpeed, hitMask, ReturnBulletToPool, HandleBulletImpact);
        }

        private void ReturnBulletToPool(TurretBullet bullet)
        {
            if (bullet != null)
            {
                _bulletPool.Enqueue(bullet);
            }
        }

        private void HandleBulletImpact(Vector3 point, Vector3 normal, Collider hitCollider)
        {
            if (_impactPool != null && _impactPool.Length > 0)
            {
                ParticleSystem ps = _impactPool[_impactIndex];
                _impactIndex = (_impactIndex + 1) % _impactPool.Length;
                if (ps != null)
                {
                    ps.transform.SetPositionAndRotation(point + normal * 0.01f, Quaternion.LookRotation(normal));
                    ps.gameObject.SetActive(true);
                    ps.Clear(true);
                    ps.Play(true);
                }
            }
        }

        private void UpdateRecoilAndFlashes(float dt)
        {
            float barrelT = 1f - Mathf.Exp(-barrelReturnSpeed * dt);
            _barrelLeftOffset = Mathf.Lerp(_barrelLeftOffset, 0f, barrelT);
            _barrelRightOffset = Mathf.Lerp(_barrelRightOffset, 0f, barrelT);

            if (barrelLeft != null)
            {
                barrelLeft.localPosition = _barrelLeftRestLocalPos - new Vector3(0f, 0f, _barrelLeftOffset);
            }

            if (barrelRight != null)
            {
                barrelRight.localPosition = _barrelRightRestLocalPos - new Vector3(0f, 0f, _barrelRightOffset);
            }

            float headT = 1f - Mathf.Exp(-headReturnSpeed * dt);
            _headKickCurrent = Mathf.Lerp(_headKickCurrent, 0f, headT);
            if (turretHead != null)
            {
                turretHead.localRotation = _headRestLocalRot * Quaternion.Euler(-_headKickCurrent, 0f, 0f);
            }

            if (_flashLeftTimer > 0f)
            {
                _flashLeftTimer -= dt;
                if (_flashLeftTimer <= 0f && muzzleFlashLeft != null)
                {
                    muzzleFlashLeft.SetActive(false);
                }
            }

            if (_flashRightTimer > 0f)
            {
                _flashRightTimer -= dt;
                if (_flashRightTimer <= 0f && muzzleFlashRight != null)
                {
                    muzzleFlashRight.SetActive(false);
                }
            }
        }
    }
}
