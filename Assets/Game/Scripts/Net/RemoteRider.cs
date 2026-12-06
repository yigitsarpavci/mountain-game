using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Another player drawn here: a figure with every mount, glided toward where they were last
    /// heard of (and on along their velocity), posed as they are, with their name floating above.
    /// </summary>
    public class RemoteRider
    {
        public readonly ulong Id;
        public float HeardAt { get; private set; }

        RiderState last;
        bool known, fallShown, worn;
        float age;
        Puppet puppet;
        NameTag tag;
        Transform holder, craft, mainRotor, tailRotor;
        Collider ground;
        FallFrame fall;
        float rotor;
        RemoteSounds sounds;
        Voice3D rotorNoise;
        readonly AtvVisual[] wheeled = new AtvVisual[3];
        HorseVisual horse;
        WingVisual wing;
        WingsuitVisual suit;
        byte outfit, palette, skis, board;

        public RemoteRider(ulong id) { Id = id; }

        /// <summary>Their figure here, if drawn (for tests).</summary>
        public Puppet Figure => holder && holder.gameObject.activeSelf ? puppet : null;
        public Transform Craft => craft && craft.gameObject.activeInHierarchy ? craft : null;
        public RiderState Last => last;

        string lastMap;

        public void Take(in RiderState state)
        {
            if (lastMap == null || last.Map != state.Map) lastMap = state.Map.ToString();
            last = state;
            age = 0f;
            HeardAt = Time.unscaledTime;
            known = true;
        }

        public void Tick(float dt, string map)
        {
            if (!known) return;
            age += dt;
            bool here = lastMap == map;
            if (!here) { if (holder) holder.gameObject.SetActive(false); return; }
            if (!holder && !Build()) return;
            if (!holder.gameObject.activeSelf) { holder.gameObject.SetActive(true); puppet.Snap(); worn = false; }

            if (!worn || outfit != last.Outfit || palette != last.Palette || skis != last.SkiDesign || board != last.BoardDesign)
            {
                worn = true;
                outfit = last.Outfit;
                palette = last.Palette;
                skis = last.SkiDesign;
                board = last.BoardDesign;
                puppet.look.Mirror(outfit, palette, skis, board);
            }

            // Glide on at their velocity and ease out what is left of the error, so a fast skier
            // is not drawn trailing behind where they are.
            var target = last.Position + last.Velocity * Mathf.Min(age, 0.25f);
            var t = puppet.transform;
            bool jumped = (t.position - target).sqrMagnitude > 36f;
            float k = jumped ? 1f : 1f - Mathf.Exp(-12f * dt);
            var guess = jumped || age > 0.25f ? t.position : t.position + last.Velocity * dt;
            t.SetPositionAndRotation(Vector3.Lerp(guess, target, k), Quaternion.Slerp(t.rotation, last.Rotation, jumped ? 1f : 1f - Mathf.Exp(-14f * dt)));
            if (jumped) puppet.Snap();

            var animator = puppet.animator;
            animator.ShowMount(last.Kind);
            sounds ??= new RemoteSounds(puppet.transform, horse);
            sounds.Tick(last);
            puppet.Hold(last.Carry, last.CarryOnBack, last.Prop);
            Feed(t);

            if (last.Crashed)
            {
                EaseFall(jumped || !fallShown ? 1f : 1f - Mathf.Exp(-18f * dt));
                fallShown = true;
                animator.StrikeFallen(last.Kind, fall);
            }
            else
            {
                if (fallShown) { fallShown = false; animator.StandUp(); puppet.Snap(); }
                var body = animator.body;
                body.localPosition = Vector3.Lerp(body.localPosition, last.BodyAt, k);
                body.localRotation = Quaternion.Slerp(body.localRotation, last.BodyTurn, jumped ? 1f : 1f - Mathf.Exp(-18f * dt));
                puppet.Pose(last.Pose, last.Kind, dt, 14f, Snow(t.position));
            }

            Helicopter(dt);

            var head = last.Crashed ? fall.World.Head : t.position + Vector3.up * 1.7f;
            tag.At = head + Vector3.up * (last.WingOpen ? 6.5f : 0.35f);
        }

        /// <summary>Tells the horse, vehicle wheels and wing how their rider is moving.</summary>
        void Feed(Transform t)
        {
            var feed = new RideFeed
            {
                Position = t.position, Velocity = last.Velocity, Forward = t.forward, Grounded = last.Grounded,
                Crashed = last.Crashed, WingOpen = last.WingOpen, Throttle = last.Throttle, Edge = last.Edge,
                YawRate = last.YawRate, Heading = last.Heading, FlightBank = last.FlightBank, FlightPitch = last.FlightPitch
            };
            foreach (var vehicle in wheeled) if (vehicle) vehicle.feed = feed;
            if (horse) horse.feed = feed;
            if (wing) wing.feed = feed;
            if (suit) suit.remoteOpen = last.Wingsuit && !last.Grounded;
        }

        void EaseFall(float k)
        {
            if (k >= 1f) fall.World = last.Fall.World;
            else
            {
                var a = fall.World;
                var b = last.Fall.World;
                Vector3 L(Vector3 x, Vector3 y) => Vector3.Lerp(x, y, k);
                b.Hip = L(a.Hip, b.Hip); b.Chest = L(a.Chest, b.Chest); b.Head = L(a.Head, b.Head);
                b.HipL = L(a.HipL, b.HipL); b.HipR = L(a.HipR, b.HipR); b.KneeL = L(a.KneeL, b.KneeL); b.KneeR = L(a.KneeR, b.KneeR);
                b.FootL = L(a.FootL, b.FootL); b.FootR = L(a.FootR, b.FootR);
                b.ShoulderL = L(a.ShoulderL, b.ShoulderL); b.ShoulderR = L(a.ShoulderR, b.ShoulderR);
                b.ElbowL = L(a.ElbowL, b.ElbowL); b.ElbowR = L(a.ElbowR, b.ElbowR); b.HandL = L(a.HandL, b.HandL); b.HandR = L(a.HandR, b.HandR);
                b.PoleTipL = L(a.PoleTipL, b.PoleTipL); b.PoleTipR = L(a.PoleTipR, b.PoleTipR);
                b.PelvisFacing = Quaternion.Slerp(a.PelvisFacing, b.PelvisFacing, k);
                b.ChestFacing = Quaternion.Slerp(a.ChestFacing, b.ChestFacing, k);
                fall.World = b;
            }
            fall.Present = last.Fall.Present;
            for (int i = 0; i < RiderFall.GearCount; i++)
            {
                fall.At[i] = Vector3.Lerp(fall.At[i], last.Fall.At[i], k);
                fall.Turn[i] = k >= 1f ? last.Fall.Turn[i] : Quaternion.Slerp(fall.Turn[i], last.Fall.Turn[i], k);
            }
        }

        /// <summary>The snow, floor or deck under them, so their skis and boots lie on it.</summary>
        Collider Snow(Vector3 at)
        {
            if (!last.Grounded || last.Carried) return null;
            return Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore) ? hit.collider : null;
        }

        /// <summary>Their helicopter: a copy of the one on the pad, flown where theirs is.</summary>
        void Helicopter(float dt)
        {
            if (!last.Heli) { if (craft) craft.gameObject.SetActive(false); return; }
            if (!craft)
            {
                var heli = HeliSki.Current;
                if (!heli || !heli.craft) return;
                var copy = Object.Instantiate(heli.craft.gameObject, holder);
                copy.name = "Their Helicopter";
                foreach (var part in copy.GetComponentsInChildren<Collider>(true)) Object.Destroy(part);
                // My helicopter's sounds come along in the copy, each on a part of its own: theirs gets its own.
                foreach (var part in copy.GetComponentsInChildren<AudioSource>(true))
                    if (part && part.gameObject != copy) Object.Destroy(part.gameObject);
                foreach (var part in copy.GetComponentsInChildren<Light>(true)) part.enabled = false;
                craft = copy.transform;
                rotorNoise = Voice3D.Make("Their Rotor", craft, new Vector3(0f, 2f, 0f), SoundBank.Get("rotor"), 110f, true, true);
                mainRotor = Same(heli.mainRotor, heli.craft, craft);
                tailRotor = Same(heli.tailRotor, heli.craft, craft);
                craft.SetPositionAndRotation(last.HeliAt, last.HeliTurn);
            }
            // In the same cabin as me (flying together): one helicopter is enough.
            var mine = HeliSki.Current;
            bool shared = mine && mine.craft && (mine.craft.position - last.HeliAt).sqrMagnitude < 36f;
            craft.gameObject.SetActive(!shared);
            float k = (craft.position - last.HeliAt).sqrMagnitude > 100f ? 1f : 1f - Mathf.Exp(-12f * dt);
            var guess = craft.position + last.Velocity * (k < 1f ? dt : 0f);
            craft.SetPositionAndRotation(Vector3.Lerp(guess, last.HeliAt + last.Velocity * Mathf.Min(age, 0.25f), k),
                                         Quaternion.Slerp(craft.rotation, last.HeliTurn, k));
            rotor = Mathf.Repeat(rotor + dt * 2100f * last.HeliPower * last.HeliPower, 360f);
            rotorNoise.level = 0.3f + 0.6f * last.HeliPower;
            rotorNoise.Pitch = 0.5f + 0.5f * last.HeliPower;
            if (mainRotor) mainRotor.localRotation = Quaternion.Euler(0f, rotor, 0f);
            if (tailRotor) tailRotor.localRotation = Quaternion.Euler(rotor * 1.9f, 0f, 0f);
        }

        /// <summary>The part of a copy that answers to a part of the original.</summary>
        static Transform Same(Transform part, Transform original, Transform copy)
        {
            if (!part) return null;
            var path = part.name;
            for (var up = part.parent; up && up != original; up = up.parent) path = up.name + "/" + path;
            return copy.Find(path);
        }

        bool Build()
        {
            var figures = Object.FindAnyObjectByType<OnlineFigures>();
            if (!figures || !figures.template) return false;
            holder = new GameObject($"Player {Id}").transform;
            puppet = Object.Instantiate(figures.template, holder);
            puppet.name = "Figure";
            var animator = puppet.animator;
            animator.puppetCarryDecided = true;
            puppet.look.enabled = false;
            puppet.transform.SetPositionAndRotation(last.Position, last.Rotation);
            puppet.gameObject.SetActive(true);
            puppet.Snap();
            wheeled[0] = animator.atv ? animator.atv.GetComponent<AtvVisual>() : null;
            wheeled[1] = animator.car ? animator.car.GetComponent<AtvVisual>() : null;
            wheeled[2] = animator.snowmobile ? animator.snowmobile.GetComponent<AtvVisual>() : null;
            horse = animator.horse ? animator.horse.GetComponent<HorseVisual>() : null;
            wing = puppet.GetComponent<WingVisual>();
            suit = puppet.GetComponent<WingsuitVisual>();
            fall = FallFrame.Empty();
            fallShown = worn = false;
            craft = null;
            // The scene that held them is gone: their sounds went with it.
            sounds = null;
            rotorNoise = null;
            mainRotor = tailRotor = null;

            tag = holder.gameObject.AddComponent<NameTag>();
            tag.Player = Id;
            return true;
        }

        public string Describe() => !known ? "nothing yet"
            : $"map={last.Map} at {last.Position:F1} {last.Kind} drawn={(Figure ? Figure.transform.position.ToString("F1") : "no")}"
              + (Figure ? $" clothes={Figure.look.Current}/{Figure.look.Palette} skis={Figure.look.SkiDesign} board={Figure.look.BoardDesign}" : "");

        public void Destroy()
        {
            if (holder) Object.Destroy(holder.gameObject);
        }
    }
}
