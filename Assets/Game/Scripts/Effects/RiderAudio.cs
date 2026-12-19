using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Everything you hear of your own ride: layered snow friction (groomed corduroy, deep powder,
    /// icy edge chatter, wet slush, wind crust), temperature-sensitive squeaky snow, ski clacks,
    /// speed/head-angle/helmet wind, nylon cloth rustle, exertion breathing, cold-night silence,
    /// boots on snow/wood/metal, engines, hooves, rail grinds, landings and falls.
    /// All AudioSources keep dopplerLevel = 0 so teleports and quick cuts never roar.
    /// </summary>
    public class RiderAudio : MonoBehaviour
    {
        // A change of speed this great in one physics step is a blow, m/s.
        const float CrashJolt = 2.2f, RideJolt = 3.5f;

        public RiderMotor motor;
        [Range(0f, 1f)] public float windVolume = 0.55f, snowVolume = 0.4f;
        [Range(0f, 1f)] public float knockVolume = 0.6f;
        [Range(0f, 1f)] public float bodyVolume = 0.55f;

        AudioSource air, wind, howl, blizzard, carve, skid, powder, iceChatter, engine;
        AudioSource clothLoop, breathVoice, stillness, cabinHum;
        GameObject glideChannel, powderChannel, iceChannel, windChannel, clothChannel, breathChannel, stillnessChannel, cabinChannel;
        AudioLowPassFilter glideLowPass, powderLowPass, iceLowPass, windLowPass, breathLowPass;

        // Single sounds each get a source of their own, so a new one's pitch never bends
        // the tail of one still ringing.
        const int ShotVoices = 10;
        AudioSource[] shots;
        int shotNext;

        AudioClip[] landings, tumbles, skiClacks, metalSteps, crustCrackles, nylonRustles, railClanks;
        AudioClip[] breathIn, breathOut;
        AudioClip stillnessClip;

        RiderAnimator animator;
        RiderLook look;
        HorseVisual horse;
        Transform headEar;

        float offPiste, deepPowder, groomedAmount, surfaceDue, knockedAt = -10f, revs;
        float prevEdge, clackCooldown, sprayCooldown, crustCooldown, rustleCooldown;
        float exertion, breathTimer = 2.2f;
        bool nextExhale, wasGrinding, wasCrashed, wasBraking;
        int tumbleBouncesLeft;
        float tumbleBounceTimer, tumbleBounceVol;
        Vector3 lastVelocity, lastPlace;

        void Start()
        {
            // Wind group on its own filtered channel (head-angle & helmet low-pass).
            windChannel = MakeChannel("WindAudio", AudioBus.Ambience, out windLowPass, 9000f);
            air = LoopOn(windChannel, AudioBus.Ambience, SoundBank.Get("wind"));
            wind = LoopOn(windChannel, AudioBus.Ambience, SoundBank.Get("wind-strong"));
            howl = LoopOn(windChannel, AudioBus.Ambience, SoundBank.Get("wind-whistle"));
            blizzard = LoopOn(windChannel, AudioBus.Ambience, SoundBank.TryGet("wind-blizzard") ?? SoundBank.Get("wind-strong"));

            // Glide / carve layer on its own filtered channel (speed & snow-type low-pass).
            glideChannel = MakeChannel("GlideAudio", AudioBus.SFX, out glideLowPass, 6500f);
            carve = LoopOn(glideChannel, AudioBus.SFX, SoundBank.Get("ski-glide"));

            // Ice chatter / scrape layer on its own channel.
            iceChannel = MakeChannel("IceChatterAudio", AudioBus.SFX, out iceLowPass, 12000f);
            iceChatter = LoopOn(iceChannel, AudioBus.SFX, SoundBank.TryGet("ice-scrape") ?? SoundBank.Get("ski-skid"));

            // Dedicated child channel so low-pass muffling only affects deep powder whoosh.
            powderChannel = MakeChannel("PowderAudio", AudioBus.SFX, out powderLowPass, 3800f);
            powder = LoopOn(powderChannel, AudioBus.SFX, SoundBank.Get("powder"));

            // Nylon clothing rustle channel.
            clothChannel = MakeChannel("ClothAudio", AudioBus.SFX, out _, 0f);
            clothLoop = LoopOn(clothChannel, AudioBus.SFX, SoundBank.TryGet("cloth-rustle"));

            // Exertion breathing channel (softly muffled under helmet / neck gaiter).
            breathChannel = MakeChannel("BreathAudio", AudioBus.Voice, out breathLowPass, 4200f);
            breathVoice = VoiceOn(breathChannel, AudioBus.Voice);

            // Cold clear night "ringing silence" channel.
            stillnessChannel = MakeChannel("StillnessAudio", AudioBus.Ambience, out _, 0f);
            stillnessClip = SoundKit.ColdNightStillness("ColdNightStillness", 409);
            stillness = LoopOn(stillnessChannel, AudioBus.Ambience, stillnessClip);

            // Gondola cabin subtle cable/enclosure hum.
            cabinChannel = MakeChannel("CabinAudio", AudioBus.Ambience, out _, 0f);
            cabinHum = LoopOn(cabinChannel, AudioBus.Ambience, SoundBank.TryGet("gondola-cable") ?? SoundBank.TryGet("lift-creak"));

            skid = LoopOn(gameObject, AudioBus.SFX, SoundBank.Get("ski-skid"));
            engine = LoopOn(gameObject, AudioBus.SFX, SoundBank.Get("engine-quad"));

            shots = new AudioSource[ShotVoices];
            for (int i = 0; i < ShotVoices; i++) shots[i] = VoiceOn(gameObject, AudioBus.SFX);

            landings = new[]
            {
                SoundKit.Landing("Land 1", 101, 1f), SoundKit.Landing("Land 2", 102, 0.85f), SoundKit.Landing("Land 3", 103, 1.2f)
            };
            tumbles = new[] { SoundKit.Tumble("Tumble 1", 111), SoundKit.Tumble("Tumble 2", 112), SoundKit.Tumble("Tumble 3", 113) };
            skiClacks = new[] { SoundKit.SkiClack("SkiClack 1", 201), SoundKit.SkiClack("SkiClack 2", 202), SoundKit.SkiClack("SkiClack 3", 203) };
            metalSteps = new[]
            {
                SoundKit.MetalBootStep("MetalStep 1", 211), SoundKit.MetalBootStep("MetalStep 2", 212),
                SoundKit.MetalBootStep("MetalStep 3", 213), SoundKit.MetalBootStep("MetalStep 4", 214)
            };
            crustCrackles = new[]
            {
                SoundKit.CrustCrackle("Crust 1", 221), SoundKit.CrustCrackle("Crust 2", 222),
                SoundKit.CrustCrackle("Crust 3", 223), SoundKit.CrustCrackle("Crust 4", 224)
            };
            nylonRustles = new[]
            {
                SoundKit.NylonRustle("Nylon 1", 231), SoundKit.NylonRustle("Nylon 2", 232),
                SoundKit.NylonRustle("Nylon 3", 233), SoundKit.NylonRustle("Nylon 4", 234)
            };
            railClanks = new[]
            {
                SoundKit.RailClank("RailClank 1", 241), SoundKit.RailClank("RailClank 2", 242), SoundKit.RailClank("RailClank 3", 243)
            };
            breathIn = new[] { SoundKit.Breath("BreathIn 1", 251, false), SoundKit.Breath("BreathIn 2", 252, false), SoundKit.Breath("BreathIn 3", 253, false) };
            breathOut = new[] { SoundKit.Breath("BreathOut 1", 261, true), SoundKit.Breath("BreathOut 2", 262, true), SoundKit.Breath("BreathOut 3", 263, true) };

            if (motor)
            {
                if (motor.Body)
                {
                    lastPlace = motor.Body.position;
                    lastVelocity = motor.Body.linearVelocity;
                }
                motor.Landed += OnLanded;
                look = motor.GetComponent<RiderLook>();
                animator = motor.GetComponentInChildren<RiderAnimator>();
                if (animator)
                {
                    animator.FootPlanted += OnFoot;
                    if (animator.horse) horse = animator.horse.GetComponentInChildren<HorseVisual>(true);
                    if (horse)
                    {
                        horse.HoofLanded += OnHoof;
                        horse.Snorted += OnSnort;
                    }
                }
            }
        }

        // Tests build and tear riders down in edit mode, where Destroy is not allowed.
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void OnDestroy()
        {
            if (motor) motor.Landed -= OnLanded;
            if (animator) animator.FootPlanted -= OnFoot;
            if (horse)
            {
                horse.HoofLanded -= OnHoof;
                horse.Snorted -= OnSnort;
            }
            DestroyClips(landings);
            DestroyClips(tumbles);
            DestroyClips(skiClacks);
            DestroyClips(metalSteps);
            DestroyClips(crustCrackles);
            DestroyClips(nylonRustles);
            DestroyClips(railClanks);
            DestroyClips(breathIn);
            DestroyClips(breathOut);
            if (stillnessClip) Kill(stillnessClip);
            DestroyChannel(glideChannel);
            DestroyChannel(powderChannel);
            DestroyChannel(iceChannel);
            DestroyChannel(windChannel);
            DestroyChannel(clothChannel);
            DestroyChannel(breathChannel);
            DestroyChannel(stillnessChannel);
            DestroyChannel(cabinChannel);
        }

        static void DestroyChannel(GameObject channel)
        {
            if (channel) Kill(channel);
        }

        static void DestroyClips(AudioClip[] clips)
        {
            if (clips == null) return;
            foreach (var clip in clips)
                if (clip) Kill(clip);
        }

        GameObject MakeChannel(string channelName, AudioBus bus, out AudioLowPassFilter filter, float initialCutoffHz)
        {
            var go = new GameObject(channelName);
            go.transform.SetParent(transform, false);
            if (initialCutoffHz > 0f)
            {
                // The filter refuses to attach without an AudioSource on the same object: add an idle one first.
                var anchor = go.AddComponent<AudioSource>();
                anchor.playOnAwake = false;
                anchor.spatialBlend = 0f;
                anchor.clip = AudioRouting.Silence;     // a filter on a source with nothing in it draws a warning
                AudioRouting.Route(anchor, bus);
                filter = go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = initialCutoffHz;
                filter.lowpassResonanceQ = 1f;
            }
            else
            {
                filter = null;
            }
            return go;
        }

        static AudioSource VoiceOn(GameObject host, AudioBus bus)
        {
            var source = host.AddComponent<AudioSource>();
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return AudioRouting.Route(source, bus);
        }

        static AudioSource LoopOn(GameObject host, AudioBus bus, AudioClip clip)
        {
            var source = VoiceOn(host, bus);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            StartLoop(source);
            return source;
        }

        /// <summary>Starts a loop somewhere inside it, so the loops never run in step or start the same.</summary>
        static void StartLoop(AudioSource source)
        {
            if (!source.clip) return;
            source.Play();
            if (source.clip.samples > 1) source.timeSamples = Random.Range(0, source.clip.samples - 1);
        }

        /// <summary>
        /// Puts another recording on a loop. One still sounding is first taken down over a few
        /// hundredths of a second (cutting it off loud clicks); until then this says false and
        /// the caller holds the loop silent.
        /// </summary>
        static bool Swap(AudioSource source, string name)
        {
            var clip = SoundBank.TryGet(name) ?? SoundBank.Get(name);
            if (source.clip == clip) return true;
            if (source.isPlaying && source.volume > 0.004f)
            {
                source.volume = Mathf.MoveTowards(source.volume, 0f, Time.deltaTime * 10f);
                return false;
            }
            source.Stop();
            source.clip = clip;
            StartLoop(source);
            return true;
        }

        /// <summary>One of several recordings, never at quite the same pitch or loudness.</summary>
        void Play(AudioClip[] clips, float volume, float pitch)
        {
            if (clips == null || clips.Length == 0 || volume <= 0.001f) return;
            Shot(clips[Random.Range(0, clips.Length)], Mathf.Clamp01(volume * Random.Range(0.85f, 1.1f)),
                 pitch * Random.Range(0.93f, 1.07f));
        }

        /// <summary>
        /// Plays one sound on a free source of the pool; with all busy, the one started longest
        /// ago gives way (by then it is nearly over).
        /// </summary>
        void Shot(AudioClip clip, float volume, float pitch)
        {
            if (!clip || shots == null || volume <= 0.001f) return;
            AudioSource source = null;
            for (int i = 0; i < shots.Length; i++)
                if (!shots[i].isPlaying) { source = shots[i]; break; }
            if (!source)
            {
                source = shots[shotNext];
                shotNext = (shotNext + 1) % shots.Length;
            }
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume) * AudioRouting.SourceScale(AudioBus.SFX, source);
            source.pitch = pitch;
            source.Play();
        }

        /// <summary>How loud a landing is, 0..1, from the speed into the snow.</summary>
        public static float LandingLoudness(float impact) => impact < 0.8f ? 0f : Mathf.Lerp(0.2f, 1f, Mathf.InverseLerp(0.8f, 11f, impact));

        void OnLanded(float impact)
        {
            float loud = LandingLoudness(impact);
            if (loud <= 0f) return;
            // The harder it is, the deeper it sounds; deep powder muffles and lowers it further (ses-tasarimi.md §7).
            float muffle = Mathf.Lerp(1f, 0.72f, deepPowder);
            float powderAtten = Mathf.Lerp(1f, 0.55f, deepPowder);
            Play(landings, loud * knockVolume * powderAtten, Mathf.Lerp(1.25f, 0.8f, loud) * muffle);
            // Skis occasionally clack slightly on firm-snow touchdowns.
            if (motor.IsSkiing && deepPowder < 0.45f && loud > 0.3f && clackCooldown <= 0f)
            {
                Play(skiClacks, Mathf.Lerp(0.18f, 0.48f, loud) * knockVolume, Random.Range(0.94f, 1.08f));
                clackCooldown = 0.45f;
            }
            // Hard landing (> 6 m/s vertical impact): sharp exhale "uhh" breath + bump exertion.
            if (impact > 6f)
            {
                PlayBreath(true, Mathf.Clamp01(0.35f + (impact - 6f) * 0.08f) * bodyVolume, 0.88f);
                exertion = Mathf.Clamp01(exertion + 0.16f);
            }
            // Jacket rustles on landing compression.
            if (loud > 0.25f)
                Play(nylonRustles, 0.25f * loud * bodyVolume, 0.95f);
            knockedAt = Time.time;
        }

        void OnFoot(Transform boot)
        {
            float speed = motor.Body.linearVelocity.magnitude;
            bool inside = IndoorArea.At(motor.Body.position, 0.2f);
            var surface = AcousticEnvironment.ClassifyBootSurface(inside, motor.GroundCollider);
            var env = AcousticEnvironment.Current;
            float baseVol = (0.16f + 0.05f * speed) * knockVolume;

            if (surface == BootSurface.Metal)
            {
                // Rigid ski boots clanking onto metal stairs, grates or lift platforms.
                Play(metalSteps, baseVol * 1.05f, 0.96f + speed * 0.02f);
            }
            else if (surface == BootSurface.Wood)
            {
                // Stiff boots on wooden chalet floors, terraces and decks.
                Play(SoundBank.Set("step-wood"), baseVol * 1.0f, 0.94f);
            }
            else
            {
                // Snow footsteps react to temperature (squeaky < -10 °C), crust and deep powder.
                float coldSqueak = env.ColdSqueak;
                float wetSlush = env.WetSlush;
                var coldSet = coldSqueak > 0.35f ? SoundBank.TrySet("step-cold") : null;
                var crustSet = offPiste > 0.4f && deepPowder < 0.35f ? SoundBank.TrySet("step-crust") : null;

                float snowPitch = (motor.SnowFrictionScale > 1.1f ? 0.88f : 1f)
                                * Mathf.Lerp(1f, 0.76f, deepPowder)
                                * Mathf.Lerp(1f, 1.16f, coldSqueak)
                                * Mathf.Lerp(1f, 0.86f, wetSlush);

                if (coldSet != null && coldSet.Length > 0 && coldSqueak > 0.4f && deepPowder < 0.5f)
                    Play(coldSet, baseVol * Mathf.Lerp(0.85f, 1.15f, coldSqueak), snowPitch);
                else if (crustSet != null && crustSet.Length > 0)
                    Play(crustSet, baseVol, snowPitch);
                else
                    Play(SoundBank.Set("step-snow"), baseVol, snowPitch);
            }

            // Walking swings the nylon pants/jacket legs past each other.
            if (rustleCooldown <= 0f && speed > 0.6f)
            {
                float loose = look ? RiderStyle.FitAmount(look.Style.JacketFit) : 0.35f;
                Play(nylonRustles, (0.10f + 0.09f * loose) * Mathf.Clamp01(speed / 3.5f) * bodyVolume, 1f);
                rustleCooldown = 0.28f;
            }
        }

        void OnHoof(int leg, float speed)
        {
            if (motor.Crashed) return;
            bool front = leg < 2;
            Play(SoundBank.Set("hoof"), (0.2f + 0.055f * speed) * knockVolume, (front ? 1.06f : 0.94f) * (1f + speed * 0.008f));
        }

        void OnSnort()
        {
            if (motor.Crashed) return;
            Shot(SoundBank.Get("horse-snort"), 0.8f * knockVolume, Random.Range(0.85f, 1.15f));
        }

        /// <summary>
        /// How fast an engine turns, 0..1. A quad bike and a jeep climb through three gears,
        /// the note dropping at each change; a snowmobile's belt drive holds it up while the
        /// throttle is open.
        /// </summary>
        /// <param name="pace">Speed as a share of top speed.</param>
        public static float Revs(MoveKind kind, float pace, float gas)
        {
            pace = Mathf.Clamp01(pace);
            if (kind == MoveKind.Snowmobile) return Mathf.Max(pace * 0.8f, gas * (0.45f + 0.55f * Mathf.Sqrt(pace)));
            float gear = Mathf.Min(2f, Mathf.Floor(pace * 3f));
            float within = pace * 3f - gear;
            return Mathf.Clamp01((gear == 0f ? within * 0.75f : 0.3f + within * 0.45f) + gear * 0.1f + gas * 0.15f);
        }

        public static string EngineOf(MoveKind kind) =>
            kind == MoveKind.Car ? "engine-diesel" : kind == MoveKind.Snowmobile ? "engine-snowmobile" : "engine-quad";

        /// <summary>
        /// Deeper, muffled whoosh parameters for deep powder: pitch and low-pass cutoff drop
        /// as skis sink deeper into the snowpack, while banked turns swell the whoosh.
        /// </summary>
        public static void PowderAudioProfile(float speed, float sinkDepth, float deepPowder, float edge, float skidding,
                                              float voice, out float volumeScale, out float pitch, out float lowPassHz)
        {
            float fast = Mathf.InverseLerp(3f, 30f, speed);
            float sunk = Mathf.Clamp01(sinkDepth / 0.45f);
            float plunge = Mathf.Clamp01(Mathf.Max(sunk, deepPowder * 0.55f));
            float surge = Mathf.Clamp01(Mathf.Abs(edge) * 0.7f + Mathf.Clamp01(skidding) * 0.6f);

            volumeScale = Mathf.Lerp(0.9f, 1.38f, plunge) * (1f + (0.4f + 0.35f * plunge) * surge);
            float basePitch = Mathf.Lerp(0.85f + 0.30f * fast, 0.58f + 0.22f * fast + 0.07f * surge, plunge);
            pitch = basePitch * voice;
            lowPassHz = Mathf.Lerp(3800f, 720f + 420f * surge + 280f * fast, plunge);
        }

        /// <summary>
        /// Classifies the dominant snow acoustic type from surface coverage, ice, hardness and temperature.
        /// </summary>
        public static SnowAudioKind ClassifySnow(float groomed, float powder, float ice, float hardness, float temperatureC)
        {
            if (ice > 0.35f) return SnowAudioKind.Ice;
            if (powder > 0.38f) return SnowAudioKind.Powder;
            if (AcousticEnvironment.WetSlushFactor(temperatureC, hardness, powder) > 0.48f) return SnowAudioKind.Slush;
            if (groomed < 0.35f && hardness > 0.50f) return SnowAudioKind.Crust;
            return SnowAudioKind.Groomed;
        }

        /// <summary>
        /// Speed-, edge-, snow-type- and temperature-driven layer mix based on ses-tasarimi.md §2–§4.
        /// </summary>
        public static void SnowLayerProfile(SnowAudioKind kind, float speed, float edge, float skidding, float temperatureC,
                                            out float glideGain, out float glidePitch, out float glideCutoffHz,
                                            out float edgeGain, out float iceChatterGain)
        {
            float v = Mathf.Max(0f, speed);
            float speedNorm = Mathf.Clamp01(v / 22f);
            // ses-tasarimi.md §2: glide_pitch = 0.85 + 0.3 * clamp(v/30, 0, 1); fc = 2500 + 6000 * clamp(v/25, 0, 1)
            float baseGlide = v < 0.4f ? 0f : Mathf.Lerp(0.06f, 1f, Mathf.Pow(speedNorm, 0.85f));
            float basePitch = 0.85f + 0.30f * Mathf.Clamp01(v / 30f);
            float baseCut = 2500f + 6000f * Mathf.Clamp01(v / 25f);

            // ses-tasarimi.md §4: edge_gain = clamp(|edge|, 0, 1) * clamp(v/15, 0, 1)
            float absEdge = Mathf.Clamp01(Mathf.Abs(edge));
            float rawEdge = absEdge * Mathf.Clamp01(v / 15f);

            // Cold dry snow (< -10 °C) shifts pitch slightly higher and brighter (squeaky crispness).
            float squeak = AcousticEnvironment.ColdSqueakFactor(temperatureC);

            glideGain = baseGlide;
            glidePitch = basePitch;
            glideCutoffHz = baseCut;
            edgeGain = rawEdge;
            iceChatterGain = 0f;

            switch (kind)
            {
                case SnowAudioKind.Powder:
                    glideGain *= 0.42f;
                    glidePitch *= 0.90f;
                    glideCutoffHz = Mathf.Lerp(1500f, 3000f, Mathf.Clamp01(v / 25f));
                    edgeGain *= 0.25f; // -12 dB
                    break;
                case SnowAudioKind.Ice:
                    glideGain *= 1.05f;
                    glidePitch *= Mathf.Lerp(1.10f, 1.20f, Mathf.Clamp01(v / 25f));
                    glideCutoffHz = Mathf.Lerp(7500f, 12000f, Mathf.Clamp01(v / 20f));
                    edgeGain *= 1.15f;
                    iceChatterGain = Mathf.Clamp01((absEdge * 0.85f + Mathf.Clamp01(skidding) * 0.75f) * Mathf.Clamp01(v / 12f));
                    break;
                case SnowAudioKind.Slush:
                    glideGain *= 0.92f;
                    glidePitch *= 0.85f;
                    glideCutoffHz = Mathf.Lerp(2000f, 4000f, Mathf.Clamp01(v / 25f));
                    edgeGain *= 0.38f;
                    break;
                case SnowAudioKind.Crust:
                    glideGain *= 0.88f;
                    glidePitch *= 1.0f + 0.04f * squeak;
                    glideCutoffHz = Mathf.Min(8000f, baseCut + 600f);
                    edgeGain *= 0.65f;
                    break;
                default: // Groomed corduroy
                    glidePitch *= 1.0f + 0.08f * squeak;
                    glideCutoffHz = Mathf.Lerp(5500f, 9000f, Mathf.Clamp01(v / 25f)) + 900f * squeak;
                    edgeGain *= 1.0f + 0.12f * squeak;
                    break;
            }

            // Skidding softens clean glide and brings cutoff toward 3 kHz (ses-tasarimi.md §4).
            float skidMix = Mathf.Clamp01(skidding);
            glideGain *= 1f - 0.55f * skidMix;
            if (kind != SnowAudioKind.Ice)
                glideCutoffHz = Mathf.Lerp(glideCutoffHz, Mathf.Min(glideCutoffHz, 3200f), skidMix * 0.6f);
        }

        /// <summary>Subtle 8–15 Hz amplitude ripple across groomed corduroy ribs (ses-tasarimi.md §3).</summary>
        public static float CorduroyModulation(float time, float speed)
        {
            float hz = Mathf.Lerp(8f, 15f, Mathf.Clamp01(speed / 24f));
            return 1f + 0.07f * Mathf.Sin(time * 2f * Mathf.PI * hz);
        }

        /// <summary>20–40 Hz edge-chatter amplitude pulsation on ice (ses-tasarimi.md §3).</summary>
        public static float IceChatterModulation(float time, float speed, float edge)
        {
            float hz = Mathf.Lerp(20f, 40f, Mathf.Clamp01(speed / 25f));
            float depth = Mathf.Lerp(0.18f, 0.42f, Mathf.Clamp01(Mathf.Abs(edge)));
            return 1f - depth * 0.5f + depth * 0.5f * Mathf.Sin(time * 2f * Mathf.PI * hz);
        }

        /// <summary>
        /// Wind mix, cutoff and stereo ear pan from speed, relative wind, camera head angle,
        /// ski helmet and gondola cabin (ses-tasarimi.md §5).
        /// </summary>
        public static void WindHeadHelmetProfile(float speed, Vector3 velocity, Vector3 wind,
                                                 Vector3 cameraForward, Vector3 cameraRight,
                                                 bool wearingHelmet, bool firstPerson, bool inCabin,
                                                 out float lightGain, out float strongGain,
                                                 out float cutoffHz, out float stereoPan)
        {
            Vector3 relAir = velocity - wind * 0.5f;
            float relSpeed = relAir.magnitude;
            float windSpeed = wind.magnitude;

            // Light wind peaks around 12-20 m/s then yields to strong rushing wind above 20 m/s.
            float lightFromSpeed = Mathf.InverseLerp(2f, 14f, relSpeed) * Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(20f, 32f, relSpeed));
            float lightAmbient = 0.14f + 0.30f * Mathf.InverseLerp(0f, 10f, windSpeed);
            lightGain = Mathf.Clamp01(Mathf.Max(lightAmbient, lightFromSpeed * 0.75f));

            // Strong wind grows steeply (~squared perceived loudness) above ~8 m/s.
            float strongSpeed = Mathf.Pow(Mathf.InverseLerp(5f, 30f, relSpeed), 1.55f);
            float strongAmbient = Mathf.InverseLerp(5f, 16f, windSpeed) * 0.55f;
            strongGain = Mathf.Clamp01(Mathf.Max(strongSpeed, strongAmbient));

            // Cutoff opens with speed: 3 kHz @ 10 m/s -> 6 kHz @ 20 m/s -> 9 kHz @ 30+ m/s.
            cutoffHz = Mathf.Lerp(2600f, 9200f, Mathf.InverseLerp(4f, 30f, Mathf.Max(relSpeed, windSpeed)));

            // Head angle relative to oncoming air: looking sideways increases ear wind +3..+6 dB and pans ±0.4.
            stereoPan = 0f;
            if (relSpeed > 2.5f && cameraForward.sqrMagnitude > 0.01f && cameraRight.sqrMagnitude > 0.01f)
            {
                Vector3 airDir = relAir / relSpeed;
                float sideDot = Mathf.Clamp(Vector3.Dot(airDir, cameraRight.normalized), -1f, 1f);
                float sideAmt = Mathf.Abs(sideDot);
                float sideBoost = Mathf.Lerp(1f, 1.55f, sideAmt * Mathf.InverseLerp(3f, 18f, relSpeed)); // up to ~+4 dB
                lightGain = Mathf.Clamp01(lightGain * sideBoost);
                strongGain = Mathf.Clamp01(strongGain * sideBoost);
                cutoffHz += 2000f * sideAmt * Mathf.InverseLerp(4f, 20f, relSpeed);
                // Air rushing across the right side hits the right ear (+pan); left side hits left ear (-pan).
                stereoPan = Mathf.Clamp(sideDot * 0.4f * Mathf.InverseLerp(3f, 15f, relSpeed), -0.4f, 0.4f);
            }

            // Helmet: -4 to -6 dB, low-pass 2.5-4 kHz (full in FPV, half in 3rd person).
            if (wearingHelmet)
            {
                float helmetWeight = firstPerson ? 1f : 0.5f;
                float atten = Mathf.Lerp(1f, 0.55f, helmetWeight);
                lightGain *= atten;
                strongGain *= atten;
                cutoffHz = Mathf.Lerp(cutoffHz, Mathf.Min(cutoffHz, 3200f), helmetWeight);
                stereoPan *= Mathf.Lerp(1f, 0.65f, helmetWeight);
            }

            // Inside gondola cabin: exterior wind dropped -12 dB and low-passed at 1.5 kHz.
            if (inCabin)
            {
                lightGain *= 0.25f;
                strongGain *= 0.25f;
                cutoffHz = Mathf.Min(cutoffHz, 1500f);
                stereoPan = 0f;
            }
        }

        /// <summary>
        /// Advances physiological exertion 0..1 from carving load, deep powder ploughing, poling,
        /// uphill climbing and high altitude; recovers smoothly when resting.
        /// </summary>
        public static float StepExertion(float current, float speed, float edge, float sinkDepth,
                                         bool pushing, bool herringbone, bool walking,
                                         float altitudeAboveVillage, float dt)
        {
            if (dt <= 0f) return Mathf.Clamp01(current);
            float altMult = 1f + Mathf.Clamp01(altitudeAboveVillage / 900f) * 0.35f;
            float carveWork = Mathf.Abs(edge) * Mathf.InverseLerp(4f, 22f, speed) * 0.14f;
            float powderWork = Mathf.Clamp01(sinkDepth / 0.4f) * Mathf.InverseLerp(1f, 14f, speed) * 0.16f;
            float pushWork = pushing ? 0.14f : 0f;
            float climbWork = herringbone ? 0.20f : (walking && speed > 1.2f ? 0.05f : 0f);
            float load = (carveWork + powderWork + pushWork + climbWork) * altMult;
            float recovery = load < 0.025f ? 0.055f : 0.015f;
            return Mathf.Clamp01(current + (load - recovery) * dt);
        }

        /// <summary>Computes nylon clothing rustle intensity 0..1 from motion and jacket looseness.</summary>
        public static float ClothRustleLevel(float speed, float edgeRate, bool walking, float walkSpeed, float jacketLooseness)
        {
            float fitScale = Mathf.Lerp(0.55f, 1.35f, Mathf.Clamp01(jacketLooseness));
            float windFlutter = Mathf.InverseLerp(6f, 28f, speed) * 0.65f;
            float turnSwing = Mathf.InverseLerp(1.2f, 6.5f, Mathf.Abs(edgeRate)) * 0.55f;
            float walkSwing = walking ? Mathf.InverseLerp(0.5f, 4.5f, walkSpeed) * 0.45f : 0f;
            return Mathf.Clamp01(Mathf.Max(windFlutter, Mathf.Max(turnSwing, walkSwing)) * fitScale);
        }

        void PlayBreath(bool exhale, float volume, float pitch)
        {
            if (!breathVoice || volume <= 0.002f) return;
            var pool = exhale ? breathOut : breathIn;
            if (pool == null || pool.Length == 0) return;
            breathVoice.clip = pool[Random.Range(0, pool.Length)];
            breathVoice.volume = Mathf.Clamp01(volume) * AudioRouting.SourceScale(AudioBus.Voice, breathVoice);
            breathVoice.pitch = pitch * Random.Range(0.95f, 1.05f);
            breathVoice.Play();
        }

        void FixedUpdate()
        {
            if (!motor || !motor.Body || shots == null) return;
            var velocity = motor.Body.linearVelocity;
            var place = motor.Body.position;
            // Blows are felt as sudden changes of speed. Being moved elsewhere is not one.
            bool moved = (place - lastPlace).sqrMagnitude > 9f;
            float jolt = (velocity - lastVelocity).magnitude;
            lastVelocity = velocity;
            lastPlace = place;
            bool crashed = motor.Crashed;
            if (crashed && !wasCrashed)
            {
                float crashLoud = Mathf.Clamp01(0.5f + motor.CrashSpeed * 0.04f) * knockVolume;
                Play(tumbles, crashLoud, 0.9f * Mathf.Lerp(1f, 0.74f, deepPowder));
                var bodyfall = SoundBank.TryGet("bodyfall");
                if (bodyfall) Shot(bodyfall, crashLoud * 0.75f, Random.Range(0.92f, 1.06f));
                if (motor.IsSkiing)
                    Play(skiClacks, Mathf.Clamp01(crashLoud * 0.85f), Random.Range(0.9f, 1.12f));
                Play(nylonRustles, Mathf.Clamp01(crashLoud * 0.7f) * bodyVolume, 0.92f);
                exertion = Mathf.Clamp01(exertion + 0.35f);
                // High-speed crash (> 12 m/s): 2-3 decaying secondary tumble thuds, -4 dB each (ses-tasarimi.md §7).
                if (motor.CrashSpeed > 12f)
                {
                    tumbleBouncesLeft = motor.CrashSpeed > 20f ? 3 : 2;
                    tumbleBounceTimer = Random.Range(0.22f, 0.36f);
                    tumbleBounceVol = crashLoud * 0.63f; // -4 dB
                }
                knockedAt = Time.time;
            }
            wasCrashed = crashed;
            if (moved || motor.Carried || motor.Grinding || Time.time - knockedAt < (crashed ? 0.13f : 0.3f)) return;
            float least = crashed ? CrashJolt : RideJolt;
            if (jolt < least || (!crashed && motor.Kind == MoveKind.Walk)) return;
            Play(tumbles, Mathf.Lerp(0.2f, 0.9f, Mathf.InverseLerp(least, least + 7f, jolt)) * knockVolume,
                 Mathf.Lerp(1.2f, 0.85f, Mathf.InverseLerp(least, least + 7f, jolt)));
            knockedAt = Time.time;
        }

        void Update()
        {
            if (!motor || !motor.Body) return;
            float dt = Time.deltaTime;
            float now = Time.time;
            var velocity = motor.Body.linearVelocity;
            float speed = velocity.magnitude;
            float fast = Mathf.InverseLerp(3f, 30f, speed);
            float gust = 0.85f + 0.3f * Mathf.PerlinNoise(now * 1.7f, 0.3f);
            float blowing = motor.Wind.magnitude;
            bool inside = IndoorArea.At(motor.Body.position, 0.2f);
            bool inCabin = motor.InCabin;
            bool wearingHelmet = look && look.Style.Headwear == HeadwearStyle.Helmet;
            bool firstPerson = FollowCamera.InFirstPerson;
            var env = AcousticEnvironment.Current;

            if (!headEar || !headEar.gameObject.activeInHierarchy)
            {
                var cam = Camera.main;
                headEar = cam ? cam.transform : transform;
            }

            // Secondary high-speed crash tumble bounces.
            if (tumbleBouncesLeft > 0)
            {
                tumbleBounceTimer -= dt;
                if (tumbleBounceTimer <= 0f)
                {
                    Play(tumbles, tumbleBounceVol, Random.Range(0.82f, 1.02f) * Mathf.Lerp(1f, 0.78f, deepPowder));
                    tumbleBouncesLeft--;
                    tumbleBounceVol *= 0.63f; // -4 dB each bounce
                    tumbleBounceTimer = Random.Range(0.24f, 0.44f);
                }
            }

            // ----- Wind + head-angle + helmet + blizzard -----
            float shelter = inside ? 0.12f : 1f;
            // Calm cold clear night quiets ambient air so the crisp mountain stillness stands out.
            float calmNightCut = Mathf.Lerp(1f, 0.32f, env.NightStillness * (1f - Mathf.Clamp01(speed / 6f)));
            WindHeadHelmetProfile(speed, velocity, motor.Wind, headEar.forward, headEar.right,
                                  wearingHelmet, firstPerson, inCabin,
                                  out float lightWind, out float strongWind, out float windCutHz, out float windPan);

            float blizzardMix = inside || inCabin ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.95f, env.SnowfallMuffle));
            float k = 1f - Mathf.Exp(-8f * dt);

            float ambScale = AudioRouting.SourceScale(AudioBus.Ambience, air);
            Ease(air, lightWind * windVolume * 0.65f * shelter * calmNightCut * ambScale, 1f);
            Ease(wind, strongWind * windVolume * 1.35f * gust * shelter * ambScale,
                 0.85f + 0.4f * fast + (gust - 1f) * 0.15f);
            Ease(howl, Mathf.InverseLerp(3.5f, 17f, blowing) * windVolume * 0.85f * shelter * (inCabin ? 0.25f : 1f) * ambScale,
                 0.9f + 0.2f * Mathf.PerlinNoise(now * 0.23f, 5.1f));
            Ease(blizzard, blizzardMix * windVolume * 0.95f * gust * shelter * ambScale,
                 0.95f + 0.12f * Mathf.PerlinNoise(now * 0.37f, 1.9f));

            wind.panStereo = Mathf.Lerp(wind.panStereo, windPan, k);
            air.panStereo = Mathf.Lerp(air.panStereo, windPan * 0.6f, k);
            if (windLowPass)
                windLowPass.cutoffFrequency = Mathf.Lerp(windLowPass.cutoffFrequency, windCutHz, k);

            // Cold clear night "ringing silence" loop.
            float stillnessLevel = AcousticEnvironment.StillnessPresence(env.NightStillness, speed) * (inside || inCabin ? 0f : 1f);
            Ease(stillness, stillnessLevel * 0.13f * ambScale, 1f);

            // Subtle gondola cabin interior cable hum (lifted gently when Gondola snapshot ducks Ambience).
            float cabinBase = AudioRouting.IsActive ? 0.36f : 0.18f;
            Ease(cabinHum, inCabin ? cabinBase * ambScale : 0f, 0.92f);

            // ----- Terrain surface lookup (~5x/s) -----
            surfaceDue -= dt;
            if (surfaceDue <= 0f)
            {
                surfaceDue = 0.2f;
                var at = motor.Body.position;
                MountainShape.PisteAt(at.x, at.z, out float groomed);
                groomedAmount = Mathf.Clamp01(groomed);
                offPiste = 1f - groomedAmount;
                deepPowder = MountainShape.Powder(at.x, at.z);
            }

            // ----- Cooldowns & edge rate -----
            clackCooldown = Mathf.Max(0f, clackCooldown - dt);
            sprayCooldown = Mathf.Max(0f, sprayCooldown - dt);
            crustCooldown = Mathf.Max(0f, crustCooldown - dt);
            rustleCooldown = Mathf.Max(0f, rustleCooldown - dt);

            float edgeRate = dt > 1e-4f ? (motor.Edge - prevEdge) / dt : 0f;
            bool edgeCrossed = (prevEdge * motor.Edge) < 0f && Mathf.Abs(motor.Edge - prevEdge) > 0.18f;
            prevEdge = motor.Edge;

            // ----- Snow & Rail layers -----
            bool onSnow = !motor.Carried || LiftLayout.OnSnowAllTheWay(motor.CarriedBy);
            bool sliding = motor.IsSliding && motor.Grounded && onSnow && !motor.Crashed && speed > 0.5f && !motor.Grinding;
            float skidding = Mathf.Clamp01(motor.SlipSpeed * 0.3f + (motor.Braking ? 0.7f : 0f));
            float powderSink = Mathf.Clamp01(motor.SinkDepth / 0.45f);
            float scrape = Mathf.Clamp01(0.25f + Mathf.Abs(motor.Edge) * 0.4f + skidding * 0.7f + motor.Snow.Ice * 0.3f);
            float amount = sliding ? Mathf.InverseLerp(0.5f, 14f, speed) * scrape * snowVolume : 0f;
            float powderBase = sliding ? Mathf.InverseLerp(0.5f, 12f, speed) * Mathf.Max(scrape, 0.52f * powderSink) * snowVolume : 0f;
            float soft = Mathf.Max(Mathf.Max(offPiste, Mathf.Max(deepPowder, motor.Snow.Soft)), Mathf.InverseLerp(1.05f, 1.3f, motor.SnowFrictionScale));
            float chatterNoise = 0.85f + 0.3f * Mathf.PerlinNoise(now * (1f + speed * 0.2f), 9.7f);
            bool board = motor.Kind == MoveKind.Snowboard;
            float voice = motor.Kind == MoveKind.Sled ? 0.78f : 1f;

            if (motor.Grinding)
            {
                if (!wasGrinding)
                    Play(railClanks, Mathf.Lerp(0.45f, 0.85f, Mathf.Clamp01(speed / 14f)) * knockVolume, 1f);
                // ses-tasarimi.md §7: metal rail grind loop, pitch = 0.8 + 0.4 * (speed / 15).
                string grindClip = SoundBank.TryGet("rail-grind") ? "rail-grind" : "board-slide";
                float rail = Swap(skid, grindClip) ? 1f : 0f;
                float railPitch = Mathf.Clamp(0.8f + 0.4f * (speed / 15f), 0.75f, 1.65f);
                Ease(skid, snowVolume * 0.95f * chatterNoise * rail, railPitch);
                Ease(carve, 0f, 1f);
                Ease(powder, 0f, 1f);
                Ease(iceChatter, 0f, 1f);
            }
            else
            {
                var snowKind = ClassifySnow(groomedAmount, deepPowder, motor.Snow.Ice, motor.SnowHardness, env.TemperatureC);
                SnowLayerProfile(snowKind, speed, motor.Edge, skidding, env.TemperatureC,
                                 out float glideGain, out float glidePitch, out float glideCutHz,
                                 out float edgeGain, out float iceChatterGain);

                float carveOn = Swap(carve, board ? "ski-glide2" : "ski-glide") ? 1f : 0f;
                float skidOn = Swap(skid, board ? "board-slide" : "ski-skid") ? 1f : 0f;
                float loud = amount * 1.7f;
                float hardSuppress = 1f - powderSink * 0.85f;

                // Subtle 8-15 Hz corduroy modulation on groomed runs.
                float corduroy = snowKind == SnowAudioKind.Groomed ? CorduroyModulation(now, speed) : 1f;
                float carveVol = sliding
                    ? carveOn * Mathf.Max(loud * (1f - soft * 0.8f), glideGain * snowVolume * 0.85f * (1f - soft * 0.75f))
                      * hardSuppress * (1f - skidding * 0.55f) * (0.70f + 0.50f * edgeGain) * corduroy
                    : 0f;
                Ease(carve, carveVol, glidePitch * voice * (board ? 0.92f : 1f));
                if (glideLowPass)
                {
                    float helmetCut = wearingHelmet ? (firstPerson ? 8500f : 11500f) : 21000f;
                    glideLowPass.cutoffFrequency = Mathf.Lerp(glideLowPass.cutoffFrequency, Mathf.Min(glideCutHz, helmetCut), k);
                }

                // Skidding / hard braking spray loop.
                Ease(skid, skidOn * loud * skidding * (1f - soft * 0.6f) * hardSuppress * chatterNoise * 1.2f,
                     (0.88f + 0.22f * fast) * voice);

                // Ice edge chatter layer with 20-40 Hz pulsation (ses-tasarimi.md §3).
                float iceMod = IceChatterModulation(now, speed, motor.Edge);
                float iceVol = sliding ? iceChatterGain * Mathf.Max(motor.Snow.Ice, snowKind == SnowAudioKind.Ice ? 0.8f : 0f) * snowVolume * 1.35f * iceMod : 0f;
                Ease(iceChatter, iceVol, (1.05f + 0.22f * fast) * voice);
                if (iceLowPass)
                    iceLowPass.cutoffFrequency = Mathf.Lerp(iceLowPass.cutoffFrequency, 12000f, k);

                // Deep powder whoosh layer (preserves exact PowderAudioProfile).
                PowderAudioProfile(speed, motor.SinkDepth, deepPowder, motor.Edge, skidding, voice,
                                   out float pVol, out float pPitch, out float lowPassHz);
                Ease(powder, powderBase * 1.7f * soft * pVol * chatterNoise, pPitch);
                if (powderLowPass)
                    powderLowPass.cutoffFrequency = Mathf.Lerp(powderLowPass.cutoffFrequency, lowPassHz, k);

                // Turn-initiation spray one-shot (ses-tasarimi.md §4: sharp edge ramp or hockey stop).
                bool hockeyStop = motor.Braking && !wasBraking && speed > 6f;
                bool sharpTurn = Mathf.Abs(edgeRate) > 3.2f && speed > 7f && Mathf.Abs(motor.Edge) > 0.35f;
                if (sliding && sprayCooldown <= 0f && (hockeyStop || sharpTurn))
                {
                    var swish = SoundBank.TryGet("snow-swish");
                    if (swish)
                    {
                        float swishVol = Mathf.Clamp01((hockeyStop ? 0.65f : 0.42f) * Mathf.InverseLerp(5f, 18f, speed)) * snowVolume * 1.25f;
                        Shot(swish, swishVol, Random.Range(0.90f, 1.10f) * Mathf.Lerp(1f, 0.86f, deepPowder));
                        sprayCooldown = hockeyStop ? 0.65f : 0.42f;
                    }
                }

                // Wind-crust irregular crackle one-shots (ses-tasarimi.md §3: 0.1-0.4 s intervals).
                if (sliding && snowKind == SnowAudioKind.Crust && speed > 3f && crustCooldown <= 0f)
                {
                    Play(crustCrackles, Mathf.InverseLerp(2.5f, 16f, speed) * 0.45f * snowVolume, Random.Range(0.90f, 1.14f));
                    crustCooldown = Random.Range(0.14f, 0.40f);
                }

                // Skis clacking when crossing edges rapidly or tight snowploughing.
                if (sliding && motor.IsSkiing && clackCooldown <= 0f && deepPowder < 0.45f
                    && ((edgeCrossed && Mathf.Abs(edgeRate) > 4.0f && speed > 2.5f)
                        || (motor.Herringbone && Random.value < dt * 1.8f)))
                {
                    float clackVol = Mathf.Clamp01(0.24f + Mathf.InverseLerp(3f, 14f, speed) * 0.25f) * knockVolume;
                    Play(skiClacks, clackVol, Random.Range(0.93f, 1.09f));
                    clackCooldown = Random.Range(0.42f, 0.85f);
                }
            }
            wasGrinding = motor.Grinding;
            wasBraking = motor.Braking;

            // ----- Nylon clothes rustle -----
            float jacketLoose = look ? RiderStyle.FitAmount(look.Style.JacketFit) : 0.35f;
            bool walking = motor.Kind == MoveKind.Walk && motor.Grounded && !motor.Carried && !motor.Crashed;
            float clothLevel = (motor.Carried || motor.Crashed) ? 0f
                : ClothRustleLevel(speed, edgeRate, walking, speed, jacketLoose);
            float clothAudible = clothLevel * bodyVolume * (firstPerson ? 0.45f : 0.28f);
            if (clothLoop && clothLoop.clip)
                Ease(clothLoop, clothAudible, 0.92f + 0.22f * fast);
            if (rustleCooldown <= 0f && !motor.Carried && !motor.Crashed
                && (Mathf.Abs(edgeRate) > 3.5f || (motor.Pushing && speed > 0.5f)))
            {
                Play(nylonRustles, (0.14f + 0.12f * jacketLoose) * bodyVolume * (firstPerson ? 1.15f : 0.8f),
                     0.94f + 0.12f * fast);
                rustleCooldown = 0.38f;
            }

            // ----- Exertion & cold-air breathing -----
            float altAboveVillage = Mathf.Max(0f, motor.Body.position.y - MountainShape.VillageHeight);
            exertion = StepExertion(exertion, speed, motor.Edge, motor.SinkDepth,
                                    motor.Pushing, motor.Herringbone, walking, altAboveVillage, dt);
            if (breathLowPass)
            {
                bool gaiter = look && look.Style.NeckGaiter;
                float bCut = gaiter ? 1900f : (wearingHelmet ? 3200f : 4800f);
                breathLowPass.cutoffFrequency = Mathf.Lerp(breathLowPass.cutoffFrequency, bCut, k);
            }
            if (!motor.IsDriving && !inCabin)
            {
                breathTimer -= dt;
                if (breathTimer <= 0f)
                {
                    // Faster cadence when winded; slower calm cadence when resting.
                    float halfCycle = Mathf.Lerp(1.65f, 0.62f, exertion);
                    breathTimer = halfCycle * Random.Range(0.90f, 1.12f);
                    // Most audible right after stopping from a hard run or in FPV; wind masks it at high speed.
                    float maskBySpeed = Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(4f, 20f, speed));
                    float fpvBoost = firstPerson ? 1.35f : 0.85f;
                    float breathVol = Mathf.Lerp(0.06f, 0.52f, Mathf.Pow(exertion, 0.8f)) * maskBySpeed * fpvBoost * bodyVolume;
                    if (exertion > 0.14f || (firstPerson && speed < 1.5f))
                        PlayBreath(nextExhale, breathVol, Mathf.Lerp(0.94f, 1.12f, exertion));
                    nextExhale = !nextExhale;
                }
            }

            // ----- Vehicle engine -----
            bool driving = motor.IsDriving && motor.Kind != MoveKind.Horse;
            float gas = Mathf.Abs(motor.Throttle);
            var tuning = VehicleTuning.For(motor.Kind);
            float engineOn = !driving || Swap(engine, EngineOf(motor.Kind)) ? 1f : 0f;
            float wanted = driving ? Revs(motor.Kind, speed / Mathf.Max(1f, tuning.MaxSpeed), gas) : 0f;
            // With the wheels off the ground there is nothing to hold it back.
            if (driving && !motor.Grounded) wanted = Mathf.Min(1.15f, wanted + gas * 0.4f);
            revs = Mathf.MoveTowards(revs, wanted, dt * (wanted > revs ? 2.2f : 3.5f));
            float lumpy = (Mathf.PerlinNoise(now * 11f, 2.2f) - 0.5f) * Mathf.Lerp(0.14f, 0.04f, revs);
            float uphill = Mathf.Clamp01(velocity.y * 0.25f);
            Ease(engine, driving ? (0.22f + 0.18f * gas + 0.09f * uphill + 0.07f * revs + lumpy * 0.25f) * engineOn : 0f,
                 0.82f + 0.85f * revs + lumpy);
        }

        void Ease(AudioSource source, float volume, float pitch)
        {
            if (!source) return;
            // Wind, stillness and cabin hum carry their own ambience channel; the rest are effects.
            if (source != air && source != wind && source != howl && source != blizzard
                && source != stillness && source != cabinHum)
                volume *= AudioRouting.SourceScale(AudioBus.SFX, source);
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            source.volume = Mathf.Lerp(source.volume, volume, k);
            source.pitch = Mathf.Lerp(source.pitch, pitch, k);
        }
    }
}
