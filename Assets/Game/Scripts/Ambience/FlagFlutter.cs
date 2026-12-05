using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Flags stream away downwind and flap, harder as it blows harder, and hang limp in a
    /// calm. Only the cloth of those near enough to see is moved.
    /// </summary>
    public class FlagFlutter : MonoBehaviour
    {
        const float SeenWithin = 150f, HalfCloth = 0.35f;

        Transform[] cloths;
        Vector3[] hoists;           // where each cloth is held to its pole, in the pole's space
        Camera view;

        /// <summary>The cloths flying, for whoever wants to hear them.</summary>
        public System.Collections.Generic.IReadOnlyList<Transform> Cloths => cloths;

        void Start()
        {
            var found = new List<Transform>();
            foreach (var pole in FindObjectsByType<BendablePole>(FindObjectsInactive.Exclude))
                foreach (Transform part in pole.transform)
                    // The cloth is the wide, thin part standing out to one side.
                    if (part.localScale.x > 0.4f && part.localScale.z < 0.1f && part.localPosition.x > 0.2f)
                        found.Add(part);
            cloths = found.ToArray();
            hoists = new Vector3[cloths.Length];
            for (int i = 0; i < cloths.Length; i++)
                hoists[i] = new Vector3(0f, cloths[i].localPosition.y, cloths[i].localPosition.z);
        }

        /// <summary>
        /// How the cloth is turned: yaw round the pole and sag below level, degrees.
        /// </summary>
        public static Quaternion ClothTurn(Vector3 localWind, float time, int flag)
        {
            float speed = new Vector2(localWind.x, localWind.z).magnitude;
            float blown = Mathf.InverseLerp(0.3f, 9f, speed);
            float own = Rhythm.Hash(flag, 3) * 20f;
            // Downwind, wandering a little; the flapping quickens with the wind.
            // The panel is stiff: in a calm it stays the way it was set, and only a real wind
            // swings it round downwind.
            float downwind = speed > 0.05f ? Mathf.Atan2(-localWind.z, localWind.x) * Mathf.Rad2Deg : 0f;
            float yaw = Mathf.LerpAngle(0f, downwind, Mathf.InverseLerp(0.2f, 0.75f, blown))
                        + (Mathf.PerlinNoise(time * 0.8f, own) - 0.5f) * (6f + 16f * blown)
                        + Mathf.Sin(time * (4f + 9f * blown) + own) * (2f + 10f * blown);
            // It droops only a little: a flat panel hanging steeply looks broken.
            float sag = Mathf.Lerp(9f, 2f, blown) + (Mathf.PerlinNoise(own, time * 1.6f) - 0.5f) * 5f;
            return Quaternion.Euler(0f, yaw, -sag);
        }

        static readonly int WindId = Shader.PropertyToID("_FlagWind");

        void Update()
        {
            Shader.SetGlobalVector(WindId, Breeze.Wind);        // the cloth itself ripples in the shader
            if (cloths == null) return;
            if (!view) view = Camera.main;
            if (!view) return;
            var eye = view.transform.position;
            for (int i = 0; i < cloths.Length; i++)
            {
                var cloth = cloths[i];
                var pole = cloth.parent;
                if ((pole.position - eye).sqrMagnitude > SeenWithin * SeenWithin) continue;
                var turn = ClothTurn(pole.InverseTransformDirection(Breeze.Wind), Time.time, i);
                cloth.SetLocalPositionAndRotation(hoists[i] + turn * new Vector3(HalfCloth, 0f, 0f), turn);
            }
        }
    }
}
