using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>Keys and buttons used at and on the lifts.</summary>
    public static class LiftInput
    {
        static Keyboard Keys => Keyboard.current;
        static Gamepad Pad => Gamepad.current;

        static bool Windowed => MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen
            || GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount;

        public static bool BoardPressed() => !Windowed &&
            ((Keys != null && Keys.fKey.wasPressedThisFrame) || (Pad != null && Pad.buttonEast.wasPressedThisFrame));
        public static bool TeleportPressed() => !Windowed &&
            ((Keys != null && Keys.zKey.wasPressedThisFrame) || (Pad != null && Pad.leftStickButton.wasPressedThisFrame && !Pad.leftShoulder.isPressed));
        public static bool ViewPressed() => !Windowed &&
            ((Keys != null && Keys.pKey.wasPressedThisFrame) || (Pad != null && Pad.buttonNorth.wasPressedThisFrame));
        public static bool Hurry() => !Windowed &&
            ((Keys != null && Keys.shiftKey.isPressed) || (Pad != null && Pad.leftShoulder.isPressed));
    }
}
