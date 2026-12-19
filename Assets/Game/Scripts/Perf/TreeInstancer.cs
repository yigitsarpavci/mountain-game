using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Draws the near woods with GPU instancing: one shared mesh per kind of spruce and a list
    /// of where each one stands, cell by cell. Fusing them instead stored every tree's corners
    /// again (hundreds of megabytes). A cell is drawn while its DistanceCuller zone shows its
    /// near picture; beyond that the fused plain pines stand in.
    /// </summary>
    [DefaultExecutionOrder(1001)]       // after DistanceCuller (1000) has decided what is near
    public class TreeInstancer : MonoBehaviour
    {
        [System.Serializable]
        public struct Cell
        {
            public int zone;                // DistanceCuller zone; -1 draws always
            public Bounds bounds;
            public Matrix4x4[] matrices;
        }

        [System.Serializable]
        public class Batch
        {
            public Mesh mesh;
            public Mesh farMesh;                    // drawn instead beyond the zone's distance (null: nothing is)
            public bool farCasts;
            public float splitDistance;             // m: inside a near cell, instances further than this (x DetailScale) draw the far mesh; 0 = whole cell
            public Material[] materials;            // one per sub-mesh
            public ShadowCastingMode[] shadows;     // one per sub-mesh
            public Cell[] cells;
        }

        /// <summary>Instances per draw call; safely under every platform's constant-buffer limit.</summary>
        public const int PerDraw = 511;

        public Batch[] batches;
        public DistanceCuller culler;

        void OnEnable()
        {
            if (!culler) culler = FindAnyObjectByType<DistanceCuller>();
        }

        /// <summary>
        /// Sorts instances into those within the distance of the eye (first, in order) and the rest (after them).
        /// </summary>
        /// <returns>How many are near; near and far are filled from the start (far with the rest).</returns>
        public static int Split(Matrix4x4[] all, int start, int count, Vector3 eye, float distance,
                                Matrix4x4[] near, Matrix4x4[] far, out int farCount)
        {
            float limit = distance * distance;
            int n = 0, f = 0;
            for (int i = 0; i < count; i++)
            {
                var m = all[start + i];
                var d = new Vector3(m.m03, m.m13, m.m23) - eye;
                if (d.sqrMagnitude <= limit) near[n++] = m;
                else far[f++] = m;
            }
            farCount = f;
            return n;
        }

        Matrix4x4[] scratchNear = new Matrix4x4[PerDraw], scratchFar = new Matrix4x4[PerDraw];
        Camera cam;

        /// <summary>Stand-ins that cast no shadow are a few pixels tall beyond this and left out (m, scaled by DetailScale).</summary>
        const float SmallSeen = 1500f;

        readonly Plane[] sides = new Plane[6];
        Matrix4x4[] gathered = new Matrix4x4[PerDraw];
        int gatheredCount;

        /// <summary>Puts the far pieces of one batch that the camera can see into as few draws as possible, instead of one per cell.</summary>
        void Gather(Batch batch, Matrix4x4[] list, int count, int layer)
        {
            for (int from = 0; from < count;)
            {
                int take = Mathf.Min(count - from, PerDraw - gatheredCount);
                System.Array.Copy(list, from, gathered, gatheredCount, take);
                gatheredCount += take;
                from += take;
                if (gatheredCount == PerDraw) FlushGathered(batch, layer);
            }
        }

        void FlushGathered(Batch batch, int layer)
        {
            if (gatheredCount == 0) return;
            // Already picked by what the camera sees, so the box only has to be in front of it.
            var everywhere = new Cell { bounds = new Bounds(cam.transform.position, Vector3.one * 8000f) };
            Draw(batch, batch.farMesh, true, everywhere, gathered, 0, gatheredCount, layer);
            gatheredCount = 0;
        }

        void Draw(Batch batch, Mesh mesh, bool far, Cell cell, Matrix4x4[] list, int start, int count, int layer)
        {
            for (int sub = 0; sub < mesh.subMeshCount && sub < batch.materials.Length; sub++)
            {
                var material = batch.materials[sub];
                if (!material) continue;
                var rp = new RenderParams(material)
                {
                    worldBounds = cell.bounds,
                    shadowCastingMode = far && !batch.farCasts ? ShadowCastingMode.Off
                        : batch.shadows != null && sub < batch.shadows.Length ? batch.shadows[sub] : ShadowCastingMode.On,
                    receiveShadows = true,
                    layer = layer,
                };
                for (int s = start; s < start + count; s += PerDraw)
                    Graphics.RenderMeshInstanced(rp, mesh, sub, list, Mathf.Min(PerDraw, start + count - s), s);
            }
        }

        void LateUpdate()
        {
            if (batches == null) return;
            if (!cam) cam = Camera.main;
            int layer = gameObject.layer;
            float gone = SmallSeen * DistanceCuller.DetailScale;
            var seenFrom = cam ? cam.transform.position : Vector3.zero;
            if (cam) GeometryUtility.CalculateFrustumPlanes(cam, sides);
            foreach (var batch in batches)
            {
                if (batch == null || !batch.mesh || batch.cells == null || batch.materials == null) continue;
                bool gather = cam && batch.farMesh && !batch.farCasts;
                for (int c = 0; c < batch.cells.Length; c++)
                {
                    var cell = batch.cells[c];
                    if (cell.matrices == null || cell.matrices.Length == 0) continue;
                    var mesh = batch.mesh;
                    bool far = culler && cell.zone >= 0 && !culler.ShowsNear(cell.zone);
                    if (far)
                    {
                        if (!batch.farMesh) continue;
                        if (gather)
                        {
                            if (cell.bounds.SqrDistance(seenFrom) < gone * gone && GeometryUtility.TestPlanesAABB(sides, cell.bounds))
                                Gather(batch, cell.matrices, cell.matrices.Length, layer);
                            continue;
                        }
                        mesh = batch.farMesh;
                    }
                    else if (batch.splitDistance > 0f && batch.farMesh && cam)
                    {
                        // Within a near cell only what is close keeps the full model.
                        var eye = cam.transform.position;
                        float reach = batch.splitDistance * DistanceCuller.DetailScale;
                        for (int start = 0; start < cell.matrices.Length; start += PerDraw)
                        {
                            int n = Split(cell.matrices, start, Mathf.Min(PerDraw, cell.matrices.Length - start), eye, reach,
                                          scratchNear, scratchFar, out int f);
                            if (n > 0) Draw(batch, batch.mesh, false, cell, scratchNear, 0, n, layer);
                            if (f == 0) continue;
                            if (!gather) Draw(batch, batch.farMesh, true, cell, scratchFar, 0, f, layer);
                            else if (GeometryUtility.TestPlanesAABB(sides, cell.bounds)) Gather(batch, scratchFar, f, layer);
                        }
                        continue;
                    }
                    for (int sub = 0; sub < mesh.subMeshCount && sub < batch.materials.Length; sub++)
                    {
                        var material = batch.materials[sub];
                        if (!material) continue;
                        var rp = new RenderParams(material)
                        {
                            worldBounds = cell.bounds,
                            shadowCastingMode = far && !batch.farCasts ? ShadowCastingMode.Off
                                : batch.shadows != null && sub < batch.shadows.Length ? batch.shadows[sub] : ShadowCastingMode.On,
                            receiveShadows = true,
                            layer = layer,
                        };
                        for (int start = 0; start < cell.matrices.Length; start += PerDraw)
                            Graphics.RenderMeshInstanced(rp, mesh, sub, cell.matrices,
                                                         Mathf.Min(PerDraw, cell.matrices.Length - start), start);
                    }
                }
                if (gather) FlushGathered(batch, layer);
            }
        }
    }
}
