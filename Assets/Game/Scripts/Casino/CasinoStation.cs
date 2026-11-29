using UnityEngine;

namespace Mountain
{
    public enum CasinoGame { Slot, Roulette, Blackjack, Poker }

    /// <summary>A place in the casino to sit and play, and where the camera watches it from.</summary>
    public class CasinoStation : MonoBehaviour
    {
        public CasinoGame game;
        public Transform eye, focus;
        public CasinoFloor floor;

        /// <summary>The station being played at (the camera looks at its table), or null.</summary>
        public static CasinoStation Active { get; set; }

        /// <summary>True while its animation is still running: the result is not shown yet.</summary>
        public virtual bool Busy => false;
    }
}
