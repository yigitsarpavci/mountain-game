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
        const int OuterBlocks = 4;                      // and this many blocks each way beyond the ski area
        const float GroundDetail = 640f;                // m: beyond this the coarse ground is drawn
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
            if (map.EdgeDistance(x, z) <= map.Boundary + ChunkMetres) return CellsPerChunk;
            // Keep the heli-ski massif's outer faces crisp (8 m cells, visual only: no collider)
            // while distant outer flat chunks stay light (16 m cells). Both 12 and 6 divide 24
            // (and 6 divides 12) evenly so adjacent chunk edges stitch with zero cracks.
            if (map.Heli != null && map.Heli.MassifWeight(x, z) > 0.08f) return CellsPerChunk / 2;
            return CellsPerChunk / 4;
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
                // Nor round the valley in the middle of the peaks, which is open ground too.
                if (map.EdgeDistance(p0.x, p0.y) < map.Boundary && map.EdgeDistance(p1.x, p1.y) < map.Boundary) across = true;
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
                // Only reads the map, so the rows can be worked out side by side.
                System.Threading.Tasks.Parallel.For(0, side, r =>
                {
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
                    // Measured over about the square itself (the larger one on a shared edge): over less, the points
                    // along a sharp brow fall on its flat or its steep side by turns, and rock shows there as saw teeth.
                    float square = Mathf.Max(cellX, cellZ) * cells / Mathf.Min(cells, Mathf.Min(along, across));
                    groom[i] = MountainShape.Grooming(x, z);
                    // Groomed features keep their crisp lips; wild ground and its cliffs are measured wider.
                    normals[i] = MountainShape.Normal(x, z, square < 1.5f ? Mathf.Lerp(2f, 0.5f, groom[i].x * 4f) : square * 0.75f);
                    uvs[i] = new Vector2(x, z) / textureTile;
                }
                });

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

            // Country nobody can get near is coarse all over: it is drawn in far bigger pieces.
            var outer = new Dictionary<(int, int), (List<CombineInstance> chunks, bool played)>();
            foreach (var key in new List<(int, int)>(blocks.Keys))
            {
                if (blocks[key].played) continue;
                var big = (10000 + key.Item1 / OuterBlocks, 10000 + key.Item2 / OuterBlocks);
                if (!outer.TryGetValue(big, out var all)) outer[big] = all = (new List<CombineInstance>(), false);
                all.chunks.AddRange(blocks[key].chunks);
                blocks.Remove(key);
            }
            foreach (var pair in outer) blocks[pair.Key] = pair.Value;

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
                   || (new Vector2(x, z) - MountainShape.Map.SiteNear(new Vector2(x, z)).At).magnitude < MountainShape.Map.SiteNear(new Vector2(x, z)).Radius + 25f
                   || (new Vector2(x, z) - MountainShape.Map.Helipad).magnitude < 26f
                   || (new Vector2(x, z) - MountainShape.Map.HeliDrop).magnitude < 22f
                   || Cliffs.InClearZone(x, z);
        }

        /// <summary>Spruce meshes drawn instanced near the eye (TreeInstancer) instead of fused.</summary>
        public static bool IsInstancedTree(MeshRenderer renderer) =>
            renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh && instancedTrees.Contains(filter.sharedMesh);
        static readonly HashSet<Mesh> instancedTrees = new();

        public static void BuildForest(string folder, Material bark, Material pine, Material snowCap,
                                       Material needles = null, Material treeSnow = null)
        {
            plainPines.Clear();
            instancedTrees.Clear();
            // The Blender spruces (Models/Blender) when they are there; the built-in pines if not.
            bool modelled = needles && treeSnow && SpruceModels.Available;
            Mesh Pine(string name, string modelName, float girth, float tallness, int shape)
            {
                var model = modelled ? SpruceModels.Load(modelName) : null;
                var full = SaveMesh(folder, name, model ? model : MakePineMesh(girth, tallness, shape));
                // Far off, the Blender spruce's own sparse version (same sub-meshes and look);
                // the built-in cones only when it is missing.
                var farModel = model ? SpruceModels.Load(modelName + "Far") : null;
                plainPines[full] = farModel ? SaveMesh(folder, name + "Far", farModel) : MakePineMesh(girth, tallness, shape, true);
                if (model) instancedTrees.Add(full);
                return full;
            }
            var kinds = new[] { Pine("PineTree", "SpruceTree", 1f, 1.12f, 1), Pine("PineSlim", "SpruceSlim", 0.7f, 1.38f, 2),
                                Pine("PineBroad", "SpruceBroad", 1.2f, 0.9f, 3) };
            var parent = new GameObject("Trees").transform;
            var random = new System.Random(7);       // fixed seed: same forest every build
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            int placed = 0;
            bool Plant(float x, float z, float scale, int kind, float spacing = 0f)
            {
                var at = new Vector2(x, z);
                if (!MountainShape.Map.Treeline(x, z) || Occupied(x, z)) return false;
                if (!Occupancy.Free(at, Mathf.Max(0.95f * scale, spacing - 0.95f))) return false;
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
                bool snowy = random.NextDouble() < 0.7;
                go.AddComponent<MeshRenderer>().sharedMaterials = instancedTrees.Contains(kinds[kind])
                    ? new[] { bark, pine, snowy ? treeSnow : pine, needles }
                    : new[] { bark, pine, snowy ? snowCap : pine };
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
            // Trees thrown at random over the whole mountain and kept as thickly as the ground
            // there is wooded (ForestCover, which the map paints by too): packed close and tall in
            // the heart of a wood, further apart and younger at its ragged edge, the odd loner out
            // on the open snow. Each stand is mostly of one kind, changing slowly across the hill.
            int budget = Mathf.RoundToInt(11500f * wider);
            for (int attempt = 0; attempt < 520000 * wider && placed < budget; attempt++)
            {
                float x = Range(minX, maxX), z = Range(minZ, maxZ);
                if (!MountainShape.Map.Treeline(x, z)) continue;
                float d = ForestCover.At(x, z);
                double roll = random.NextDouble();
                bool loner = d < 0.05f && roll < 0.014;
                if (!loner && roll > d) continue;
                float stand = Mathf.PerlinNoise(x * 0.0047f + 71.3f, z * 0.0047f + 13.9f);
                int mainKind = stand < 0.42f ? 1 : stand < 0.6f ? 0 : 2;
                int kind = random.NextDouble() < 0.8 ? mainKind : random.Next(3);
                // Near the upper treeline trees stunt into wind-shaped subalpine krummholz.
                float krummholz = (!MountainShape.Map.Treeline(x, z - 45f) || !MountainShape.Map.Treeline(x + 45f, z)) ? 0.72f : 1f;
                float size = (loner ? Range(0.65f, 1.25f)
                            : random.NextDouble() < 0.3f * (1f - d) ? Range(0.32f, 0.62f)          // saplings at the edges
                            : Mathf.Lerp(0.72f, 1.28f, d) * Range(0.8f, 1.2f)) * krummholz;
                Plant(x, z, size, kind, loner ? 0f : Mathf.Lerp(6.8f, 2.8f, d));
            }
        }

        /// <summary>
        /// Felled spruce stumps with bark ridges, flared roots, growth-ring cut tops and drifted
        /// snow caps, scattered along wooded piste margins, the village woodline and forest glades.
        /// Placed under "Trees" after BuildRocks so existing tree and rock placements never shift,
        /// and culled past TreeDetail via PlainPine so distant frames pay zero triangles or draws.
        /// </summary>
        public static void BuildStumps(string folder, Material bark, Material snowCap,
                                       System.Func<string, Color, float, Material> makeMaterial)
        {
            var stumpCut = makeMaterial("StumpCut", Color.white, 0.08f);
            stumpCut.SetTexture("_BaseMap", MakeStumpRingTexture(folder));
            EditorUtility.SetDirty(stumpCut);

            (Mesh body, Mesh cut) Stump(string name, float radius, float height, int seed, float snow)
            {
                var (body, cut) = MakeStumpMesh(radius, height, seed, snow);
                var savedBody = SaveMesh(folder, name, body);
                var savedCut = SaveMesh(folder, name + "Cut", cut);
                // Stumps are low ground detail: drop them beyond TreeDetail so far forests stay lean.
                plainPines[savedBody] = null;
                plainPines[savedCut] = null;
                return (savedBody, savedCut);
            }
            var variants = new[]
            {
                Stump("TreeStumpA", 0.36f, 0.62f, 1, 0.62f),
                Stump("TreeStumpB", 0.30f, 0.72f, 2, 0.46f)
            };

            var existing = GameObject.Find("Trees");
            var parent = existing ? existing.transform : new GameObject("Trees").transform;
            var random = new System.Random(43);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            int placed = 0;
            bool Place(float x, float z, float scale)
            {
                var at = new Vector2(x, z);
                if (!MountainShape.Map.Treeline(x, z) || Occupied(x, z)) return false;
                if (!Occupancy.Free(at, 0.95f * scale)) return false;
                var slope = MountainShape.Normal(x, z);
                if (slope.y < 0.78f) return false;
                Occupancy.Claim(at, 0.95f * scale);

                var go = new GameObject("Tree Stump");
                go.transform.SetParent(parent);
                // Seated on the lowest snow around the root flare so downhill roots stay buried.
                float footRadius = 0.48f * scale, ground = MountainShape.Height(x, z);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    ground = Mathf.Min(ground, MountainShape.Height(x + Mathf.Cos(a) * footRadius, z + Mathf.Sin(a) * footRadius));
                }
                go.transform.position = new Vector3(x, ground - 0.04f, z);
                go.transform.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, slope), 0.25f)
                                        * Quaternion.Euler(Range(-3f, 3f), Range(0f, 360f), Range(-3f, 3f));
                go.transform.localScale = new Vector3(scale * Range(0.92f, 1.12f), scale * Range(0.85f, 1.18f), scale * Range(0.92f, 1.12f));
                var variant = variants[random.Next(variants.Length)];
                go.AddComponent<MeshFilter>().sharedMesh = variant.body;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, snowCap };
                var top = new GameObject("Cut Top");
                top.transform.SetParent(go.transform, false);
                top.AddComponent<MeshFilter>().sharedMesh = variant.cut;
                top.AddComponent<MeshRenderer>().sharedMaterial = stumpCut;
                go.AddComponent<Obstacle>();
                var collider = go.AddComponent<CapsuleCollider>();
                collider.radius = 0.36f;
                collider.height = 0.85f;
                collider.center = new Vector3(0f, 0.35f, 0f);
                placed++;
                return true;
            }

            // 1. Cleared run margins where trees were felled along wooded pistes.
            foreach (var piste in MountainShape.Pistes)
            {
                for (float s = 60f; s < piste.Length - 40f; s += 135f)
                {
                    var centre = piste.PointAt(s);
                    var dir = piste.DirectionAt(s);
                    var side = new Vector2(dir.y, -dir.x);
                    foreach (float sign in new[] { -1f, 1f })
                    {
                        if (random.NextDouble() > 0.45) continue;
                        var spot = centre + side * (sign * (piste.HalfWidth + Range(8f, 20f)));
                        Place(spot.x, spot.y, Range(0.85f, 1.3f));
                    }
                }
            }

            // 2. A few felled firewood stumps along the treeline edge outside the village.
            var map = MountainShape.Map;
            foreach (var site in map.Sites)
            for (int i = 0; i < 48; i++)
            {
                float a = Range(0f, Mathf.PI * 2f);
                float r = site.Radius + Range(26f, 52f);
                Place(site.At.x + Mathf.Cos(a) * r, site.At.y + Mathf.Sin(a) * r, Range(0.9f, 1.35f));
            }

            // 3. Natural scatter in forest glades across the playable area.
            float reach = MountainShape.PlayEdge + 15f;
            float minX = -reach - map.WestExtra, maxX = reach + map.EastExtra;
            float minZ = -reach - map.SouthExtra, maxZ = reach + map.NorthExtra;
            float wider = (maxX - minX) * (maxZ - minZ) / ((maxX + reach) * 2f * reach);
            int target = Mathf.RoundToInt(220f * wider);
            for (int attempt = 0; attempt < 2400 * wider && placed < target; attempt++)
                Place(Range(minX, maxX), Range(minZ, maxZ), Range(0.8f, 1.35f));
        }

        public static void BuildRocks(string folder, Material stone)
        {
            var fallback = SaveMesh(folder, "Rock", MakeRockMesh());
            var scanned = RockModels.Load(folder);
            var rocks = scanned.Length > 0 ? scanned : new[] { fallback };
            var parent = new GameObject("Rocks").transform;
            var random = new System.Random(23);
            var map = MountainShape.Map;
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            void SpawnRock(Vector2 at, float sx, float sy, float sz, float sinkFrac, bool withCollider, bool castShadows)
            {
                var slope = MountainShape.Normal(at.x, at.y);
                var go = new GameObject("Rock");
                go.transform.SetParent(parent);
                // Bedded along the slope and sunk deep enough that downhill edges never overhang air.
                go.transform.position = MountainShape.OnSnow(at) - slope * (sy * sinkFrac);
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, slope)
                                        * Quaternion.Euler(Range(-12f, 12f), Range(0f, 360f), Range(-12f, 12f));
                go.transform.localScale = new Vector3(sx, sy, sz);
                var rock = rocks[random.Next(rocks.Length)];
                go.AddComponent<MeshFilter>().sharedMesh = rock;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = stone;
                if (!castShadows) mr.shadowCastingMode = ShadowCastingMode.Off;
                if (withCollider)
                {
                    // Box fitted to the scan's bounds: the scans exceed PhysX's 256-polygon
                    // convex limit (warning spam on every scene load) and a static rock needs no hull.
                    var collider = go.AddComponent<BoxCollider>();
                    collider.center = rock.bounds.center;
                    collider.size = rock.bounds.size * 0.85f;
                    go.AddComponent<Obstacle>();
                }
            }

            int placed = 0;
            float reach = MountainShape.PlayEdge - 30f;
            float minX = -reach - map.WestExtra, maxX = reach + map.EastExtra;
            float minZ = -reach - map.SouthExtra, maxZ = reach + map.NorthExtra;
            float wider = (maxX - minX) * (maxZ - minZ) / ((maxX + reach) * 2f * reach);

            // 1. General alpine boulder & outcrop scatter across off-piste snow.
            int scatterLimit = Mathf.RoundToInt(780f * wider);
            for (int attempt = 0; attempt < 38000 * wider && placed < scatterLimit; attempt++)
            {
                float x = Range(minX, maxX), z = Range(minZ, maxZ);
                if (new Vector2(x - map.Spawn.x, z - map.Spawn.y).sqrMagnitude < 3600f) continue;
                int group = random.NextDouble() < 0.48 ? random.Next(2, 5) : 1;
                float size = Range(0.95f, 3.2f);
                for (int i = 0; i < group && placed < scatterLimit; i++)
                {
                    float s = i == 0 ? size : size * Range(0.25f, 0.55f);
                    var at = i == 0 ? new Vector2(x, z)
                        : new Vector2(x, z) + new Vector2(Range(-1f, 1f), Range(-1f, 1f)).normalized * (size * 1.5f + s);
                    if (Occupied(at.x, at.y) || !Occupancy.Free(at, s * 1.25f)) continue;
                    Occupancy.Claim(at, s * 1.25f);
                    float edge = map.EdgeDistance(at.x, at.y);
                    SpawnRock(at, s * Range(0.8f, 1.4f), s * Range(0.55f, 1f), s, 0.24f,
                              edge <= map.Boundary + 25f, edge <= map.Boundary + 60f);
                    placed++;
                }
            }

            // 2. Steep-face rock bands & cliff crags on steep mountain faces (horns, headwalls, couloir walls).
            int bandPlaced = 0, bandLimit = Mathf.RoundToInt(520f * wider);
            for (int attempt = 0; attempt < 34000 * wider && bandPlaced < bandLimit; attempt++)
            {
                float x = Range(minX, maxX), z = Range(minZ, maxZ);
                if (new Vector2(x - map.Spawn.x, z - map.Spawn.y).sqrMagnitude < 4200f) continue;
                var slope = MountainShape.Normal(x, z);
                if (slope.y > 0.81f) continue;      // only steep faces & cliff bands
                if (Occupied(x, z)) continue;

                // Place a layered rock-band rib: 2-5 wide crag slabs hugging the contour plus tumbled talus.
                var contour = new Vector2(-slope.z, slope.x);
                if (contour.sqrMagnitude < 1e-4f) continue;
                contour.Normalize();
                var downhill = new Vector2(slope.x, slope.z).normalized;
                int slabs = random.Next(2, 6);
                float baseSize = Range(2.2f, 5.4f);
                for (int i = 0; i < slabs && bandPlaced < bandLimit; i++)
                {
                    float along = (i - (slabs - 1) * 0.5f) * baseSize * Range(1.1f, 1.65f);
                    float drop = Range(-1.2f, 2.2f);
                    var at = new Vector2(x, z) + contour * along + downhill * drop;
                    float s = baseSize * (i == 0 ? 1f : Range(0.55f, 0.95f));
                    if (Occupied(at.x, at.y) || !Occupancy.Free(at, s * 1.15f)) continue;
                    Occupancy.Claim(at, s * 1.15f);
                    float edge = map.EdgeDistance(at.x, at.y);
                    SpawnRock(at, s * Range(1.1f, 1.75f), s * Range(0.65f, 1.15f), s * Range(0.85f, 1.35f),
                              0.32f, edge <= map.Boundary + 25f, edge <= map.Boundary + 60f);
                    bandPlaced++;
                }
            }

            // 3. Heli-ski massif crags: summit ridge rocks, sub-peak horns, couloir spines & outer rock faces.
            if (map.Heli != null)
            {
                var heli = map.Heli;
                int heliPlaced = 0;
                const int heliLimit = 360;
                for (int attempt = 0; attempt < 18000 && heliPlaced < heliLimit; attempt++)
                {
                    float ang = Range(0f, Mathf.PI * 2f);
                    float rad = Mathf.Sqrt(Range(0f, 1f)) * 960f;
                    var at = heli.PeakAt + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    if (at.x < map.MinX + 40f || at.x > map.MaxX - 40f || at.y < map.MinZ + 40f || at.y > map.MaxZ - 40f) continue;
                    // Keep the helicopter landing pad and approach completely clear.
                    if ((at - map.HeliDrop).sqrMagnitude < 40f * 40f) continue;
                    if (Occupied(at.x, at.y)) continue;

                    var slope = MountainShape.Normal(at.x, at.y);
                    bool onCrest = (at - heli.PeakAt).magnitude < 160f || (at - heli.NorthPeak).magnitude < 160f
                                   || (at - heli.SouthPeak).magnitude < 160f || (at - heli.EastButtress).magnitude < 170f;
                    if (!onCrest && slope.y > 0.80f) continue;

                    float edge = map.EdgeDistance(at.x, at.y);
                    bool playable = edge <= map.Boundary + 20f;
                    float s = playable ? Range(1.5f, 4.2f) : Range(3.2f, 8.8f);
                    if (!Occupancy.Free(at, s * 1.15f)) continue;
                    Occupancy.Claim(at, s * 1.15f);
                    SpawnRock(at, s * Range(1.0f, 1.6f), s * Range(0.7f, 1.25f), s * Range(0.85f, 1.4f),
                              0.34f, playable, playable);
                    heliPlaced++;
                }
            }

            // 4. Jumpable cliff rock walls (rock_face_01.fbx embedded into each cliff step + flanking buttresses).
            BuildCliffFaces(parent, folder, stone, rocks, random);
        }

        static void BuildCliffFaces(Transform parent, string folder, Material stone, Mesh[] boulders, System.Random random)
        {
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var cliffFaces = RockModels.LoadCliffFaces(folder);

            foreach (var cliff in Cliffs.Current)
            {
                var ice = IceWallBuilder.On(cliff);
                foreach (var (iceAt, iceHalf) in ice) IceWallBuilder.Build(parent, folder, cliff, iceAt, iceHalf, boulders, random);
                float faceSpan = Cliffs.FaceSpan(cliff);
                var faceForward = new Vector3(cliff.Direction.x, 0f, cliff.Direction.y);
                var baseRot = Quaternion.LookRotation(faceForward, Vector3.up);

                // Tiled rock_face_01 slabs across the cliff width, tilted slightly outward for a
                // vertical/overhanging rock wall while staying cleanly below the snow rollover lip.
                float spanWidth = cliff.HalfWidth * 2f + 4.5f;
                float panelW = Mathf.Clamp(cliff.Height * 1.15f, 7.5f, 15.5f);
                int panels = Mathf.Max(2, Mathf.CeilToInt(spanWidth / (panelW * 0.74f)));
                for (int i = 0; i < panels; i++)
                {
                    float u = Mathf.Lerp(-cliff.HalfWidth - 1.4f, cliff.HalfWidth + 1.4f, panels > 1 ? i / (float)(panels - 1) : 0.5f);
                    if (IceWallBuilder.Covers(ice, u, panelW * 0.22f)) continue;
                    var lipAt = Cliffs.LipPoint(cliff, u, 0.2f);
                    var footAt = Cliffs.LipPoint(cliff, u, faceSpan + 0.6f);
                    float lipY = MountainShape.Height(lipAt.x, lipAt.y);
                    float footY = MountainShape.Height(footAt.x, footAt.y);
                    float rockTop = lipY - 0.48f;
                    float rockBot = footY - 1.15f;
                    float rockH = Mathf.Max(3.0f, rockTop - rockBot);

                    var midXZ = Cliffs.LipPoint(cliff, u, faceSpan * 0.44f);
                    var pos = new Vector3(midXZ.x, (rockTop + rockBot) * 0.5f, midXZ.y)
                            + faceForward * Range(0.25f, 0.65f);
                    var rot = baseRot * Quaternion.Euler(Range(-10.5f, -5.5f), Range(-5.5f, 5.5f), Range(-3.5f, 3.5f));

                    var go = new GameObject("Cliff Face");
                    go.transform.SetParent(parent);
                    go.transform.SetPositionAndRotation(pos, rot);
                    if (cliffFaces.Length > 0)
                    {
                        var cliffFace = cliffFaces[random.Next(cliffFaces.Length)];
                        float depth = Mathf.Clamp(faceSpan * 1.15f + 1.5f, 3.2f, 6.8f);
                        go.transform.localScale = new Vector3(panelW * 0.55f, rockH * 0.52f, depth);
                        go.AddComponent<MeshFilter>().sharedMesh = cliffFace;
                    }
                    else
                    {
                        go.transform.localScale = new Vector3(panelW * 0.52f, rockH * 0.58f, faceSpan * 0.9f + 1.2f);
                        go.AddComponent<MeshFilter>().sharedMesh = boulders[random.Next(boulders.Length)];
                    }
                    go.AddComponent<MeshRenderer>().sharedMaterial = stone;
                }

                // Layered crag shelves embedded into the mid-lower face for bold 3D rock relief
                // (strictly below the takeoff lip, visual-only so jumpers never snag a convex hull).
                int crags = Mathf.Max(3, Mathf.RoundToInt(cliff.HalfWidth * 0.45f));
                for (int i = 0; i < crags; i++)
                {
                    float u = Mathf.Lerp(-cliff.HalfWidth * 0.92f, cliff.HalfWidth * 0.92f, crags > 1 ? i / (float)(crags - 1) : 0.5f)
                            + Range(-1.2f, 1.2f);
                    if (IceWallBuilder.Covers(ice, u, 1.5f)) continue;
                    var lipAt = Cliffs.LipPoint(cliff, u, 0.25f);
                    var footAt = Cliffs.LipPoint(cliff, u, faceSpan + 0.5f);
                    float lipY = MountainShape.Height(lipAt.x, lipAt.y);
                    float footY = MountainShape.Height(footAt.x, footAt.y);
                    float drop = Mathf.Max(2.5f, lipY - footY);
                    float y = Mathf.Lerp(footY + 0.4f, lipY - Mathf.Max(1.3f, drop * 0.28f), Range(0.15f, 0.85f));
                    var midXZ = Cliffs.LipPoint(cliff, u, faceSpan * Range(0.28f, 0.62f));
                    float s = Mathf.Clamp(drop * Range(0.20f, 0.34f), 1.4f, 4.8f);
                    var go = new GameObject("Cliff Crag");
                    go.transform.SetParent(parent);
                    go.transform.position = new Vector3(midXZ.x, y, midXZ.y);
                    go.transform.rotation = baseRot * Quaternion.Euler(Range(-14f, 14f), Range(0f, 360f), Range(-14f, 14f));
                    go.transform.localScale = new Vector3(s * Range(1.1f, 1.65f), s * Range(0.65f, 1.15f), s * Range(0.85f, 1.25f));
                    go.AddComponent<MeshFilter>().sharedMesh = boulders[random.Next(boulders.Length)];
                    go.AddComponent<MeshRenderer>().sharedMaterial = stone;
                }

                // Flanking solid boulder buttresses framing both ends of the cliff band so the
                // open rock_face_01 edges stay hidden from every side view.
                foreach (float side in new[] { -1f, 1f })
                {
                    int wings = cliff.Height >= 15f ? 5 : 3;
                    for (int w = 0; w < wings; w++)
                    {
                        float t = w / (float)Mathf.Max(1, wings - 1);
                        float u = side * (cliff.HalfWidth + 1.6f + t * (5.5f + cliff.Height * 0.26f));
                        float along = Mathf.Lerp(faceSpan * 0.35f, faceSpan + 1.8f, t) + Range(-0.9f, 0.9f);
                        var at = Cliffs.LipPoint(cliff, u, along);
                        float s = Mathf.Lerp(Mathf.Clamp(cliff.Height * 0.34f, 2.0f, 5.8f), 1.6f, t) * Range(0.85f, 1.2f);
                        var slope = MountainShape.Normal(at.x, at.y);
                        var go = new GameObject("Cliff Buttress");
                        go.transform.SetParent(parent);
                        go.transform.position = MountainShape.OnSnow(at) - slope * (s * 0.35f);
                        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, slope)
                                              * Quaternion.Euler(Range(-12f, 12f), Range(0f, 360f), Range(-12f, 12f));
                        go.transform.localScale = new Vector3(s * Range(1.1f, 1.55f), s * Range(0.75f, 1.25f), s * Range(0.95f, 1.35f));
                        var rock = boulders[random.Next(boulders.Length)];
                        go.AddComponent<MeshFilter>().sharedMesh = rock;
                        go.AddComponent<MeshRenderer>().sharedMaterial = stone;
                        if (Mathf.Abs(u) >= cliff.HalfWidth + 3.0f)
                        {
                            var col = go.AddComponent<BoxCollider>();
                            col.center = rock.bounds.center;
                            col.size = rock.bounds.size * 0.85f;
                            go.AddComponent<Obstacle>();
                        }
                    }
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
                    var at = centre + new Vector2(d.y, -d.x) * (edge * (piste.HalfWidthAt(distance) - 2f));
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

            // Orange warning poles lining the top brow of every jumpable cliff band.
            int orangeIdx = Mathf.Min(3, meshes.Length - 1);
            foreach (var cliff in Cliffs.Current)
            {
                float span = cliff.HalfWidth * 2f;
                int poles = Mathf.Max(4, Mathf.RoundToInt(span / 4.8f) + 1);
                for (int i = 0; i < poles; i++)
                {
                    float u = Mathf.Lerp(-cliff.HalfWidth - 0.8f, cliff.HalfWidth + 0.8f, i / (float)(poles - 1));
                    // Leave a clear central takeoff window framed by orange warning poles on both sides,
                    // with extra boundary poles at the outer edges of wider bands.
                    if (Mathf.Abs(u) < Mathf.Min(3.4f, cliff.HalfWidth * 0.34f)) continue;
                    var at = Cliffs.LipPoint(cliff, u, -2.0f);
                    var root = new GameObject("Cliff Warning Pole").transform;
                    root.SetParent(parent);
                    root.position = MountainShape.OnSnow(at);
                    root.localScale = new Vector3(1.15f, 1.28f, 1.15f);
                    Occupancy.Claim(at, 0.6f);
                    Outline(root, "Cylinder", PoleAt, PoleSize);
                    Outline(root, "Cylinder", CapAt, CapSize);
                    root.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[orangeIdx];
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
                // The trunk: root-flared where it meets the snow, smooth-shaded and thinning upward.
                const int trunkSides = 7;
                int trunkStart = corners[0].Count;
                float flareTop = Mathf.Min(0.95f * tallness, foot);
                for (int i = 0; i < trunkSides; i++)
                {
                    float a = i * Mathf.PI * 2f / trunkSides;
                    float rootLobe = 1f + 0.14f * Mathf.Cos(a * 3f + seed * 1.1f);
                    corners[0].Add(Ring(a, 0.34f * girth * rootLobe, 0f));
                }
                for (int i = 0; i < trunkSides; i++)
                    corners[0].Add(Ring(i * Mathf.PI * 2f / trunkSides, 0.22f * girth, flareTop));
                for (int i = 0; i < trunkSides; i++)
                    corners[0].Add(Ring(i * Mathf.PI * 2f / trunkSides, 0.07f * girth, crown));
                for (int band = 0; band < 2; band++)
                {
                    int lowRow = trunkStart + band * trunkSides;
                    int highRow = lowRow + trunkSides;
                    for (int i = 0; i < trunkSides; i++)
                    {
                        int next = (i + 1) % trunkSides;
                        int b0 = lowRow + i, b1 = lowRow + next, t0 = highRow + i, t1 = highRow + next;
                        parts[0].AddRange(new[] { b0, t0, b1, b1, t0, t1 });
                    }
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

        /// <summary>
        /// Procedural concentric growth-ring texture for sawn stump tops: warm heartwood fading
        /// to pale sapwood, wobbled annual latewood rings, radial drying checks and a dark bark rim.
        /// </summary>
        static Texture2D MakeStumpRingTexture(string folder)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "StumpRings",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var pixels = new Color[size * size];
            var heart = new Color(0.58f, 0.39f, 0.21f);
            var sap = new Color(0.77f, 0.62f, 0.42f);
            var late = new Color(0.35f, 0.21f, 0.10f);
            var rim = new Color(0.22f, 0.14f, 0.09f);
            var crack = new Color(0.14f, 0.08f, 0.05f);
            float[] checkAngles = { 0.42f, 2.38f, 4.12f, 5.52f };

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float dx = (u - 0.52f) * 2f, dy = (v - 0.48f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float warp = 0.042f * Mathf.Sin(ang * 3f + 0.7f)
                           + 0.026f * Mathf.Sin(ang * 5f - 1.2f)
                           + 0.015f * Mathf.Sin(ang * 8f + 2.1f)
                           + (Mathf.PerlinNoise(u * 5.5f + 3.1f, v * 5.5f + 7.4f) - 0.5f) * 0.06f;
                float rr = Mathf.Max(0f, r + warp);

                // Annual growth rings: wider near the pith, tighter toward the sapwood.
                float ringPos = rr * 13f + rr * rr * 4.5f;
                int ringIdx = Mathf.FloorToInt(ringPos);
                float frac = ringPos - ringIdx;
                float band = Mathf.SmoothStep(0.66f, 0.89f, frac) * (1f - Mathf.SmoothStep(0.90f, 1.0f, frac));
                float ringVar = 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(ringIdx * 12.9898f));

                Color c = Color.Lerp(heart, sap, Mathf.SmoothStep(0.28f, 0.78f, rr));
                c = Color.Lerp(c, late, band * ringVar * 0.78f);
                // Dark pith spot at the very centre.
                c = Color.Lerp(c, late, (1f - Mathf.SmoothStep(0f, 0.065f, rr)) * 0.7f);

                // Subtle medullary rays and fine saw-kerf texture across the cut face.
                float rays = (Mathf.PerlinNoise(Mathf.Cos(ang) * 9f + 11f, Mathf.Sin(ang) * 9f + 17f) - 0.5f) * 0.09f;
                float saw = Mathf.Sin((u * 0.85f + v * 0.52f) * 190f) * 0.022f;
                float grain = (Mathf.PerlinNoise(u * 38f + 2f, v * 38f + 5f) - 0.5f) * 0.06f;
                c *= 1f + rays + saw + grain;

                // Radial heartwood drying checks radiating part-way from centre.
                for (int k = 0; k < checkAngles.Length; k++)
                {
                    float delta = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, checkAngles[k] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    float arc = delta * Mathf.Max(rr, 0.06f);
                    float reach = k % 2 == 0 ? 0.76f : 0.54f;
                    float width = Mathf.Lerp(0.015f, 0.002f, Mathf.Clamp01(rr / reach));
                    if (rr < reach && arc < width)
                    {
                        float strength = (1f - arc / width) * (1f - Mathf.SmoothStep(reach * 0.7f, reach, rr));
                        c = Color.Lerp(c, crack, strength * 0.85f);
                    }
                }

                // Cambium and inner bark transition around the outer edge.
                c = Color.Lerp(c, rim, Mathf.SmoothStep(0.87f, 0.96f, rr));
                pixels[y * size + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            }
            texture.SetPixels(pixels);
            texture.Apply(true);
            string path = $"{folder}/StumpRings.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>
        /// A felled spruce stump split into two lean shared meshes: a UV-free body (bark ridges,
        /// buried buttress root flare, bark rim bevel and wind-drifted snow pillow) that matches
        /// pine vertex layout when merged, and a UV-mapped sawn cut top for the growth-ring texture.
        /// </summary>
        static (Mesh body, Mesh cut) MakeStumpMesh(float radius, float height, int seed, float snowCoverage)
        {
            var rng = new System.Random(seed * 97 + 13);
            float Range(float low, float high) => low + (float)rng.NextDouble() * (high - low);

            int rootCount = 5 + (seed & 1);
            var rootAngles = new float[rootCount];
            var rootStrength = new float[rootCount];
            for (int k = 0; k < rootCount; k++)
            {
                rootAngles[k] = (k + Range(-0.22f, 0.22f)) * (Mathf.PI * 2f / rootCount);
                rootStrength[k] = Range(0.75f, 1.25f);
            }
            float phaseA = Range(0f, Mathf.PI * 2f);
            float phaseB = Range(0f, Mathf.PI * 2f);
            float phaseC = Range(0f, Mathf.PI * 2f);
            float cutAngle = Range(0f, Mathf.PI * 2f);
            float cosCut = Mathf.Cos(cutAngle), sinCut = Mathf.Sin(cutAngle);
            const float tilt = 0.085f;
            const float yBase = -0.24f;

            float BarkRadius(float angle, float t)
            {
                float flare = Mathf.Pow(1f - Mathf.Clamp01(t / 0.78f), 2f);
                float roots = 0f;
                for (int k = 0; k < rootCount; k++)
                {
                    float d = Mathf.DeltaAngle(angle * Mathf.Rad2Deg, rootAngles[k] * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    roots += Mathf.Exp(-(d * d) / 0.14f) * rootStrength[k];
                }
                roots = Mathf.Min(1.35f, roots);
                float ridges = 0.068f * Mathf.Sin(angle * 8f + phaseA + t * 0.45f)
                             + 0.045f * Mathf.Sin(angle * 5f + phaseB - t * 0.3f)
                             + 0.025f * Mathf.Cos(angle * 11f + phaseC);
                float taper = Mathf.Lerp(1.05f, 0.93f, t);
                return radius * (taper + flare * (0.14f + 0.56f * roots) + ridges);
            }

            float CutY(float x, float z) => height + (x * cosCut + z * sinCut) * tilt;
            var cutNormal = new Vector3(-cosCut * tilt, 1f, -sinCut * tilt).normalized;

            var barkVerts = new List<Vector3>();
            var barkNorms = new List<Vector3>();
            var barkTris = new List<int>();
            var snowVerts = new List<Vector3>();
            var snowNorms = new List<Vector3>();
            var snowTris = new List<int>();
            var cutVerts = new List<Vector3>();
            var cutNorms = new List<Vector3>();
            var cutUvs = new List<Vector2>();
            var cutTris = new List<int>();

            static void ComputeSmoothNormals(List<Vector3> v, List<int> t, int startVert, int countVert, int startTri, List<Vector3> n)
            {
                var acc = new Vector3[countVert];
                for (int i = startTri; i < t.Count; i += 3)
                {
                    int a = t[i] - startVert, b = t[i + 1] - startVert, c = t[i + 2] - startVert;
                    if (a < 0 || b < 0 || c < 0 || a >= countVert || b >= countVert || c >= countVert) continue;
                    var fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    acc[a] += fn; acc[b] += fn; acc[c] += fn;
                }
                for (int i = 0; i < countVert; i++)
                    n[startVert + i] = acc[i].sqrMagnitude > 1e-10f ? acc[i].normalized : Vector3.up;
            }

            // ----- Body submesh 0: ridged bark wall with buttress root flare + cut-edge bark bevel -----
            const int sides = 16;
            int stride = sides + 1;
            float[] tRings = { 0f, 0.24f, 0.48f, 0.75f, 1f };
            for (int r = 0; r < tRings.Length; r++)
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float rad = BarkRadius(a, tRings[r]);
                float px = Mathf.Cos(a) * rad, pz = Mathf.Sin(a) * rad;
                float py = Mathf.Lerp(yBase, CutY(px, pz), tRings[r]);
                barkVerts.Add(new Vector3(px, py, pz));
                barkNorms.Add(Vector3.up);
            }
            for (int r = 0; r + 1 < tRings.Length; r++)
            for (int i = 0; i < sides; i++)
            {
                int b0 = r * stride + i, b1 = b0 + 1, t0 = b0 + stride, t1 = t0 + 1;
                barkTris.Add(b0); barkTris.Add(t0); barkTris.Add(b1);
                barkTris.Add(b1); barkTris.Add(t0); barkTris.Add(t1);
            }
            int wallVerts = barkVerts.Count;
            ComputeSmoothNormals(barkVerts, barkTris, 0, wallVerts, 0, barkNorms);
            for (int r = 0; r < tRings.Length; r++)
            {
                int first = r * stride, last = first + sides;
                barkNorms[first] = barkNorms[last] = (barkNorms[first] + barkNorms[last]).normalized;
            }

            // Crisp bark bevel framing the sawn wood top so the bark shows real thickness.
            int bevelStart = barkVerts.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float rOut = BarkRadius(a, 1f), rIn = rOut * 0.915f;
                var bn = Vector3.Lerp(new Vector3(ca, 0f, sa), cutNormal, 0.65f).normalized;
                float ox = ca * rOut, oz = sa * rOut, ix = ca * rIn, iz = sa * rIn;
                barkVerts.Add(new Vector3(ox, CutY(ox, oz), oz));
                barkNorms.Add(bn);
                barkVerts.Add(new Vector3(ix, CutY(ix, iz) + 0.009f, iz));
                barkNorms.Add(bn);
            }
            for (int i = 0; i < sides; i++)
            {
                int b0 = bevelStart + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                barkTris.Add(b0); barkTris.Add(t0); barkTris.Add(b1);
                barkTris.Add(b1); barkTris.Add(t0); barkTris.Add(t1);
            }

            // ----- Cut mesh: ring-textured sawn top -----
            float maxCutR = 0.01f;
            for (int i = 0; i < sides; i++)
                maxCutR = Mathf.Max(maxCutR, BarkRadius(i * Mathf.PI * 2f / sides, 1f) * 0.92f);
            cutVerts.Add(new Vector3(0f, CutY(0f, 0f) + 0.013f, 0f));
            cutNorms.Add(cutNormal);
            cutUvs.Add(new Vector2(0.5f, 0.5f));
            for (int ring = 0; ring < 2; ring++)
            {
                float frac = ring == 0 ? 0.52f : 1f;
                float lift = ring == 0 ? 0.011f : 0.009f;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    float rad = BarkRadius(a, 1f) * 0.92f * frac;
                    float px = Mathf.Cos(a) * rad, pz = Mathf.Sin(a) * rad;
                    cutVerts.Add(new Vector3(px, CutY(px, pz) + lift, pz));
                    cutNorms.Add(cutNormal);
                    cutUvs.Add(new Vector2(0.5f + px / maxCutR * 0.46f, 0.5f + pz / maxCutR * 0.46f));
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int in0 = 1 + i, in1 = 1 + next;
                int out0 = 1 + sides + i, out1 = 1 + sides + next;
                cutTris.Add(0); cutTris.Add(in1); cutTris.Add(in0);
                cutTris.Add(in0); cutTris.Add(in1); cutTris.Add(out1);
                cutTris.Add(in0); cutTris.Add(out1); cutTris.Add(out0);
            }

            // ----- Body submesh 1: wind-drifted sculpted snow cap resting on part of the cut top -----
            const int snowSides = 12;
            float snowAng = cutAngle + Range(-0.35f, 0.35f);
            var dir = new Vector2(Mathf.Cos(snowAng), Mathf.Sin(snowAng));
            var perp = new Vector2(-dir.y, dir.x);
            float shift = radius * Mathf.Lerp(0.42f, 0.24f, snowCoverage);
            float aLen = radius * Mathf.Lerp(0.62f, 0.80f, snowCoverage);
            float bWid = radius * Mathf.Lerp(0.84f, 0.98f, snowCoverage);
            float peak = Mathf.Lerp(0.11f, 0.16f, snowCoverage);

            Vector3 SnowPoint(float phi, float rho, bool tuckUnder)
            {
                float wobble = 1f + 0.09f * Mathf.Sin(phi * 3f + seed * 1.7f) + 0.05f * Mathf.Cos(phi * 5f - seed);
                var pt = dir * shift + dir * (Mathf.Cos(phi) * aLen * rho * wobble) + perp * (Mathf.Sin(phi) * bWid * rho * wobble);
                float dist = pt.magnitude;
                float sa = Mathf.Atan2(pt.y, pt.x);
                float rRim = BarkRadius(sa, 1f);
                float rimBlend = Mathf.SmoothStep(rRim * 0.82f, rRim * 0.98f, dist);
                float limit = rRim + (tuckUnder ? -0.01f : Mathf.Lerp(-0.02f, 0.036f, rho));
                if (dist > limit && dist > 1e-4f) pt *= limit / dist;
                float baseY = CutY(pt.x, pt.y) + 0.009f;
                float offsetY;
                if (tuckUnder) offsetY = Mathf.Lerp(-0.004f, -0.055f, rimBlend);
                else if (rho >= 0.999f) offsetY = Mathf.Lerp(-0.002f, -0.038f, rimBlend);
                else offsetY = peak * Mathf.Sqrt(Mathf.Max(0f, 1f - rho * rho));
                return new Vector3(pt.x, baseY + offsetY, pt.y);
            }

            snowVerts.Add(SnowPoint(0f, 0f, false));
            snowNorms.Add(Vector3.up);
            (float rho, bool tuck)[] snowRings = { (0.48f, false), (0.84f, false), (1f, false), (0.94f, true) };
            for (int r = 0; r < snowRings.Length; r++)
            for (int i = 0; i < snowSides; i++)
            {
                float phi = i * Mathf.PI * 2f / snowSides;
                snowVerts.Add(SnowPoint(phi, snowRings[r].rho, snowRings[r].tuck));
                snowNorms.Add(Vector3.up);
            }
            for (int i = 0; i < snowSides; i++)
            {
                int next = (i + 1) % snowSides;
                snowTris.Add(0); snowTris.Add(1 + next); snowTris.Add(1 + i);
            }
            for (int r = 0; r + 1 < snowRings.Length; r++)
            {
                int row0 = 1 + r * snowSides, row1 = row0 + snowSides;
                for (int i = 0; i < snowSides; i++)
                {
                    int next = (i + 1) % snowSides;
                    int in0 = row0 + i, in1 = row0 + next, out0 = row1 + i, out1 = row1 + next;
                    snowTris.Add(in0); snowTris.Add(in1); snowTris.Add(out1);
                    snowTris.Add(in0); snowTris.Add(out1); snowTris.Add(out0);
                }
            }
            ComputeSmoothNormals(snowVerts, snowTris, 0, snowVerts.Count, 0, snowNorms);

            // Body mesh (bark + snow): positions & normals only so merged pine cells add zero UV/tangent overhead.
            int snowOffset = barkVerts.Count;
            for (int k = 0; k < snowTris.Count; k++) snowTris[k] += snowOffset;
            var bodyVerts = new List<Vector3>(barkVerts.Count + snowVerts.Count);
            bodyVerts.AddRange(barkVerts);
            bodyVerts.AddRange(snowVerts);
            var bodyNorms = new List<Vector3>(bodyVerts.Count);
            bodyNorms.AddRange(barkNorms);
            bodyNorms.AddRange(snowNorms);
            var body = new Mesh();
            body.SetVertices(bodyVerts);
            body.SetNormals(bodyNorms);
            body.subMeshCount = 2;
            body.SetTriangles(barkTris, 0);
            body.SetTriangles(snowTris, 1);
            body.RecalculateBounds();

            var cut = new Mesh();
            cut.SetVertices(cutVerts);
            cut.SetNormals(cutNorms);
            cut.SetUVs(0, cutUvs);
            cut.SetTriangles(cutTris, 0);
            cut.RecalculateBounds();
            return (body, cut);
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
