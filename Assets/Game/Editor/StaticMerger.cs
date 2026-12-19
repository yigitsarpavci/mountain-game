using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Fuses the pictures of things that never move into a few big meshes, one per material
    /// and square of ground, so thousands of objects cost a few hundred draws. Colliders
    /// and everything else on the objects stay where they are. The parts of things that do
    /// move are fused too, each moving piece into a mesh of its own.
    /// </summary>
    static class StaticMerger
    {
        const string BuiltIn = "Library/unity default resources";

        /// <summary>What is not drawn from far off; gathered while the scene is built.</summary>
        static readonly List<DistanceCuller.Zone> zones = new();
        static readonly HashSet<Renderer> zoned = new();
        static readonly Dictionary<string, (Mesh mesh, Material[] materials)> shared = new();
        static Mesh smallBall, smallCapsule;
        static readonly List<DistanceCuller.Stretch> stretches = new();

        /// <summary>Beyond the distance, one plain picture is drawn for all these far ones.</summary>
        public static void Stretch(Bounds bounds, float distance, List<Renderer> distant, List<Renderer> covers) =>
            stretches.Add(new DistanceCuller.Stretch { bounds = bounds, distance = distance, distant = distant.ToArray(), covers = covers.ToArray() });
        static string fusedPath, folderPath;
        static bool fusedSaved;

        /// <summary>Forgets the last map's zones and shared meshes. Call before building one.</summary>
        public static void Begin(string folder)
        {
            zones.Clear();
            stretches.Clear();
            zoned.Clear();
            shared.Clear();
            smallBall = smallCapsule = null;
            folderPath = folder;
            // Written beside the old file, which stays until the new map is saved (Keep): a build that stops halfway
            // used to leave the saved map without its helicopter, chairs and cabins.
            fusedPath = $"{folder}/Fused-new.asset";
            fusedSaved = false;
        }

        /// <summary>Puts this build's shared meshes in the place of the last one's. Call once the new map is saved; it keeps pointing at them.</summary>
        public static void Keep()
        {
            if (!fusedSaved || folderPath == null) return;
            AssetDatabase.SaveAssets();
            AssetDatabase.DeleteAsset($"{folderPath}/Fused.asset");
            string error = AssetDatabase.MoveAsset(fusedPath, $"{folderPath}/Fused.asset");
            if (!string.IsNullOrEmpty(error)) Debug.LogError($"Shared meshes stay in {fusedPath}: {error}");
        }

        /// <summary>Adds the object that does the distance culling, once everything is built.</summary>
        public static void Finish()
        {
            var culler = new GameObject("Distance Culler").AddComponent<DistanceCuller>();
            culler.zones = zones.ToArray();
            culler.stretches = stretches.ToArray();
            foreach (var instancer in Object.FindObjectsByType<TreeInstancer>(FindObjectsInactive.Include)) instancer.culler = culler;
            // Every material of the map exists by now, so this is where they get their final look.
            if (folderPath != null) VisualBuilder.DressMaterials(folderPath);
        }

        public static bool IsZoned(Renderer renderer) => zoned.Contains(renderer);

        /// <summary>Draw these only from within a distance of the box round them.</summary>
        public static void Cull(IReadOnlyList<Renderer> near, float distance)
        {
            if (near.Count == 0) return;
            var bounds = near[0].bounds;
            foreach (var renderer in near) bounds.Encapsulate(renderer.bounds);
            Cull(bounds, near, distance);
        }

        /// <returns>The zone's index in the DistanceCuller.</returns>
        public static int Cull(Bounds bounds, IReadOnlyList<Renderer> near, float distance, IReadOnlyList<Renderer> far = null)
        {
            var zone = new DistanceCuller.Zone { bounds = bounds, distance = distance, near = new Renderer[near.Count], far = new Renderer[far?.Count ?? 0] };
            for (int i = 0; i < near.Count; i++) { zone.near[i] = near[i]; zoned.Add(near[i]); }
            for (int i = 0; i < zone.far.Length; i++)
            {
                zone.far[i] = far[i];
                zoned.Add(far[i]);
                far[i].enabled = false;     // so the two are never drawn together, even before play
            }
            zones.Add(zone);
            return zones.Count - 1;
        }

        /// <summary>Whether a material's things need to cast shadows at all.</summary>
        static bool Casts(Material material) =>
            !material || material.shader.name != "Mountain/LampGlow"     // lamps and lit windows (the shader casts none)
                         && material.name != "Icicle";                   // too thin to leave a shadow anyone could see

        public static int Merge(string folder, string name, Transform root, float cellSize) =>
            Merge(folder, name, new[] { root }, cellSize);

        /// <param name="take">Which pictures to fuse; all of them if not given.</param>
        /// <param name="farMesh">A plainer stand-in for a mesh, drawn instead beyond farDistance.</param>
        /// <param name="made">Receives the new renderers.</param>
        /// <param name="shadowMinSize">Pieces whose box is smaller than this (diagonal, m) cast no shadow (with shadowProxy: leave out of the proxy).</param>
        /// <param name="instanceSplit">For instanced pieces with a far stand-in: each one switches to the stand-in beyond this
        /// distance from the eye (m, scaled by DetailScale), not a whole cell at a time. 0: by cell only.</param>
        /// <param name="instance">Which pictures to draw instanced near the eye (TreeInstancer) instead of
        /// fusing their near picture; their far stand-ins are fused all the same.</param>
        public static int Merge(string folder, string name, IReadOnlyList<Transform> roots, float cellSize,
                                System.Predicate<MeshRenderer> take = null, System.Func<Mesh, Mesh> farMesh = null,
                                float farDistance = 0f, List<Renderer> made = null, System.Predicate<MeshRenderer> instance = null,
                                bool farCasts = true, bool compress = false, bool shadowProxy = false, float shadowMinSize = 0f, bool instanceFar = false, float instanceSplit = 0f)
        {
            var groups = new Dictionary<(Material, int, int, ShadowCastingMode), List<CombineInstance>>();
            var plain = new Dictionary<(Material, int, int, ShadowCastingMode), List<CombineInstance>>();
            // The shadows of detailed things are cast by plainer copies that are always there (see shadowProxy).
            var proxies = new Dictionary<(Material, int, int, ShadowCastingMode), List<CombineInstance>>();
            var done = new List<MeshRenderer>();
            // Instanced: one batch per mesh and set of materials, its trees listed cell by cell.
            var batches = new Dictionary<string, (TreeInstancer.Batch batch, Dictionary<(int, int), List<Matrix4x4>> cells)>();
            var instancedBounds = new Dictionary<(int, int), Bounds>();
            foreach (var root in roots)
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    // Lettering uses its own material and font texture: leave it.
                    if (renderer.GetComponent<TextMesh>()) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    if (take != null && !take(renderer)) continue;
                    var at = renderer.bounds.center;
                    int cx = Mathf.FloorToInt(at.x / cellSize), cz = Mathf.FloorToInt(at.z / cellSize);
                    var materials = renderer.sharedMaterials;
                    var mesh = Slim(filter.sharedMesh, renderer.transform);
                    var far = farMesh?.Invoke(mesh);
                    bool instanced = instance != null && instance(renderer);
                    if (instanced)
                    {
                        string batchKey = mesh.GetEntityId().ToString();
                        foreach (var material in materials) batchKey += "/" + (material ? material.GetEntityId().ToString() : "-");
                        if (!batches.TryGetValue(batchKey, out var entry))
                        {
                            var shadows = new ShadowCastingMode[materials.Length];
                            for (int i = 0; i < materials.Length; i++)
                                shadows[i] = Casts(materials[i]) ? renderer.shadowCastingMode : ShadowCastingMode.Off;
                            batches[batchKey] = entry = (new TreeInstancer.Batch { mesh = mesh, materials = materials, shadows = shadows,
                                                                                   farMesh = instanceFar && far && far != mesh ? far : null, farCasts = farCasts,
                                                                                   splitDistance = instanceFar && far && far != mesh ? instanceSplit : 0f },
                                                         new Dictionary<(int, int), List<Matrix4x4>>());
                        }
                        if (!entry.cells.TryGetValue((cx, cz), out var list)) entry.cells[(cx, cz)] = list = new List<Matrix4x4>();
                        list.Add(renderer.transform.localToWorldMatrix);
                        if (instancedBounds.TryGetValue((cx, cz), out var cellBounds)) cellBounds.Encapsulate(renderer.bounds);
                        else cellBounds = renderer.bounds;
                        instancedBounds[(cx, cz)] = cellBounds;
                    }
                    for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                    {
                        if (mesh.GetIndexCount(sub) == 0) continue;
                        var shadow = Casts(materials[sub]) ? renderer.shadowCastingMode : ShadowCastingMode.Off;
                        var farShadow = farCasts ? shadow : ShadowCastingMode.Off;
                        if (shadowProxy && shadow != ShadowCastingMode.Off)
                        {
                            // The near and far pictures cast nothing; one plain copy casts for both.
                            var stand = far ? far : mesh;
                            if (stand && sub < stand.subMeshCount && stand.GetIndexCount(sub) > 0 && renderer.bounds.size.magnitude >= shadowMinSize)
                                Group(proxies, (materials[sub], cx, cz, ShadowCastingMode.ShadowsOnly))
                                    .Add(new CombineInstance { mesh = stand, subMeshIndex = sub, transform = renderer.transform.localToWorldMatrix });
                            shadow = farShadow = ShadowCastingMode.Off;
                        }
                        else if (!shadowProxy && shadowMinSize > 0f && renderer.bounds.size.magnitude < shadowMinSize)
                            shadow = farShadow = ShadowCastingMode.Off;      // too small to leave a shadow anyone could see
                        var key = (materials[sub], cx, cz, shadow);
                        var matrix = renderer.transform.localToWorldMatrix;
                        if (!instanced) Group(groups, key).Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = matrix });
                        // The stand-ins cast shadows too. A cell switches to them while much of it is
                        // still inside the shadows' reach (from the air above all), and whole woods'
                        // shadows went out and came back as cells changed over.
                        if (far && !(instanced && instanceFar) && sub < far.subMeshCount && far.GetIndexCount(sub) > 0)
                            Group(plain, (materials[sub], cx, cz, farShadow))
                                .Add(new CombineInstance { mesh = far, subMeshIndex = sub, transform = matrix });
                    }
                    done.Add(renderer);
                }

            var merged = new GameObject(name + " (merged)").transform;
            string path = $"{folder}/Merged-{name}.asset";
            AssetDatabase.DeleteAsset(path);
            bool first = true;
            var cells = new Dictionary<(int, int), (List<Renderer> near, List<Renderer> far)>();
            void Emit(Dictionary<(Material, int, int, ShadowCastingMode), List<CombineInstance>> from, bool isFar, bool proxy = false)
            {
                foreach (var pair in from)
                {
                    var mesh = new Mesh { name = $"{name}{(proxy ? " shadow" : isFar ? " far" : "")} {pair.Key.Item2} {pair.Key.Item3}", indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                    mesh.RecalculateBounds();
                    // Woods are most of what a download weighs. Their corners are packed to about
                    // a centimetre, which no one can see on a branch.
                    if (compress) MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
                    if (first) AssetDatabase.CreateAsset(mesh, path);
                    else AssetDatabase.AddObjectToAsset(mesh, path);
                    first = false;
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(merged, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = pair.Key.Item1;
                    mr.shadowCastingMode = pair.Key.Item4;
                    go.isStatic = true;
                    if (proxy) continue;        // always drawn into the shadow maps, whatever the distance
                    made?.Add(mr);
                    var cell = (pair.Key.Item2, pair.Key.Item3);
                    if (!cells.TryGetValue(cell, out var lists)) cells[cell] = lists = (new List<Renderer>(), new List<Renderer>());
                    (isFar ? lists.far : lists.near).Add(mr);
                }
            }
            Emit(groups, false);
            Emit(plain, true);
            Emit(proxies, false, true);

            foreach (var cell in instancedBounds.Keys)
                if (!cells.ContainsKey(cell)) cells[cell] = (new List<Renderer>(), new List<Renderer>());
            var zoneOf = new Dictionary<(int, int), int>();
            if (farMesh != null)
                foreach (var pair in cells)
                {
                    var (near, far) = pair.Value;
                    bool haveBounds = instancedBounds.TryGetValue(pair.Key, out var bounds);
                    foreach (var renderer in near)
                    {
                        if (haveBounds) bounds.Encapsulate(renderer.bounds);
                        else { bounds = renderer.bounds; haveBounds = true; }
                    }
                    if (!haveBounds) continue;
                    zoneOf[pair.Key] = Cull(bounds, near, farDistance, far);
                }

            if (batches.Count > 0)
            {
                var instancer = new GameObject(name + " (instanced)").AddComponent<TreeInstancer>();
                var list = new List<TreeInstancer.Batch>();
                foreach (var (batch, byCell) in batches.Values)
                {
                    var cellList = new List<TreeInstancer.Cell>();
                    foreach (var pair in byCell)
                        cellList.Add(new TreeInstancer.Cell
                        {
                            zone = zoneOf.TryGetValue(pair.Key, out int zone) ? zone : -1,
                            bounds = instancedBounds[pair.Key],
                            matrices = pair.Value.ToArray(),
                        });
                    batch.cells = cellList.ToArray();
                    list.Add(batch);
                }
                instancer.batches = list.ToArray();
            }

            foreach (var renderer in done)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Object.DestroyImmediate(renderer);
                Object.DestroyImmediate(filter);
            }
            return groups.Count + plain.Count;
        }

        static List<CombineInstance> Group<T>(Dictionary<T, List<CombineInstance>> groups, T key)
        {
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
            return list;
        }

        /// <summary>
        /// Fuses the plain parts of one moving piece into a single mesh on the piece itself,
        /// with one part of the mesh per material, and removes the part objects. Pieces of the
        /// same shared name (every chair's bar, say) use the same mesh. Children kept apart
        /// move on their own and are left alone.
        /// </summary>
        public static MeshRenderer Fuse(string sharedName, Transform piece, System.Predicate<Transform> apart = null)
        {
            var parts = new List<MeshRenderer>();
            void Gather(Transform under)
            {
                foreach (Transform child in under)
                {
                    if (apart != null && apart(child)) continue;
                    if (child.gameObject.activeSelf && child.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled
                        && !child.GetComponent<TextMesh>() && child.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                        parts.Add(renderer);
                    Gather(child);
                }
            }
            Gather(piece);
            if (parts.Count == 0) return null;

            bool casts = false;
            foreach (var part in parts) casts |= part.shadowCastingMode != ShadowCastingMode.Off;

            if (!shared.TryGetValue(sharedName, out var fused))
            {
                var order = new List<Material>();
                var groups = new Dictionary<Material, List<CombineInstance>>();
                foreach (var part in parts)
                {
                    var mesh = Slim(part.GetComponent<MeshFilter>().sharedMesh, part.transform);
                    var materials = part.sharedMaterials;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                    {
                        if (!groups.ContainsKey(materials[sub])) order.Add(materials[sub]);
                        Group(groups, materials[sub]).Add(new CombineInstance
                            { mesh = mesh, subMeshIndex = sub, transform = piece.worldToLocalMatrix * part.transform.localToWorldMatrix });
                    }
                }
                var each = new CombineInstance[order.Count];
                for (int i = 0; i < order.Count; i++)
                {
                    var one = new Mesh { indexFormat = IndexFormat.UInt32 };
                    one.CombineMeshes(groups[order[i]].ToArray(), true, true);
                    each[i] = new CombineInstance { mesh = one };
                }
                var whole = new Mesh { name = sharedName, indexFormat = IndexFormat.UInt32 };
                whole.CombineMeshes(each, false, false);
                whole.RecalculateBounds();
                foreach (var one in each) Object.DestroyImmediate(one.mesh);
                if (!fusedSaved) { AssetDatabase.DeleteAsset(fusedPath); AssetDatabase.CreateAsset(whole, fusedPath); }
                else AssetDatabase.AddObjectToAsset(whole, fusedPath);
                fusedSaved = true;
                shared[sharedName] = fused = (whole, order.ToArray());
            }

            // Deepest first, so that a part holding other parts is empty by its turn.
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var go = parts[i].gameObject;
                if (go.transform.childCount == 0 && go.GetComponents<Component>().Length == 3) Object.DestroyImmediate(go);
                else
                {
                    var filter = go.GetComponent<MeshFilter>();
                    Object.DestroyImmediate(parts[i]);
                    Object.DestroyImmediate(filter);
                }
            }
            piece.gameObject.AddComponent<MeshFilter>().sharedMesh = fused.mesh;
            var result = piece.gameObject.AddComponent<MeshRenderer>();
            result.sharedMaterials = fused.materials;
            result.shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return result;
        }

        /// <summary>
        /// Unity's own ball and capsule have some 800 triangles each. Small ones (bulbs, knobs,
        /// the snow along a sign) look just the same with far fewer.
        /// </summary>
        static Mesh Slim(Mesh mesh, Transform at)
        {
            bool ball = mesh.name == "Sphere", capsule = mesh.name == "Capsule";
            if (!ball && !capsule || AssetDatabase.GetAssetPath(mesh) != BuiltIn) return mesh;
            var size = at.lossyScale;
            float across = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z));
            if (ball) across = Mathf.Max(across, Mathf.Abs(size.y));
            if (across > 0.4f) return mesh;
            if (ball) return smallBall ? smallBall : smallBall = Round(12, 8, 0f);
            return smallCapsule ? smallCapsule : smallCapsule = Round(10, 6, 0.5f);
        }

        /// <summary>A ball of radius a half; with a stretch, its two halves are drawn that far apart (a capsule).</summary>
        static Mesh Round(int sides, int stacks, float stretch)
        {
            var rows = new List<(float angle, float lift)>();
            for (int j = 0; j <= stacks; j++)
            {
                float angle = j * Mathf.PI / stacks;
                if (stretch > 0f && j == stacks / 2) { rows.Add((angle, stretch)); rows.Add((angle, -stretch)); }
                else rows.Add((angle, j < stacks / 2 ? stretch : -stretch));
            }
            int across = sides + 1;
            var vertices = new Vector3[rows.Count * across];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new List<int>();
            for (int r = 0; r < rows.Count; r++)
            for (int s = 0; s < across; s++)
            {
                float turn = s * Mathf.PI * 2f / sides, wide = Mathf.Sin(rows[r].angle);
                var normal = new Vector3(wide * Mathf.Cos(turn), Mathf.Cos(rows[r].angle), wide * Mathf.Sin(turn));
                int i = r * across + s;
                normals[i] = normal;
                vertices[i] = normal * 0.5f + Vector3.up * rows[r].lift;
                uvs[i] = new Vector2(s / (float)sides, 1f - r / (rows.Count - 1f));
            }
            for (int r = 0; r + 1 < rows.Count; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = r * across + s, b = a + 1, c = a + across, d = c + 1;
                if (r > 0) triangles.AddRange(new[] { a, b, d });
                if (r + 2 < rows.Count) triangles.AddRange(new[] { a, d, c });
            }
            var mesh = new Mesh { vertices = vertices, normals = normals, uv = uvs, triangles = triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
