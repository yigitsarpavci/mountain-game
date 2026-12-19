using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// Reads the keyboard in Update. One-shot presses are latched until the physics
    /// step consumes them, so a press between two FixedUpdates is never lost.
    /// </summary>
    public class KeyboardInputReader : MonoBehaviour
    {
        /// <summary>Set by tests and tools to drive the rider without a keyboard.</summary>
        [System.NonSerialized] public RiderInput? Override;

        // Live read-only input state mirrored each Update/Consume so animation can react without
        // needing extra physics-plumbing changes in RiderMotor.
        public float CurrentSteer { get; private set; }
        public float CurrentThrottle { get; private set; }
        public bool CurrentSprint { get; private set; }
        public bool CurrentGrab { get; private set; }
        public Vector2 CurrentGrabDirection { get; private set; }
        public GrabKind CurrentGrabStyle { get; private set; }
        public float CurrentPress { get; private set; }
        public bool CurrentJumpHeld { get; private set; }
        public float LastJumpPressedAt { get; private set; } = -10f;
        public float LastResetPressedAt { get; private set; } = -10f;

        /// <summary>Resolves which grab style is requested from Grab + direction/modifier.</summary>
        public static GrabKind ResolveGrab(bool grab, float steer, float throttle, bool modifier)
        {
            if (!grab) return GrabKind.None;
            if (modifier) return GrabKind.Critical;
            if (Mathf.Abs(throttle) >= Mathf.Abs(steer) && Mathf.Abs(throttle) > 0.3f)
                return throttle > 0f ? GrabKind.Nose : GrabKind.Tail;
            if (Mathf.Abs(steer) > 0.3f)
                return steer < 0f ? GrabKind.Mute : GrabKind.Japan;
            return GrabKind.Safety;
        }

        bool jump, toggle, board, atv, car, sled, carry, reset, sledge, horse, wing, suit;
        int station;

        void Awake()
        {
            // The selection wheels (V, F) live next to the reader and hand their choice back to it.
            if (Application.isPlaying && !GetComponent<RadialWheel>()) gameObject.AddComponent<RadialWheel>();
        }

        /// <summary>
        /// A choice made on a selection wheel: sets the very flag the old direct key would have set,
        /// so the rider code takes it the same way, for one step.
        /// </summary>
        public void QueueWheelChoice(WheelItem item)
        {
            switch (item)
            {
                case WheelItem.Atv: atv = true; break;
                case WheelItem.Car: car = true; break;
                case WheelItem.Snowmobile: sled = true; break;
                case WheelItem.Horse: horse = true; break;
                case WheelItem.Sledge: sledge = true; break;
                case WheelItem.Skis: toggle = true; break;
                case WheelItem.Snowboard: board = true; break;
                case WheelItem.Wing: wing = true; break;
                case WheelItem.Wingsuit: suit = true; break;
                case WheelItem.Carry: carry = true; break;
            }
        }

        void Update()
        {
            // Do not latch inputs while a menu or overlay is open, or on the frame it closes.
            if (InteractionSystem.MenuOpen || MapView.IsOpen || PrototypeHud.HelpOpen || GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount)
            {
                jump = toggle = board = atv = car = sled = carry = reset = sledge = horse = wing = suit = false;
                station = 0;
                ClearLive();
                return;
            }

            // While a selection wheel is up (or closed this frame) its keys are its own: nothing else latches.
            bool wheel = RadialWheel.Busy;
            var pad = Gamepad.current;
            bool padJumpPressed = false;
            if (pad != null && !wheel)
            {
                padJumpPressed = pad.buttonSouth.wasPressedThisFrame;
                jump |= padJumpPressed;                                 // A / Cross
                toggle |= pad.buttonWest.wasPressedThisFrame;           // X / Square: skis
                board |= pad.buttonNorth.wasPressedThisFrame;           // Y / Triangle: board
                reset |= pad.selectButton.wasPressedThisFrame;
                // RB held turns the D-pad into the second row: sledge, horse and the wing.
                if (pad.rightShoulder.isPressed)
                {
                    sledge |= pad.dpad.left.wasPressedThisFrame;
                    horse |= pad.dpad.right.wasPressedThisFrame;
                    wing |= pad.dpad.up.wasPressedThisFrame;
                    suit |= pad.dpad.down.wasPressedThisFrame;
                }
                else
                {
                    // LB + up / down open the selection wheels instead.
                    if (!pad.leftShoulder.isPressed)
                    {
                        carry |= pad.dpad.down.wasPressedThisFrame;
                        car |= pad.dpad.up.wasPressedThisFrame;
                    }
                    atv |= pad.dpad.left.wasPressedThisFrame;
                    sled |= pad.dpad.right.wasPressedThisFrame;
                }
            }

            var kb = Keyboard.current;
            bool kbJumpPressed = false;
            if (kb != null && !wheel)
            {
                kbJumpPressed = kb.spaceKey.wasPressedThisFrame;
                jump |= kbJumpPressed;
                toggle |= kb.eKey.wasPressedThisFrame;
                board |= kb.bKey.wasPressedThisFrame;
                // V is the vehicle wheel now (RadialWheel reads it); the ATV is its first slice.
                if (kb.xKey.wasPressedThisFrame) { car = true; RadialWheel.Note(WheelItem.Car); }
                if (kb.yKey.wasPressedThisFrame) { sled = true; RadialWheel.Note(WheelItem.Snowmobile); }
                if (kb.lKey.wasPressedThisFrame) { sledge = true; RadialWheel.Note(WheelItem.Sledge); }
                if (kb.pKey.wasPressedThisFrame) { horse = true; RadialWheel.Note(WheelItem.Horse); }
                if (kb.oKey.wasPressedThisFrame) { wing = true; RadialWheel.Note(WheelItem.Wing); }
                if (kb.iKey.wasPressedThisFrame) { suit = true; RadialWheel.Note(WheelItem.Wingsuit); }
                if (kb.nKey.wasPressedThisFrame) { carry = true; RadialWheel.Note(WheelItem.Carry); }
                reset |= kb.rKey.wasPressedThisFrame;
                for (int i = 0; i < 9; i++)         // Digit1..Digit9 are numbered in a row
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) station = i + 1;
            }
            if (kbJumpPressed || padJumpPressed) LastJumpPressedAt = Time.time;
            if (!wheel && ((kb != null && kb.rKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame)))
                LastResetPressedAt = Time.time;

            if (!Override.HasValue)
            {
                var live = FillContinuous(default, kb, pad);
                MirrorLive(live, (kb != null && kb.spaceKey.isPressed) || (pad != null && pad.buttonSouth.isPressed));
            }
        }

        public RiderInput Consume()
        {
            if (Override.HasValue)
            {
                var forced = Override.Value;
                Enrich(ref forced);
                if (forced.JumpPressed) LastJumpPressedAt = Time.time;
                if (forced.ResetPressed) LastResetPressedAt = Time.time;
                MirrorLive(forced, forced.JumpPressed);
                var once = forced;
                once.JumpPressed = once.ToggleSkiPressed = once.ResetPressed = false;
                once.ToggleSnowboardPressed = once.ToggleAtvPressed = once.ToggleCarPressed = once.ToggleCarryPressed = once.ToggleSnowmobilePressed = false;
                once.ToggleSledPressed = once.ToggleHorsePressed = once.ToggleWingPressed = once.ToggleWingsuitPressed = false;
                once.StationPressed = 0;
                Override = once;
                return forced;
            }

            // While a window is open the keys belong to it, not to the rider.
            if (InteractionSystem.MenuOpen || MapView.IsOpen || PrototypeHud.HelpOpen || GameMenu.IsOpen)
            {
                jump = toggle = board = atv = car = sled = carry = reset = sledge = horse = wing = suit = false;
                station = 0;
                ClearLive();
                return default;
            }

            var input = new RiderInput
            {
                JumpPressed = jump, ToggleSkiPressed = toggle, ResetPressed = reset, StationPressed = station,
                ToggleSnowboardPressed = board, ToggleAtvPressed = atv, ToggleCarPressed = car, ToggleCarryPressed = carry, ToggleSnowmobilePressed = sled,
                ToggleSledPressed = sledge, ToggleHorsePressed = horse, ToggleWingPressed = wing, ToggleWingsuitPressed = suit
            };
            jump = toggle = board = atv = car = sled = carry = reset = sledge = horse = wing = suit = false;
            station = 0;

            var kb = Keyboard.current;
            var pad = Gamepad.current;
            input = FillContinuous(input, kb, pad);
            MirrorLive(input, (kb != null && kb.spaceKey.isPressed) || (pad != null && pad.buttonSouth.isPressed));
            return input;
        }

        static RiderInput FillContinuous(RiderInput input, Keyboard kb, Gamepad pad)
        {
            if (kb != null)
            {
                input.Steer = Axis(kb.aKey.isPressed || kb.leftArrowKey.isPressed,
                                   kb.dKey.isPressed || kb.rightArrowKey.isPressed);
                input.Throttle = Axis(kb.sKey.isPressed || kb.downArrowKey.isPressed,
                                      kb.wKey.isPressed || kb.upArrowKey.isPressed);
                input.Sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                input.Grab = kb.qKey.isPressed;
            }
            input = WithPad(input, pad);
            if (RadialWheel.PadMode) input.Sprint = input.Grab = false;     // the shoulders belong to the wheel
            // The key that takes the skis off on the snow makes shapes in the air.
            else if (!input.Grab && ((kb != null && kb.eKey.isPressed) || (pad != null && pad.buttonWest.isPressed)))
            {
                input.Grab = true;
                input.GrabStyle = ResolveShape(input.Steer, input.Throttle, input.Sprint);
            }
            Enrich(ref input);
            return input;
        }

        static void Enrich(ref RiderInput input)
        {
            if (input.Grab)
            {
                if (input.GrabDirection.sqrMagnitude < 1e-6f)
                    input.GrabDirection = new Vector2(input.Steer, input.Throttle);
                if (input.GrabStyle == GrabKind.None)
                    input.GrabStyle = ResolveGrab(true, input.GrabDirection.x, input.GrabDirection.y, input.Sprint);
            }
            else
            {
                input.GrabDirection = Vector2.zero;
                input.GrabStyle = GrabKind.None;
            }
            if (Mathf.Approximately(input.Press, 0f) && input.Sprint && Mathf.Abs(input.Throttle) > 0.05f)
                input.Press = Mathf.Clamp(input.Throttle, -1f, 1f);
        }

        /// <summary>Which shape E makes in the air. With Shift (a flip) it is always the open one.</summary>
        public static GrabKind ResolveShape(float steer, float throttle, bool modifier)
        {
            if (modifier) return GrabKind.Eagle;
            if (Mathf.Abs(throttle) > 0.3f && Mathf.Abs(throttle) >= Mathf.Abs(steer)) return throttle > 0f ? GrabKind.Daffy : GrabKind.BackScratcher;
            if (Mathf.Abs(steer) > 0.3f) return steer < 0f ? GrabKind.IronCross : GrabKind.Twister;
            return GrabKind.Eagle;
        }

        void MirrorLive(in RiderInput input, bool jumpHeld)
        {
            CurrentSteer = input.Steer;
            CurrentThrottle = input.Throttle;
            CurrentSprint = input.Sprint;
            CurrentGrab = input.Grab;
            CurrentGrabDirection = input.GrabDirection;
            CurrentGrabStyle = input.GrabStyle;
            CurrentPress = input.Press;
            CurrentJumpHeld = jumpHeld;
        }

        void ClearLive()
        {
            CurrentSteer = CurrentThrottle = CurrentPress = 0f;
            CurrentSprint = CurrentGrab = CurrentJumpHeld = false;
            CurrentGrabDirection = Vector2.zero;
            CurrentGrabStyle = GrabKind.None;
        }

        /// <summary>
        /// Left stick steers and pushes; triggers are throttle and brake for vehicles and
        /// skiers alike; the left shoulder runs or flips, the right one grabs.
        /// </summary>
        static RiderInput WithPad(RiderInput input, Gamepad pad)
        {
            if (pad == null) return input;
            var stick = pad.leftStick.ReadValue();
            float pedals = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            float forward = Mathf.Abs(pedals) > 0.25f ? pedals : stick.y;
            // Whichever is pushed further wins, so a drifting stick can't overrule the keys.
            // Past the dead zone the stick starts again from zero, so a turn or a push can be
            // gentle instead of jumping straight to a fifth of full.
            float steer = OutOfDeadZone(stick.x, 0.18f), drive = OutOfDeadZone(forward, 0.25f);
            if (steer != 0f && Mathf.Abs(steer) > Mathf.Abs(input.Steer)) input.Steer = steer;
            if (drive != 0f && Mathf.Abs(drive) > Mathf.Abs(input.Throttle)) input.Throttle = drive;
            input.Sprint |= pad.leftShoulder.isPressed;
            input.Grab |= pad.rightShoulder.isPressed;
            return input;
        }

        static float OutOfDeadZone(float value, float dead) =>
            Mathf.Abs(value) <= dead ? 0f : Mathf.Sign(value) * Mathf.Clamp01((Mathf.Abs(value) - dead) / (1f - dead));

        static float Axis(bool negative, bool positive) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }
}
