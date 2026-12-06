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

        bool jump, toggle, board, atv, car, sled, carry, reset, sledge, horse, wing, suit;
        int station;

        void Update()
        {
            // Do not latch inputs while a menu or overlay is open, or on the frame it closes.
            if (InteractionSystem.MenuOpen || MapView.IsOpen || PrototypeHud.HelpOpen || GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount)
            {
                jump = toggle = board = atv = car = sled = carry = reset = sledge = horse = wing = suit = false;
                station = 0;
                return;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                jump |= pad.buttonSouth.wasPressedThisFrame;            // A / Cross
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
                    carry |= pad.dpad.down.wasPressedThisFrame;
                    atv |= pad.dpad.left.wasPressedThisFrame;
                    sled |= pad.dpad.right.wasPressedThisFrame;
                    car |= pad.dpad.up.wasPressedThisFrame;
                }
            }

            var kb = Keyboard.current;
            if (kb == null) return;
            jump |= kb.spaceKey.wasPressedThisFrame;
            toggle |= kb.eKey.wasPressedThisFrame;
            board |= kb.bKey.wasPressedThisFrame;
            atv |= kb.vKey.wasPressedThisFrame;
            car |= kb.xKey.wasPressedThisFrame;
            sled |= kb.yKey.wasPressedThisFrame;
            sledge |= kb.lKey.wasPressedThisFrame;
            horse |= kb.pKey.wasPressedThisFrame;
            wing |= kb.oKey.wasPressedThisFrame;
            suit |= kb.iKey.wasPressedThisFrame;
            carry |= kb.nKey.wasPressedThisFrame;
            reset |= kb.rKey.wasPressedThisFrame;
            for (int i = 0; i < 9; i++)         // Digit1..Digit9 are numbered in a row
                if (kb[Key.Digit1 + i].wasPressedThisFrame) station = i + 1;
        }

        public RiderInput Consume()
        {
            if (Override.HasValue)
            {
                var forced = Override.Value;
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
            if (kb == null) return WithPad(input, pad);
            input.Steer = Axis(kb.aKey.isPressed || kb.leftArrowKey.isPressed,
                               kb.dKey.isPressed || kb.rightArrowKey.isPressed);
            input.Throttle = Axis(kb.sKey.isPressed || kb.downArrowKey.isPressed,
                                  kb.wKey.isPressed || kb.upArrowKey.isPressed);
            input.Sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            input.Grab = kb.qKey.isPressed;
            return WithPad(input, pad);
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
