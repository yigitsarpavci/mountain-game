using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>Keys that change the time of day and the weather.</summary>
    public static class EnvironmentInput
    {
        public static bool NextTimePressed() => !GameMenu.IsOpen && !MapView.IsOpen && !InteractionSystem.MenuOpen && !PrototypeHud.HelpOpen && Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
        public static bool NextWeatherPressed() => !GameMenu.IsOpen && !MapView.IsOpen && !InteractionSystem.MenuOpen && !PrototypeHud.HelpOpen && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
    }
}
