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

        /// <summary>A friend's table being looked on at (the camera goes to it, the game is theirs), or null.</summary>
        public static CasinoStation Watched { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active = Watched = null;

        /// <summary>True while its animation is still running: the result is not shown yet.</summary>
        public virtual bool Busy => false;

        /// <summary>Idle animation is not run when the camera is farther than this from the station, m.</summary>
        public const float IdleRange = 40f;
        static Camera viewCam;

        /// <summary>Whether a distance is too far for idle ticking.</summary>
        public static bool BeyondIdleRange(float sqrDistance) => sqrDistance > IdleRange * IdleRange;

        /// <summary>True when the camera is far away, so an idle station need not animate (no camera: false).</summary>
        protected bool FarFromCamera()
        {
            if (!viewCam) viewCam = Camera.main;
            return viewCam && BeyondIdleRange((transform.position - viewCam.transform.position).sqrMagnitude);
        }
    }
}
