using UnityEngine;

namespace Mountain
{
    /// <summary>Distinct airborne grabs selected by Q plus a direction or modifier.</summary>
    public enum GrabKind : byte
    {
        None = 0,
        Safety = 1,     // Q alone: right hand to ski beside boot (board: Indy)
        Nose = 2,       // Q + W: reach forward to tip/nose
        Tail = 3,       // Q + S: reach back to tail
        Mute = 4,       // Q + A: cross hand across to front edge
        Japan = 5,      // Q + D: reach behind/around, ski pulled high
        Critical = 6,   // Q + Shift: deeply tweaked cross grab (board: Method)
        // Shapes made with the whole body, no hand on the ski: E held in the air, plus a direction.
        Eagle = 7,          // E: legs and arms flung wide
        Daffy = 8,          // E + W: one leg kicked out ahead, the other behind
        BackScratcher = 9,  // E + S: heels up behind, tips hanging down
        IronCross = 10,     // E + A: heels up, the skis crossed
        Twister = 11,       // E + D: skis turned one way, the chest the other
        Shifty = 12         // the same on a snowboard
    }

    /// <summary>
    /// What the player wants to do, independent of the device.
    /// Keyboard fills it today; touch controls will fill the same struct later.
    /// </summary>
    public struct RiderInput
    {
        public float Steer;        // -1 left .. +1 right
        public float Throttle;     // -1 back/brake .. +1 forward/tuck
        public bool Sprint;        // run on foot; trick modifier in the air; butter/press modifier on snow
        public bool Grab;
        public Vector2 GrabDirection;   // steer (x) and throttle (y) held with Grab
        public GrabKind GrabStyle;      // resolved grab type when Grab is held
        public float Press;             // -1 tail butter/press .. +1 nose butter/press (Shift + W/S on snow/rail)
        public bool JumpPressed;
        public bool ToggleSkiPressed;
        public bool ToggleSnowboardPressed;
        public bool ToggleAtvPressed;
        public bool ToggleCarPressed;
        public bool ToggleSnowmobilePressed;
        public bool ToggleSledPressed, ToggleHorsePressed, ToggleWingPressed;
        public bool ToggleWingsuitPressed;  // the wingsuit: off the snow into flight, or back to the wing
        public bool ToggleCarryPressed;     // gear in the hand, on the back or out of sight
        public bool ResetPressed;
        public int StationPressed;  // 0 = none, 1.. = travel to that station
    }
}
