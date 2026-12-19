using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Gives the cloth shader the wind: flags stream away downwind and flap, harder as it blows harder, and hang
    /// limp in a calm. The cloth itself moves in the shader (Flag.shader).
    /// </summary>
    public class FlagFlutter : MonoBehaviour
    {
        Transform[] cloths;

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
        }

        /// <summary>How far below level (radians) a flag hangs from its pole in a wind of this speed (m/s).</summary>
        public static float Hang(float wind) => Mathf.Lerp(1.2f, 0.06f, Mathf.Pow(Mathf.InverseLerp(0.2f, 10f, wind), 0.6f));

        static readonly int WindId = Shader.PropertyToID("_FlagWind");

        void Update()
        {
            var wind = Breeze.Wind;
            Shader.SetGlobalVector(WindId, new Vector4(wind.x, 0f, wind.z, Hang(new Vector2(wind.x, wind.z).magnitude)));
        }
    }
}
