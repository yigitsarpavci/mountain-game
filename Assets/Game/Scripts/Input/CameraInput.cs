using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>Camera controls. Mouse today; a finger drag will feed the same values on the phone.</summary>
    public static class CameraInput
    {
        /// <summary>The mouse is busy picking things on the map or in a window.</summary>
        static bool Busy => MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen;

        public static Vector2 OrbitDrag()
        {
            var pad = Gamepad.current;
            if (pad != null)
            {
                var look = pad.rightStick.ReadValue();
                // Scaled to feel like a mouse drag of the same speed.
                if (look.sqrMagnitude > 0.04f && !Busy) return look * (480f * Time.deltaTime);
            }
            var mouse = Mouse.current;
            if (Busy) return Vector2.zero;
            if (mouse == null || !(mouse.leftButton.isPressed || mouse.rightButton.isPressed)) return Vector2.zero;
            return mouse.delta.ReadValue();
        }

        public static float Zoom()
        {
            var mouse = Mouse.current;
            return mouse == null || Busy ? 0f : Mathf.Clamp(mouse.scroll.ReadValue().y, -1f, 1f);
        }

        public static bool RecentrePressed() =>
            !Busy && ((Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
                      || (Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame));
    }
}
