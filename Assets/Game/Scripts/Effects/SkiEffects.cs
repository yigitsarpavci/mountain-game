using UnityEngine;

namespace Mountain
{
    /// <summary>Marks left in the snow (ski tracks and boot prints) and spray from the skis.</summary>
    [DefaultExecutionOrder(50)]     // after the animator has placed the skis
    public class SkiEffects : MonoBehaviour
    {
        public RiderMotor motor;
        public SkiShape skiL, skiR, board;
        public AtvVisual atv, car, snowmobile;
        public Material trackMaterial, sprayMaterial;

        static readonly float[] TwoSkis = { -0.19f, 0.19f }, OneBoard = { 0f };

        SkiTrack trackL, trackR;
        ParticleSystem spray;
        FootprintTrail prints;
        RiderAnimator animator;
        float pending, fan, pivotFrom;
        Vector3 pivotAt, scrapeAt;
        Vector3 lastPosition;
        AudioSource thuds;
        AudioClip thud;
        float thudAt;

        void Start()
        {
            trackL = new SkiTrack("Track L", trackMaterial);
            trackR = new SkiTrack("Track R", trackMaterial);
            spray = ParticleFactory.Create("Snow Spray", transform, sprayMaterial, 1600, 0.8f,
                                           ParticleSystemSimulationSpace.World);
            lastPosition = transform.position;

            prints = new FootprintTrail("Footprints", trackMaterial, autoFlush: false);
            animator = GetComponent<RiderAnimator>();
            animator.FootPlanted += StampFoot;
            motor.Landed += Land;
            motor.BodyHit += Hit;
            thud = MakeThud();
            thuds = gameObject.AddComponent<AudioSource>();
            thuds.playOnAwake = false;
            thuds.spatialBlend = 0f;
        }

        /// <summary>A falling body striking the snow (or a tree): spray, and a dull thud.</summary>
        void Hit(Vector3 point, float speed)
        {
            Puff(point, Mathf.Clamp(speed * 1.2f, 1.5f, 11f), 0.3f);
            if (Time.time - thudAt < 0.11f) return;     // one blow, not one for every joint
            thudAt = Time.time;
            thuds.pitch = Random.Range(0.8f, 1.2f);
            thuds.PlayOneShot(thud, Mathf.Clamp01((speed - 1.8f) / 8f) * 0.8f);
        }

        /// <summary>A soft low knock with a little crunch of snow, made by code.</summary>
        static AudioClip MakeThud()
        {
            const int rate = 22050;
            var data = new float[rate / 4];
            var random = new System.Random(23);
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                low += ((float)random.NextDouble() * 2f - 1f - low) * 0.12f;
                data[i] = Mathf.Sin(t * 2f * Mathf.PI * (85f - 110f * t)) * Mathf.Exp(-t * 24f) * 0.7f
                          + low * Mathf.Exp(-t * 17f) * 0.8f;
                data[i] *= Mathf.Min(1f, i / 60f);      // no click at the start
            }
            var clip = AudioClip.Create("BodyThud", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Coming down leaves a dent and throws up a puff that grows with the impact.</summary>
        void Land(float impact)
        {
            var snow = motor.GroundCollider;
            if (!snow || motor.Carried || motor.Grinding) return;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(transform.position + up, -up, out var hit, 2.5f)) return;

            var forward = motor.visual.forward;
            if (motor.IsSkiing)
            {
                StampShape(skiL.Contact, 1.1f, 5.6f);
                StampShape(skiR.Contact, 1.1f, 5.6f);
            }
            else if (motor.Kind == MoveKind.Snowboard) StampShape(board.Contact, 2.4f, 4.6f);
            else prints.Stamp(hit.point, forward, hit.normal, 2.2f, 1.5f);

            Puff(hit.point, Mathf.Clamp(impact, 1.5f, 12f), 0.5f);
        }

        /// <summary>A burst of snow thrown out around a point.</summary>
        void Puff(Vector3 centre, float strength, float spread)
        {
            int count = Mathf.RoundToInt(6f + strength * 7f);
            for (int i = 0; i < count; i++)
            {
                var out_ = Random.insideUnitCircle * spread;
                var velocity = new Vector3(out_.x * strength * 0.8f, Random.Range(0.3f, 0.25f * strength + 0.8f), out_.y * strength * 0.8f)
                               + motor.Body.linearVelocity * 0.3f;
                spray.Emit(new ParticleSystem.EmitParams
                {
                    position = centre + new Vector3(out_.x, 0.05f, out_.y),
                    velocity = velocity,
                    startSize = Random.Range(0.05f, 0.18f),
                    startLifetime = Random.Range(0.3f, 0.8f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.4f, 0.8f))
                }, 1);
            }
        }

        void StampShape(Vector3 at, float width, float length)
        {
            var up = motor.GroundNormal;
            var along = motor.visual.forward;
            if (SnowSurface.Raycast(at + up, -up, out var hit, 2f))
                prints.Stamp(hit.point, along, hit.normal, width, length);
        }

