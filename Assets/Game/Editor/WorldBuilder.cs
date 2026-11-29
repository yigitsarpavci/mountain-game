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

        /// <summary>The snow park needs finer snow than the rest: the halfpipe's walls are only a few metres.</summary>
        static bool IsFine(int cx, int cz)
        {
            if (cx < 0 || cz < 0 || cx >= ChunksX || cz >= ChunksZ) return false;
            var map = MountainShape.Map;
            var chunk = new Rect(map.MinX + cx * ChunkSizeX, map.MinZ + cz * ChunkSizeZ, ChunkSizeX, ChunkSizeZ);
            int park = map.ParkPiste;
            if (park < 0) return false;
            for (float r = MountainShape.PipeStart; r <= MountainShape.PipeEnd; r += 6f)
            {
                var at = MountainShape.Pistes[park].PointAt(r);
                var d = MountainShape.Pistes[park].DirectionAt(r);
                var across = new Vector2(d.y, -d.x) * MountainShape.PipeOuter;
                if (chunk.Contains(at) || chunk.Contains(at + across) || chunk.Contains(at - across)) return true;
            }
            return false;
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

            var ring = new List<Vector2>();
            float edge = map.Boundary + 1.5f;
            if (map.Id == MapId.Zirve)
                for (int i = 0; i < 960; i++)
                {
                    float a = i * Mathf.PI * 2f / 960f;
                    ring.Add(new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * edge);
                }
            else
                foreach (var (from, to) in new[] { (new Vector2(-edge, -edge), new Vector2(edge, -edge)), (new Vector2(edge, -edge), new Vector2(edge, edge)),
                                                   (new Vector2(edge, edge), new Vector2(-edge, edge)), (new Vector2(-edge, edge), new Vector2(-edge, -edge)) })
                    for (int i = 0; i < 300; i++) ring.Add(Vector2.Lerp(from, to, i / 300f));

            for (int i = 0; i < ring.Count; i++)
            {
                var p0 = ring[i];
                var p1 = ring[(i + 1) % ring.Count];
                // Keep the heli-ski outlet open so skiers descend freely back into the resort.
                if (heli != null && heli.SignedBoundaryDistance(p0.x, p0.y) < 0f && heli.SignedBoundaryDistance(p1.x, p1.y) < 0f)
                    continue;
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

                bool InsideResort(Vector2 p) =>
                    map.Id == MapId.Zirve ? p.magnitude < map.Boundary : Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) < map.Boundary;

                for (int i = 0; i + 1 < wedge.Count; i++)
                {
                    if (InsideResort(wedge[i]) && InsideResort(wedge[i + 1])) continue;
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

            // All chunks live in one asset file.
            string path = $"{folder}/MountainChunks.asset";
            AssetDatabase.DeleteAsset(path);
            bool first = true;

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
                if (first) AssetDatabase.CreateAsset(mesh, path);
                else AssetDatabase.AddObjectToAsset(mesh, path);
                first = false;

                var go = new GameObject(mesh.name) { layer = LayerMask.NameToLayer(SnowSurface.LayerName) };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = snow;
                if (cells >= CellsPerChunk) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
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
            var kinds = new[]
            {
                SaveMesh(folder, "PineTree", MakePineMesh(1f, 1f, 3)),
                SaveMesh(folder, "PineSlim", MakePineMesh(0.66f, 1.22f, 4)),
                SaveMesh(folder, "PineBroad", MakePineMesh(1.22f, 0.82f, 3))
            };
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
                go.transform.position = new Vector3(x, MountainShape.Height(x, z) - 0.28f, z);
                go.transform.rotation = Quaternion.Euler(Range(-2.5f, 2.5f), Range(0f, 360f), Range(-2.5f, 2.5f));
                go.transform.localScale = new Vector3(scale * Range(0.9f, 1.1f), scale * Range(0.88f, 1.16f), scale * Range(0.9f, 1.1f));
                go.AddComponent<MeshFilter>().sharedMesh = kinds[kind];
                // Most carry snow on their tips; some have shed it.
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, pine, random.NextDouble() < 0.7 ? snowCap : pine };
                go.AddComponent<Obstacle>();
                var trunk = go.AddComponent<CapsuleCollider>();
                trunk.radius = 0.3f;
                trunk.height = 4f;
                trunk.center = new Vector3(0f, 2f, 0f);
                placed++;
                return true;
            }

            float reach = MountainShape.PlayEdge + 25f;
            float maxX = reach + MountainShape.Map.EastExtra;
            // Woods: clumps of many trees, mostly one kind each, bigger and denser lower down.
            for (int clump = 0; clump < 4200 && placed < 5500; clump++)
            {
                float cx = Range(-reach, maxX), cz = Range(-reach, reach);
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
            for (int i = 0; i < 3900 && placed < 6300; i++)
                Plant(Range(-reach, maxX), Range(-reach, reach), random.NextDouble() < 0.4 ? Range(0.28f, 0.55f) : Range(0.7f, 1.25f), random.Next(3));
        }

        public static void BuildRocks(string folder, Material stone)
        {
            var rock = SaveMesh(folder, "Rock", MakeRockMesh());
            var parent = new GameObject("Rocks").transform;
            var random = new System.Random(23);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            int placed = 0;
            float reach = MountainShape.PlayEdge - 30f;
            float maxX = reach + MountainShape.Map.EastExtra;
            for (int attempt = 0; attempt < 26000 && placed < 430; attempt++)
            {
                float x = Range(-reach, maxX), z = Range(-reach, reach);
                if (new Vector2(x - MountainShape.Map.Spawn.x, z - MountainShape.Map.Spawn.y).sqrMagnitude < 3600f) continue;
                // Outcrops: a large boulder with a few smaller ones tumbled beside it.
                int group = random.NextDouble() < 0.45 ? random.Next(2, 5) : 1;
                float size = Range(0.9f, 3f);
                for (int i = 0; i < group && placed < 330; i++)
                {
                    float s = i == 0 ? size : size * Range(0.25f, 0.55f);
                    var at = i == 0 ? new Vector2(x, z)
                        : new Vector2(x, z) + new Vector2(Range(-1f, 1f), Range(-1f, 1f)).normalized * (size * 1.5f + s);
                    if (Occupied(at.x, at.y) || !Occupancy.Free(at, s * 1.25f)) continue;
                    Occupancy.Claim(at, s * 1.25f);

                    var go = new GameObject("Rock");
                    go.transform.SetParent(parent);
                    // Sunk a little, so it grows out of the snow instead of sitting on it.
                    go.transform.position = new Vector3(at.x, MountainShape.Height(at.x, at.y) - s * 0.18f, at.y);
                    go.transform.rotation = Quaternion.Euler(Range(-15f, 15f), Range(0f, 360f), Range(-15f, 15f));
                    go.transform.localScale = new Vector3(s * Range(0.8f, 1.4f), s * Range(0.55f, 1f), s);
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
        public static void BuildPisteMarkers(Material[] colours, Material dark)
        {
            var parent = new GameObject("Piste Markers").transform;
            for (int p = 0; p < MountainShape.Pistes.Length; p++)
            {
                var piste = MountainShape.Pistes[p];
                var colour = colours[Mathf.Min((int)piste.Grade, colours.Length - 1)];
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
                    PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, colour, new Vector3(0f, 0.6f, 0f), new Vector3(0.1f, 0.65f, 0.1f));
                    PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, dark, new Vector3(0f, 1.3f, 0f), new Vector3(0.12f, 0.1f, 0.12f));
                }
            }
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
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, flag, new Vector3(0.35f, 1.55f, 0f), new Vector3(0.7f, 0.45f, 0.05f));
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

        /// <summary>A low-polygon pine: trunk, three stacked cones and a snowy tip. Cheap enough for thousands.</summary>
        static Mesh MakePineMesh(float girth, float tallness, int tiers)
        {
            var vertices = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() };
            const int sides = 8;

            void Cone(int part, float bottom, float top, float bottomRadius, float topRadius)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 Ring(float angle, float radius, float y) => new(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                    int v = vertices.Count;
                    vertices.Add(Ring(a, bottomRadius, bottom));
                    vertices.Add(Ring(b, bottomRadius, bottom));
                    vertices.Add(Ring(b, topRadius, top));
                    vertices.Add(Ring(a, topRadius, top));
                    parts[part].AddRange(new[] { v, v + 3, v + 1, v + 1, v + 3, v + 2 });
                    int u = vertices.Count;     // underside, so the branches are not see-through
                    vertices.Add(Ring(a, bottomRadius, bottom));
                    vertices.Add(Ring(b, bottomRadius, bottom));
                    vertices.Add(new Vector3(0f, bottom + 0.15f, 0f));
                    parts[part].AddRange(new[] { u, u + 1, u + 2 });
                }
            }

            Cone(0, 0f, 1.6f * tallness, 0.26f * girth, 0.18f * girth);
            float foot = 1.1f * tallness, crown = 4.65f * tallness;
            for (int tier = 0; tier < tiers; tier++)
            {
                float t = tier / (float)tiers;
                float from = Mathf.Lerp(foot, crown - 0.9f, t);
                float to = from + (crown - foot) / tiers * 1.55f;
                Cone(1, from, Mathf.Min(to, crown + 0.1f), Mathf.Lerp(1.55f, 0.78f, t) * girth, Mathf.Lerp(0.34f, 0.28f, t) * girth);
            }
            Cone(2, crown, crown + 0.75f * tallness, 0.4f * girth, 0.02f);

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
