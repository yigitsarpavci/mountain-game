using UnityEngine;

namespace Mountain
{
    /// <summary>The Blender groomer's meshes and materials, stored in the scene by the map builder so the
    /// snowcats that drive at runtime are the same machine as the parked one.</summary>
    public class GroomerModel : MonoBehaviour
    {
        public const float Scale = 1.2f;
        public Mesh[] meshes;
        public Material[] materials;
        /// <summary>Index of the lamp part, whose material the patrol swaps when the lights go on.</summary>
        public int lampPart = -1;

        public bool Complete
        {
            get
            {
                if (meshes == null || materials == null || meshes.Length == 0 || meshes.Length != materials.Length) return false;
                foreach (var m in meshes) if (!m) return false;
                return true;
            }
        }

        /// <summary>Adds one renderer per part under <paramref name="root"/>; returns the lamp renderer (or null).</summary>
        public MeshRenderer Build(Transform root, out float top)
        {
            MeshRenderer lamp = null;
            top = 0f;
            for (int i = 0; i < meshes.Length; i++)
            {
                var go = new GameObject("Groomer Part " + i);
                go.transform.SetParent(root, false);
                go.transform.localScale = Vector3.one * Scale;
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = materials[i];
                top = Mathf.Max(top, meshes[i].bounds.max.y * Scale);
                if (i == lampPart) lamp = r;
            }
            return lamp;
        }
    }
}
