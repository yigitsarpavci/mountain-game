using UnityEngine;

namespace Mountain
{
    /// <summary>Draws in step with the screen, so movement doesn't tear or judder.</summary>
    static class SmoothFrames
    {
        [RuntimeInitializeOnLoadMethod]
        static void Apply() => GameSettings.ApplyFrames();      // in step with the screen unless the settings say otherwise
    }
}
