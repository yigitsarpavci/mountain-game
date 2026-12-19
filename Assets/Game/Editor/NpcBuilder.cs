using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Poses a roughly made copy of the player's figure in a handful of ways and freezes each
    /// pose into one mesh, for the other people on the mountain.
    /// </summary>
    static class NpcBuilder
    {
        const int WalkFrames = 16;

        public static NpcCrowd Build(string folder, System.Func<string, Color, float, Material> material,
                                     Transform viewer, Transform[] seats)
        {
            // Their own folders: building a second figure must not overwrite the shapes the
            // player's figure is already using. The roughly made one, for freezing, comes
            // first: the materials are shared, and must be left holding the textures of the
            // figure that stays.
            string kept = folder + "/Mannequin", rough = kept + "/Far";
            System.IO.Directory.CreateDirectory(rough);
            AssetDatabase.Refresh();

            (GameObject figure, RiderMotor motor, Transform body) Mannequin(string into, CharacterBuilder.Detail detail)
            {
                var figure = new GameObject("NPC Mannequin");
                var held = figure.AddComponent<RiderMotor>();        // not awake in the editor: only holds state
                var shape = new GameObject("Body").transform;
                shape.SetParent(figure.transform, false);
                CharacterBuilder.Build(into, figure, held, shape, material, detail);
                // From here the figure is posed by hand: nothing is carried, whatever the motor holds.
                figure.GetComponent<RiderAnimator>().motor = null;
                return (figure, held, shape);
            }
            void Strip(GameObject figure, RiderMotor held)
            {
                Object.DestroyImmediate(held);
                RemoteRider.MakeHarmless(figure);
            }

            var (frozen, frozenMotor, frozenBody) = Mannequin(rough, CharacterBuilder.Detail.Far);
            var animator = frozen.GetComponent<RiderAnimator>();
            var look = frozen.GetComponent<RiderLook>();

            string path = $"{folder}/Crowd.asset";
            AssetDatabase.DeleteAsset(path);
            bool first = true;

            // Each entry: the wardrobe field, its place if it is a series, and the pose.
            var poses = new List<(string field, int index, PoseInput input, MoveKind kind)>();
            void One(string field, PoseInput input, MoveKind kind = MoveKind.Walk) => poses.Add((field, -1, input, kind));
            // Seven steps from a hard left turn to a hard right one.
            for (int i = 0; i < 7; i++)
            {
                float turn = (i - 3) / 3f;
                poses.Add(("ski", i, new PoseInput { Skiing = true, Tuck = 0.12f * (1f - Mathf.Abs(turn)), Edge = turn, Lean = turn * 38f, CarveL = turn * 0.75f, CarveR = turn * 0.75f }, MoveKind.Ski));
                poses.Add(("board", i, new PoseInput { Skiing = true, Board = true, Edge = turn, Lean = turn * 34f }, MoveKind.Snowboard));
            }
            // Sixteen frames of one stride: with fewer the far walkers tick along like clockwork.
            for (int i = 0; i < WalkFrames; i++)
                poses.Add(("walk", i, new PoseInput { Walk = 0.9f, WalkPhase = i * Mathf.PI * 2f / WalkFrames }, MoveKind.Walk));
            One("tuck", new PoseInput { Skiing = true, Tuck = 0.85f }, MoveKind.Ski);
            One("plough", new PoseInput { Skiing = true, Brake = 1f }, MoveKind.Ski);
            One("stand", new PoseInput());
            One("standRelaxed", new PoseInput { Edge = 0.25f, HandCarry = 0.35f });
            One("talk", new PoseInput { Hold = 0.75f, Sip = 0.28f });
            One("drink", new PoseInput { Hold = 1f, Sip = 1f });
            One("sit", new PoseInput { Sit = 1f });
            One("sitDrink", new PoseInput { Sit = 1f, Hold = 1f, Sip = 1f });
            One("chairSit", new PoseInput { Sit = 1f, Skiing = true, Chair = true, Bar = 1f }, MoveKind.Ski);
            // The same with the bar still up, for going through the stations.
            One("chairOpen", new PoseInput { Sit = 1f, Skiing = true, Chair = true }, MoveKind.Ski);
            One("drag", new PoseInput { Skiing = true, Drag = 1f, Uphill = 16f }, MoveKind.Ski);
            One("platter", new PoseInput { Skiing = true, Drag = 1f, Platter = true, Uphill = 16f }, MoveKind.Ski);
            One("rope", new PoseInput { Skiing = true, Rope = 1f }, MoveKind.Ski);

            // Colours: jacket, trousers, trim.
            var colours = new RiderLook.Palette_[]
            {
                // Real slopes: earth tones and blocked panels as much as bright shells, light trousers too. The fourth is the lift crew's.
                new(null, 0, H(0x2c4a6b), H(0x1f2226), H(0xdcdad2), H(0x1d2836), 1, 0),
                new(null, 0, H(0x8c2f22), H(0x262628), H(0x2a2a2c), H(0xe0d6c4), 4, 0),
                new(null, 0, H(0x4c5a43), H(0x3a3128), H(0xc99a3a), H(0x2a2f27), 5, 0),
                new(null, 0, H(0xc79a2e), H(0x232c40), H(0x262626), H(0x26282b), 1, 0),
                new(null, 0, H(0x6a5674), H(0x26262a), H(0x6fa39a), H(0x3c3347), 7, 0),
                new(null, 0, H(0xdedcd5), H(0x34363b), H(0xa83a2c), H(0x8f9396), 3, 0),
                new(null, 0, H(0x6b7074), H(0xbdb9b0), H(0xd9662a), H(0x34383c), 2, 0),
                new(null, 0, H(0xa3835c), H(0x3b4036), H(0xe6dcc8), H(0x4a3d30), 1, 0),
                new(null, 0, H(0x23384a), H(0x7a2a2c), H(0xe9e9e6), H(0xc8ccca), 6, 0),
                new(null, 0, H(0xcf9aa0), H(0xdcd9d4), H(0x3a3844), H(0xf0e8e0), 5, 0)
            };
            static Color H(int rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);
            var jackets = new Material[colours.Length];
            var trousers = new Material[colours.Length];
            var trims = new Material[colours.Length];
            var quiltedTex = look.outfits[0].jacket ? look.outfits[0].jacket.GetTexture("_BaseMap") : null;
            var twillTex = look.outfits[0].pants ? look.outfits[0].pants.GetTexture("_BaseMap") : null;
            for (int i = 0; i < colours.Length; i++)
            {
                jackets[i] = material($"NpcJacket{i}", colours[i].jacket, 0.25f);
                if (quiltedTex) { jackets[i].SetTexture("_BaseMap", quiltedTex); EditorUtility.SetDirty(jackets[i]); }
                trousers[i] = material($"NpcPants{i}", colours[i].pants, 0.18f);
                if (twillTex) { trousers[i].SetTexture("_BaseMap", twillTex); EditorUtility.SetDirty(trousers[i]); }
                RiderLook.Sew(jackets[i], trousers[i], colours[i]);
                EditorUtility.SetDirty(jackets[i]);
                EditorUtility.SetDirty(trousers[i]);
                trims[i] = material($"NpcTrim{i}", colours[i].accent, 0.3f);
            }

            // One wardrobe for every colour on each of the two figures. The figure goes by
            // whether the number is even or odd, the colour by what is left over from five.
            var wardrobes = new NpcCrowd.Wardrobe[colours.Length * 2];
            for (int i = 0; i < wardrobes.Length; i++)
                wardrobes[i] = new NpcCrowd.Wardrobe { ski = new NpcCrowd.Look[7], board = new NpcCrowd.Look[7], walk = new NpcCrowd.Look[WalkFrames] };

            foreach (int figure in new[] { 0, 1 })
            {
                look.Wear(figure);
                var outfit = look.outfits[figure];
                foreach (var (field, index, input, kind) in poses)
                {
                    animator.Strike(input, kind);
                    var (mesh, materials) = Freeze(frozenBody);
                    mesh.name = $"{outfit.name} {field} {index}";
                    if (first) AssetDatabase.CreateAsset(mesh, path);
                    else AssetDatabase.AddObjectToAsset(mesh, path);
                    first = false;

                    for (int w = figure; w < wardrobes.Length; w += 2)
                    {
                        // Wardrobe w: figure w % 2, colours (w / 2): every colour on both figures,
                        // matching NpcCrowd.MakePuppet so a person coming near keeps their look.
                        int c = (w / 2) % colours.Length;
                        var dressed = new Material[materials.Length];
                        for (int m = 0; m < materials.Length; m++)
                            dressed[m] = materials[m] == outfit.jacket ? jackets[c]
                                       : materials[m] == outfit.pants ? trousers[c]
                                       : materials[m] == outfit.accent ? trims[c] : materials[m];
                        var entry = new NpcCrowd.Look { mesh = mesh, materials = dressed };
                        var slot = typeof(NpcCrowd.Wardrobe).GetField(field);
                        if (index < 0) slot.SetValue(wardrobes[w], entry);
                        else ((NpcCrowd.Look[])slot.GetValue(wardrobes[w]))[index] = entry;
                    }
                }
            }
            // Its pieces were only needed for freezing.
            Strip(frozen, frozenMotor);
            Object.DestroyImmediate(frozen);
            AssetDatabase.DeleteAsset(rough);

            // A better made figure is kept, switched off, as the pattern for the people who
            // are posed live: casino staff, and whoever is near enough to be watched.
            var (temp, motor, _) = Mannequin(kept, CharacterBuilder.Detail.Live);
            animator = temp.GetComponent<RiderAnimator>();
            look = temp.GetComponent<RiderLook>();
            animator.puppetCarry = MoveKind.Walk;
            Strip(temp, motor);
            look.Wear(0);
            look.enabled = false;               // it must not answer the character key
            animator.Strike(new PoseInput(), MoveKind.Walk);        // standing, until someone poses it
            var puppet = temp.AddComponent<Puppet>();
            puppet.animator = animator;
            puppet.look = look;
            temp.name = "Puppet Template";
            temp.SetActive(false);

            var crowd = new GameObject("Crowd").AddComponent<NpcCrowd>();
            crowd.template = puppet;
            crowd.jackets = jackets;
            crowd.trousers = trousers;
            crowd.trims = trims;
            crowd.wardrobes = wardrobes;
            crowd.viewer = viewer;
            crowd.seats = seats;
            return crowd;
        }

        /// <summary>Fuses everything visible under a body into one mesh with a part per material.</summary>
        static (Mesh, Material[]) Freeze(Transform body)
        {
            var groups = new List<(Material material, List<CombineInstance> parts)>();
            foreach (var renderer in body.GetComponentsInChildren<MeshRenderer>(false))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                int at = groups.FindIndex(g => g.material == renderer.sharedMaterial);
                if (at < 0)
                {
                    at = groups.Count;
                    groups.Add((renderer.sharedMaterial, new List<CombineInstance>()));
                }
                groups[at].parts.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = body.worldToLocalMatrix * renderer.transform.localToWorldMatrix
                });
            }

            // The skinned body, baked as it stands, one part per material (extracting only used vertices per submesh).
            var bakedMeshes = new List<Mesh>();
            foreach (var skinned in body.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!skinned.sharedMesh) continue;
                var baked = new Mesh();
                skinned.BakeMesh(baked, true);
                bakedMeshes.Add(baked);
                var t = skinned.transform;
                var place = body.worldToLocalMatrix * Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
                var worn = skinned.sharedMaterials;
                var bVerts = baked.vertices;
                var bNorms = baked.normals;
                var bUvs = baked.uv;
                // What the cloth shader draws panels and folds from.
                var sewn = new[] { new List<Vector4>(), new List<Vector4>() };
                skinned.sharedMesh.GetUVs(3, sewn[0]);
                skinned.sharedMesh.GetUVs(5, sewn[1]);
                for (int s = 0; s < baked.subMeshCount && s < worn.Length; s++)
                {
                    var subMesh = ExtractSubMesh(bVerts, bNorms, bUvs, baked.GetTriangles(s), sewn);
                    bakedMeshes.Add(subMesh);
                    var wornMaterial = worn[s];
                    int at = groups.FindIndex(g => g.material == wornMaterial);
                    if (at < 0)
                    {
                        at = groups.Count;
                        groups.Add((wornMaterial, new List<CombineInstance>()));
                    }
                    groups[at].parts.Add(new CombineInstance { mesh = subMesh, transform = place });
                }
            }

            var combined = new CombineInstance[groups.Count];
            var materials = new Material[groups.Count];
            int totalVerts = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(groups[i].parts.ToArray(), true, true);
                totalVerts += part.vertexCount;
                combined[i] = new CombineInstance { mesh = part, transform = Matrix4x4.identity };
                materials[i] = groups[i].material;
            }
            var mesh = new Mesh { indexFormat = totalVerts > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.CombineMeshes(combined, false, false);
            mesh.RecalculateBounds();
            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
            foreach (var c in combined) Object.DestroyImmediate(c.mesh);
            foreach (var b in bakedMeshes) Object.DestroyImmediate(b);
            return (mesh, materials);
        }

        static Mesh ExtractSubMesh(Vector3[] srcV, Vector3[] srcN, Vector2[] srcUv, int[] tris, List<Vector4>[] sewn)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var extra = new[] { new List<Vector4>(), new List<Vector4>() };
            var outTris = new int[tris.Length];
            var map = new Dictionary<int, int>();
            for (int i = 0; i < tris.Length; i++)
            {
                int old = tris[i];
                if (!map.TryGetValue(old, out int idx))
                {
                    idx = v.Count;
                    v.Add(srcV[old]);
                    if (srcN.Length > old) n.Add(srcN[old]);
                    if (srcUv.Length > old) uv.Add(srcUv[old]);
                    for (int k = 0; k < 2; k++) if (sewn[k].Count > old) extra[k].Add(sewn[k][old]);
                    map[old] = idx;
                }
                outTris[i] = idx;
            }
            var m = new Mesh();
            m.SetVertices(v);
            if (n.Count == v.Count) m.SetNormals(n);
            if (uv.Count == v.Count) m.SetUVs(0, uv);
            for (int k = 0; k < 2; k++) if (extra[k].Count == v.Count) m.SetUVs(3 + k * 2, extra[k]);
            m.SetTriangles(outTris, 0);
            return m;
        }
    }
}
