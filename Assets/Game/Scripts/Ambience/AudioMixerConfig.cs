using UnityEngine;
using UnityEngine.Audio;

namespace Mountain
{
    /// <summary>
    /// Serialized reference to Assets/Game/Audio/Main.mixer stored under Assets/Game/Audio/Resources/
    /// so both Editor and Player builds load the single canonical AudioMixer without scene edits.
    /// </summary>
    public class AudioMixerConfig : ScriptableObject
    {
        public AudioMixer mainMixer;
    }
}
