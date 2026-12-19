using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Another person built like the player and posed anew every frame, so they move as
    /// smoothly as you do. Whoever drives it says what it should be doing; the puppet eases
    /// from one pose into the next.
    /// </summary>
    public class Puppet : MonoBehaviour
    {
        public RiderAnimator animator;
        public RiderLook look;

        PoseInput pose;
        bool posed;

        Renderer[] casters;         // the parts that cast shadows when any do
        bool shadows = true;

        /// <summary>Lets the figure's shadow be left out when it is too far off to be seen.</summary>
        public void SetShadows(bool on)
        {
            if (on == shadows) return;
            shadows = on;
            if (casters == null)
            {
                var found = new System.Collections.Generic.List<Renderer>();
                foreach (var drawn in GetComponentsInChildren<Renderer>(true))
                    if (drawn.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) found.Add(drawn);
                casters = found.ToArray();
            }
            foreach (var drawn in casters)
                if (drawn) drawn.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        Renderer[] fine;            // buckles, eyes and the like: too small to make out from a way off
        bool fineShown = true;
        const float FineSize = 0.24f;           // m, across the part's box

        static bool IsFine(Renderer drawn)
        {
            var mesh = drawn is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                     : drawn.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            return mesh && Vector3.Scale(mesh.bounds.size, drawn.transform.lossyScale).magnitude < FineSize;
        }

        void FindFine()
        {
            if (fine != null) return;
            var found = new System.Collections.Generic.List<Renderer>();
            foreach (var drawn in GetComponentsInChildren<Renderer>(true))
                if (IsFine(drawn))
                {
                    drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;      // no shadow worth the draw
                    found.Add(drawn);
                }
            fine = found.ToArray();
        }

        /// <summary>Draws the small parts only while the figure is near enough for them to show.</summary>
        public void SetFine(bool on)
        {
            if (on == fineShown) return;
            fineShown = on;
            FindFine();
            foreach (var drawn in fine)
                if (drawn) drawn.forceRenderingOff = !on;
        }

        /// <summary>What the figure looks like it is doing right now (after easing).</summary>
        public PoseInput Current => pose;

        /// <summary>A copy of the template figure, dressed.</summary>
        public static Puppet Make(Puppet template, Transform parent, int figure, Material jacket, Material pants, Material accent)
        {
            var copy = Instantiate(template, parent);
            copy.name = "Puppet";
            copy.gameObject.SetActive(true);
            copy.Dress(figure, jacket, pants, accent);
            copy.FindFine();
            return copy;
        }

        public void Dress(int figure, Material jacket, Material pants, Material accent, bool pack = false)
        {
            if (Application.isPlaying && look)
            {
                int seed = figure * 31 + (jacket ? jacket.name.GetHashCode() : 0);
                var style = RiderStyle.ForNpc(seed);
                style.Backpack |= pack;
                look.DressPuppet(figure, jacket, pants, accent, style);
                casters = null;
                fine = null;
                return;
            }
            var outfit = look.outfits[((figure % look.outfits.Length) + look.outfits.Length) % look.outfits.Length];
            var j = jacket ? jacket : outfit.jacket;
            var p = pants ? pants : outfit.pants;
            var a = accent ? accent : outfit.accent;
            if (look.torso) look.torso.profile = outfit.torso;
            if (look.pelvis) look.pelvis.localScale = outfit.pelvisScale;
            foreach (var o in look.outfits)
            {
                if (o.hair) o.hair.SetActive(o == outfit);
                if (o.skin)
                {
                    var skinRoot = o.skin.GetComponentInParent<SkinBody>(true);
                    if (skinRoot) skinRoot.gameObject.SetActive(o == outfit);
                }
            }
            if (outfit.skin)
            {
                var worn = outfit.skin.sharedMaterials;
                if (worn.Length >= 4 && (worn[1] != j || worn[2] != p || worn[3] != a))
                {
                    worn[1] = j;
                    worn[2] = p;
                    worn[3] = a;
                    outfit.skin.sharedMaterials = worn;
                }
            }
            foreach (var part in look.jacketParts) part.sharedMaterial = j;
            foreach (var part in look.pantsParts) part.sharedMaterial = p;
            foreach (var part in look.accentParts) part.sharedMaterial = a;
        }

        /// <summary>Gear held or worn on the back while on foot, and whatever is in the right hand.</summary>
        /// <summary>Where the held thing stands while the hand is not on it (a cup on a table), or none.</summary>
        public void RestProp(Vector3? at) => animator.puppetPropRest = at;

        public void Hold(MoveKind carry, bool onBack, Emote prop)
        {
            animator.puppetCarry = carry;
            animator.puppetCarryOnBack = onBack;
            animator.puppetProp = prop;
        }

        /// <summary>Eases every amount toward the wanted pose; rate is how quickly (per second).</summary>
        public static PoseInput Ease(PoseInput from, in PoseInput to, float rate, float dt)
        {
            float k = 1f - Mathf.Exp(-rate * dt);
            float F(float a, float b) => Mathf.Lerp(a, b, k);
            var p = to;                         // switches and phases are taken as they are
            p.Walk = F(from.Walk, to.Walk); p.Tuck = F(from.Tuck, to.Tuck); p.Brake = F(from.Brake, to.Brake);
            p.Push = F(from.Push, to.Push); p.Air = F(from.Air, to.Air); p.Edge = F(from.Edge, to.Edge);
            p.Lean = F(from.Lean, to.Lean); p.CarveL = F(from.CarveL, to.CarveL); p.CarveR = F(from.CarveR, to.CarveR);
            p.Run = F(from.Run, to.Run);
            p.Hold = F(from.Hold, to.Hold); p.Sip = F(from.Sip, to.Sip); p.HandCarry = F(from.HandCarry, to.HandCarry);
            p.Herringbone = F(from.Herringbone, to.Herringbone);
            p.SideStep = F(from.SideStep, to.SideStep); p.Poleless = F(from.Poleless, to.Poleless);
            p.Turn = F(from.Turn, to.Turn); p.Speed = F(from.Speed, to.Speed); p.Still = F(from.Still, to.Still);
            p.Switch = F(from.Switch, to.Switch); p.Drag = F(from.Drag, to.Drag);
            p.Uphill = F(from.Uphill, to.Uphill); p.Hill = F(from.Hill, to.Hill);
            p.Rope = F(from.Rope, to.Rope); p.Compress = F(from.Compress, to.Compress);
            p.Spin = F(from.Spin, to.Spin); p.Flip = F(from.Flip, to.Flip);
            p.Windmill = F(from.Windmill, to.Windmill); p.Land = F(from.Land, to.Land);
            p.Sit = F(from.Sit, to.Sit); p.Bar = F(from.Bar, to.Bar); p.Climb = F(from.Climb, to.Climb);
            p.Wing = F(from.Wing, to.Wing); p.Grab = F(from.Grab, to.Grab);
            // Taken as they were, these snapped a figure straight into a hockey stop, across a
            // rail, into the wingsuit or onto the speed bar, and its stance on a steep pitch.
            p.BrakeTurn = F(from.BrakeTurn, to.BrakeTurn); p.RailAcross = F(from.RailAcross, to.RailAcross);
            p.Fly = F(from.Fly, to.Fly); p.SpeedBar = F(from.SpeedBar, to.SpeedBar);
            p.Pitch = F(from.Pitch, to.Pitch);
            p.Look = F(from.Look, to.Look);
            p.Act = F(from.Act, to.Act);
            if (to.Gesture == Gesture.None) p.Gesture = from.Gesture;      // lowering the arms again
            p.Lag = Vector3.Lerp(from.Lag, to.Lag, k);
            p.HandLag = Vector3.Lerp(from.HandLag, to.HandLag, k);
            if (from.Grip.sqrMagnitude > 1e-6f && to.Grip.sqrMagnitude > 1e-6f)
                p.Grip = Vector3.Lerp(from.Grip, to.Grip, k);
            return p;
        }

        float breath = -1f, idle = -1f, breathing = 1f, fidgety = 1f;
        BodyDynamics dynamics;
        Vector3 lastPos;
        float lastYaw;
        bool hasLast;

        public void Pose(in PoseInput wanted, MoveKind kind, float dt, float rate = 9f, Collider snow = null)
        {
            var next = wanted;
            if (breath < 0f)
            {
                // Not all in step, nor at the same pace: some are calm and some are restless.
                breath = Random.value * Mathf.PI * 2f;
                idle = Random.value * RiderPoser.IdleWrap;
                breathing = Random.Range(0.8f, 1.2f);
                fidgety = Random.Range(0.7f, 1.35f);
            }
            breath = Mathf.Repeat(breath + dt * 1.7f * breathing, Mathf.PI * 2f);
            idle = Mathf.Repeat(idle + dt * fidgety, RiderPoser.IdleWrap);
            if (dt > 1e-4f)
            {
                var pos = transform.position;
                float yaw = transform.eulerAngles.y;
                var vel = hasLast && posed ? (pos - lastPos) / dt : Vector3.zero;
                float yawRate = hasLast && posed ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0f;
                // The first frame only notes where it is: no speed is known yet, and taking it
                // for standing still would feel like a great shove a frame later.
                if (hasLast && posed) dynamics.Step(vel, transform.rotation, dt, kind == MoveKind.Walk ? 1f : 0f);
                lastPos = pos; lastYaw = yaw; hasLast = true;
                next.Lag = dynamics.Lag;
                next.HandLag = dynamics.HandLag;
                if (Mathf.Approximately(next.Turn, 0f)) next.Turn = Mathf.Clamp(yawRate / 95f, -1f, 1f);
                if (kind == MoveKind.Ski && !wanted.Board && wanted.Air < 0.5f) next.Hill = transform.InverseTransformDirection(Vector3.up).x;
                if (Mathf.Approximately(next.Speed, 0f) && (kind == MoveKind.Ski || kind == MoveKind.Snowboard))
                    next.Speed = Mathf.InverseLerp(2f, 22f, vel.magnitude);
                if (Mathf.Approximately(next.Still, 0f) && kind == MoveKind.Walk && next.Walk < 0.05f && next.Sit < 0.05f)
                    next.Still = 1f;
            }
            pose = posed ? Ease(pose, next, rate, dt) : next;
            posed = true;
            pose.Breath = 0.0001f + breath;
            pose.Idle = idle;
            animator.Strike(pose, kind, snow);
        }

        /// <summary>
        /// Advances a walk cycle by the ground covered, so the feet do not skate. The cycle is
        /// as long as the stride the pose draws for that walk (a fixed rate made a planted
        /// foot slide along at half the ground's speed).
        /// </summary>
        public static float Stride(float phase, float metres, float walk = 0.85f, float run = 0f) =>
            Mathf.Repeat(phase + metres * (Mathf.PI * 2f / RiderPoser.WalkCycleDistance(walk, run)), Mathf.PI * 2f);

        /// <summary>Next time it is shown it starts straight in the new pose.</summary>
        public void Snap() { posed = false; hasLast = false; dynamics = default; }
    }
}
