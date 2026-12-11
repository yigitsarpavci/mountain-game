using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The wingsuit's cloth: a wing under each arm, from the wrist to the hip, and one between
    /// the legs. Stretched each frame between the body's own joints, so it follows every pose.
    /// </summary>
    public class WingsuitVisual : MonoBehaviour
    {
        public RiderMotor motor;
        public Material cloth;
        /// <summary>For another player's figure, which has no motor: whether their suit is spread.</summary>
        public bool remoteOpen;

        RiderAnimator animator;
        Mesh mesh;
        MeshRenderer view;
        float open;
        // Arm wing: shoulder, elbow, hand, hip. Leg wing: both hips, both knees, both feet.
        readonly Vector3[] points = new Vector3[14];
        Vector3[] vertices;

        static readonly int[] Faces =
        {
            // left arm wing
            0, 1, 3,  1, 2, 3,
            // right arm wing
            4, 7, 5,  5, 7, 6,
            // between the legs: hips, knees, feet
            8, 9, 10,  9, 11, 10,  10, 11, 12,  11, 13, 12
        };

        void Start()
        {
            animator = GetComponentInChildren<RiderAnimator>();
            mesh = new Mesh { name = "Wingsuit" };
            mesh.MarkDynamic();
            vertices = new Vector3[points.Length * 2];
            var triangles = new int[Faces.Length * 2];
            for (int i = 0; i < Faces.Length; i += 3)
            {
                triangles[i] = Faces[i]; triangles[i + 1] = Faces[i + 1]; triangles[i + 2] = Faces[i + 2];
                // The same faces again from behind, on their own copies of the points (cloth has two sides).
                int b = Faces.Length + i;
                triangles[b] = Faces[i] + points.Length; triangles[b + 1] = Faces[i + 2] + points.Length; triangles[b + 2] = Faces[i + 1] + points.Length;
            }
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            var go = new GameObject("Wingsuit Cloth");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = cloth;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            view.enabled = false;
        }

        void OnDisable()
        {
            if (view) view.enabled = false;
            open = 0f;
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (view) Destroy(view.gameObject);
        }

        void LateUpdate()
        {
            if (!view) return;
            // Nothing to stretch it on: hidden, not left hanging where it last was.
            if (!animator || !animator.body) { view.enabled = false; open = 0f; return; }
            bool spread = motor ? motor.Wingsuit && !motor.Grounded : remoteOpen;
            open = Mathf.MoveTowards(open, spread ? 1f : 0f, Time.deltaTime * 3f);
            view.enabled = open > 0.01f;
            if (!view.enabled) return;
            var p = animator.Drawn;
            // Folded, the cloth lies along the body; open, it fills to the joints.
            Vector3 Fold(Vector3 at, Vector3 rest) => Vector3.Lerp(rest, at, open);
            var chest = p.Chest;
            points[0] = p.ShoulderL; points[1] = Fold(p.ElbowL, chest); points[2] = Fold(p.HandL, chest); points[3] = p.HipL;
            points[4] = p.ShoulderR; points[5] = Fold(p.ElbowR, chest); points[6] = Fold(p.HandR, chest); points[7] = p.HipR;
            var middle = (p.FootL + p.FootR) * 0.5f;
            points[8] = p.HipL; points[9] = p.HipR;
            points[10] = Fold(p.KneeL, middle); points[11] = Fold(p.KneeR, middle);
            points[12] = Fold(p.FootL, middle); points[13] = Fold(p.FootR, middle);
            var body = animator.body;
            for (int i = 0; i < points.Length; i++) vertices[i] = vertices[i + points.Length] = body.TransformPoint(points[i]);
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
