using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Gives a TextMesh a material that respects depth, using the font's texture. Unity
    /// rebuilds that texture as new letters are needed, so it is re-assigned when that happens.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(TextMesh), typeof(MeshRenderer))]
    public class SignText : MonoBehaviour
    {
        public Shader shader;

        static Material shared;

        void OnEnable()
        {
            var font = GetComponent<TextMesh>().font;
            if (!font || !shader) return;
            if (!shared) shared = new Material(shader) { name = "Sign Text", hideFlags = HideFlags.HideAndDontSave };
            shared.mainTexture = font.material.mainTexture;
            GetComponent<MeshRenderer>().sharedMaterial = shared;
            Font.textureRebuilt += OnRebuilt;
        }

        void OnDisable() => Font.textureRebuilt -= OnRebuilt;

        void OnRebuilt(Font font)
        {
            if (shared && font == GetComponent<TextMesh>().font) shared.mainTexture = font.material.mainTexture;
        }
    }
}