        /// <summary>
        /// Turning on the spot, or shuffling, presses the skis into new places: each few
        /// degrees leaves their shape, so a fan of marks builds up.
        /// </summary>
        void Pivot()
        {
            if (!motor.IsSliding || !motor.Grounded || motor.Carried || motor.Grinding || motor.Crashed
                || motor.Body.linearVelocity.magnitude > 1.2f)
            {
                pivotFrom = motor.Heading;
                pivotAt = transform.position;
                return;
            }
            bool turned = Mathf.Abs(Mathf.DeltaAngle(pivotFrom, motor.Heading)) > 9f;
            bool shuffled = (transform.position - pivotAt).sqrMagnitude > 0.12f;
            if (!turned && !shuffled) return;
            pivotFrom = motor.Heading;
            pivotAt = transform.position;

            var up = motor.GroundNormal;
            var forward = motor.ForwardOn(up);
            var right = Vector3.Cross(up, forward);
            bool ski = motor.IsSkiing;
            foreach (float side in ski ? TwoSkis : OneBoard)
            {
                var at = transform.position + right * side + forward * (ski ? 0.1f : 0f);
                if (SnowSurface.Raycast(at + up, -up, out var hit, 2f))
                    prints.Stamp(hit.point, forward, hit.normal, ski ? 0.62f : 1.5f, ski ? 5.6f : 4.8f);
            }
            if (turned) Puff(transform.position + forward * (Random.value < 0.5f ? 0.8f : -0.7f), 1.1f, 0.25f);
        }

