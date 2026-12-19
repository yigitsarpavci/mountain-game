using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Builds real surrounding alpine mountain ranges (3–15 km) around the playable resort using
    /// domain-warped ridged multifractals, glacial valley carving, layered depth troughs and
    /// real massif geography (a high alpine amphitheatre with passes between its groups).
    ///
    /// Built as two LOD-friendly concentric rings (dense near/mid, coarse far), sharing one
    /// URP-fog-aware material (Mountain/DistantPeaks), zero colliders, and shadows disabled.
    /// </summary>
    static class FarRangeBuilder
    {
        // Inner/mid range: dense near the valley floor, crisp arêtes out to ~5.6 km past the map edge.
        const int NearAround = 720, NearRings = 56;
        const float NearStart = 420f, NearEnd = 5600f;

        // Outer skyline range: towering 3,000–4,200 m peaks out to ~13.2 km past the map edge (up to ~15 km).
        const int FarAround = 360, FarRings = 28;
        const float FarStart = 5000f, FarEnd = 13200f;

        // ------------------------------------------------------------------ real elevation data (editor-only)

        const string DemFolder = "Assets/Game/Editor/World/RealTerrain";
        const int DemSize = 1792;

        /// <summary>Vertical exaggeration of the real relief on top of the map's own altitude scale (tunable).</summary>
        const float Relief = 1.0f;

        /// <summary>
        /// A real-world heightmap (uint16 metres, row 0 = north, column 0 = west) with a box-filtered mip
        /// pyramid so coarse meshes do not alias the ridges. Loaded with File.ReadAllBytes: never at runtime.
        /// </summary>
        sealed class Dem
        {
            readonly List<float[]> levels = new();
            readonly float metresPerPixel, eastM, northM, altZero, scale;
            public float Offset;           // vertical shift so valley floors match the playable terrain

            public Dem(byte[] bytes, float metresPerPixel, float eastM, float northM, float altZero, float scale)
            {
                this.metresPerPixel = metresPerPixel;
                this.eastM = eastM;
                this.northM = northM;
                this.altZero = altZero;
                this.scale = scale;
                var top = new float[DemSize * DemSize];
                for (int i = 0; i < top.Length; i++) top[i] = bytes[i * 2] | (bytes[i * 2 + 1] << 8);
                levels.Add(top);
                int size = DemSize;
                while (size % 2 == 0 && levels.Count < 6)
                {
                    int half = size / 2;
                    var src = levels[levels.Count - 1];
                    var dst = new float[half * half];
                    for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                        dst[y * half + x] = (src[(2 * y) * size + 2 * x] + src[(2 * y) * size + 2 * x + 1]
                                           + src[(2 * y + 1) * size + 2 * x] + src[(2 * y + 1) * size + 2 * x + 1]) * 0.25f;
                    levels.Add(dst);
                    size = half;
                }
            }

            /// <summary>Real height in metres above sea level at a world point, from mip <paramref name="level"/>.</summary>
            public float Metres(float x, float z, int level)
            {
                level = Mathf.Clamp(level, 0, levels.Count - 1);
                int size = DemSize >> level;
                float step = 1f / (1 << level);
                // Pixel-centre coordinates in the full-resolution grid, then into the mip grid.
                float fx = (DemSize - 1) * 0.5f + (eastM + x) / metresPerPixel;
                float fy = (DemSize - 1) * 0.5f - (northM + z) / metresPerPixel;
                float gx = Mathf.Clamp((fx + 0.5f) * step - 0.5f, 0f, size - 1.001f);
                float gy = Mathf.Clamp((fy + 0.5f) * step - 0.5f, 0f, size - 1.001f);
                int x0 = (int)gx, y0 = (int)gy;
                float tx = gx - x0, ty = gy - y0;
                var h = levels[level];
                float a = Mathf.Lerp(h[y0 * size + x0], h[y0 * size + x0 + 1], tx);
                float b = Mathf.Lerp(h[(y0 + 1) * size + x0], h[(y0 + 1) * size + x0 + 1], tx);
                return Mathf.Lerp(a, b, ty);
            }

            /// <summary>World height (m) of the real terrain at a point, in the playable map's own vertical units.</summary>
            public float Y(float x, float z, int level) => (Metres(x, z, level) - altZero) * scale + Offset;

            /// <summary>1 well inside the data, fading to 0 across its last 2 km so missing data never makes a wall.</summary>
            public float Coverage(float x, float z)
            {
                float fx = (DemSize - 1) * 0.5f + (eastM + x) / metresPerPixel;
                float fy = (DemSize - 1) * 0.5f - (northM + z) / metresPerPixel;
                float edge = Mathf.Min(Mathf.Min(fx, DemSize - 1 - fx), Mathf.Min(fy, DemSize - 1 - fy)) * metresPerPixel;
                return TerrainNoise.Smooth01(edge / 2000f);
            }
        }

        static Dem dem;            // null when the data file is missing: the procedural ranges are used instead
        static int demLevel;       // mip level matching the ring being built

        /// <summary>Loads the real heightmap for a map and shifts it to sit on the playable terrain's valley floors.</summary>
        static void PrepareDem(MapDefinition map, Vector2 centre)
        {
            dem = null;
            string file = $"{DemFolder}/alps.height.bytes";
            if (!File.Exists(file)) { Debug.LogWarning($"[FarRangeBuilder] {file} missing: using procedural ranges"); return; }
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length != DemSize * DemSize * 2) { Debug.LogWarning($"[FarRangeBuilder] {file} has an unexpected size: using procedural ranges"); return; }

            // World origin <-> real place.
            // Alps: 20.8 m/px centred 45.88N 6.92E, Zirve at the centre (Mont Blanc ~6.8 km to the south-west).
            float mpp, east, north, relief;
            mpp = 20.8f; east = 0f; north = 0f; relief = Relief;

            float a0 = map.Altitude(0f);
            float perMetre = (map.Altitude(1000f) - a0) / 1000f;          // altitude metres per world metre
            float scale = (perMetre > 1e-3f ? 1f / perMetre : 1f) * relief;
            dem = new Dem(bytes, mpp, east, north, a0, scale);

            // Median difference between our valley floors and the real terrain just outside the edge.
            var diffs = new List<float>();
            for (int i = 0; i < 90; i++)
            {
                float angle = i * Mathf.PI * 2f / 90f;
                float cx = Mathf.Cos(angle), cz = Mathf.Sin(angle);
                float er = EdgeRadius(map, cx, cz);
                float foot = MountainShape.Height(centre.x + cx * (er - 2f), centre.y + cz * (er - 2f));
                float real = dem.Y(centre.x + cx * (er + 1500f), centre.y + cz * (er + 1500f), 2);
                diffs.Add(foot - real);
            }
            diffs.Sort();
            dem.Offset = diffs[diffs.Count / 2];
            Debug.Log($"[FarRangeBuilder] real elevation {file}: scale {scale:0.000}, offset {dem.Offset:0} m");
        }

        /// <summary>Distance from map centre to the map's rectangular edge along unit direction (cx, cz).</summary>
        static float EdgeRadius(MapDefinition map, float cx, float cz)
        {
            float halfX = (map.MaxX - map.MinX) * 0.5f;
            float halfZ = (map.MaxZ - map.MinZ) * 0.5f;
            return Mathf.Min(halfX / Mathf.Max(Mathf.Abs(cx), 1e-4f), halfZ / Mathf.Max(Mathf.Abs(cz), 1e-4f));
        }

        /// <summary>
        /// Continuous alpine elevation for the surrounding ranges at world (x, z), given its
        /// radial distance past the playable map's edge, compass angle, and the valley floor height
        /// at the edge. Produces sharp ridges, glacial cirques, valleys between chains, and tall
        /// skyline massifs.
        /// </summary>
        static float RangeHeight(float x, float z, float angle, float beyondEdge, float edgeFoot)
        {
            // Normalised progress across the near/mid range (0..1) and full 15 km depth (0..1).
            float tNear = TerrainNoise.Smooth01((beyondEdge - NearStart) / (NearEnd - NearStart));
            float tFull = Mathf.Clamp01((beyondEdge - NearStart) / (FarEnd - NearStart));

            // 1. Macro directional massif envelopes & valley openings (map-specific geography).
            float massifBoost;
            float valleyOpen = 0f;
            float baseFloor;
            // Zirve: 360-degree high alpine amphitheatre with distinct towering massifs
            // separated by dramatic glacial valley passes so the skyline breathes.
            float pass1 = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 42f) / 22f, 2f));
            float pass2 = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, -142f) / 20f, 2f));
            float pass3 = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 152f) / 18f, 2f));
            valleyOpen = Mathf.Clamp01(pass1 * 0.58f + pass2 * 0.45f + pass3 * 0.40f)
                       * (1f - TerrainNoise.Smooth01((beyondEdge - 5800f) / 4200f));

            float macroCluster = TerrainNoise.Fbm(Mathf.Cos(angle) * 1.9f + 24.3f, Mathf.Sin(angle) * 1.9f + 11.7f, 3) * 0.5f + 0.5f;
            massifBoost = Mathf.Lerp(0.68f, 1.38f, macroCluster) * (1f - valleyOpen * 0.48f);
            baseFloor = -520f;

            // 2. Layered depth troughs: carve a real valley between the foreground range (1.8–4.8 km)
            //    and the towering background skyline chain (6.5–13 km) so overlapping ridges read in depth.
            float troughWave = Mathf.Sin((beyondEdge - 1400f) * (Mathf.PI * 2f / 5400f)
                                         + TerrainNoise.SNoise(x * 0.00022f + 4.1f, z * 0.00022f + 17.8f) * 2.2f);
            float chainMask = 0.62f + 0.38f * Mathf.Clamp01(troughWave * 0.55f + 0.55f);
            // Far skyline rises progressively taller behind the foreground range so it clears the near crests.
            float skylineLift = Mathf.Lerp(0.66f, 1.28f, TerrainNoise.Smooth01((beyondEdge - 2400f) / 7600f));

            // 3. Domain-warped ridged multifractal + erosion-like glacial valley carving.
            float seed = 5.2f;
            float primaryRidge = TerrainNoise.WarpedRidged(x, z, 0.00034f, 5, 0.72f, 0.48f, seed);
            float secondarySpur = TerrainNoise.WarpedRidged(x, z, 0.00105f, 4, 0.54f, 0.52f, seed + 21.3f);
            float gullyCarve = TerrainNoise.WarpedRidged(x, z, 0.00072f, 3, 0.50f, 0.55f, seed + 43.9f);
            float massifSwell = TerrainNoise.Fbm(x * 0.00018f + 31.1f + seed, z * 0.00018f + 12.7f, 3) * 0.5f + 0.5f;

            // Combine into sharp alpine horns & arêtes above broad U-shaped glacial troughs.
            float eroded = TerrainNoise.ErosionShape(primaryRidge, gullyCarve);
            float sharpHorn = Mathf.Pow(primaryRidge, 1.65f);
            float fineDetail = (secondarySpur - 0.42f) * Mathf.Lerp(175f, 90f, tFull);

            // Height above valley floor: reaches +900..+1750 m above playable summits on major peaks.
            float peakHeight = (massifSwell * 390f + eroded * 960f + sharpHorn * 680f)
                             * massifBoost * chainMask * skylineLift
                             + fineDetail * massifBoost;

            // Suppress into valley floor inside open basins.
            peakHeight *= 1f - valleyOpen * 0.75f;

            // Smooth entry from the Beyond foothill skirt (no sharp cliff step at the join) and
            // clean drop-off at the outer horizon edge so the mesh skirt closes into the haze.
            float riseIn = TerrainNoise.Smooth01((beyondEdge - NearStart) / 1450f);
            float horizonFall = 1f - TerrainNoise.Smooth01((beyondEdge - (FarEnd - 1800f)) / 1800f);

            // Tuck the inner foot slightly below Beyond's outer edge so the two meshes meet seamlessly.
            float tuckedFoot = edgeFoot - 42f;
            float alpineY = baseFloor + peakHeight;
            if (dem != null)
            {
                // Real elevation (Mont Blanc massif); the procedural range only shows where the data ends.
                float real = dem.Y(x, z, demLevel);
                alpineY = Mathf.Lerp(alpineY, real, dem.Coverage(x, z));
            }
            float y = Mathf.Lerp(tuckedFoot, alpineY, riseIn);
            y = Mathf.Lerp(baseFloor - 360f, y, horizonFall);
            return y;
        }

        /// <summary>Reuses or creates the single fog-aware material for all distant mountain ranges.</summary>
        static Material GetOrCreateMaterial(string folder)
        {
            string path = $"{folder}/FarPeaks.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Mountain/DistantPeaks");
            if (!shader) shader = Shader.Find("Mountain/Surface");
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader)
            {
                mat.shader = shader;
            }

            // Map-appropriate alpine rock & snow palette.
            mat.SetColor("_SnowColor", new Color(0.93f, 0.96f, 1.0f, 1f));
            mat.SetColor("_RockColor", new Color(0.27f, 0.28f, 0.31f, 1f));
            mat.SetColor("_ShadowTint", new Color(0.63f, 0.76f, 0.98f, 1f));
            mat.SetFloat("_HazeHeight", -390f);
            mat.SetFloat("_HazeSpan", 480f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Mesh BuildRingMesh(string meshName, MapDefinition map, Vector2 centre,
                                  int around, int rings, float startDist, float endDist, float radialPower,
                                  float normalEps, float innerDrop)
        {
            var vertices = new Vector3[around * rings];
            var normals = new Vector3[around * rings];
            var triangles = new List<int>(around * (rings - 1) * 6);

            // Cache edge foot height per angular column so inner skirt tucks seamlessly under Beyond.
            var footHeights = new float[around];
            var edgeRadii = new float[around];
            var cosA = new float[around];
            var sinA = new float[around];
            for (int a = 0; a < around; a++)
            {
                float angle = a * Mathf.PI * 2f / around;
                float cx = Mathf.Cos(angle), cz = Mathf.Sin(angle);
                cosA[a] = cx;
                sinA[a] = cz;
                float er = EdgeRadius(map, cx, cz);
                edgeRadii[a] = er;
                float ex = centre.x + cx * (er - 2f);
                float ez = centre.y + cz * (er - 2f);
                footHeights[a] = MountainShape.Height(ex, ez);
            }

            float SampleAt(float x, float z)
            {
                float dx = x - centre.x, dz = z - centre.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float ang = Mathf.Atan2(dz, dx);
                if (ang < 0f) ang += Mathf.PI * 2f;
                float fa = ang / (Mathf.PI * 2f) * around;
                int a0 = (int)fa % around;
                int a1 = (a0 + 1) % around;
                float frac = fa - (int)fa;
                float er = Mathf.Lerp(edgeRadii[a0], edgeRadii[a1], frac);
                float foot = Mathf.Lerp(footHeights[a0], footHeights[a1], frac);
                return RangeHeight(x, z, ang, Mathf.Max(NearStart, d - er), foot);
            }

            for (int r = 0; r < rings; r++)
            {
                float t = r / (rings - 1f);
                float dist = Mathf.Lerp(startDist, endDist, Mathf.Pow(t, radialPower));
                // Gently tuck the very first ring down so there is never an edge gap against the inner tier.
                float skirtDrop = r == 0 ? innerDrop : 0f;
                for (int a = 0; a < around; a++)
                {
                    float angle = a * Mathf.PI * 2f / around;
                    float reach = edgeRadii[a] + dist;
                    float x = centre.x + cosA[a] * reach;
                    float z = centre.y + sinA[a] * reach;
                    float y = RangeHeight(x, z, angle, dist, footHeights[a]) - skirtDrop;
                    int idx = r * around + a;
                    vertices[idx] = new Vector3(x, y, z);

                    // Analytical central-difference normal from the continuous heightfield so even
                    // coarse outer skyline rings keep crisp sunlit arêtes and snow-vs-rock shading.
                    float hx0 = SampleAt(x - normalEps, z);
                    float hx1 = SampleAt(x + normalEps, z);
                    float hz0 = SampleAt(x, z - normalEps);
                    float hz1 = SampleAt(x, z + normalEps);
                    normals[idx] = new Vector3(hx0 - hx1, 2f * normalEps, hz0 - hz1).normalized;
                }
            }

            for (int r = 0; r < rings - 1; r++)
            for (int a = 0; a < around; a++)
            {
                int i = r * around + a;
                int j = r * around + (a + 1) % around;
                triangles.Add(i);
                triangles.Add(j);
                triangles.Add(i + around);
                triangles.Add(j);
                triangles.Add(j + around);
                triangles.Add(i + around);
            }

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = IndexFormat.UInt32,
                vertices = vertices,
                normals = normals,
                triangles = triangles.ToArray()
            };
            // Verify upward winding using the geometry normal of a sample mid-ring triangle.
            int sampleTri = (rings / 2) * around * 6;
            if (sampleTri + 2 < triangles.Count)
            {
                var v0 = vertices[triangles[sampleTri]];
                var v1 = vertices[triangles[sampleTri + 1]];
                var v2 = vertices[triangles[sampleTri + 2]];
                if (Vector3.Cross(v1 - v0, v2 - v0).y < 0f)
                {
                    var flipped = mesh.triangles;
                    System.Array.Reverse(flipped);
                    mesh.triangles = flipped;
                }
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Replaces any legacy Distant Peaks ring with the full multi-tier 3–15 km alpine ranges.
        /// Single material, no colliders, shadows off, URP fog enabled.
        /// </summary>
        public static void Build(string folder, Transform parent)
        {
            // Remove the legacy simple peak ring built earlier so our full alpine ranges own the skyline cleanly.
            var legacy = GameObject.Find("Distant Peaks");
            if (legacy) Object.DestroyImmediate(legacy);

            var map = MountainShape.Map;
            var centre = new Vector2((map.MinX + map.MaxX) * 0.5f, (map.MinZ + map.MaxZ) * 0.5f);
            var material = GetOrCreateMaterial(folder);

            PrepareDem(map, centre);
            demLevel = 2;       // ~90 m: matches the near ring's vertex spacing
            var nearMesh = BuildRingMesh("FarRangesNear", map, centre,
                                         NearAround, NearRings, NearStart, NearEnd, 1.45f, 32f, 22f);
            demLevel = 3;       // ~180 m for the coarse outer skyline
            var farMesh = BuildRingMesh("FarRangesOuter", map, centre,
                                        FarAround, FarRings, FarStart, FarEnd, 1.35f, 68f, 36f);

            string assetPath = $"{folder}/FarRanges.asset";
            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(nearMesh, assetPath);
            AssetDatabase.AddObjectToAsset(farMesh, assetPath);

            var root = new GameObject("Alpine Ranges").transform;
            root.SetParent(parent, false);

            void Attach(string name, Mesh mesh)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            Attach("Near Alpine Range", nearMesh);
            Attach("Outer Alpine Skyline", farMesh);
            dem = null;
        }
    }
}
