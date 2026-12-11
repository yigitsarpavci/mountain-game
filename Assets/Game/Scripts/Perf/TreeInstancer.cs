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
    [DefaultExecutionOrder(1000)]       // after DistanceCuller has decided what is near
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

        void LateUpdate()
        {
            if (batches == null) return;
            int layer = gameObject.layer;
            foreach (var batch in batches)
            {
                if (batch == null || !batch.mesh || batch.cells == null) continue;
                for (int c = 0; c < batch.cells.Length; c++)
                {
                    var cell = batch.cells[c];
                    if (cell.matrices == null || cell.matrices.Length == 0) continue;
                    if (culler && cell.zone >= 0 && !culler.ShowsNear(cell.zone)) continue;
                    for (int sub = 0; sub < batch.mesh.subMeshCount && sub < batch.materials.Length; sub++)
                    {
                        var material = batch.materials[sub];
                        if (!material) continue;
                        var rp = new RenderParams(material)
                        {
                            worldBounds = cell.bounds,
                            shadowCastingMode = batch.shadows != null && sub < batch.shadows.Length ? batch.shadows[sub] : ShadowCastingMode.On,
                            receiveShadows = true,
                            layer = layer,
                        };
                        for (int start = 0; start < cell.matrices.Length; start += PerDraw)
                            Graphics.RenderMeshInstanced(rp, batch.mesh, sub, cell.matrices,
                                                         Mathf.Min(PerDraw, cell.matrices.Length - start), start);
                    }
                }
            }
        }
    }
}
