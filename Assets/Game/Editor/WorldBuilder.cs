using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>The mountain itself: snow chunks, forest, rocks, piste markers and flags.</summary>
    static class WorldBuilder
    {
        const int CellsPerChunk = 24, Finer = 4;        // 4 m cells; 1 m in the snow park
        const float ChunkMetres = 96f;
        const int ChunksPerBlock = 2;                   // drawn together, a block this many chunks each way
        const int FarCells = 6;                         // 16 m cells, for ground seen from far off
        const float GroundDetail = 430f;                // m: beyond this the coarse ground is drawn
        const float Skirt = 5f;                         // m: hung under a block's edge, to hide the join
        const float MarkerCell = 96f, MarkersSeen = 420f;   // m: beyond that a 10 cm pole is lost in the haze
        static int ChunksX => Mathf.RoundToInt((MountainShape.Map.MaxX - MountainShape.Map.MinX) / ChunkMetres);
        static int ChunksZ => Mathf.RoundToInt((MountainShape.Map.MaxZ - MountainShape.Map.MinZ) / ChunkMetres);
        static float ChunkSizeX => (MountainShape.Map.MaxX - MountainShape.Map.MinX) / ChunksX;
        static float ChunkSizeZ => (MountainShape.Map.MaxZ - MountainShape.Map.MinZ) / ChunksZ;

        /// <summary>Adds the snow's own physics layer to the project the first time.</summary>
        static void EnsureTerrainLayer()
        {
            if (LayerMask.NameToLayer(SnowSurface.LayerName) >= 0) return;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var slot = layers.GetArrayElementAtIndex(i);
                if (slot.stringValue.Length > 0) continue;
                slot.stringValue = SnowSurface.LayerName;
                tags.ApplyModifiedProperties();
                return;
            }
        }

        /// <summary>The halfpipe and kickers need finer snow (1 m cells) than the 4 m mountain grid.</summary>
        static bool IsFine(int cx, int cz)
        {
            if (cx < 0 || cz < 0 || cx >= ChunksX || cz >= ChunksZ) return false;
            var map = MountainShape.Map;
            var chunk = new Rect(map.MinX + cx * ChunkSizeX, map.MinZ + cz * ChunkSizeZ, ChunkSizeX, ChunkSizeZ);
            return MountainShape.NeedsFineSnow(chunk);
        }

        /// <summary>Grid squares along a chunk: fine in the park, coarse beyond the boundary.</summary>
        static int CellsFor(int cx, int cz)
        {
            if (cx < 0 || cz < 0 || cx >= ChunksX || cz >= ChunksZ) return CellsPerChunk;
            if (IsFine(cx, cz)) return CellsPerChunk * Finer;
            var map = MountainShape.Map;
            float x = map.MinX + (cx + 0.5f) * ChunkSizeX, z = map.MinZ + (cz + 0.5f) * ChunkSizeZ;
            return map.EdgeDistance(x, z) > map.Boundary + ChunkMetres ? CellsPerChunk / 3 : CellsPerChunk;
        }

        /// <summary>An orange safety net all round the edge of the ski area.</summary>
        public static void BuildBoundary(Material net, Material post)
        {
            var parent = new GameObject("Boundary").transform;
            var map = MountainShape.Map;
            var heli = map.Heli;

            void AddSegment(Vector2 p0, Vector2 p1)
            {
                Vector3 a = MountainShape.OnSnow(p0), b = MountainShape.OnSnow(p1);
                var rail = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, net, Vector3.zero, Vector3.one);
                foreach (float height in new[] { 0.55f, 1.15f })
                {
                    var band = height > 1f ? rail : PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, net, Vector3.zero, Vector3.one);
                    band.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * height, Quaternion.LookRotation(b - a));
                    band.localScale = new Vector3(0.04f, 0.28f, Vector3.Distance(a, b));
                }
                var stake = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, post, Vector3.zero, new Vector3(0.1f, 1.5f, 0.1f));
                stake.position = a + Vector3.up * 0.7f;
            }

            var rings = new List<List<Vector2>>();
            float edge = map.Boundary + 1.5f;
            var rounds = map.Rounds;
            if (rounds.Length > 0)
                foreach (var centre in rounds)
                {
                    var ring = new List<Vector2>();
                    for (int i = 0; i < 960; i++)
                    {
                        float a = i * Mathf.PI * 2f / 960f;
                        ring.Add(centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * edge);
                    }
                    rings.Add(ring);
                }
            else
            {
                var ring = new List<Vector2>();
                foreach (var (from, to) in new[] { (new Vector2(-edge, -edge), new Vector2(edge, -edge)), (new Vector2(edge, -edge), new Vector2(edge, edge)),
                                                   (new Vector2(edge, edge), new Vector2(-edge, edge)), (new Vector2(-edge, edge), new Vector2(-edge, -edge)) })
                    for (int i = 0; i < 300; i++) ring.Add(Vector2.Lerp(from, to, i / 300f));
                rings.Add(ring);
            }

            for (int n = 0; n < rings.Count; n++)
            for (int i = 0; i < rings[n].Count; i++)
            {
                var p0 = rings[n][i];
                var p1 = rings[n][(i + 1) % rings[n].Count];
                // Keep the heli-ski outlet open so skiers descend freely back into the resort.
                if (heli != null && heli.SignedBoundaryDistance(p0.x, p0.y) < 0f && heli.SignedBoundaryDistance(p1.x, p1.y) < 0f)
                    continue;
                // And no net across the saddle, where one mountain's ground runs into the next's.
                bool across = false;
                for (int other = 0; other < rounds.Length; other++)
                    if (other != n && (p0 - rounds[other]).magnitude < map.Boundary && (p1 - rounds[other]).magnitude < map.Boundary)
                        across = true;
                if (across) continue;
                AddSegment(p0, p1);
            }

            if (heli != null)
            {
                var wedge = new List<Vector2>();
                float maxD = heli.Crest + 41.5f;
                float maxPhi = heli.Beta + 4f * Mathf.Deg2Rad;
                Vector2 WedgePoint(float d, float phi) =>
                    heli.Outlet + heli.Axis * (d * Mathf.Cos(phi)) + heli.Side * (d * Mathf.Sin(phi));
                for (int i = 0; i <= 140; i++) wedge.Add(WedgePoint(maxD * i / 140f, -maxPhi));
                for (int i = 1; i <= 90; i++) wedge.Add(WedgePoint(maxD, Mathf.Lerp(-maxPhi, maxPhi, i / 90f)));
                for (int i = 1; i <= 140; i++) wedge.Add(WedgePoint(maxD * (1f - i / 140f), maxPhi));

                for (int i = 0; i + 1 < wedge.Count; i++)
                {
                    if (map.InResort(wedge[i]) && map.InResort(wedge[i + 1])) continue;
                    AddSegment(wedge[i], wedge[i + 1]);
                }
            }
        }

        public static void BuildTerrain(string folder, Material snow, float textureTile)
        {
            EnsureTerrainLayer();
            var parent = new GameObject("Mountain").transform;
            var map = MountainShape.Map;
            float sizeX = ChunkSizeX, sizeZ = ChunkSizeZ;

            int[] Triangles(int cells)
            {
                int side = cells + 1, t = 0;
                var result = new int[cells * cells * 6];
                for (int r = 0; r < cells; r++)
                for (int c = 0; c < cells; c++)
                {
                    int i = r * side + c;
                    result[t++] = i; result[t++] = i + side; result[t++] = i + 1;
                    result[t++] = i + 1; result[t++] = i + side; result[t++] = i + side + 1;
                }
                return result;
            }

            // All the meshes live in one asset file. Every chunk keeps its own for the physics;
            // what is drawn is whole blocks of them, to cost a quarter of the draws.
            string path = $"{folder}/MountainChunks.asset";
            AssetDatabase.DeleteAsset(path);
            bool first = true;
            void Keep(Mesh kept)
            {
                if (first) AssetDatabase.CreateAsset(kept, path);
                else AssetDatabase.AddObjectToAsset(kept, path);
                first = false;
            }
            var blocks = new Dictionary<(int, int), (List<CombineInstance> chunks, bool played)>();
            var coarse = new Dictionary<(int, int), List<CombineInstance>>();
            var unused = new List<Mesh>();
            int snowLayer = LayerMask.NameToLayer(SnowSurface.LayerName);

            for (int cz = 0; cz < ChunksZ; cz++)
            for (int cx = 0; cx < ChunksX; cx++)
            {
                int cells = CellsFor(cx, cz);
                int side = cells + 1;
                float cellX = sizeX / cells, cellZ = sizeZ / cells;
                float x0 = map.MinX + cx * sizeX, z0 = map.MinZ + cz * sizeZ;
                var vertices = new Vector3[side * side];
                var normals = new Vector3[side * side];
                var uvs = new Vector2[side * side];
                var groom = new Vector2[side * side];       // where the piste machine has been
                for (int r = 0; r < side; r++)
                for (int c = 0; c < side; c++)
                {
                    float x = x0 + c * cellX, z = z0 + r * cellZ;
                    float y = MountainShape.Height(x, z);
                    // An edge beside a coarser chunk must follow its straight lines exactly,
                    // or cracks open between the two.
                    int along = r == 0 ? CellsFor(cx, cz - 1) : r == cells ? CellsFor(cx, cz + 1) : cells;
                    int across = c == 0 ? CellsFor(cx - 1, cz) : c == cells ? CellsFor(cx + 1, cz) : cells;
                    if (along < cells)
                    {
                        int every = cells / along;
                        int k = c / every * every;
                        if (k < cells) y = Mathf.Lerp(MountainShape.Height(x0 + k * cellX, z), MountainShape.Height(x0 + (k + every) * cellX, z), (c - k) / (float)every);
                    }
                    else if (across < cells)
                    {
                        int every = cells / across;
                        int k = r / every * every;
                        if (k < cells) y = Mathf.Lerp(MountainShape.Height(x, z0 + k * cellZ), MountainShape.Height(x, z0 + (k + every) * cellZ), (r - k) / (float)every);
                    }
                    int i = r * side + c;
                    vertices[i] = new Vector3(x, y, z);
                    normals[i] = MountainShape.Normal(x, z, cells > CellsPerChunk ? 0.5f : 1.5f);
                    uvs[i] = new Vector2(x, z) / textureTile;
                    groom[i] = MountainShape.Grooming(x, z);
                }

                var mesh = new Mesh { name = $"Chunk {cx} {cz}", vertices = vertices, normals = normals, uv = uvs, uv2 = groom, triangles = Triangles(cells) };
                mesh.RecalculateBounds();

                bool solid = cells >= CellsPerChunk;
                var key = (cx / ChunksPerBlock, cz / ChunksPerBlock);
                if (!blocks.TryGetValue(key, out var block)) block = (new List<CombineInstance>(), false);
                block.chunks.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.identity });
                blocks[key] = (block.chunks, block.played || solid);
                if (solid)
                {
                    if (!coarse.TryGetValue(key, out var plain)) coarse[key] = plain = new List<CombineInstance>();
                    var rough = CoarseChunk(x0, z0, sizeX, sizeZ, textureTile);
                    plain.Add(new CombineInstance { mesh = rough, transform = Matrix4x4.identity });
                    plain.Add(new CombineInstance { mesh = SkirtFor(rough, cx, cz), transform = Matrix4x4.identity });
                    var hung = SkirtFor(mesh, cx, cz);
                    block.chunks.Add(new CombineInstance { mesh = hung, transform = Matrix4x4.identity });
                    unused.Add(hung);
                }
                if (!solid) { unused.Add(mesh); continue; }

                Keep(mesh);
                var go = new GameObject(mesh.name) { layer = snowLayer };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            foreach (var pair in blocks)
            {
                var mesh = new Mesh { name = $"Ground {pair.Key.Item1} {pair.Key.Item2}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.chunks.ToArray(), true, false);
                mesh.RecalculateBounds();
                Keep(mesh);
                var go = new GameObject(mesh.name) { layer = snowLayer };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = snow;
                // Country nobody can get near casts no shadow anyone would see.
                if (!pair.Value.played) renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (!coarse.TryGetValue(pair.Key, out var plain)) continue;

                // The same block drawn with far fewer corners, for when it is a long way off. The
                // chunks of it that are coarse already (out past the boundary) are kept as they are.
                foreach (var chunk in pair.Value.chunks)
                    if (chunk.mesh.name != "Skirt" && chunk.mesh.vertexCount < (CellsPerChunk + 1) * (CellsPerChunk + 1)) plain.Add(chunk);
                var far = new Mesh { name = mesh.name + " far", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                far.CombineMeshes(plain.ToArray(), true, false);
                far.RecalculateBounds();
                Keep(far);
                var distant = new GameObject(far.name) { layer = snowLayer };
                distant.transform.SetParent(parent, false);
                distant.AddComponent<MeshFilter>().sharedMesh = far;
                var drawn = distant.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = snow;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                StaticMerger.Cull(mesh.bounds, new Renderer[] { renderer }, GroundDetail, new Renderer[] { drawn });
            }
            foreach (var list in coarse.Values)
                foreach (var chunk in list)
                    if (chunk.mesh && !AssetDatabase.Contains(chunk.mesh) && !unused.Contains(chunk.mesh)) Object.DestroyImmediate(chunk.mesh);
            foreach (var mesh in unused) Object.DestroyImmediate(mesh);
        }

        /// <summary>A chunk of snow with few corners.</summary>
        static Mesh CoarseChunk(float x0, float z0, float sizeX, float sizeZ, float textureTile)
        {
            const int side = FarCells + 1;
            var vertices = new Vector3[side * side];
            var normals = new Vector3[side * side];
            var uvs = new Vector2[side * side];
            var groom = new Vector2[side * side];
            var triangles = new List<int>();
            for (int r = 0; r < side; r++)
            for (int c = 0; c < side; c++)
            {
                float x = x0 + c * sizeX / FarCells, z = z0 + r * sizeZ / FarCells;
                int i = r * side + c;
                vertices[i] = new Vector3(x, MountainShape.Height(x, z), z);
                normals[i] = MountainShape.Normal(x, z, 4f);
                uvs[i] = new Vector2(x, z) / textureTile;
                groom[i] = MountainShape.Grooming(x, z);
            }
            for (int r = 0; r < FarCells; r++)
            for (int c = 0; c < FarCells; c++)
            {
                int i = r * side + c;
                triangles.AddRange(new[] { i, i + side, i + 1, i + 1, i + side, i + side + 1 });
            }
            var mesh = new Mesh { name = "Coarse", vertices = vertices, normals = normals, uv = uvs, uv2 = groom, triangles = triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A little curtain of snow hung from the sides of a chunk that lie on its block's edge,
        /// so that no sky shows through where finely and coarsely drawn blocks meet.
        /// </summary>
        static Mesh SkirtFor(Mesh chunk, int cx, int cz)
        {
            var from = chunk.vertices;
            var fromNormals = chunk.normals;
            var fromUvs = chunk.uv;
            var fromGroom = chunk.uv2;
            int side = Mathf.RoundToInt(Mathf.Sqrt(from.Length)), last = side - 1;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var groom = new List<Vector2>();
            var triangles = new List<int>();
            void Hang(int start, int step)
            {
                int first = vertices.Count;
                for (int k = 0; k < side; k++)
                {
                    int i = start + k * step;
                    foreach (float drop in new[] { 0f, Skirt })
                    {
                        vertices.Add(from[i] + Vector3.down * drop);
                        normals.Add(fromNormals[i]);
                        uvs.Add(fromUvs[i]);
                        groom.Add(fromGroom[i]);
                    }
                }
                for (int k = 0; k < last; k++)
                {
                    int a = first + k * 2, c = a + 1, b = a + 2, d = a + 3;
                    // Both ways round: a join may be looked at from either side.
                    triangles.AddRange(new[] { a, b, c, b, d, c, a, c, b, b, c, d });
                }
            }
            if (cx % ChunksPerBlock == 0) Hang(0, side);
            if (cx % ChunksPerBlock == ChunksPerBlock - 1) Hang(last, side);
            if (cz % ChunksPerBlock == 0) Hang(0, 1);
            if (cz % ChunksPerBlock == ChunksPerBlock - 1) Hang(last * side, 1);
            var mesh = new Mesh { name = "Skirt", vertices = vertices.ToArray(), normals = normals.ToArray(), uv = uvs.ToArray(), uv2 = groom.ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Whether a piste, lift or the village needs this ground.</summary>
        static bool Occupied(float x, float z)
        {
            MountainShape.PisteAt(x, z, out float onPiste);
            return onPiste > 0.02f || MountainShape.LiftCorridor(x, z) > 0.02f
                   || (new Vector2(x, z) - MountainShape.Map.Village).magnitude < MountainShape.Map.VillageRadius + 25f
                   || (new Vector2(x, z) - MountainShape.Map.Helipad).magnitude < 26f
                   || (new Vector2(x, z) - MountainShape.Map.HeliDrop).magnitude < 22f;
        }

        public static void BuildForest(string folder, Material bark, Material pine, Material snowCap)
        {
            plainPines.Clear();
            Mesh Pine(string name, float girth, float tallness, int shape)
            {
                var full = SaveMesh(folder, name, MakePineMesh(girth, tallness, shape));
                plainPines[full] = MakePineMesh(girth, tallness, shape, true);
                return full;
            }
            var kinds = new[] { Pine("PineTree", 1f, 1.12f, 1), Pine("PineSlim", 0.7f, 1.38f, 2), Pine("PineBroad", 1.2f, 0.9f, 3) };
            var parent = new GameObject("Trees").transform;
            var random = new System.Random(7);       // fixed seed: same forest every build
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            // A bell curve, so a clump is dense in the middle and ragged at the edges.
            float Spread() => (Range(-1f, 1f) + Range(-1f, 1f) + Range(-1f, 1f)) / 3f;

            int placed = 0;
            bool Plant(float x, float z, float scale, int kind)
            {
                var at = new Vector2(x, z);
                if (!MountainShape.Map.Treeline(x, z) || Occupied(x, z)) return false;
                if (!Occupancy.Free(at, 0.95f * scale)) return false;
                if (MountainShape.Normal(x, z).y < 0.72f) return false;      // too steep to hold a tree
                Occupancy.Claim(at, 0.95f * scale);

                var go = new GameObject("Tree");
                go.transform.SetParent(parent);
                // Stood on the lowest snow round the trunk, so on a slope the downhill side of
                // the foot is not left hanging over the snow.
                float footRadius = 0.3f * scale, ground = MountainShape.Height(x, z);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    ground = Mathf.Min(ground, MountainShape.Height(x + Mathf.Cos(a) * footRadius, z + Mathf.Sin(a) * footRadius));
                }
                go.transform.position = new Vector3(x, ground - 0.22f, z);
                go.transform.rotation = Quaternion.Euler(Range(-2.5f, 2.5f), Range(0f, 360f), Range(-2.5f, 2.5f));
                go.transform.localScale = new Vector3(scale * Range(0.9f, 1.1f), scale * Range(0.88f, 1.16f), scale * Range(0.9f, 1.1f));
                go.AddComponent<MeshFilter>().sharedMesh = kinds[kind];
                // Most carry snow on their tips; some have shed it.
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, pine, random.NextDouble() < 0.7 ? snowCap : pine };
                go.AddComponent<Obstacle>();
                var trunk = go.AddComponent<CapsuleCollider>();
                trunk.radius = 0.3f;
                trunk.height = 6f;
                trunk.center = new Vector3(0f, 3f, 0f);
                placed++;
                return true;
            }

            float reach = MountainShape.PlayEdge + 25f;
            float minX = -reach - MountainShape.Map.WestExtra, maxX = reach + MountainShape.Map.EastExtra;
            float minZ = -reach - MountainShape.Map.SouthExtra, maxZ = reach + MountainShape.Map.NorthExtra;
            // A wider map holds more wood.
            float wider = (maxX - minX) * (maxZ - minZ) / ((maxX + reach) * 2f * reach);
            // Woods: clumps of many trees, mostly one kind each, bigger and denser lower down.
            for (int clump = 0; clump < 6000 * wider && placed < 8200 * wider; clump++)
            {
                float cx = Range(minX, maxX), cz = Range(minZ, maxZ);
                float lushness = Mathf.PerlinNoise(cx * 0.0075f + 5.1f, cz * 0.0075f + 9.4f);
                if (lushness < 0.42f) continue;
                int trees = Mathf.RoundToInt(Mathf.Lerp(3f, 24f, Mathf.InverseLerp(0.42f, 0.75f, lushness)) * Range(0.6f, 1.3f));
                float radius = 4f + trees * 0.8f;
                int mainKind = random.Next(3);
                float stature = Range(0.8f, 1.15f);
                for (int i = 0; i < trees; i++)
                {
                    float dx = Spread(), dz = Spread();
                    float middle = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz) * 1.6f);
                    float size = stature * Mathf.Lerp(0.55f, 1.35f, middle) * Range(0.78f, 1.22f);
                    Plant(cx + dx * radius * 1.7f, cz + dz * radius * 1.7f, size,
                          random.NextDouble() < 0.78 ? mainKind : random.Next(3));
                }
            }
            // Loners and saplings between the woods.
            for (int i = 0; i < 5600 * wider && placed < 9000 * wider; i++)
                Plant(Range(minX, maxX), Range(minZ, maxZ), random.NextDouble() < 0.4 ? Range(0.28f, 0.55f) : Range(0.7f, 1.25f), random.Next(3));
        }

        public static void BuildRocks(string folder, Material stone)
        {
            var fallback = SaveMesh(folder, "Rock", MakeRockMesh());
            var scanned = RockModels.Load(folder);
            var rocks = scanned.Length > 0 ? scanned : new[] { fallback };
            var parent = new GameObject("Rocks").transform;
            var random = new System.Random(23);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            int placed = 0;
            float reach = MountainShape.PlayEdge - 30f;
            float minX = -reach - MountainShape.Map.WestExtra, maxX = reach + MountainShape.Map.EastExtra;
            float minZ = -reach - MountainShape.Map.SouthExtra, maxZ = reach + MountainShape.Map.NorthExtra;
            float wider = (maxX - minX) * (maxZ - minZ) / ((maxX + reach) * 2f * reach);
            for (int attempt = 0; attempt < 36000 * wider && placed < 760 * wider; attempt++)
            {
                float x = Range(minX, maxX), z = Range(minZ, maxZ);
                if (new Vector2(x - MountainShape.Map.Spawn.x, z - MountainShape.Map.Spawn.y).sqrMagnitude < 3600f) continue;
                // Outcrops: a large boulder with a few smaller ones tumbled beside it.
                int group = random.NextDouble() < 0.45 ? random.Next(2, 5) : 1;
                float size = Range(0.9f, 3f);
                for (int i = 0; i < group && placed < 640 * wider; i++)
                {
                    float s = i == 0 ? size : size * Range(0.25f, 0.55f);
                    var at = i == 0 ? new Vector2(x, z)
                        : new Vector2(x, z) + new Vector2(Range(-1f, 1f), Range(-1f, 1f)).normalized * (size * 1.5f + s);
                    if (Occupied(at.x, at.y) || !Occupancy.Free(at, s * 1.25f)) continue;
                    Occupancy.Claim(at, s * 1.25f);

                    var go = new GameObject("Rock");
                    go.transform.SetParent(parent);
                    // Bedded along the slope and sunk a little, so it grows out of the snow instead
                    // of sitting on it: set level on a slope, its downhill edge would hang in the air.
                    var slope = MountainShape.Normal(at.x, at.y);
                    go.transform.position = MountainShape.OnSnow(at) - slope * (s * 0.2f);
                    go.transform.rotation = Quaternion.FromToRotation(Vector3.up, slope)
                                            * Quaternion.Euler(Range(-10f, 10f), Range(0f, 360f), Range(-10f, 10f));
                    go.transform.localScale = new Vector3(s * Range(0.8f, 1.4f), s * Range(0.55f, 1f), s);
                    var rock = rocks[random.Next(rocks.Length)];
                    go.AddComponent<MeshFilter>().sharedMesh = rock;
                    go.AddComponent<MeshRenderer>().sharedMaterial = stone;
                    var collider = go.AddComponent<MeshCollider>();
                    collider.sharedMesh = rock;
                    collider.convex = true;
                    go.AddComponent<Obstacle>();
                    placed++;
                }
            }
        }

        /// <summary>Poles along both edges of every piste, coloured by run.</summary>
        public static void BuildPisteMarkers(string folder, Material[] colours, Material dark, Material paint)
        {
            var parent = new GameObject("Piste Markers").transform;
            var meshes = MarkerMeshes(folder, colours, dark, paint);
            var nearby = new Dictionary<(int, int), List<Renderer>>();
            for (int p = 0; p < MountainShape.Pistes.Length; p++)
            {
                var piste = MountainShape.Pistes[p];
                int grade = Mathf.Min((int)piste.Grade, colours.Length - 1);
                for (float distance = 40f; distance < piste.Length - 8f; distance += 20f)
                foreach (float edge in new[] { -1f, 1f })
                {
                    var centre = piste.PointAt(distance);
                    var d = piste.DirectionAt(distance);
                    var at = centre + new Vector2(d.y, -d.x) * (edge * (piste.HalfWidth - 2f));
                    // No poles in the middle of a crossing run.
                    int other = MountainShape.PisteAt(at.x, at.y, out float weight);
                    if (other >= 0 && other != p && weight > 0.97f) continue;
                    if (MountainShape.VillageGround(at.x, at.y) > 0.1f || MountainShape.LiftCorridor(at.x, at.y) > 0.9f) continue;
                    var root = new GameObject("Marker").transform;
                    root.SetParent(parent);
                    root.position = MountainShape.OnSnow(at);
                    Occupancy.Claim(at, 0.6f);
                    // Their sizes stay on record (the crowd walks round them); the pole is drawn in one.
                    Outline(root, "Cylinder", PoleAt, PoleSize);
                    Outline(root, "Cylinder", CapAt, CapSize);
                    root.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[grade];
                    var renderer = root.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = paint;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    var cell = (Mathf.FloorToInt(at.x / MarkerCell), Mathf.FloorToInt(at.y / MarkerCell));
                    if (!nearby.TryGetValue(cell, out var list)) nearby[cell] = list = new List<Renderer>();
                    list.Add(renderer);
                }
            }
            foreach (var list in nearby.Values) StaticMerger.Cull(list, MarkersSeen);
        }

        static readonly Vector3 PoleAt = new(0f, 0.6f, 0f), PoleSize = new(0.1f, 0.65f, 0.1f);
        static readonly Vector3 CapAt = new(0f, 1.3f, 0f), CapSize = new(0.12f, 0.1f, 0.12f);

        /// <summary>The size of a part with no picture of its own.</summary>
        static void Outline(Transform parent, string name, Vector3 at, Vector3 size)
        {
            var part = new GameObject(name).transform;
            part.SetParent(parent, false);
            part.localPosition = at;
            part.localScale = size;
        }

        /// <summary>
        /// One mesh for each colour of marker, pole and dark cap together. All of them share one
        /// material, painted from a little strip of colours.
        /// </summary>
        static Mesh[] MarkerMeshes(string folder, Material[] colours, Material dark, Material paint)
        {
            int count = colours.Length + 1;
            var strip = new Texture2D(count, 1, TextureFormat.RGBA32, false)
                { name = "MarkerColours", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            for (int i = 0; i < count; i++) strip.SetPixel(i, 0, (i < colours.Length ? colours[i] : dark).GetColor("_BaseColor"));
            strip.Apply();
            string path = $"{folder}/MarkerColours.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(strip, path);
            paint.SetTexture("_BaseMap", strip);

            var round = PostMesh(8);
            Mesh Painted(int colour)
            {
                var copy = Object.Instantiate(round);
                var uvs = new Vector2[copy.vertexCount];
                for (int i = 0; i < uvs.Length; i++) uvs[i] = new Vector2((colour + 0.5f) / count, 0.5f);
                copy.uv = uvs;
                return copy;
            }
            var result = new Mesh[colours.Length];
            var cap = Painted(colours.Length);
            for (int i = 0; i < colours.Length; i++)
            {
                var pole = Painted(i);
                var mesh = new Mesh();
                mesh.CombineMeshes(new[]
                {
                    new CombineInstance { mesh = pole, transform = Matrix4x4.TRS(PoleAt, Quaternion.identity, PoleSize) },
                    new CombineInstance { mesh = cap, transform = Matrix4x4.TRS(CapAt, Quaternion.identity, CapSize) }
                }, true, true);
                mesh.RecalculateBounds();
                result[i] = SaveMesh(folder, "Marker" + i, mesh);
                Object.DestroyImmediate(pole);
            }
            Object.DestroyImmediate(cap);
            Object.DestroyImmediate(round);
            return result;
        }

        /// <summary>Like Unity's cylinder (radius a half, from -1 to 1 high), with only so many sides.</summary>
        static Mesh PostMesh(int sides)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                foreach (float y in new[] { -1f, 1f })
                {
                    vertices.Add(out_ * 0.5f + Vector3.up * y);
                    normals.Add(out_);
                }
                if (i == 0) continue;
                int v = i * 2 - 2;
                triangles.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
            }
            foreach (float y in new[] { -1f, 1f })
            {
                int middle = vertices.Count;
                vertices.Add(Vector3.up * y);
                normals.Add(Vector3.up * y);
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    vertices.Add(new Vector3(Mathf.Cos(a) * 0.5f, y, Mathf.Sin(a) * 0.5f));
                    normals.Add(Vector3.up * y);
                    if (i == 0) continue;
                    triangles.AddRange(y > 0f ? new[] { middle, middle + i + 1, middle + i } : new[] { middle, middle + i, middle + i + 1 });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Slalom flags weaving down the first run.</summary>
        public static void BuildFlags(Material flag, Material pole)
        {
            var parent = new GameObject("Flags").transform;
            int index = 0;
            for (float distance = 55f; distance < 300f; distance += 24f, index++)
            {
                bool jump = false;
                foreach (var (piste, at_) in MountainShape.Kickers) jump |= piste == 0 && Mathf.Abs(distance - at_) < 22f;
                if (jump) continue;
                var along = MountainShape.PisteDirection(0, distance);
                var across = new Vector3(along.z, 0f, -along.x);
                var at = MountainShape.PistePoint(0, distance) + across * (Mathf.Sin(index * 1.4f) * 11f);
                var root = new GameObject("Flag").transform;
                root.SetParent(parent);
                root.position = new Vector3(at.x, MountainShape.Height(at.x, at.z), at.z);
                PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, pole, new Vector3(0f, 0.9f, 0f), new Vector3(0.08f, 0.9f, 0.08f));
                var cloth = PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, FlagCloth.Of(flag), new Vector3(0.35f, 1.55f, 0f), new Vector3(0.7f, 0.45f, 0.05f));
                cloth.GetComponent<MeshFilter>().sharedMesh = FlagCloth.Unit();
            }
        }

        static Mesh SaveMesh(string folder, string name, Mesh mesh)
        {
            string path = $"{folder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static readonly Dictionary<Mesh, Mesh> plainPines = new();

        /// <summary>The stand-in for a pine seen from far off, or the mesh itself if it has none.</summary>
        public static Mesh PlainPine(Mesh full) => plainPines.TryGetValue(full, out var plain) ? plain : full;

        /// <summary>
        /// A spruce: a tapering trunk, whorl on whorl of separate drooping boughs, each of its
        /// own length and turn, with snow lying on top of it, and a thin leading shoot. The
        /// distant one is a few ragged cones: from hundreds of metres it looks the same at a
        /// tenth of the triangles. <paramref name="seed"/> fixes the shape of each kind.
        /// </summary>
        static Mesh MakePineMesh(float girth, float tallness, int seed, bool distant = false)
        {
            // Each colour keeps its corners to itself, in one run: fusing woods copies the whole run of
            // corners a colour reaches across, so mixed together every tree was stored three times.
            var corners = new[] { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() };    // bark, needles, snow
            var random = new System.Random(seed * 131 + 17);
            float Range(float low, float high) => low + (float)random.NextDouble() * (high - low);

            // Corners shared by the triangles of one patch, each turned to show from above (or below).
            void Patch(int part, bool fromAbove, Vector3[] at, params int[] triples)
            {
                var list = corners[part];
                int start = list.Count;
                list.AddRange(at);
                for (int i = 0; i < triples.Length; i += 3)
                {
                    int a = triples[i], b = triples[i + 1], c = triples[i + 2];
                    if (Vector3.Cross(at[b] - at[a], at[c] - at[a]).y < 0f == fromAbove) (b, c) = (c, b);
                    parts[part].Add(start + a); parts[part].Add(start + b); parts[part].Add(start + c);
                }
            }
            Vector3 Ring(float angle, float radius, float height) => new(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            // A cone's flank, with a rim that rises and falls so it does not read as a cone.
            void Skirt(int part, float bottom, float top, float radius, int sides, float ragged, float turn)
            {
                var rim = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float out_ = 1f + (i % 2 == 0 ? ragged : -ragged) * Range(0.6f, 1f);
                    rim[i] = Ring(turn + i * Mathf.PI * 2f / sides, radius * out_, bottom + (i % 2 == 0 ? -0.22f : 0.18f) * ragged);
                }
                var at = new Vector3[sides + 1];
                rim.CopyTo(at, 0);
                at[sides] = new Vector3(0f, top, 0f);
                var triples = new int[sides * 3];
                for (int i = 0; i < sides; i++) { triples[i * 3] = i; triples[i * 3 + 1] = (i + 1) % sides; triples[i * 3 + 2] = sides; }
                Patch(part, true, at, triples);
            }

            float foot = 1.0f * tallness, crown = 6.9f * tallness, apexAt = crown + 0.9f * tallness;
            if (distant)
            {
                for (int tier = 0; tier < 3; tier++)
                {
                    float t = tier / 3f, from = Mathf.Lerp(foot * 0.8f, crown - 1.3f, t);
                    Skirt(1, from, from + (apexAt - foot) * 0.52f, Mathf.Lerp(1.45f, 0.75f, t) * girth, 7, 0.16f, tier * 0.7f);
                }
                Skirt(2, crown - 0.55f, apexAt + 0.05f, 0.42f * girth, 5, 0.2f, 0.3f);
            }
            else
            {
                // The trunk, thinning upward.
                for (int i = 0; i < 6; i++)
                {
                    float a1 = i * Mathf.PI / 3f, a2 = (i + 1) * Mathf.PI / 3f;
                    Vector3 low1 = Ring(a1, 0.24f * girth, 0f), low2 = Ring(a2, 0.24f * girth, 0f);
                    Vector3 high1 = Ring(a1, 0.07f * girth, crown), high2 = Ring(a2, 0.07f * girth, crown);
                    int v = corners[0].Count;
                    corners[0].Add(low1); corners[0].Add(low2); corners[0].Add(high2); corners[0].Add(high1);
                    parts[0].AddRange(new[] { v, v + 3, v + 1, v + 1, v + 3, v + 2 });
                }
                // A thin dark heart, so the sky does not show through the middle of the crown.
                Skirt(1, foot + 0.1f, crown * 0.74f, 0.92f * girth, 9, 0.28f, 0.2f);
                Skirt(1, crown * 0.45f, crown + 0.2f, 0.6f * girth, 7, 0.26f, 1.1f);

                const int Whorls = 8;
                for (int whorl = 0; whorl < Whorls; whorl++)
                {
                    float t = whorl / (Whorls - 1f);
                    int boughs = t > 0.6f ? 4 : 5;
                    float turn = whorl * 2.39996f;         // the golden angle: no boughs line up
                    for (int k = 0; k < boughs; k++)
                    {
                        float angle = turn + (k + Range(-0.22f, 0.22f)) * Mathf.PI * 2f / boughs;
                        float height = Mathf.Lerp(foot, crown - 0.15f, t) + Range(-0.22f, 0.22f);
                        float reach = Mathf.Lerp(1.75f, 0.42f, Mathf.Pow(t, 0.9f)) * girth * Range(0.78f, 1.16f);
                        float droop = reach * Mathf.Lerp(0.52f, 0.2f, t) * Range(0.75f, 1.25f);
                        var way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                        var side = new Vector3(-way.z, 0f, way.x);
                        var up = Vector3.up;

                        var root = up * (height + 0.34f * reach);
                        var spine = way * (reach * 0.55f) + up * (height - droop * 0.3f + 0.1f);
                        var left = way * (reach * 0.58f) + side * (reach * 0.37f) + up * (height - droop * 0.62f);
                        var right = way * (reach * 0.58f) - side * (reach * 0.37f) + up * (height - droop * 0.62f);
                        var tip = way * reach + up * (height - droop * 0.72f);

                        Patch(1, true, new[] { root, left, spine, right, tip }, 0, 1, 2, 0, 2, 3, 1, 4, 2, 2, 4, 3);
                        Patch(1, false, new[] { root, left, tip, right }, 0, 1, 2, 0, 2, 3);

                        // Snow settled along the bough, short of its fringes.
                        var cover = up * 0.075f;
                        var crest = spine + up * 0.13f;
                        var edgeL = Vector3.Lerp(root, left, 0.72f) + cover;
                        var edgeR = Vector3.Lerp(root, right, 0.72f) + cover;
                        var end = Vector3.Lerp(spine, tip, Range(0.3f, 0.65f)) + cover;
                        var head = root + cover;
                        Patch(2, true, new[] { head, edgeL, crest, edgeR, end }, 0, 1, 2, 0, 2, 3, 1, 4, 2, 2, 4, 3);
                    }
                }
                Skirt(1, crown - 0.35f, apexAt, 0.34f * girth, 6, 0.2f, 0.9f);
                Skirt(2, apexAt - 0.55f * tallness, apexAt + 0.12f, 0.15f * girth, 5, 0.18f, 0.1f);
            }

            var vertices = new List<Vector3>();
            for (int i = 0; i < 3; i++)
            {
                for (int k = 0; k < parts[i].Count; k++) parts[i][k] += vertices.Count;
                vertices.AddRange(corners[i]);
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A jagged boulder: a squashed octahedron with each corner pushed around.</summary>
        static Mesh MakeRockMesh()
        {
            var corners = new[]
            {
                new Vector3(1.1f, 0.1f, 0f), new Vector3(0.35f, -0.1f, 0.95f), new Vector3(-0.85f, 0.15f, 0.65f),
                new Vector3(-1f, -0.1f, -0.4f), new Vector3(0.2f, 0.1f, -1f), new Vector3(0.1f, 0.95f, 0.15f),
                new Vector3(0f, -0.6f, 0f)
            };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < 5; i++)
            foreach (var face in new[] { new[] { i, 5, (i + 1) % 5 }, new[] { (i + 1) % 5, 6, i } })
            foreach (int corner in face)
            {
                triangles.Add(vertices.Count);
                vertices.Add(corners[corner]);
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
