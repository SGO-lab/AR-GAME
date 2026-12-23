using System;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Pooled sci-fi projectile with SphereCast hit detection and tracer trail cleanup.
    /// Zero allocations during firing for smooth mobile WebGL framerates.
    /// </summary>
    public sealed class TurretBullet : MonoBehaviour
    {
        [SerializeField] private float hitRadius = 0.08f;
        [SerializeField] private float maxLifetime = 2.0f;
        [SerializeField] private TrailRenderer trailRenderer;

        private Vector3 _velocity;
        private float _age;
        private LayerMask _hitMask;
        private Action<TurretBullet> _returnToPool;
        private Action<Vector3, Vector3, Collider> _onImpact;
        private bool _active;

        public void Launch(
            Vector3 origin,
            Vector3 direction,
            float speed,
            LayerMask hitMask,
            Action<TurretBullet> returnToPool,
            Action<Vector3, Vector3, Collider> onImpact)
        {
            transform.position = origin;
            transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            _velocity = direction.normalized * speed;
            _hitMask = hitMask;
            _returnToPool = returnToPool;
            _onImpact = onImpact;
            _age = 0f;
            _active = true;

            if (trailRenderer != null)
            {
                trailRenderer.Clear();
            }

            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_active)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _age += dt;
            if (_age >= maxLifetime)
            {
                Despawn();
                return;
            }

            Vector3 step = _velocity * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f && Physics.SphereCast(transform.position, hitRadius, step / dist, out RaycastHit hit, dist, _hitMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point;
                _onImpact?.Invoke(hit.point, hit.normal, hit.collider);
                Despawn();
                return;
            }

            transform.position += step;
        }

        private void Despawn()
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            gameObject.SetActive(false);
            _returnToPool?.Invoke(this);
        }
    }
}
