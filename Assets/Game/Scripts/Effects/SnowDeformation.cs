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
    /// the patch builds its undisturbed surface from the very same terrain triangles (read off
    /// the snow collider, which is the drawn mesh), so where nothing is pressed it lies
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
        // Mirrors WorldBuilder: 96 m chunks laid from the map's low corner, of 4 m squares, or of 1 m ones
        // round jumps and cliffs. The nodes lie 1 m apart, so both are followed exactly.
        const float ChunkMetres = 96f;
        public const int NodesPerChunk = 96;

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

        float PackDepthAt(float x, float z) => SnowConditions.PackDepth(MountainShape.Powder(x, z), Hardness);

        void SetupNodeGrid()
        {
            var map = MountainShape.Map;
            float width = map.MaxX - map.MinX, depthZ = map.MaxZ - map.MinZ;
            int chunksX = Mathf.Max(1, Mathf.RoundToInt(width / ChunkMetres));
            int chunksZ = Mathf.Max(1, Mathf.RoundToInt(depthZ / ChunkMetres));
            gridMinX = map.MinX;
            gridMinZ = map.MinZ;
            gridCellX = width / chunksX / NodesPerChunk;
            gridCellZ = depthZ / chunksZ / NodesPerChunk;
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
            lastAt = at;
            known = true;
        }

        void LateUpdate()
        {
            if (++qualityCheck >= 90)
            {
                qualityCheck = 0;
                if (WantedStep() != renderStep) BuildPatch();
            }
            Prefetch();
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

        int nodesI = int.MinValue, nodesJ;

        /// <summary>Fills terrain nodes that came into the window (a row of ~70 for every metre travelled).</summary>
        void UpdateNodes()
        {
            var origin = field.Origin;
            float extent = field.Extent;
            int i0 = Mathf.FloorToInt((origin.x - gridMinX) / gridCellX) - 1;
            int j0 = Mathf.FloorToInt((origin.y - gridMinZ) / gridCellZ) - 1;
            if (i0 == nodesI && j0 == nodesJ) return;
            nodesI = i0;
            nodesJ = j0;
            int i1 = Mathf.CeilToInt((origin.x + extent - gridMinX) / gridCellX) + 1;
            int j1 = Mathf.CeilToInt((origin.y + extent - gridMinZ) / gridCellZ) + 1;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int slot = (j & ringMask) * ring + (i & ringMask);
                if (nodeKeyI[slot] == i && nodeKeyJ[slot] == j) continue;
                nodeKeyI[slot] = i;
                nodeKeyJ[slot] = j;
                nodes[slot] = Node(i, j);
            }
            baseTex.SetPixels(nodes);
            baseTex.Apply(false, false);
        }

        /// <summary>
        /// One point of the terrain as drawn: height, normal and groom read off the snow collider's mesh
        /// (the same mesh the terrain draws), so a scene baked before the shape code last changed
        /// still matches. Falls back to the shape functions where there is no readable mesh.
        /// </summary>
        Color Node(int i, int j)
        {
            float x = gridMinX + i * gridCellX, z = gridMinZ + j * gridCellZ;
            int ci = Mathf.FloorToInt(i / (float)NodesPerChunk), cj = Mathf.FloorToInt(j / (float)NodesPerChunk);
            var chunk = ChunkAt(ci, cj);
            float h;
            if (chunk != null)
            {
                OnMesh(chunk.v, chunk.n, chunk.g, NodesPerChunk / chunk.finer, (i - ci * NodesPerChunk) / (float)chunk.finer,
                       (j - cj * NodesPerChunk) / (float)chunk.finer, out h, out var vn, out float vg);
                return new Color(h, vn.x, vn.z, vg);
            }
            h = MountainShape.Height(x, z);
            var n = MountainShape.Normal(x, z, 1.5f);
            return new Color(h, n.x, n.z, MountainShape.Grooming(x, z).y);
        }

        /// <summary>
        /// The readable copy of the terrain chunk under (ci, cj). Copying a chunk's mesh out takes a few milliseconds, so
        /// they are fetched ahead of the rider one frame at a time (see Prefetch) and this mostly finds one ready.
        /// </summary>
        MeshData ChunkAt(int ci, int cj)
        {
            if (chunks.TryGetValue((ci, cj), out var chunk)) return chunk;
            if (unfit.Contains((ci, cj))) return null;
            float x = gridMinX + (ci + 0.5f) * NodesPerChunk * gridCellX, z = gridMinZ + (cj + 0.5f) * NodesPerChunk * gridCellZ, h = MountainShape.Height(x, z);
            // A little inside the chunk, so that its own mesh answers and not the neighbour's.
            if (SnowSurface.Raycast(new Vector3(x + 0.05f, h + 40f, z + 0.05f), Vector3.down, out var hit, 80f)
                && hit.collider is MeshCollider mc && mc.sharedMesh && mc.sharedMesh.isReadable)
            {
                var mesh = mc.sharedMesh;
                var data = new MeshData { v = mesh.vertices, n = mesh.normals, g = mesh.uv2 };
                int cells = Mathf.RoundToInt(Mathf.Sqrt(data.v.Length)) - 1;
                data.finer = cells > 0 ? NodesPerChunk / cells : 0;
                // Only a whole chunk lying where this one should (not some other snow in the way).
                if (data.finer > 0 && cells * data.finer == NodesPerChunk && (cells + 1) * (cells + 1) == data.v.Length && data.n.Length == data.v.Length
                    && Mathf.Abs(data.v[0].x - (gridMinX + ci * NodesPerChunk * gridCellX)) < 0.05f
                    && Mathf.Abs(data.v[0].z - (gridMinZ + cj * NodesPerChunk * gridCellZ)) < 0.05f)
                    return chunks[(ci, cj)] = data;
            }
            unfit.Add((ci, cj));
            return null;
        }

        Vector3 lastAt;
        bool known;
        readonly System.Collections.Generic.HashSet<(int, int)> unfit = new();

        /// <summary>
        /// Gets the terrain chunks round the rider ready, one a frame, in the direction they are going: a chunk first met
        /// at speed cost a frame several times its length.
        /// </summary>
        void Prefetch()
        {
            if (!known || chunks.Count > 400) return;
            float chunkX = NodesPerChunk * gridCellX, chunkZ = NodesPerChunk * gridCellZ;
            int ci = Mathf.FloorToInt((lastAt.x - gridMinX) / chunkX), cj = Mathf.FloorToInt((lastAt.z - gridMinZ) / chunkZ);
            var ahead = lastAt - lastFetchAt;
            int di = ahead.x > 0.01f ? 1 : ahead.x < -0.01f ? -1 : 0, dj = ahead.z > 0.01f ? 1 : ahead.z < -0.01f ? -1 : 0;
            // Nearest first, and the way being travelled before the others.
            for (int ring = 0; ring <= 2; ring++)
            for (int b = 0; b < 25; b++)
            {
                int oi = b % 5 - 2, oj = b / 5 - 2;
                if (Mathf.Max(Mathf.Abs(oi), Mathf.Abs(oj)) != ring) continue;
                if (ring > 0 && (oi * di < 0 || oj * dj < 0) && ring > 1) continue;
                int i = ci + oi, j = cj + oj;
                if (chunks.ContainsKey((i, j)) || unfit.Contains((i, j))) continue;
                ChunkAt(i, j);
                lastFetchAt = lastAt;
                return;
            }
            lastFetchAt = lastAt;
        }

        Vector3 lastFetchAt;

        /// <summary>A chunk's surface at a place given in its own grid squares: straight across the triangle drawn there.</summary>
        public static void OnMesh(Vector3[] v, Vector3[] n, Vector2[] g, int cells, float u, float w, out float height, out Vector3 normal, out float groom)
        {
            int side = cells + 1, c = Mathf.Clamp((int)u, 0, cells - 1), r = Mathf.Clamp((int)w, 0, cells - 1);
            float s = u - c, t = w - r;
            int a = r * side + c, right = a + 1, up = a + side, far = up + 1;
            // Each square is cut from its upper left to its lower right corner (WorldBuilder lays them so).
            bool near = s + t <= 1f;
            int corner = near ? a : far, p = near ? right : up, q = near ? up : right;
            float kp = near ? s : 1f - s, kq = near ? t : 1f - t, k = 1f - kp - kq;
            height = v[corner].y * k + v[p].y * kp + v[q].y * kq;
            normal = (n[corner] * k + n[p] * kp + n[q] * kq).normalized;
            groom = g != null && g.Length == v.Length ? g[corner].y * k + g[p].y * kp + g[q].y * kq : 0f;
        }

        class MeshData { public Vector3[] v, n; public Vector2[] g; public int finer; }
        readonly System.Collections.Generic.Dictionary<(int, int), MeshData> chunks = new();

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
            chunks.Clear();
        }
    }
}
