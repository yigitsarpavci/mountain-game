using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// What a horse, vehicle or wing needs to know about whoever is on it, in order to be drawn
    /// moving. Filled from the player's own motor, or from the network for another player's figure.
    /// </summary>
    public struct RideFeed
    {
        public Vector3 Position, Velocity, Forward, WindVector;
        public bool Grounded, Crashed, WingOpen;
        public float Throttle, Edge, YawRate, Heading, FlightBank, FlightPitch, Wind;
    }
}
