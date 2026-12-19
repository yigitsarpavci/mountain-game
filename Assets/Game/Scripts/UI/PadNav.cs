using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// Gamepad focus for the IMGUI panels (village, casino, map): the D-pad or left stick moves
    /// a highlight to the nearest button that way, A (south) presses it. Each panel keeps one,
    /// calls <see cref="Begin"/> at the top of OnGUI and <see cref="Next"/> for every button it
    /// draws, in the same order each frame. The mouse keeps working; the highlight only shows
    /// once the pad has been touched, and goes when the mouse moves.
    /// </summary>
    public sealed class PadNav
    {
        /// <summary>Whether the last thing used was a pad (so the highlight shows).</summary>
        public static bool UsingPad { get; private set; }
        static int readFrame = -1;
        static Vector2 lastMouse;

        readonly List<(Rect rect, bool enabled)> drawing = new(), shown = new();
        int focus = -1, frame = -1, index;
        bool press;
        Vector2 heldDirection;
        float repeatAt;

        /// <summary>Notes whether the pad or the mouse was used last (once a frame).</summary>
        public static void ReadDevice()
        {
            if (readFrame == Time.frameCount) return;
            readFrame = Time.frameCount;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var at = mouse.position.ReadValue();
                if ((at - lastMouse).sqrMagnitude > 4f || mouse.leftButton.wasPressedThisFrame) UsingPad = false;
                lastMouse = at;
            }
            var pad = Gamepad.current;
            if (pad != null && (pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.leftStick.ReadValue().sqrMagnitude > 0.25f
                                || pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame
                                || pad.startButton.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame
                                || pad.rightShoulder.wasPressedThisFrame))
                UsingPad = true;
            var keys = Keyboard.current;
            if (keys != null && (keys.upArrowKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame
                                 || keys.leftArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame
                                 || keys.escapeKey.wasPressedThisFrame))
                UsingPad = false;
        }

        /// <summary>Call first in OnGUI: once a frame it reads the pad and moves the highlight.</summary>
        public void Begin()
        {
            index = 0;
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            ReadDevice();
            shown.Clear();
            shown.AddRange(drawing);
            drawing.Clear();
            press = false;

            var pad = Gamepad.current;
            if (pad == null || shown.Count == 0) { focus = -1; return; }
            if (focus >= shown.Count || (focus >= 0 && !shown[focus].enabled)) focus = -1;
            if (focus < 0 && UsingPad) focus = First();

            var dir = pad.dpad.ReadValue();
            var stick = pad.leftStick.ReadValue();
            if (dir.sqrMagnitude < 0.25f && stick.sqrMagnitude > 0.36f) dir = stick;
            var step = Vector2.zero;
            if (dir.sqrMagnitude > 0.25f)
            {
                var snapped = Mathf.Abs(dir.x) > Mathf.Abs(dir.y) ? new Vector2(Mathf.Sign(dir.x), 0f) : new Vector2(0f, Mathf.Sign(dir.y));
                // A fresh push moves at once; held, it repeats after a pause.
                if (snapped != heldDirection) { step = snapped; repeatAt = Time.unscaledTime + 0.38f; }
                else if (Time.unscaledTime >= repeatAt) { step = snapped; repeatAt = Time.unscaledTime + 0.14f; }
                heldDirection = snapped;
            }
            else heldDirection = Vector2.zero;
            if (step != Vector2.zero && focus >= 0) focus = Neighbour(focus, new Vector2(step.x, -step.y));     // GUI y runs down
            press = focus >= 0 && pad.buttonSouth.wasPressedThisFrame;
        }

        /// <summary>
        /// Registers the next button. Returns true once when the pad presses it; focused says
        /// whether to draw it highlighted.
        /// </summary>
        public bool Next(Rect rect, bool enabled, out bool focused)
        {
            int i = index++;
            if (Event.current.type == EventType.Repaint) drawing.Add((rect, enabled));
            focused = UsingPad && i == focus && enabled;
            if (!focused || !press || Event.current.type != EventType.Repaint) return false;
            press = false;
            return true;
        }

        /// <summary>Forgets the highlight (a panel closed or changed page).</summary>
        public void Reset() { focus = -1; heldDirection = Vector2.zero; repeatAt = 0f; press = false; drawing.Clear(); shown.Clear(); }

        int First()
        {
            for (int i = 0; i < shown.Count; i++) if (shown[i].enabled) return i;
            return -1;
        }

        int Neighbour(int from, Vector2 way)
        {
            var origin = shown[from].rect.center;
            int best = from;
            float bestScore = float.MaxValue;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i == from || !shown[i].enabled) continue;
                var to = shown[i].rect.center - origin;
                float along = Vector2.Dot(to, way);
                if (along <= 1f) continue;
                float across = Mathf.Abs(to.x * way.y - to.y * way.x);
                float score = along + across * 2.5f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }
}
