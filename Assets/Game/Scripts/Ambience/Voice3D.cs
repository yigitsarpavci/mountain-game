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
        /// <summary>AudioMixer bus this voice routes into (Master/Music/SFX/Ambience/UI/Voice).</summary>
        public AudioBus Bus { get; private set; } = AudioBus.SFX;
        /// <summary>Optional low-pass ceiling for this voice (Hz), e.g. for distant low-frequency motor hum.</summary>
        public float maxCutoffHz = 21000f;

        AudioSource source;
        AudioLowPassFilter dull;
        float reach, wallDue;
        bool loops, indoors;

        /// <summary>Within this distance a sound of that strength (dB at 1 m) plays in full, m.</summary>
        public static float Reach(float decibels) => LoudestReach * Mathf.Pow(10f, (decibels - LoudestDecibels) * Narrowing / 20f);

        static Transform ear;
        static float earDue;
        static bool earIndoors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ear = null;
            earDue = 0f;
            earIndoors = false;
        }

        static Transform Ear()
        {
            if (!ear || !ear.gameObject.activeInHierarchy)
            {
                var listener = FindAnyObjectByType<AudioListener>();
                ear = listener ? listener.transform : null;
            }
            if (ear && (Time.unscaledTime >= earDue || earDue - Time.unscaledTime > 1f))
            {
                earDue = Time.unscaledTime + 0.2f;
                earIndoors = IndoorArea.At(ear.position);
            }
            return ear;
        }

        public static Voice3D Make(string name, Transform parent, Vector3 local, AudioClip clip, float decibels,
                                   bool loop = true, bool ambience = false, AudioBus? bus = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;   // the camera teleports (start, respawn, stations): doppler made it roar like a jet
            source.spread = 25f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.priority = Mathf.Clamp(Mathf.RoundToInt(250f - decibels * 1.5f), 40, 220);
            source.volume = 0f;
            var resolvedBus = bus ?? AudioRouting.InferBus(name, ambience);
            AudioRouting.Route(source, resolvedBus);
            var voice = go.AddComponent<Voice3D>();
            voice.source = source;
            voice.loops = loop;
            voice.ambience = ambience;
            voice.Bus = resolvedBus;
            voice.dull = go.AddComponent<AudioLowPassFilter>();
            voice.Strength(decibels);
            return voice;
        }

        public void Strength(float decibels)
        {
            reach = Reach(decibels);
            source.minDistance = reach;
            source.maxDistance = reach * 500f;
            if (shots != null)
                foreach (var shot in shots) CopySettings(source, shot);
        }

        // Single strokes each get a source (and filter) of their own on a child, so a new one's
        // pitch, loudness or muffling never bends the tail of one still ringing.
        const int ShotVoices = 3;
        AudioSource[] shots;
        AudioLowPassFilter[] shotDull;
        int shotNext;

        static void CopySettings(AudioSource from, AudioSource to)
        {
            to.spatialBlend = from.spatialBlend;
            to.dopplerLevel = 0f;
            to.spread = from.spread;
            to.rolloffMode = from.rolloffMode;
            to.priority = from.priority;
            to.minDistance = from.minDistance;
            to.maxDistance = from.maxDistance;
            to.outputAudioMixerGroup = from.outputAudioMixerGroup;
        }

        public const float SettleSeconds = 1.5f;

        /// <summary>
        /// Effective low-pass cutoff (Hz) and gain (0..1) for a 3D world voice given distance,
        /// room separation and ambient muffling (snowfall, deep snow, gondola cabin, helmet).
        /// </summary>
        public static void EffectiveMuffle(float distance, bool wallBetween, bool bothIndoors,
                                           float envCutoffHz, float envGain,
                                           out float cutoffHz, out float gain)
        {
            if (wallBetween)
            {
                cutoffHz = 750f;
                gain = 0.18f;
                return;
            }
            float airCutoff = Mathf.Clamp(21000f / (1f + Mathf.Max(0f, distance) / 45f), 900f, 21000f);
            if (bothIndoors)
            {
                cutoffHz = airCutoff;
                gain = 1f;
                return;
            }
            cutoffHz = Mathf.Min(airCutoff, Mathf.Clamp(envCutoffHz, 900f, 21000f));
            gain = Mathf.Clamp01(envGain);
        }

        void MakeShots()
        {
            shots = new AudioSource[ShotVoices];
            shotDull = new AudioLowPassFilter[ShotVoices];
            for (int i = 0; i < ShotVoices; i++)
            {
                var go = new GameObject("Stroke");
                go.transform.SetParent(transform, false);
                var shot = go.AddComponent<AudioSource>();
                shot.playOnAwake = false;
                shot.loop = false;
                CopySettings(source, shot);
                AudioRouting.Route(shot, Bus);
                shots[i] = shot;
                shotDull[i] = go.AddComponent<AudioLowPassFilter>();
            }
        }

        public float Pitch { set => source.pitch = value; }

        // A clip asked for while the old one is still sounding: put on once that has faded out
        // (stopping a loop mid-sound clicks).
        AudioClip pending;
        bool hasPending;

        public AudioClip Clip
        {
            get => hasPending ? pending : source.clip;
            set
            {
                if (source.clip == value) { hasPending = false; pending = null; return; }
                if (loops && source.isPlaying && source.volume > 0.002f)
                {
                    pending = value;
                    hasPending = true;
                    return;
                }
                hasPending = false;
                pending = null;
                source.Stop();
                source.clip = value;
            }
        }

        float Setting => AudioRouting.SourceScale(Bus, source);

        /// <summary>One stroke from here.</summary>
        public void Once(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            // The first moments after a load: chairs, cabins and the camera still sit at the world
            // origin before they are laid out, so every lift "passed" right at the ear at once (a roar).
            if (Time.timeSinceLevelLoad < SettleSeconds) return;
            var listener = Ear();
            if (!clip || !listener) return;
            float d = Vector3.Distance(listener.position, transform.position);
            if (volume * reach / Mathf.Max(reach, d) < Faintest) return;
            Muffle(d, true);
            if (shots == null) MakeShots();
            int pick = -1;
            for (int i = 0; i < shots.Length; i++)
                if (!shots[i].isPlaying) { pick = i; break; }
            if (pick < 0)
            {
                pick = shotNext;            // all ringing: the one started longest ago gives way
                shotNext = (shotNext + 1) % shots.Length;
            }
            var shot = shots[pick];
            shotDull[pick].cutoffFrequency = dull.cutoffFrequency;
            shot.clip = clip;
            shot.volume = Mathf.Clamp01(volume) * Setting * muffleGain;
            shot.pitch = pitch;
            shot.Play();
        }

        float muffleGain = 1f;

        void Muffle(float distance, bool now)
        {
            if (now || Time.unscaledTime >= wallDue)
            {
                wallDue = Time.unscaledTime + 0.3f + Random.value * 0.2f;
                indoors = IndoorArea.At(transform.position);
            }
            var env = AcousticEnvironment.Current;
            EffectiveMuffle(distance, indoors != earIndoors, indoors && earIndoors,
                            env.WorldCutoffHz, env.WorldGain, out float cutoff, out float gain);
            cutoff = Mathf.Min(cutoff, Mathf.Clamp(maxCutoffHz, 200f, 21000f));
            // A loop glides to it (stepping through a door would otherwise snap the tone);
            // a single stroke takes it at once.
            float k = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            dull.cutoffFrequency = now ? cutoff : Mathf.Lerp(dull.cutoffFrequency, cutoff, k);
            muffleGain = now ? gain : Mathf.Lerp(muffleGain, gain, k);
        }

        void Update()
        {
            if (!loops || AudioListener.pause || Time.timeSinceLevelLoad < SettleSeconds) return;
            var listener = Ear();
            if (!listener) return;
            if (hasPending && (!source.isPlaying || source.volume < 0.002f))
            {
                source.Stop();
                source.clip = pending;
                hasPending = false;
                pending = null;
            }
            if (!source.clip) return;
            float d = Vector3.Distance(listener.position, transform.position);
            bool near = !hasPending && level * reach / Mathf.Max(reach, d) >= Faintest;
            if (!near && !source.isPlaying) return;
            Muffle(d, false);
            float wanted = near ? Mathf.Clamp01(level) * Setting * muffleGain : 0f;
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
