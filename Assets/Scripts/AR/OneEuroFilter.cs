using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Adaptive low-pass filter (Casiez et al., CHI 2012):
    /// heavy smoothing when nearly still (kills jitter), fast response when moving (cuts lag).
    /// Zero allocations during filtering for mobile WebGL performance.
    /// </summary>
    public sealed class OneEuroFloatFilter
    {
        private readonly float _minCutoff;
        private readonly float _beta;
        private readonly float _dCutoff;
        private bool _hasPrev;
        private float _prevRaw;
        private float _prevFiltered;
        private float _prevDeriv;

        public OneEuroFloatFilter(float minCutoff = 1.2f, float beta = 0.08f, float dCutoff = 1.0f)
        {
            _minCutoff = minCutoff;
            _beta = beta;
            _dCutoff = dCutoff;
        }

        public void Reset() => _hasPrev = false;

        public float Filter(float value, float dt)
        {
            if (!_hasPrev || dt <= 0.0001f)
            {
                _hasPrev = true;
                _prevRaw = value;
                _prevFiltered = value;
                _prevDeriv = 0f;
                return value;
            }

            float deriv = (value - _prevRaw) / dt;
            float aD = SmoothingFactor(dt, _dCutoff);
            float derivFiltered = Mathf.Lerp(_prevDeriv, deriv, aD);

            float cutoff = _minCutoff + _beta * Mathf.Abs(derivFiltered);
            float a = SmoothingFactor(dt, cutoff);
            float filtered = Mathf.Lerp(_prevFiltered, value, a);

            _prevRaw = value;
            _prevFiltered = filtered;
            _prevDeriv = derivFiltered;
            return filtered;
        }

        internal static float SmoothingFactor(float dt, float cutoff)
        {
            float r = 2f * Mathf.PI * cutoff * dt;
            return r / (r + 1f);
        }
    }

    /// <summary>
    /// Adaptive One-Euro filter for 2D viewport coordinates.
    /// </summary>
    public sealed class OneEuroVector2Filter
    {
        private readonly OneEuroFloatFilter _x;
        private readonly OneEuroFloatFilter _y;

        public OneEuroVector2Filter(float minCutoff = 1.6f, float beta = 0.25f, float dCutoff = 1.0f)
        {
            _x = new OneEuroFloatFilter(minCutoff, beta, dCutoff);
            _y = new OneEuroFloatFilter(minCutoff, beta, dCutoff);
        }

        public void Reset()
        {
            _x.Reset();
            _y.Reset();
        }

        public Vector2 Filter(Vector2 v, float dt)
        {
            return new Vector2(_x.Filter(v.x, dt), _y.Filter(v.y, dt));
        }
    }

    /// <summary>
    /// Adaptive One-Euro filter for 3D positions.
    /// </summary>
    public sealed class OneEuroVector3Filter
    {
        private readonly OneEuroFloatFilter _x;
        private readonly OneEuroFloatFilter _y;
        private readonly OneEuroFloatFilter _z;

        public OneEuroVector3Filter(float minCutoff = 1.4f, float beta = 0.35f, float dCutoff = 1.0f)
        {
            _x = new OneEuroFloatFilter(minCutoff, beta, dCutoff);
            _y = new OneEuroFloatFilter(minCutoff, beta, dCutoff);
            _z = new OneEuroFloatFilter(minCutoff, beta, dCutoff);
        }

        public void Reset()
        {
            _x.Reset();
            _y.Reset();
            _z.Reset();
        }

        public Vector3 Filter(Vector3 v, float dt)
        {
            return new Vector3(_x.Filter(v.x, dt), _y.Filter(v.y, dt), _z.Filter(v.z, dt));
        }
    }

    /// <summary>
    /// Adaptive One-Euro filter for rotations using shortest-arc quaternion slerp.
    /// Eliminates handheld MEMS IMU micro-jitter while keeping fast pans responsive.
    /// </summary>
    public sealed class OneEuroQuaternionFilter
    {
        private readonly float _minCutoff;
        private readonly float _beta;
        private readonly float _dCutoff;
        private bool _hasPrev;
        private Quaternion _prevRaw;
        private Quaternion _prevFiltered;
        private float _prevSpeed;

        public OneEuroQuaternionFilter(float minCutoff = 1.8f, float beta = 0.15f, float dCutoff = 1.0f)
        {
            _minCutoff = minCutoff;
            _beta = beta;
            _dCutoff = dCutoff;
        }

        public void Reset() => _hasPrev = false;

        public Quaternion Filter(Quaternion value, float dt)
        {
            value.Normalize();
            if (!_hasPrev || dt <= 0.0001f)
            {
                _hasPrev = true;
                _prevRaw = value;
                _prevFiltered = value;
                _prevSpeed = 0f;
                return value;
            }

            // Ensure shortest hemisphere path
            if (Quaternion.Dot(_prevFiltered, value) < 0f)
            {
                value = new Quaternion(-value.x, -value.y, -value.z, -value.w);
            }

            float angularSpeed = Quaternion.Angle(_prevRaw, value) / dt;
            float aD = OneEuroFloatFilter.SmoothingFactor(dt, _dCutoff);
            float speedFiltered = Mathf.Lerp(_prevSpeed, angularSpeed, aD);

            float cutoff = _minCutoff + _beta * speedFiltered;
            float a = OneEuroFloatFilter.SmoothingFactor(dt, cutoff);
            Quaternion filtered = Quaternion.Slerp(_prevFiltered, value, a);
            filtered.Normalize();

            _prevRaw = value;
            _prevFiltered = filtered;
            _prevSpeed = speedFiltered;
            return filtered;
        }
    }
}
