using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Everything you hear of your own ride, from recordings: the air, the snow under the edges
    /// (clean running, skidding, soft off the piste), engines, footsteps, hooves, landings and falls.
    /// </summary>
    public class RiderAudio : MonoBehaviour
    {
        // A change of speed this great in one physics step is a blow, m/s.
        const float CrashJolt = 2.2f, RideJolt = 3.5f;

        public RiderMotor motor;
        [Range(0f, 1f)] public float windVolume = 0.55f, snowVolume = 0.4f;
        [Range(0f, 1f)] public float knockVolume = 0.6f;

        AudioSource air, wind, howl, carve, skid, powder, engine;
        // Single sounds each get a source of their own, so a new one's pitch never bends
        // the tail of one still ringing.
        const int ShotVoices = 6;
        AudioSource[] shots;
        int shotNext;
        AudioClip[] landings, tumbles;
        RiderAnimator animator;
        HorseVisual horse;

        float offPiste, surfaceDue, knockedAt = -10f, revs;
        Vector3 lastVelocity, lastPlace;
        bool wasCrashed;

        void Start()
        {
            air = Loop(SoundBank.Get("wind"));
            wind = Loop(SoundBank.Get("wind-strong"));
            howl = Loop(SoundBank.Get("wind-whistle"));
            carve = Loop(SoundBank.Get("ski-glide"));
            skid = Loop(SoundBank.Get("ski-skid"));
            powder = Loop(SoundBank.Get("powder"));
            engine = Loop(SoundBank.Get("engine-quad"));
            shots = new AudioSource[ShotVoices];
            for (int i = 0; i < ShotVoices; i++) shots[i] = Voice();

            landings = new[]
            {
                SoundKit.Landing("Land 1", 101, 1f), SoundKit.Landing("Land 2", 102, 0.85f), SoundKit.Landing("Land 3", 103, 1.2f)
            };
            tumbles = new[] { SoundKit.Tumble("Tumble 1", 111), SoundKit.Tumble("Tumble 2", 112), SoundKit.Tumble("Tumble 3", 113) };

            motor.Landed += OnLanded;
            animator = motor.GetComponentInChildren<RiderAnimator>();
            if (!animator) return;
            animator.FootPlanted += OnFoot;
            if (animator.horse) horse = animator.horse.GetComponentInChildren<HorseVisual>(true);
            if (!horse) return;
            horse.HoofLanded += OnHoof;
            horse.Snorted += OnSnort;
        }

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
        }

        static void DestroyClips(AudioClip[] clips)
        {
            if (clips == null) return;
            foreach (var clip in clips)
                if (clip) Destroy(clip);
        }

        AudioSource Voice()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        AudioSource Loop(AudioClip clip)
        {
            var source = Voice();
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
            var clip = SoundBank.Get(name);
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
            if (clips == null || clips.Length == 0) return;
            Shot(clips[Random.Range(0, clips.Length)], Mathf.Clamp01(volume * Random.Range(0.85f, 1.1f)),
                 pitch * Random.Range(0.93f, 1.07f));
        }

        /// <summary>
        /// Plays one sound on a free source of the pool; with all busy, the one started longest
        /// ago gives way (by then it is nearly over).
        /// </summary>
        void Shot(AudioClip clip, float volume, float pitch)
        {
            if (!clip || shots == null) return;
            AudioSource source = null;
            for (int i = 0; i < shots.Length; i++)
                if (!shots[i].isPlaying) { source = shots[i]; break; }
            if (!source)
            {
                source = shots[shotNext];
                shotNext = (shotNext + 1) % shots.Length;
            }
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume) * GameSettings.Effects;
            source.pitch = pitch;
            source.Play();
        }

        /// <summary>How loud a landing is, 0..1, from the speed into the snow.</summary>
        public static float LandingLoudness(float impact) => impact < 0.8f ? 0f : Mathf.Lerp(0.2f, 1f, Mathf.InverseLerp(0.8f, 11f, impact));

        void OnLanded(float impact)
        {
            float loud = LandingLoudness(impact);
            if (loud <= 0f) return;
            // The harder it is, the deeper it sounds.
            Play(landings, loud * knockVolume, Mathf.Lerp(1.25f, 0.8f, loud));
            knockedAt = Time.time;
        }

        void OnFoot(Transform boot)
        {
            float speed = motor.Body.linearVelocity.magnitude;
            bool inside = IndoorArea.At(motor.Body.position, 0.2f);
            Play(SoundBank.Set(inside ? "step-wood" : "step-snow"), (0.16f + 0.05f * speed) * knockVolume,
                 motor.SnowFrictionScale > 1.1f ? 0.85f : 1f);       // fresh snow sounds softer and lower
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
                Play(tumbles, (0.5f + motor.CrashSpeed * 0.04f) * knockVolume, 0.9f);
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
            var velocity = motor.Body.linearVelocity;
            float speed = velocity.magnitude;
            float now = Time.time;
            float fast = Mathf.InverseLerp(3f, 30f, speed);
            float gust = 0.85f + 0.3f * Mathf.PerlinNoise(now * 1.7f, 0.3f);
            float blowing = motor.Wind.magnitude;
            bool inside = IndoorArea.At(motor.Body.position, 0.2f);
            float shelter = inside ? 0.12f : 1f;
            float storm = Mathf.InverseLerp(2f, 15f, blowing) * 0.4f;
            // Into the wind it roars; running with it, it is quieter.
            float against = Mathf.InverseLerp(3f, 30f, (velocity - motor.Wind * 0.5f).magnitude);
            // The mountain is never silent: a little air always moves, and more the faster you go.
            Ease(air, (0.14f + 0.25f * Mathf.InverseLerp(0f, 8f, blowing)) * shelter * GameSettings.Ambience, 1f);
            Ease(wind, (Mathf.Pow(against, 1.4f) * windVolume * 1.5f + storm) * gust * shelter * GameSettings.Ambience,
                 0.85f + 0.4f * fast + (gust - 1f) * 0.15f);
            Ease(howl, Mathf.InverseLerp(3.5f, 17f, blowing) * windVolume * 0.9f * shelter * GameSettings.Ambience,
                 0.9f + 0.2f * Mathf.PerlinNoise(now * 0.23f, 5.1f));

            // Whether the snow here is groomed is looked up a few times a second.
            surfaceDue -= Time.deltaTime;
            if (surfaceDue <= 0f)
            {
                surfaceDue = 0.2f;
                var at = motor.Body.position;
                MountainShape.PisteAt(at.x, at.z, out float groomed);
                offPiste = 1f - Mathf.Clamp01(groomed);
            }

            bool onSnow = !motor.Carried || LiftLayout.OnSnowAllTheWay(motor.CarriedBy);
            bool sliding = motor.IsSliding && motor.Grounded && onSnow && !motor.Crashed && speed > 0.5f && !motor.Grinding;
            float skidding = Mathf.Clamp01(motor.SlipSpeed * 0.3f + (motor.Braking ? 0.7f : 0f));
            float scrape = Mathf.Clamp01(0.25f + Mathf.Abs(motor.Edge) * 0.4f + skidding * 0.7f + motor.Snow.Ice * 0.3f);   // ice rasps
            float amount = sliding ? Mathf.InverseLerp(0.5f, 14f, speed) * scrape * snowVolume : 0f;
            float soft = Mathf.Max(Mathf.Max(offPiste, motor.Snow.Soft), Mathf.InverseLerp(1.05f, 1.3f, motor.SnowFrictionScale));
            // The snow is never even.
            float chatter = 0.85f + 0.3f * Mathf.PerlinNoise(now * (1f + speed * 0.2f), 9.7f);
            // A board is deeper than two skis, and a sledge deeper still.
            bool board = motor.Kind == MoveKind.Snowboard;
            float voice = motor.Kind == MoveKind.Sled ? 0.78f : 1f;
            if (motor.Grinding)
            {
                // Steel on a rail: the scrape, high and thin.
                float rail = Swap(skid, "board-slide") ? 1f : 0f;
                Ease(skid, snowVolume * 0.9f * chatter * rail, 1.6f);
                Ease(carve, 0f, 1f);
                Ease(powder, 0f, 1f);
            }
            else
            {
                float carveOn = Swap(carve, board ? "ski-glide2" : "ski-glide") ? 1f : 0f;
                float skidOn = Swap(skid, board ? "board-slide" : "ski-skid") ? 1f : 0f;
                float loud = amount * 1.7f;
                Ease(carve, carveOn * loud * (1f - soft * 0.8f) * (1f - skidding * 0.6f) * (0.75f + 0.45f * Mathf.Abs(motor.Edge)),
                     (0.88f + 0.28f * fast + 0.08f * Mathf.Abs(motor.Edge)) * voice * (board ? 0.92f : 1f));
                Ease(skid, skidOn * loud * skidding * (1f - soft * 0.6f) * chatter * 1.2f, (0.88f + 0.22f * fast) * voice);
                Ease(powder, loud * soft * (0.9f + 0.4f * skidding) * chatter, (0.85f + 0.3f * fast) * voice);
            }

            bool driving = motor.IsDriving && motor.Kind != MoveKind.Horse;
            float gas = Mathf.Abs(motor.Throttle);
            var tuning = VehicleTuning.For(motor.Kind);
            float engineOn = !driving || Swap(engine, EngineOf(motor.Kind)) ? 1f : 0f;
            float wanted = driving ? Revs(motor.Kind, speed / Mathf.Max(1f, tuning.MaxSpeed), gas) : 0f;
            // With the wheels off the ground there is nothing to hold it back.
            if (driving && !motor.Grounded) wanted = Mathf.Min(1.15f, wanted + gas * 0.4f);
            revs = Mathf.MoveTowards(revs, wanted, Time.deltaTime * (wanted > revs ? 2.2f : 3.5f));
            float lumpy = (Mathf.PerlinNoise(now * 11f, 2.2f) - 0.5f) * Mathf.Lerp(0.14f, 0.04f, revs);
            float uphill = Mathf.Clamp01(velocity.y * 0.25f);
            Ease(engine, driving ? (0.22f + 0.18f * gas + 0.09f * uphill + 0.07f * revs + lumpy * 0.25f) * engineOn : 0f,
                 0.82f + 0.85f * revs + lumpy);
        }

        void Ease(AudioSource source, float volume, float pitch)
        {
            // Wind has its own channel (applied where it is worked out); the rest are effects.
            if (source != air && source != wind && source != howl) volume *= GameSettings.Effects;
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            source.volume = Mathf.Lerp(source.volume, volume, k);
            source.pitch = Mathf.Lerp(source.pitch, pitch, k);
        }
    }
}