        /// <summary>A body sliding after a fall scrapes a broad trough and scatters snow.</summary>
        void Scrape()
        {
            if (!motor.Crashed || !motor.Grounded || motor.Body.linearVelocity.magnitude < 1f) return;
            if ((transform.position - scrapeAt).sqrMagnitude < 0.12f) return;
            scrapeAt = transform.position;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(transform.position + up, -up, out var hit, 2f)) return;
            prints.Stamp(hit.point, motor.Body.linearVelocity, hit.normal, Random.Range(3.4f, 5.2f), Random.Range(1.6f, 2.4f));
            Puff(hit.point, Mathf.Min(7f, motor.Body.linearVelocity.magnitude * 0.6f), 0.45f);
        }

        void StampFoot(Transform boot)
        {
            if (IndoorArea.At(boot.position)) return;          // no prints on a carpet
            var snow = motor.GroundCollider;
            if (!snow || !motor.Grounded) return;
            var up = motor.GroundNormal;
            if (SnowSurface.Raycast(boot.position + up, -up, out var hit, 2f))
                prints.Stamp(hit.point, boot.forward, hit.normal);
        }

        void OnDestroy()
        {
            if (animator) animator.FootPlanted -= StampFoot;
            if (motor)
            {
                motor.Landed -= Land;
                motor.BodyHit -= Hit;
            }
            if (thud) Destroy(thud);
            prints?.Destroy();
            trackL?.Destroy();
            trackR?.Destroy();
        }

        void LateUpdate()
        {
            LeaveMarks();
            prints.Flush();     // after the animator's footfalls and landings too
        }

        void LeaveMarks()
        {
            if ((transform.position - lastPosition).sqrMagnitude > 100f)    // respawned
            {
                trackL.Clear();
                trackR.Clear();
                spray.Clear();
                prints.Clear();
            }
            lastPosition = transform.position;
            Pivot();
            Scrape();

            float speed = motor.Body.linearVelocity.magnitude;
            bool onSnow = !motor.Carried || LiftLayout.OnSnowAllTheWay(motor.CarriedBy);
            bool leaving = motor.Kind != MoveKind.Walk && motor.Grounded && onSnow && !motor.Crashed && !motor.Grinding && speed >= 0.4f;
            if (!leaving)
            {
                trackL.Break();
                trackR.Break();
                return;
            }

            float braking = motor.IsSliding ? motor.BrakeAmount : motor.Braking ? 1f : 0f;
            float skid = Mathf.Max(Mathf.InverseLerp(0.6f, 5f, motor.SlipSpeed),
                                   braking * Mathf.InverseLerp(0.5f, 6f, speed));
            if (motor.IsSliding && braking > 0.2f) BrakeFan(speed, braking);
            var up = motor.GroundNormal;
            switch (motor.Kind)
            {
                case MoveKind.Ski:
                    trackL.Add(skiL.Contact, up, Mathf.Lerp(0.045f, 0.2f, skid));
                    trackR.Add(skiR.Contact, up, Mathf.Lerp(0.045f, 0.2f, skid));
                    Spray(speed, skid, skiL.Tail, skiL.Contact, skiR.Tail, skiR.Contact);
                    break;
                case MoveKind.Snowboard:        // one board, one line
                    trackL.Add(board.Contact, up, Mathf.Lerp(0.07f, 0.36f, skid));
                    trackR.Break();
                    Spray(speed, skid, board.Tail, board.Contact, board.Tail, board.Contact);
                    break;
                case MoveKind.Sled:             // two thin runners
                    var side_ = Vector3.Cross(up, motor.visual.forward) * 0.26f;
                    trackL.Add(OnSnow(transform.position - side_), up, 0.035f);
                    trackR.Add(OnSnow(transform.position + side_), up, 0.035f);
                    Spray(speed, skid, transform.position - side_, transform.position, transform.position + side_, transform.position);
                    break;
                case MoveKind.Horse:            // hoof prints
                    trackL.Break();
                    trackR.Break();
                    Hooves(speed);
                    break;
                default:                        // two fat tyre tracks
                    var wheels = motor.Kind == MoveKind.Car ? car : motor.Kind == MoveKind.Snowmobile ? snowmobile : atv;
                    Vector3 left = OnSnow(wheels.RearContactLeft), right = OnSnow(wheels.RearContactRight);
                    bool sledding = motor.Kind == MoveKind.Snowmobile;     // one broad belt: two strips side by side
                    float tyre = sledding ? 0.16f : motor.Kind == MoveKind.Car ? 0.17f : 0.13f;
                    if (sledding) skid = Mathf.Max(skid, Mathf.InverseLerp(2f, 14f, speed) * 0.7f);
                    trackL.Add(left, up, tyre);
                    trackR.Add(right, up, tyre);
                    Spray(speed, Mathf.Max(skid, 0.2f), left, left, right, right);
                    break;
            }
        }

        /// <summary>The curtain of snow a hockey stop shoves ahead of the edges.</summary>
        void BrakeFan(float speed, float amount)
        {
            float strength = amount * SkiPhysics.HockeyShare(speed) * Mathf.InverseLerp(3f, 16f, speed);
            fan += strength * 620f * Time.deltaTime;
            var travel = Vector3.ProjectOnPlane(motor.Body.linearVelocity, motor.GroundNormal).normalized;
            var across = Vector3.Cross(motor.GroundNormal, travel);
            var ski = motor.IsSkiing ? skiL : board;
            var other = motor.IsSkiing ? skiR : board;
            for (; fan >= 1f; fan -= 1f)
            {
                var shape = Random.value < 0.5f ? ski : other;
                var from = shape.Contact + across * Random.Range(-0.7f, 0.7f) + travel * Random.Range(0.05f, 0.35f);
                spray.Emit(new ParticleSystem.EmitParams
                {
                    position = from,
                    velocity = travel * (speed * Random.Range(0.75f, 1.2f)) + across * Random.Range(-2.2f, 2.2f)
                               + motor.GroundNormal * Random.Range(0.8f, 4.2f),
                    startSize = Random.Range(0.035f, 0.15f),
                    startLifetime = Random.Range(0.25f, 0.65f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.28f, 0.7f))
                }, 1);
            }
        }

        float hoofDistance;

        void Hooves(float speed)
        {
            hoofDistance += speed * Time.deltaTime;
            if (hoofDistance < 0.55f) return;
            hoofDistance = 0f;
            var up = motor.GroundNormal;
            var forward = motor.visual.forward;
            var side = Vector3.Cross(up, forward) * (Random.value < 0.5f ? -0.2f : 0.2f);
            var at = transform.position + side + forward * Random.Range(-0.7f, 0.7f);
            if (!SnowSurface.Raycast(at + up, -up, out var hit, 2f)) return;
            prints.Stamp(hit.point, forward, hit.normal, 1.05f, 0.55f);
            if (speed > 4f) Puff(hit.point, 1.6f, 0.15f);
        }

        Vector3 OnSnow(Vector3 point)
        {
            var up = motor.GroundNormal;
            return SnowSurface.Raycast(point + up, -up, out var hit, 3f) ? hit.point : point;
        }

        void Spray(float speed, float skid, Vector3 tailA, Vector3 midA, Vector3 tailB, Vector3 midB)
        {
            float lean = motor.IsSliding
                ? SkiPhysics.LeanAngle(speed, motor.YawRate, motor.ActiveSettings.maxLean) : 0f;
            float carve = Mathf.Abs(lean) / motor.ActiveSettings.maxLean;
            float powder = MountainShape.Powder(transform.position.x, transform.position.z);
            float strength = Mathf.InverseLerp(3f, 22f, speed) * (0.12f + carve * 1.1f + skid * 2f + powder * 1.4f);

            pending += strength * 170f * Time.deltaTime;
            // Snow is thrown toward the outside of the turn.
            var outward = motor.visual.right * -Mathf.Sign(lean);

            for (; pending >= 1f; pending -= 1f)
            {
                bool first = Random.value < 0.5f;
                var velocity = motor.Body.linearVelocity * Random.Range(0.35f, 0.65f)
                               + motor.GroundNormal * Random.Range(0.6f, 1.6f + 2.4f * (carve + skid) + 1.8f * powder)
                               + outward * (Random.Range(0.5f, 4f) * (carve + powder * 0.4f))
                               + Random.insideUnitSphere * (1.1f + 0.7f * powder);
                var particle = new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(first ? tailA : tailB, first ? midA : midB, Random.value * 0.6f),
                    velocity = velocity,
                    startSize = Random.Range(0.06f, 0.16f + 0.22f * skid + 0.24f * powder),
                    startLifetime = Random.Range(0.3f, 0.75f + 0.35f * powder),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.5f, 0.95f))
                };
                spray.Emit(particle, 1);
            }
        }
    }
}
