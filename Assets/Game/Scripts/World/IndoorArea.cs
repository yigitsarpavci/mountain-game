using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The inside of a building you can walk into: a box standing on its floor. Indoors the
    /// camera stays in the room, no snow falls, and nothing can be ridden.
    /// </summary>
    public class IndoorArea : MonoBehaviour
    {
        public Vector3 size = new(20f, 5f, 16f);      // width, height, depth; the origin is the middle of the floor

        static readonly List<IndoorArea> all = new();

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>Whether a point is in a box of this size, in the box's own space.</summary>
        public static bool Inside(Vector3 local, Vector3 size, float margin = 0f) =>
            Mathf.Abs(local.x) < size.x * 0.5f + margin && Mathf.Abs(local.z) < size.z * 0.5f + margin
            && local.y > -1f && local.y < size.y;

        /// <summary>The nearest point at least a margin in from the walls, floor and ceiling.</summary>
        public static Vector3 Clamp(Vector3 local, Vector3 size, float margin) => new(
            Mathf.Clamp(local.x, -size.x * 0.5f + margin, size.x * 0.5f - margin),
            Mathf.Clamp(local.y, margin, size.y - margin),
            Mathf.Clamp(local.z, -size.z * 0.5f + margin, size.z * 0.5f - margin));

        public bool Contains(Vector3 world, float margin = 0f) => Inside(transform.InverseTransformPoint(world), size, margin);

        public Vector3 KeepIn(Vector3 world, float margin) =>
            transform.TransformPoint(Clamp(transform.InverseTransformPoint(world), size, margin));

        /// <summary>The building a point is inside, or null out of doors.</summary>
        public static IndoorArea At(Vector3 world, float margin = 0f)
        {
            foreach (var area in all)
                if (area.Contains(world, margin)) return area;
            return null;
        }
    }
}
