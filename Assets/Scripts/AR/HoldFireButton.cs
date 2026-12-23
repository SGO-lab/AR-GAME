using UnityEngine;
using UnityEngine.EventSystems;

namespace ARGame.WebAR
{
    /// <summary>
    /// Touch-friendly hold-to-fire UI button wired to <see cref="TurretShooterController"/>.
    /// </summary>
    public sealed class HoldFireButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private TurretShooterController shooter;
        [SerializeField] private float pressedScale = 0.92f;

        private Vector3 _baseScale = Vector3.one;

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            transform.localScale = _baseScale * pressedScale;
            shooter?.SetFireHeld(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void Release()
        {
            transform.localScale = _baseScale;
            shooter?.SetFireHeld(false);
        }
    }
}
