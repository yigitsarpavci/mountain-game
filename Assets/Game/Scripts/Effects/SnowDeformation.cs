using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Deep powder that really gives way. Owns the <see cref="SnowDeformField"/> round the local rider
    /// (512 x 512 cells of 12.5 cm = 64 m), mirrors it into a half-float texture and draws it as a
    /// GPU-displaced grid patch with the terrain's own snow material (Mountain/Snow, _SNOW_PATCH).
    ///
    /// How it avoids fighting the terrain mesh (documented in Snow.shader / SnowDeform.hlsl):
    /// the patch builds its undisturbed surface from the very same 4 m terrain triangles (heights
    /// raycast off the snow collider, which is the drawn mesh), so where nothing is pressed it lies
    /// exactly on the terrain. The terrain discards itself where the snow is moved more than 3 mm; the
    /// patch draws only the triangles with moved snow in or beside them. Shadow, depth and depth-normals passes do the
    /// same, so the terrain casts no shadow over a trench it no longer draws. Deformation fades to 0
    /// over the last metres of the window, so there is no seam at the patch edge.
    /// </summary>
    [DefaultExecutionOrder(100)]    // after every SkiEffects / RemoteRider stamp of the frame
    public class SnowDeformation : MonoBehaviour
    {
        public const int Size = 512;
        public const float Cell = 0.125f;
        /// <summary>Deformation fades out over this many metres at the window edge.</summary>
        public const float EdgeFade = 5f;
        // Mirrors WorldBuilder: 96 m chunks of 24 cells (4 m) laid from the map's low corner.
        const float ChunkMetres = 96f;
        const int CellsPerChunk = 24;

        public static SnowDeformation Instance { get; private set; }
        /// <summary>The live field, or null when there is no local rider.</summary>
        public static SnowDeformField Field => Instance ? Instance.field : null;
        /// <summary>This instance's field.</summary>
        public SnowDeformField Deform => field;

        /// <summary>Snow hardness used for new pack-depth samples (set by the local rider's effects).</summary>
        public float Hardness = 0.5f;
        /// <summary>Current snowfall refill rate (m/s) slowly filling tracks during Snowing/Blizzard.</summary>
        public float SnowfallRefillRate;

        static readonly int TexId = Shader.PropertyToID("_SnowDeformTex");
        static readonly int BaseId = Shader.PropertyToID("_SnowDeformBase");
        static readonly int WindowId = Shader.PropertyToID("_SnowDeformWindow");
        static readonly int GridId = Shader.PropertyToID("_SnowDeformGrid");
        static readonly int BaseGridId = Shader.PropertyToID("_SnowDeformBaseGrid");
        static readonly int RingId = Shader.PropertyToID("_SnowDeformRing");
        static readonly int PatchId = Shader.PropertyToID("_SnowPatch");
        GlobalKeyword deformKeyword;
        bool keywordOn;

        SnowDeformField field;
        Texture2D deformTex, baseTex;
        Mesh patchMesh;
        Material patchMaterial;
        GameObject patch;
        MeshRenderer patchRenderer;
        int renderStep, qualityCheck;
        float followY;

        // Terrain node ring (heights, normals, groom) the patch rebuilds the drawn surface from.
        int ring, ringMask;
        int[] nodeKeyI, nodeKeyJ;
        Color[] nodes;
        float gridMinX, gridMinZ, gridCellX, gridCellZ;
        bool nodesDirty;
        int lazyUploads;

        /// <summary>The single field, made on first use by the local rider's effects.</summary>
        public static SnowDeformation Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("Snow Deformation");
            return go.AddComponent<SnowDeformation>();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            field = new SnowDeformField(Size, Cell, PackDepthAt);

            deformTex = new Texture2D(Size, Size, TextureFormat.RHalf, false, true)
            {
                name = "SnowDeform", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0
            };
            var raw = deformTex.GetRawTextureData<ushort>();
            for (int k = 0; k < raw.Length; k++) raw[k] = 0;
            deformTex.Apply(false, false);
            field.SetMirror(deformTex.GetRawTextureData<ushort>());

            deformKeyword = GlobalKeyword.Create("_SNOW_DEFORM");
            Shader.SetKeyword(deformKeyword, false);
            SetupNodeGrid();
            Shader.SetGlobalTexture(TexId, deformTex);
            Shader.SetGlobalTexture(BaseId, baseTex);
            Shader.SetGlobalVector(WindowId, Vector4.zero);
        }

        float PackDepthAt(float x, float z) => Uneven(x, z) ? 0f : SnowConditions.PackDepth(MountainShape.Powder(x, z), Hardness);

        readonly System.Collections.Generic.Dictionary<int, bool> finelyDrawn = new(), unevenSquare = new();

        /// <summary>
        /// Where the terrain is drawn finer than the grid the patch is laid on (cliffs, jumps, halfpipes) and the two differ,
        /// no marks are made: the patch would lie inside the rock, and the terrain cut away for it left holes through the world.
        /// </summary>
        bool Uneven(float x, float z)
        {
            var map = MountainShape.Map;
            int i = Mathf.FloorToInt((x - gridMinX) / gridCellX), j = Mathf.FloorToInt((z - gridMinZ) / gridCellZ);
            int ci = Mathf.FloorToInt(i / (float)CellsPerChunk), cj = Mathf.FloorToInt(j / (float)CellsPerChunk), chunk = cj * 4096 + ci;
            if (!finelyDrawn.TryGetValue(chunk, out bool fine))
            {
                float w = gridCellX * CellsPerChunk, h = gridCellZ * CellsPerChunk;
                finelyDrawn[chunk] = fine = MountainShape.NeedsFineSnow(new Rect(gridMinX + ci * w, gridMinZ + cj * h, w, h));
            }
            if (!fine) return false;
            int square = j * 65536 + i;
            if (unevenSquare.TryGetValue(square, out bool uneven)) return uneven;
            float x0 = gridMinX + i * gridCellX, z0 = gridMinZ + j * gridCellZ;
            float a = MountainShape.Height(x0, z0), b = MountainShape.Height(x0 + gridCellX, z0),
                  c = MountainShape.Height(x0, z0 + gridCellZ), d = MountainShape.Height(x0 + gridCellX, z0 + gridCellZ);
            for (int k = 0; k <= 4 && !uneven; k++)
            for (int l = 0; l <= 4 && !uneven; l++)
            {
                float u = k * 0.25f, v = l * 0.25f;
                float flat = u + v <= 1f ? a + u * (b - a) + v * (c - a) : d + (1f - u) * (c - d) + (1f - v) * (b - d);
                uneven = Mathf.Abs(flat - MountainShape.Height(x0 + u * gridCellX, z0 + v * gridCellZ)) > 0.03f;
            }
            return unevenSquare[square] = uneven;
        }

        void SetupNodeGrid()
        {
            var map = MountainShape.Map;
            float width = map.MaxX - map.MinX, depthZ = map.MaxZ - map.MinZ;
            int chunksX = Mathf.Max(1, Mathf.RoundToInt(width / ChunkMetres));
            int chunksZ = Mathf.Max(1, Mathf.RoundToInt(depthZ / ChunkMetres));
            gridMinX = map.MinX;
            gridMinZ = map.MinZ;
            gridCellX = width / chunksX / CellsPerChunk;
            gridCellZ = depthZ / chunksZ / CellsPerChunk;
            float need = Size * Cell / Mathf.Min(gridCellX, gridCellZ) + 4f;
            ring = Mathf.NextPowerOfTwo(Mathf.CeilToInt(need));
            ringMask = ring - 1;
            nodeKeyI = new int[ring * ring];
            nodeKeyJ = new int[ring * ring];
            for (int k = 0; k < nodeKeyI.Length; k++) nodeKeyI[k] = int.MinValue;
            nodes = new Color[ring * ring];
            baseTex = new Texture2D(ring, ring, TextureFormat.RGBAFloat, false, true)
            {
                name = "SnowDeformBase", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0
            };
        }

        void Start() => BuildPatch();

        int WantedStep()
        {
            bool light = Application.isMobilePlatform;
            return light || GameSettings.Quality == GameSettings.Graphics.Low ? 2 : 1;
        }

        /// <summary>The grid drawn over the field: one quad per cell (or per two on low quality).</summary>
        void BuildPatch()
        {
            renderStep = WantedStep();
            int quads = Size / renderStep, side = quads + 1;
            var vertices = new Vector3[side * side];
            var normals = new Vector3[side * side];
            for (int k = 0; k < normals.Length; k++) normals[k] = Vector3.up;
            float step = renderStep * Cell;
            for (int r = 0; r < side; r++)
            for (int c = 0; c < side; c++)
                vertices[r * side + c] = new Vector3(c * step, 0f, r * step);
            var triangles = new int[quads * quads * 6];
            int t = 0;
            for (int r = 0; r < quads; r++)
            for (int c = 0; c < quads; c++)
            {
                int i = r * side + c;
                triangles[t++] = i; triangles[t++] = i + side; triangles[t++] = i + 1;
                triangles[t++] = i + 1; triangles[t++] = i + side; triangles[t++] = i + side + 1;
            }
            if (patchMesh) Destroy(patchMesh);
            patchMesh = new Mesh { name = "Snow Deform Patch", indexFormat = side * side > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            patchMesh.vertices = vertices;
            patchMesh.normals = normals;
            patchMesh.triangles = triangles;
            float extent = Size * Cell;
            // The vertex shader sets the real height; the box only has to hold the ground round the rider.
            patchMesh.bounds = new Bounds(new Vector3(extent * 0.5f, 0f, extent * 0.5f), new Vector3(extent, 400f, extent));

            if (!patch)
            {
                patch = new GameObject("Snow Deform Patch");
                patch.transform.SetParent(transform, false);
                patch.AddComponent<MeshFilter>();
                patchRenderer = patch.AddComponent<MeshRenderer>();
                patchRenderer.shadowCastingMode = ShadowCastingMode.On;
                patchRenderer.receiveShadows = true;
                patchRenderer.lightProbeUsage = LightProbeUsage.Off;
                patchRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                patchMaterial = new Material(FindSnowMaterial()) { name = "Snow Deform Patch" };
                patchMaterial.SetFloat(PatchId, 1f);
                patchRenderer.sharedMaterial = patchMaterial;
                patchRenderer.enabled = false;
            }
            patch.GetComponent<MeshFilter>().sharedMesh = patchMesh;
        }

        /// <summary>The terrain's own snow material (scanned textures and all), found once.</summary>
        static Material FindSnowMaterial()
        {
            int layer = LayerMask.NameToLayer(SnowSurface.LayerName);
            Material any = null;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (!m || !m.shader || m.shader.name != "Mountain/Snow" || (m.HasProperty(PatchId) && m.GetFloat(PatchId) > 0.5f)) continue;
                if (r.gameObject.layer == layer) return m;
                any ??= m;
            }
            if (any) return any;
            var shader = Shader.Find("Mountain/Snow");
            return shader ? new Material(shader) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }

        /// <summary>Moves the window to centre on the rider (call before stamping each frame).</summary>
        public void Follow(Vector3 at)
        {
            field.Follow(at.x, at.z);
            followY = at.y;
        }

        void LateUpdate()
        {
            if (++qualityCheck >= 90)
            {
                qualityCheck = 0;
                if (WantedStep() != renderStep) BuildPatch();
            }
            if (SnowfallRefillRate > 0f && field.HasMarks)
                field.StepSnowfallRefill(SnowfallRefillRate, Time.deltaTime);
            if (field.Dirty && (field.Urgent || ++lazyUploads >= 4))
            {
                // A whole-texture upload (512 KB): stamps and scrolls go up at once, the slow refill every 4th frame.
                deformTex.Apply(false, false);
                field.Dirty = field.Urgent = false;
                lazyUploads = 0;
            }
            bool on = field.HasMarks;
            if (on) UpdateNodes();
            var origin = field.Origin;
            float extent = field.Extent;
            if (patch)
            {
                patch.transform.position = new Vector3(origin.x, followY, origin.y);
                patchRenderer.enabled = on;
            }
            Shader.SetGlobalVector(WindowId, new Vector4(origin.x, origin.y, 1f / extent, on ? 1f : 0f));
            Shader.SetGlobalVector(GridId, new Vector4(1f / Cell, Size, EdgeFade, extent));
            Shader.SetGlobalVector(BaseGridId, new Vector4(gridMinX, gridMinZ, 1f / gridCellX, 1f / gridCellZ));
            Shader.SetGlobalVector(RingId, new Vector4(ringMask, renderStep * Cell, 0f, 0f));
            if (on != keywordOn)
            {
                keywordOn = on;
                Shader.SetKeyword(deformKeyword, on);
            }
        }

        /// <summary>Fills terrain nodes that came into the window (a row of ~20 every 4 m travelled).</summary>
        void UpdateNodes()
        {
            var origin = field.Origin;
            float extent = field.Extent;
            int i0 = Mathf.FloorToInt((origin.x - gridMinX) / gridCellX) - 1;
            int j0 = Mathf.FloorToInt((origin.y - gridMinZ) / gridCellZ) - 1;
            int i1 = Mathf.CeilToInt((origin.x + extent - gridMinX) / gridCellX) + 1;
            int j1 = Mathf.CeilToInt((origin.y + extent - gridMinZ) / gridCellZ) + 1;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int slot = (j & ringMask) * ring + (i & ringMask);
                if (nodeKeyI[slot] == i && nodeKeyJ[slot] == j) continue;
                nodeKeyI[slot] = i;
                nodeKeyJ[slot] = j;
                nodes[slot] = Node(gridMinX + i * gridCellX, gridMinZ + j * gridCellZ);
                nodesDirty = true;
            }
            if (!nodesDirty) return;
            nodesDirty = false;
            baseTex.SetPixels(nodes);
            baseTex.Apply(false, false);
        }

        /// <summary>
        /// One terrain vertex as drawn: height, normal and groom read off the snow collider's mesh
        /// (the same mesh the terrain draws), so a scene baked before the shape code last changed
        /// still matches. Falls back to the shape functions where there is no readable mesh.
        /// </summary>
        Color Node(float x, float z)
        {
            float h = MountainShape.Height(x, z);
            var from = new Vector3(x + 0.002f, h + 40f, z + 0.002f);
            if (SnowSurface.Raycast(from, Vector3.down, out var hit, 80f))
            {
                h = hit.point.y;
                if (hit.collider is MeshCollider mc && mc.sharedMesh && TryVertex(mc.sharedMesh, hit.triangleIndex, x, z, out var vn, out float vg))
                    return new Color(h, vn.x, vn.z, vg);
            }
            var n = MountainShape.Normal(x, z, 1.5f);
            return new Color(h, n.x, n.z, MountainShape.Grooming(x, z).y);
        }

        class MeshData { public Vector3[] v, n; public Vector2[] g; public int[] t; }
        readonly System.Collections.Generic.Dictionary<Mesh, MeshData> meshes = new();

        /// <summary>Normal and groom of the hit triangle's corner nearest (x, z); mesh arrays are read once per chunk.</summary>
        bool TryVertex(Mesh mesh, int triangle, float x, float z, out Vector3 normal, out float groom)
        {
            normal = Vector3.up;
            groom = 0f;
            if (!meshes.TryGetValue(mesh, out var data))
            {
                data = null;
                if (mesh.isReadable)
                {
                    data = new MeshData { v = mesh.vertices, n = mesh.normals, g = mesh.uv2, t = mesh.triangles };
                    if (data.n.Length != data.v.Length) data = null;
                }
                meshes[mesh] = data;
            }
            if (data == null || triangle < 0 || triangle * 3 + 2 >= data.t.Length) return false;
            int best = -1;
            float bestD = float.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                int vi = data.t[triangle * 3 + k];
                float dx = data.v[vi].x - x, dz = data.v[vi].z - z, d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = vi; }
            }
            normal = data.n[best];
            groom = data.g.Length == data.v.Length ? data.g[best].y : 0f;
            return true;
        }

        /// <summary>Clears every mark (respawn, map change).</summary>
        public void ClearAll()
        {
            field.ClearAll();
            field.ResetPackCache();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            Shader.SetGlobalVector(WindowId, Vector4.zero);
            Shader.SetKeyword(deformKeyword, false);
            if (deformTex) Destroy(deformTex);
            if (baseTex) Destroy(baseTex);
            if (patchMesh) Destroy(patchMesh);
            if (patchMaterial) Destroy(patchMaterial);
            meshes.Clear();
        }
    }
}
