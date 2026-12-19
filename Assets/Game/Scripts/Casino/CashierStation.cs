using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The cashier's window. Buying chips, your notes go across the counter and stacks of
    /// chips come back; cashing out goes the other way.
    /// </summary>
    public class CashierStation : MonoBehaviour
    {
        public CasinoFloor floor;
        public Transform yours, theirs;     // your side of the counter, and the cashier's
        public Puppet cashier;

        public Transform eye, focus;        // where the camera watches the counter from

        /// <summary>The cashier being dealt with (the camera watches the counter), or null.</summary>
        public static CashierStation Watching { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Watching = null;

        float busyUntil;

        public bool Busy => Time.time < busyUntil;
        public float ActedAt { get; private set; } = -100f;

        public void Exchange(int amount, bool buying)
        {
            ActedAt = Time.time;
            busyUntil = Time.time + 1.9f;
            var across = yours.right;
            int notes = Mathf.Clamp(amount / 100 + 1, 1, 6);
            Vector3 chipsFrom = (buying ? theirs : yours).position, chipsTo = (buying ? yours : theirs).position;
            // The money crosses first, then the chips come the other way.
            for (int i = 0; i < notes; i++)
            {
                var shift = across * ((i % 3 - 1) * 0.12f) + Vector3.up * (i / 3 * 0.012f);
                var note = floor.NewNote(chipsTo + shift);
                floor.Slide(note, chipsFrom + shift - across * 0.34f, 0.55f, (buying ? 0f : 0.75f) + i * 0.07f, 0.05f, 0.45f);
            }
            floor.Sound(CasinoSounds.Kind.Note, (buying ? theirs : yours).position, 0.8f, buying ? 0f : 0.75f);
            floor.Sound(CasinoSounds.Kind.Chips, chipsFrom, 0.9f, buying ? 0.8f : 0f);
            int left = amount, piles = Mathf.Clamp(amount / 150 + 1, 1, 4);
            for (int i = 0; i < piles; i++)
            {
                int share = i == piles - 1 ? left : amount / piles;
                left -= share;
                var shift = across * ((i - (piles - 1) * 0.5f) * 0.11f + 0.14f);
                var stack = floor.Stack(chipsFrom + shift, share);
                floor.Slide(stack, chipsTo + shift, 0.7f, (buying ? 0.75f : 0f) + i * 0.1f, 0.02f, 0.55f);
            }
        }
    }
}
