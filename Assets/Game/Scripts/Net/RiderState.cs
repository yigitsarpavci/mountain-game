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
            }
            return s;
        }

        public void Write(FastBufferWriter w)
        {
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
            foreach (float f in Floats(p)) w.WriteValueSafe(f);
            w.WriteValueSafe(p.Grip);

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
            if (Heli) { w.WriteValueSafe(HeliAt); w.WriteValueSafe(HeliTurn); w.WriteValueSafe(HeliPower); }
        }

        public static RiderState Read(FastBufferReader r)
        {
            var s = new RiderState();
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
            var values = new float[FloatCount];
            for (int i = 0; i < values.Length; i++) r.ReadValueSafe(out values[i]);
            SetFloats(ref p, values);
            r.ReadValueSafe(out p.Grip);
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
            if (s.Heli) { r.ReadValueSafe(out s.HeliAt); r.ReadValueSafe(out s.HeliTurn); r.ReadValueSafe(out s.HeliPower); }
            return s;
        }

        static void WriteFall(FastBufferWriter w, in FallFrame f)
        {
            var p = f.World;
            foreach (var v in new[] { p.Hip, p.Chest, p.Head, p.HipL, p.HipR, p.KneeL, p.KneeR, p.FootL, p.FootR, p.ShoulderL,
                                      p.ShoulderR, p.ElbowL, p.ElbowR, p.HandL, p.HandR, p.PoleTipL, p.PoleTipR, p.Gaze, p.KneeHint })
                w.WriteValueSafe(v);
            w.WriteValueSafe(p.PelvisFacing);
            w.WriteValueSafe(p.ChestFacing);
            w.WriteValueSafe((byte)f.Present);
            for (int i = 0; i < RiderFall.GearCount; i++)
                if ((f.Present & (1 << i)) != 0) { w.WriteValueSafe(f.At[i]); w.WriteValueSafe(f.Turn[i]); }
        }

        static FallFrame ReadFall(FastBufferReader r)
        {
            var f = FallFrame.Empty();
            var v = new Vector3[19];
            for (int i = 0; i < v.Length; i++) r.ReadValueSafe(out v[i]);
            var p = new RiderPose
            {
                Hip = v[0], Chest = v[1], Head = v[2], HipL = v[3], HipR = v[4], KneeL = v[5], KneeR = v[6], FootL = v[7], FootR = v[8],
                ShoulderL = v[9], ShoulderR = v[10], ElbowL = v[11], ElbowR = v[12], HandL = v[13], HandR = v[14],
                PoleTipL = v[15], PoleTipR = v[16], Gaze = v[17], KneeHint = v[18], Free = true
            };
            r.ReadValueSafe(out p.PelvisFacing);
            r.ReadValueSafe(out p.ChestFacing);
            f.World = p;
            r.ReadValueSafe(out byte present);
            f.Present = present;
            for (int i = 0; i < RiderFall.GearCount; i++)
                if ((present & (1 << i)) != 0) { r.ReadValueSafe(out f.At[i]); r.ReadValueSafe(out f.Turn[i]); }
            return f;
        }

        // The pose's numbers, in a fixed order on both ends.
        const int FloatCount = 44;

        static float[] Floats(in PoseInput p) => new[]
        {
            p.Tuck, p.Walk, p.Push, p.Brake, p.Air, p.Grab, p.Edge, p.Lean, p.CarveL, p.CarveR,
            p.WalkPhase, p.Run, p.Compress, p.Pitch, p.Sit, p.Rope, p.Bar, p.Wing, p.SpeedBar, p.Climb,
            p.HandCarry, p.BrakeTurn, p.RailAcross, p.Switch, p.Spin, p.Flip, p.Windmill, p.Land, p.Drag, p.Herringbone,
            p.PushPhase, p.Plant, p.PlantSide, p.Hold, p.Sip, p.Chew, p.Still, p.Look, p.Hill, p.Uphill,
            p.DragSide, p.Style, p.Bounce, p.Fly
        };

        static void SetFloats(ref PoseInput p, float[] v)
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
            p.DragSide = v[i++]; p.Style = v[i++]; p.Bounce = v[i++]; p.Fly = v[i];
        }
    }

}
