using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// One player's state as sent to the others: everything needed to draw their figure the way
    /// their own game draws it, whatever they are doing (skiing, riding, flying, falling, sitting).
    /// </summary>
    public struct RiderState
    {
        public const int MaxBytes = 1100;
        /// <summary>
        /// The layout of a state on the wire. Raised whenever Write and Read change, so a game
        /// of another build ignores the packets instead of misreading them.
        /// </summary>
        public const byte Format = 3;

        /// <summary>When it was sent, on the sender's own clock (unscaled seconds): orders and spaces the states.</summary>
        public float SentAt;
        public FixedString64Bytes Map;
        public Vector3 Position, Velocity;
        public Quaternion Rotation;
        public MoveKind Kind;
        public bool Crashed, Carried;
        public PoseInput Pose;

        public Vector3 BodyAt;              // the body inside the figure: flips, hanging from the wing
        public Quaternion BodyTurn;
        public bool Grounded, WingOpen, CarryOnBack, Wingsuit;
        public MoveKind Carry;              // skis or board in the hand or on the back (Walk: none)
        public Emote Prop;
        public byte Outfit, Palette, SkiDesign, BoardDesign;
        public float Throttle, Edge, YawRate, Heading, FlightBank, FlightPitch;
        public FallFrame Fall;              // only while crashed
        public bool Heli;                   // aboard their helicopter
        public Vector3 HeliAt;
        public Quaternion HeliTurn;
        public float HeliPower;
        public int HeliSeed;                // which way the flight goes, so a friend can take the same
        public byte HeliStage;              // 0 parked/none, 1 boarding, 2 spooling, 3 out, 4 disembark
        public sbyte HeliSeat;              // -1 left, 0 middle, 1 right
        public float HeliProgress;          // distance travelled along path while flying out
        public double HeliDepart;           // shared server time of liftoff (0 when offline)

        public static RiderState From(RiderMotor rider, string map)
        {
            var drawn = rider.visual ? rider.visual : rider.transform;
            var animator = rider.GetComponent<RiderAnimator>();
            var look = rider.GetComponent<RiderLook>();
            bool still = Time.timeScale <= 0f;      // paused: do not have others guess us onward
            bool aside = rider.Kind != MoveKind.Walk || rider.Carrying == CarryStyle.Hidden || rider.Crashed || (rider.Seated && !rider.HoldingForLift)
                         || IndoorArea.At(rider.transform.position);
            var s = new RiderState
            {
                SentAt = Time.unscaledTime,
                Map = map,
                Position = drawn.position,
                Rotation = drawn.rotation,
                Velocity = !still && rider.Body ? rider.Body.linearVelocity : Vector3.zero,
                Kind = rider.Kind,
                Crashed = rider.Crashed,
                Carried = rider.Carried,
                Pose = animator ? animator.CurrentInput : default,
                BodyAt = animator && animator.body ? animator.body.localPosition : Vector3.zero,
                BodyTurn = animator && animator.body ? animator.body.localRotation : Quaternion.identity,
                Grounded = rider.Grounded,
                WingOpen = rider.WingOpen,
                Wingsuit = rider.Wingsuit,
                CarryOnBack = rider.CarryOnBack && !rider.HoldingForLift,
                Carry = aside ? MoveKind.Walk : rider.StoredGear,
                Prop = rider.Emote,
                Outfit = look ? (byte)look.Current : (byte)0,
                Palette = look ? (byte)look.Palette : (byte)0,
                SkiDesign = look ? (byte)look.SkiDesign : (byte)0, BoardDesign = look ? (byte)look.BoardDesign : (byte)0,
                Throttle = rider.Throttle, Edge = rider.Edge, YawRate = still ? 0f : rider.YawRate, Heading = rider.Heading,
                FlightBank = rider.FlightBank, FlightPitch = rider.FlightPitch
            };
            if (s.Crashed)
            {
                s.Fall = FallFrame.Empty();
                s.Crashed = animator && animator.TryFallFrame(ref s.Fall);
            }
            var heli = HeliSki.Current;
            if (heli && heli.Flying && rider.Carried && heli.craft)
            {
                s.Heli = true;
                s.HeliAt = heli.craft.position;
                s.HeliTurn = heli.craft.rotation;
                s.HeliPower = heli.RotorPower;
                s.HeliSeed = heli.Seed;
                s.HeliStage = heli.Stage;
                s.HeliSeat = heli.SeatSide;
                s.HeliProgress = heli.Travelled;
                s.HeliDepart = heli.DepartAt;
            }
            return s;
        }

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(Format);
            w.WriteValueSafe(SentAt);
            w.WriteValueSafe(Map);
            w.WriteValueSafe(Position);
            w.WriteValueSafe(Rotation);
            w.WriteValueSafe(Velocity);
            w.WriteValueSafe((byte)Kind);
            var p = Pose;
            int flags = (Crashed ? 1 : 0) | (Carried ? 2 : 0) | (p.Skiing ? 4 : 0) | (p.Board ? 8 : 0) | (p.Atv ? 16 : 0)
                        | (p.Chair ? 32 : 0) | (p.Sledging ? 64 : 0) | (p.Mounted ? 128 : 0) | (p.Platter ? 256 : 0) | (p.Eating ? 512 : 0)
                        | (Grounded ? 1024 : 0) | (WingOpen ? 2048 : 0) | (CarryOnBack ? 4096 : 0) | (Heli ? 8192 : 0) | (Wingsuit ? 16384 : 0);
            w.WriteValueSafe(flags);
            PoseWire.Floats(p, writeBuffer);
            foreach (float f in writeBuffer) w.WriteValueSafe(f);
            w.WriteValueSafe(p.Grip);
            // How the moment throws the body about, and what the arms are doing in passing.
            w.WriteValueSafe(p.Lag);
            w.WriteValueSafe(p.HandLag);
            w.WriteValueSafe((byte)p.Gesture);

            w.WriteValueSafe(BodyAt);
            w.WriteValueSafe(BodyTurn);
            w.WriteValueSafe((byte)Carry);
            w.WriteValueSafe((byte)Prop);
            w.WriteValueSafe(Outfit);
            w.WriteValueSafe(Palette);
            w.WriteValueSafe(SkiDesign);
            w.WriteValueSafe(BoardDesign);
            w.WriteValueSafe(Throttle); w.WriteValueSafe(Edge); w.WriteValueSafe(YawRate);
            w.WriteValueSafe(Heading); w.WriteValueSafe(FlightBank); w.WriteValueSafe(FlightPitch);
            if (Crashed) WriteFall(w, Fall);
            if (Heli)
            {
                w.WriteValueSafe(HeliAt); w.WriteValueSafe(HeliTurn); w.WriteValueSafe(HeliPower); w.WriteValueSafe(HeliSeed);
                w.WriteValueSafe(HeliStage); w.WriteValueSafe(HeliSeat); w.WriteValueSafe(HeliProgress); w.WriteValueSafe(HeliDepart);
            }
        }

        /// <summary>Reads a state; throws if it was written by a build with another layout (see TryRead).</summary>
        public static RiderState Read(FastBufferReader r)
        {
            if (!TryRead(r, out var s)) throw new System.InvalidOperationException("Rider state of another format");
            return s;
        }

        /// <summary>Reads a state, or returns false (having read only its first byte) if it is of another layout.</summary>
        public static bool TryRead(FastBufferReader r, out RiderState s)
        {
            s = new RiderState();
            if (!r.TryBeginRead(1)) return false;
            r.ReadValueSafe(out byte format);
            if (format != Format) return false;
            r.ReadValueSafe(out s.SentAt);
            r.ReadValueSafe(out s.Map);
            r.ReadValueSafe(out s.Position);
            r.ReadValueSafe(out s.Rotation);
            r.ReadValueSafe(out s.Velocity);
            r.ReadValueSafe(out byte kind);
            s.Kind = (MoveKind)kind;
            r.ReadValueSafe(out int flags);
            s.Crashed = (flags & 1) != 0;
            s.Carried = (flags & 2) != 0;
            s.Grounded = (flags & 1024) != 0;
            s.WingOpen = (flags & 2048) != 0;
            s.CarryOnBack = (flags & 4096) != 0;
            s.Heli = (flags & 8192) != 0;
            s.Wingsuit = (flags & 16384) != 0;
            var p = new PoseInput
            {
                Skiing = (flags & 4) != 0, Board = (flags & 8) != 0, Atv = (flags & 16) != 0, Chair = (flags & 32) != 0,
                Sledging = (flags & 64) != 0, Mounted = (flags & 128) != 0, Platter = (flags & 256) != 0, Eating = (flags & 512) != 0
            };
            var values = readBuffer;
            for (int i = 0; i < values.Length; i++) r.ReadValueSafe(out values[i]);
            PoseWire.SetFloats(ref p, values);
            r.ReadValueSafe(out p.Grip);
            r.ReadValueSafe(out p.Lag);
            r.ReadValueSafe(out p.HandLag);
            r.ReadValueSafe(out byte gesture);
            p.Gesture = (Gesture)gesture;
            s.Pose = p;

            r.ReadValueSafe(out s.BodyAt);
            r.ReadValueSafe(out s.BodyTurn);
            r.ReadValueSafe(out byte carry);
            r.ReadValueSafe(out byte prop);
            s.Carry = (MoveKind)carry;
            s.Prop = (Emote)prop;
            r.ReadValueSafe(out s.Outfit);
            r.ReadValueSafe(out s.Palette);
            r.ReadValueSafe(out s.SkiDesign);
            r.ReadValueSafe(out s.BoardDesign);
            r.ReadValueSafe(out s.Throttle); r.ReadValueSafe(out s.Edge); r.ReadValueSafe(out s.YawRate);
            r.ReadValueSafe(out s.Heading); r.ReadValueSafe(out s.FlightBank); r.ReadValueSafe(out s.FlightPitch);
            if (s.Crashed) s.Fall = ReadFall(r);
            if (s.Heli)
            {
                r.ReadValueSafe(out s.HeliAt); r.ReadValueSafe(out s.HeliTurn); r.ReadValueSafe(out s.HeliPower); r.ReadValueSafe(out s.HeliSeed);
                r.ReadValueSafe(out s.HeliStage); r.ReadValueSafe(out s.HeliSeat); r.ReadValueSafe(out s.HeliProgress); r.ReadValueSafe(out s.HeliDepart);
            }
            return true;
        }

        static void WriteFall(FastBufferWriter w, in FallFrame f)
        {
            var p = f.World;
            w.WriteValueSafe(p.Hip); w.WriteValueSafe(p.Chest); w.WriteValueSafe(p.Head);
            w.WriteValueSafe(p.HipL); w.WriteValueSafe(p.HipR); w.WriteValueSafe(p.KneeL); w.WriteValueSafe(p.KneeR);
            w.WriteValueSafe(p.FootL); w.WriteValueSafe(p.FootR); w.WriteValueSafe(p.ShoulderL); w.WriteValueSafe(p.ShoulderR);
            w.WriteValueSafe(p.ElbowL); w.WriteValueSafe(p.ElbowR); w.WriteValueSafe(p.HandL); w.WriteValueSafe(p.HandR);
            w.WriteValueSafe(p.PoleTipL); w.WriteValueSafe(p.PoleTipR); w.WriteValueSafe(p.Gaze); w.WriteValueSafe(p.KneeHint);
            w.WriteValueSafe(p.PelvisFacing);
            w.WriteValueSafe(p.ChestFacing);
            w.WriteValueSafe((byte)f.Present);
            for (int i = 0; i < RiderFall.GearCount; i++)
                if ((f.Present & (1 << i)) != 0) { w.WriteValueSafe(f.At[i]); w.WriteValueSafe(f.Turn[i]); }
        }

        static FallFrame ReadFall(FastBufferReader r)
        {
            var f = FallFrame.Empty();
            var p = new RiderPose { Free = true };
            r.ReadValueSafe(out p.Hip); r.ReadValueSafe(out p.Chest); r.ReadValueSafe(out p.Head);
            r.ReadValueSafe(out p.HipL); r.ReadValueSafe(out p.HipR); r.ReadValueSafe(out p.KneeL); r.ReadValueSafe(out p.KneeR);
            r.ReadValueSafe(out p.FootL); r.ReadValueSafe(out p.FootR); r.ReadValueSafe(out p.ShoulderL); r.ReadValueSafe(out p.ShoulderR);
            r.ReadValueSafe(out p.ElbowL); r.ReadValueSafe(out p.ElbowR); r.ReadValueSafe(out p.HandL); r.ReadValueSafe(out p.HandR);
            r.ReadValueSafe(out p.PoleTipL); r.ReadValueSafe(out p.PoleTipR); r.ReadValueSafe(out p.Gaze); r.ReadValueSafe(out p.KneeHint);
            r.ReadValueSafe(out p.PelvisFacing);
            r.ReadValueSafe(out p.ChestFacing);
            f.World = p;
            r.ReadValueSafe(out byte present);
            f.Present = present;
            for (int i = 0; i < RiderFall.GearCount; i++)
                if ((present & (1 << i)) != 0) { r.ReadValueSafe(out f.At[i]); r.ReadValueSafe(out f.Turn[i]); }
            return f;
        }

        // The pose's numbers pass through these (main thread only) rather than a new array each time.
        static readonly float[] writeBuffer = new float[PoseWire.FloatCount], readBuffer = new float[PoseWire.FloatCount];

        /// <summary>
        /// A state part way (t: 0..1) from a to b, for drawing between two that were heard: where
        /// they are, which way they face, how the body and every part of the pose stand. What
        /// cannot be in between (a mount, a flag, a fall) is that of the nearer of the two.
        /// </summary>
        public static RiderState Blend(in RiderState a, in RiderState b, float t)
        {
            t = Mathf.Clamp01(t);
            var s = t < 0.5f ? a : b;
            s.SentAt = Mathf.Lerp(a.SentAt, b.SentAt, t);
            s.Position = Vector3.Lerp(a.Position, b.Position, t);
            s.Velocity = Vector3.Lerp(a.Velocity, b.Velocity, t);
            s.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t);
            s.Throttle = Mathf.Lerp(a.Throttle, b.Throttle, t);
            s.Edge = Mathf.Lerp(a.Edge, b.Edge, t);
            s.YawRate = Mathf.Lerp(a.YawRate, b.YawRate, t);
            s.Heading = Mathf.LerpAngle(a.Heading, b.Heading, t);
            s.FlightBank = Mathf.Lerp(a.FlightBank, b.FlightBank, t);
            s.FlightPitch = Mathf.Lerp(a.FlightPitch, b.FlightPitch, t);
            if (a.Heli && b.Heli)
            {
                s.HeliAt = Vector3.Lerp(a.HeliAt, b.HeliAt, t);
                s.HeliTurn = Quaternion.Slerp(a.HeliTurn, b.HeliTurn, t);
                s.HeliPower = Mathf.Lerp(a.HeliPower, b.HeliPower, t);
                s.HeliSeed = b.HeliSeed;
                s.HeliStage = b.HeliStage;
                s.HeliSeat = b.HeliSeat;
                s.HeliProgress = Mathf.Lerp(a.HeliProgress, b.HeliProgress, t);
                s.HeliDepart = b.HeliDepart;
            }
            // Getting on or off something changes the whole figure: that is not blended.
            if (a.Kind != b.Kind || a.Crashed != b.Crashed) return s;
            s.BodyAt = Vector3.Lerp(a.BodyAt, b.BodyAt, t);
            s.BodyTurn = Quaternion.Slerp(a.BodyTurn, b.BodyTurn, t);
            s.Pose = PoseWire.Blend(a.Pose, b.Pose, t, s.Pose);
            return s;
        }
    }

    /// <summary>
    /// The numbers of a pose as they go over the network, in one fixed order on both ends, and
    /// how a pose part way between two heard ones is made. Kept apart from RiderState, which
    /// needs the network's own types, so it can be tested on its own.
    /// </summary>
    public static class PoseWire
    {
        /// <summary>How many numbers a pose sends, in the order of Floats.</summary>
        public const int FloatCount = 47;
        // The ones that go round a cycle: blended the short way round, not back through zero.
        const int WalkPhaseAt = 10, PushPhaseAt = 30, PlantAt = 31;

        static readonly float[] blendFrom = new float[FloatCount], blendTo = new float[FloatCount];

        public static void Floats(in PoseInput p, float[] v)
        {
            int i = 0;
            v[i++] = p.Tuck; v[i++] = p.Walk; v[i++] = p.Push; v[i++] = p.Brake; v[i++] = p.Air; v[i++] = p.Grab;
            v[i++] = p.Edge; v[i++] = p.Lean; v[i++] = p.CarveL; v[i++] = p.CarveR;
            v[i++] = p.WalkPhase; v[i++] = p.Run; v[i++] = p.Compress; v[i++] = p.Pitch; v[i++] = p.Sit; v[i++] = p.Rope;
            v[i++] = p.Bar; v[i++] = p.Wing; v[i++] = p.SpeedBar; v[i++] = p.Climb;
            v[i++] = p.HandCarry; v[i++] = p.BrakeTurn; v[i++] = p.RailAcross; v[i++] = p.Switch; v[i++] = p.Spin;
            v[i++] = p.Flip; v[i++] = p.Windmill; v[i++] = p.Land; v[i++] = p.Drag; v[i++] = p.Herringbone;
            v[i++] = p.PushPhase; v[i++] = p.Plant; v[i++] = p.PlantSide; v[i++] = p.Hold; v[i++] = p.Sip; v[i++] = p.Chew;
            v[i++] = p.Still; v[i++] = p.Look; v[i++] = p.Hill; v[i++] = p.Uphill;
            v[i++] = p.DragSide; v[i++] = p.Style; v[i++] = p.Bounce; v[i++] = p.Fly;
            v[i++] = p.Act; v[i++] = p.Turn; v[i] = p.Speed;
        }

        public static void SetFloats(ref PoseInput p, float[] v)
        {
            int i = 0;
            p.Tuck = v[i++]; p.Walk = v[i++]; p.Push = v[i++]; p.Brake = v[i++]; p.Air = v[i++]; p.Grab = v[i++];
            p.Edge = v[i++]; p.Lean = v[i++]; p.CarveL = v[i++]; p.CarveR = v[i++];
            p.WalkPhase = v[i++]; p.Run = v[i++]; p.Compress = v[i++]; p.Pitch = v[i++]; p.Sit = v[i++]; p.Rope = v[i++];
            p.Bar = v[i++]; p.Wing = v[i++]; p.SpeedBar = v[i++]; p.Climb = v[i++];
            p.HandCarry = v[i++]; p.BrakeTurn = v[i++]; p.RailAcross = v[i++]; p.Switch = v[i++]; p.Spin = v[i++];
            p.Flip = v[i++]; p.Windmill = v[i++]; p.Land = v[i++]; p.Drag = v[i++]; p.Herringbone = v[i++];
            p.PushPhase = v[i++]; p.Plant = v[i++]; p.PlantSide = v[i++]; p.Hold = v[i++]; p.Sip = v[i++]; p.Chew = v[i++];
            p.Still = v[i++]; p.Look = v[i++]; p.Hill = v[i++]; p.Uphill = v[i++];
            p.DragSide = v[i++]; p.Style = v[i++]; p.Bounce = v[i++]; p.Fly = v[i++];
            p.Act = v[i++]; p.Turn = v[i++]; p.Speed = v[i];
        }

        /// <summary>Between a and b, the short way round a cycle of that length.</summary>
        public static float Around(float a, float b, float cycle, float t)
        {
            float step = Mathf.Repeat(b - a + cycle * 0.5f, cycle) - cycle * 0.5f;
            return Mathf.Repeat(a + step * t, cycle);
        }

        /// <summary>A pose part way (t) from a to b; what has no in-between (flags, the gesture) comes from nearer.</summary>
        public static PoseInput Blend(in PoseInput a, in PoseInput b, float t, PoseInput nearer)
        {
            Floats(a, blendFrom);
            Floats(b, blendTo);
            for (int i = 0; i < FloatCount; i++)
            {
                float from = blendFrom[i], to = blendTo[i];
                blendFrom[i] = i == WalkPhaseAt ? Around(from, to, Mathf.PI * 2f, t)
                             : i == PushPhaseAt || i == PlantAt ? Around(from, to, 1f, t)
                             : Mathf.Lerp(from, to, t);
            }
            // A different gesture is not halfway between two: the nearer one, as far as it had got.
            if (a.Gesture != b.Gesture) blendFrom[FloatCount - 3] = nearer.Act;
            SetFloats(ref nearer, blendFrom);
            nearer.Grip = Vector3.Lerp(a.Grip, b.Grip, t);
            nearer.Lag = Vector3.Lerp(a.Lag, b.Lag, t);
            nearer.HandLag = Vector3.Lerp(a.HandLag, b.HandLag, t);
            return nearer;
        }
    }
}
