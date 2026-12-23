using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Lightweight zero-allocation planar 4-corner homography (DLT) pose solver.
    /// Converts 4 ordered QR viewport corners (TL, TR, BR, BL in Unity 0..1 bottom-left coords)
    /// into a camera-space 6DoF pose (position + surface rotation) using the camera's exact FOV/aspect.
    /// </summary>
    public static class PlanarHomographyPoseSolver
    {
        // Reused scratch buffers to avoid GC allocations per frame
        private static readonly double[,] A = new double[8, 9];
        private static readonly double[] H = new double[9];

        /// <summary>
        /// Attempts to solve a 6DoF pose in Unity's camera local space (+X right, +Y up, +Z forward).
        /// </summary>
        public static bool TrySolve(
            Vector2 tlUV,
            Vector2 trUV,
            Vector2 brUV,
            Vector2 blUV,
            float markerSizeMeters,
            float verticalFovDeg,
            float aspect,
            out Vector3 cameraLocalPos,
            out Quaternion cameraLocalRot)
        {
            cameraLocalPos = Vector3.zero;
            cameraLocalRot = Quaternion.identity;

            if (markerSizeMeters <= 0.001f || aspect <= 0.01f)
            {
                return false;
            }

            float tanHalfV = Mathf.Tan(verticalFovDeg * 0.5f * Mathf.Deg2Rad);
            float tanHalfH = tanHalfV * aspect;

            // Convert viewport UVs (0..1) directly into normalized camera-plane coordinates (Z = 1)
            Vector2 i0 = UVToNormalizedPlane(tlUV, tanHalfH, tanHalfV);
            Vector2 i1 = UVToNormalizedPlane(trUV, tanHalfH, tanHalfV);
            Vector2 i2 = UVToNormalizedPlane(brUV, tanHalfH, tanHalfV);
            Vector2 i3 = UVToNormalizedPlane(blUV, tanHalfH, tanHalfV);

            // Physical square corners in meters: TL, TR, BR, BL on Z=0 plane (+Y up on marker)
            float h = markerSizeMeters * 0.5f;
            FillRowPair(0, -h,  h, i0.x, i0.y);
            FillRowPair(2,  h,  h, i1.x, i1.y);
            FillRowPair(4,  h, -h, i2.x, i2.y);
            FillRowPair(6, -h, -h, i3.x, i3.y);

            if (!Solve8x8())
            {
                return false;
            }

            // Columns of normalized homography B = K^-1 * H directly in camera space
            Vector3 b1 = new Vector3((float)H[0], (float)H[3], (float)H[6]);
            Vector3 b2 = new Vector3((float)H[1], (float)H[4], (float)H[7]);
            Vector3 b3 = new Vector3((float)H[2], (float)H[5], (float)H[8]);

            float norm1 = b1.magnitude;
            float norm2 = b2.magnitude;
            float avgNorm = 0.5f * (norm1 + norm2);
            if (avgNorm < 1e-5f || float.IsNaN(avgNorm) || float.IsInfinity(avgNorm))
            {
                return false;
            }

            float scale = 1f / avgNorm;
            if (b3.z * scale < 0f)
            {
                scale = -scale;
            }

            Vector3 r1 = (b1 * scale).normalized;
            Vector3 r2Raw = b2 * scale;
            // Gram-Schmidt orthonormalization
            Vector3 r2 = r2Raw - Vector3.Dot(r2Raw, r1) * r1;
            if (r2.sqrMagnitude < 1e-5f)
            {
                return false;
            }
            r2.Normalize();

            // Unity Left-Handed Cross(right, up) = forward (+Z into screen);
            // -r3 points out of the QR front face toward the camera.
            Vector3 normalOut = -Vector3.Cross(r1, r2).normalized;
            Vector3 pos = b3 * scale;

            if (pos.z <= 0.1f || pos.z > 8f || float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z))
            {
                return false;
            }

            cameraLocalPos = pos;
            cameraLocalRot = Quaternion.LookRotation(r2, normalOut);
            return true;
        }

        private static Vector2 UVToNormalizedPlane(Vector2 uv, float tanHalfH, float tanHalfV)
        {
            return new Vector2(
                (uv.x * 2f - 1f) * tanHalfH,
                (uv.y * 2f - 1f) * tanHalfV);
        }

        private static void FillRowPair(int row, double X, double Y, double u, double v)
        {
            A[row, 0] = X; A[row, 1] = Y; A[row, 2] = 1;
            A[row, 3] = 0; A[row, 4] = 0; A[row, 5] = 0;
            A[row, 6] = -u * X; A[row, 7] = -u * Y; A[row, 8] = u;

            A[row + 1, 0] = 0; A[row + 1, 1] = 0; A[row + 1, 2] = 0;
            A[row + 1, 3] = X; A[row + 1, 4] = Y; A[row + 1, 5] = 1;
            A[row + 1, 6] = -v * X; A[row + 1, 7] = -v * Y; A[row + 1, 8] = v;
        }

        private static bool Solve8x8()
        {
            const int n = 8;
            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                double maxAbs = System.Math.Abs(A[col, col]);
                for (int r = col + 1; r < n; r++)
                {
                    double val = System.Math.Abs(A[r, col]);
                    if (val > maxAbs)
                    {
                        maxAbs = val;
                        pivot = r;
                    }
                }

                if (maxAbs < 1e-10)
                {
                    return false;
                }

                if (pivot != col)
                {
                    for (int c = col; c <= n; c++)
                    {
                        double tmp = A[col, c];
                        A[col, c] = A[pivot, c];
                        A[pivot, c] = tmp;
                    }
                }

                double diag = A[col, col];
                for (int c = col; c <= n; c++)
                {
                    A[col, c] /= diag;
                }

                for (int r = 0; r < n; r++)
                {
                    if (r == col) continue;
                    double factor = A[r, col];
                    for (int c = col; c <= n; c++)
                    {
                        A[r, c] -= factor * A[col, c];
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                H[i] = A[i, n];
            }
            H[8] = 1.0;
            return true;
        }
    }
}
