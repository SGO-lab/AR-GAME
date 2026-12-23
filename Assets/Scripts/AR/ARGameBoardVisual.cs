using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Simple visual animation on the placed AR game board centerpiece so placement
    /// feedback is clear in both Editor preview and mobile browser tests.
    /// </summary>
    public sealed class ARGameBoardVisual : MonoBehaviour
    {
        [SerializeField] private Transform centerpiece;
        [SerializeField] private float rotationSpeed = 45f;
        [SerializeField] private float bobAmplitude = 0.03f;
        [SerializeField] private float bobFrequency = 2f;

        private Vector3 _centerpieceBaseLocalPos;
        private bool _hasBasePos;

        private void OnEnable()
        {
            if (centerpiece != null && !_hasBasePos)
            {
                _centerpieceBaseLocalPos = centerpiece.localPosition;
                _hasBasePos = true;
            }
        }

        private void Update()
        {
            if (centerpiece == null)
            {
                return;
            }

            centerpiece.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);

            Vector3 pos = _centerpieceBaseLocalPos;
            pos.y += Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
            centerpiece.localPosition = pos;
        }
    }
}
