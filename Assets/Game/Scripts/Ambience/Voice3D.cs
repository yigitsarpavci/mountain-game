using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A sound out in the world. How far it carries follows from how loud the thing really is;
    /// from there it fades with distance, loses its top end on the way, and is muffled through
    /// walls. Loops too far off to be heard are stopped and take no voice.
    /// </summary>
    public class Voice3D : MonoBehaviour
    {
        // The loudest thing here (a helicopter) is at full volume this near, m.
        const float LoudestDecibels = 110f, LoudestReach = 10f;
        // The ear is more forgiving than a speaker: differences in loudness are narrowed to this share.
        const float Narrowing = 0.6f;
        const float Faintest = 0.0025f;

        /// <summary>How loud this should be now, 0..1, before distance. 0 is silent.</summary>
        public float level;
        public bool ambience;

        AudioSource source;
        AudioLowPassFilter dull;
        float reach, wallDue;
        bool loops, indoors;

        /// <summary>Within this distance a sound of that strength (dB at 1 m) plays in full, m.</summary>
        public static float Reach(float decibels) => LoudestReach * Mathf.Pow(10f, (decibels - LoudestDecibels) * Narrowing / 20f);

        static Transform ear;
        static float earDue;
        static bool earIndoors;

        static Transform Ear()
        {
            if (!ear || !ear.gameObject.activeInHierarchy)
            {
                var listener = FindAnyObjectByType<AudioListener>();
                ear = listener ? listener.transform : null;
            }
            if (ear && Time.unscaledTime >= earDue)
            {
                earDue = Time.unscaledTime + 0.2f;
                earIndoors = IndoorArea.At(ear.position);
            }
            return ear;
        }

        public static Voice3D Make(string name, Transform parent, Vector3 local, AudioClip clip, float decibels,
                                   bool loop = true, bool ambience = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0.4f;
            source.spread = 25f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.priority = Mathf.Clamp(Mathf.RoundToInt(250f - decibels * 1.5f), 40, 220);
            source.volume = 0f;
            var voice = go.AddComponent<Voice3D>();
            voice.source = source;
            voice.loops = loop;
            voice.ambience = ambience;
            voice.dull = go.AddComponent<AudioLowPassFilter>();
            voice.Strength(decibels);
            return voice;
        }

        public void Strength(float decibels)
        {
            reach = Reach(decibels);
            source.minDistance = reach;
            source.maxDistance = reach * 500f;
        }

        public float Pitch { set => source.pitch = value; }

        public AudioClip Clip
        {
            get => source.clip;
            set
            {
                if (source.clip == value) return;
                source.Stop();
                source.clip = value;
            }
        }

        float Setting => ambience ? GameSettings.Ambience : GameSettings.Effects;

        /// <summary>One stroke from here.</summary>
        public void Once(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            var listener = Ear();
            if (!clip || !listener) return;
            float d = Vector3.Distance(listener.position, transform.position);
            if (volume * reach / Mathf.Max(reach, d) < Faintest) return;
            Muffle(d, true);
            source.volume = Setting * (indoors != earIndoors ? 0.18f : 1f);
            source.pitch = pitch;
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        void Muffle(float distance, bool now)
        {
            if (now || Time.unscaledTime >= wallDue)
            {
                wallDue = Time.unscaledTime + 0.3f + Random.value * 0.2f;
                indoors = IndoorArea.At(transform.position);
            }
            // Air and snow take the highs first; a wall takes nearly all of them.
            dull.cutoffFrequency = indoors != earIndoors ? 750f : Mathf.Clamp(21000f / (1f + distance / 45f), 900f, 21000f);
        }

        void Update()
        {
            if (!loops || AudioListener.pause) return;
            var listener = Ear();
            if (!listener || !source.clip) return;
            float d = Vector3.Distance(listener.position, transform.position);
            bool near = level * reach / Mathf.Max(reach, d) >= Faintest;
            if (!near && !source.isPlaying) return;
            Muffle(d, false);
            float wanted = near ? Mathf.Clamp01(level) * Setting * (indoors != earIndoors ? 0.18f : 1f) : 0f;
            source.volume = Mathf.Lerp(source.volume, wanted, 1f - Mathf.Exp(-6f * Time.deltaTime));
            if (near && !source.isPlaying)
            {
                source.timeSamples = Random.Range(0, source.clip.samples);      // never two in step
                source.Play();
            }
            else if (!near && source.volume < 0.002f) source.Stop();
        }
    }
}
