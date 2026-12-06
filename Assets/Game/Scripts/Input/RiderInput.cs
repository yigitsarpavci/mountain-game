namespace Mountain
{
    /// <summary>
    /// What the player wants to do, independent of the device.
    /// Keyboard fills it today; touch controls will fill the same struct later.
    /// </summary>
    public struct RiderInput
    {
        public float Steer;        // -1 left .. +1 right
        public float Throttle;     // -1 back/brake .. +1 forward/tuck
        public bool Sprint;        // run on foot; trick modifier in the air
        public bool Grab;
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
