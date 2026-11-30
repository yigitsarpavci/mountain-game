using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>Builds what the park's rails look like. The sliding itself comes from RailLayout.</summary>
    static class ParkBuilder
    {
        public static void Build(Material steel, Material paint, Material boxTop, Material leg)
        {
            var parent = new GameObject("Park Rails").transform;
            for (int i = 0; i < RailLayout.Count; i++)
            {
                var kind = RailLayout.Kind(i);
                var path = RailLayout.Path(i);
                var root = new GameObject(RailLayout.Name(kind)).transform;
                root.SetParent(parent);
                bool box = kind == RailKind.Box;
                float width = box ? 0.5f : 0.12f, depth = box ? 0.16f : 0.12f;

                for (int p = 1; p < path.Points.Count; p++)
                {
                    Vector3 a = path.Points[p - 1], b = path.Points[p];
                    // The slide surface is the top of the bar, so the bar hangs just below the path.
                    Bar(root, box ? boxTop : steel, a, b, width, depth, -depth * 0.5f);
                    if (box) Bar(root, paint, a, b, width + 0.06f, 0.07f, -depth - 0.03f);
                }
                // The ends have painted legs of their own: two in one place would flicker.
                for (int p = 4; p < path.Points.Count - 1; p += 4) Leg(root, leg, path.Points[p], depth);
                Leg(root, paint, path.Points[path.Points.Count - 1], depth);
                Leg(root, paint, path.Points[0], depth);
            }
        }

        static void Bar(Transform parent, Material material, Vector3 from, Vector3 to, float width, float depth, float drop)
        {
            var bar = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, material, Vector3.zero, Vector3.one);
            bar.SetPositionAndRotation((from + to) * 0.5f + Vector3.up * drop, Quaternion.LookRotation(to - from));
            bar.localScale = new Vector3(width, depth, Vector3.Distance(from, to) + 0.02f);
        }

        static void Leg(Transform parent, Material material, Vector3 top, float depth)
        {
            float ground = MountainShape.Height(top.x, top.z) - 0.15f;
            float height = top.y - depth - ground;
            var leg = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, material, Vector3.zero, Vector3.one);
            leg.position = new Vector3(top.x, ground + height * 0.5f, top.z);
            leg.localScale = new Vector3(0.08f, height * 0.5f, 0.08f);
        }
    }
}
