using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The reins: a strap from each side of the bit to the rider's hand, and the slack
    /// between the hands lying over the horse's neck. Drawn every frame after both the
    /// horse and the rider have moved.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public class HorseReins : MonoBehaviour
    {
        const int Pieces = 8;
        const float Width = 0.018f, Thickness = 0.01f;

        public RiderAnimator rider;
        public HorseVisual horse;
        public Material leather;

        Transform[] straps;

        /// <summary>A point of a strap hanging between two ends; t runs 0..1.</summary>
        public static Vector3 Sagging(Vector3 from, Vector3 to, float sag, float t) =>
            Vector3.Lerp(from, to, t) + Vector3.down * (sag * 4f * t * (1f - t));

        void Awake()
        {
            straps = new Transform[Pieces * 3];
            for (int i = 0; i < straps.Length; i++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = "Rein";
                if (piece.TryGetComponent<Collider>(out var col)) { col.enabled = false; Destroy(col); }
                piece.transform.SetParent(transform, false);
                piece.GetComponent<Renderer>().sharedMaterial = leather;
                straps[i] = piece.transform;
            }
        }

        void Strap(int first, Vector3 from, Vector3 to, float sag)
        {
            var before = from;
            for (int i = 0; i < Pieces; i++)
            {
                var next = Sagging(from, to, sag, (i + 1f) / Pieces);
                var along = next - before;
                var piece = straps[first + i];
                piece.position = (before + next) * 0.5f;
                if (along.sqrMagnitude > 1e-8f) piece.rotation = Quaternion.LookRotation(along);
                piece.localScale = new Vector3(Width, Thickness, along.magnitude + 0.004f);
                before = next;
            }
        }

        void LateUpdate()
        {
            if (!rider || !horse) return;
            Vector3 left = rider.gloveL.position, right = rider.gloveR.position;
            // Slack at a stand, taken up as the pace rises, and jouncing with the horse's back.
            float speed = rider.motor && rider.motor.Body ? rider.motor.Body.linearVelocity.magnitude : 0f;
            float slack = Mathf.Lerp(1.25f, 0.5f, Mathf.InverseLerp(1f, 10f, speed));
            float jounce = horse.SeatBounce * 0.55f;
            Strap(0, horse.Bit(-1f), left, Mathf.Max(0.02f, 0.1f * slack + jounce));
            Strap(Pieces, horse.Bit(1f), right, Mathf.Max(0.02f, 0.1f * slack - jounce * 0.4f));
            Strap(Pieces * 2, left, right, Mathf.Max(0.02f, 0.07f * slack - jounce));
        }
    }
}
