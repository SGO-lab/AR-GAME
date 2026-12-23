#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARGame.WebAR
{
    /// <summary>
    /// Editor-only helper allowing right-mouse drag look and WASD movement in Play Mode
    /// so you can aim at different spots on the virtual plane when testing Tap-to-Place.
    /// Excluded automatically from WebGL and all player builds.
    /// </summary>
    public sealed class EditorCameraPreviewLook : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 2.0f;
        [SerializeField] private float lookSensitivity = 0.15f;

        private float _yaw;
        private float _pitch;

        private void Awake()
        {
            Vector3 angles = transform.eulerAngles;
            _yaw = angles.y;
            _pitch = angles.x > 180f ? angles.x - 360f : angles.x;
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -80f, 80f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            Vector3 input = Vector3.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.z += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.z -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;

            if (input.sqrMagnitude > 0f)
            {
                Vector3 move = transform.TransformDirection(input.normalized) * (moveSpeed * Time.deltaTime);
                move.y = 0f;
                transform.position += move;
            }
        }
    }
}
#endif
