using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The snowy spruces modelled in Blender (Tools/Blender/spruce_tree.py, spruce_branch.py):
    /// drooping boughs of cut-out needle cards round a trunk, a dark heart and snow on the boughs.
    /// Each FBX holds one mesh per part; they are stacked here as sub-meshes in the order the
    /// forest's materials go: bark, heart (opaque pine), snow, needle cards.
    /// </summary>
    static class SpruceModels
    {
        const string Root = "Assets/Game/Models/Blender";
        public const string BranchTexture = Root + "/spruce_branch.png";
        static readonly string[] Parts = { "Bark", "Core", "Snow", "Cards" };

        /// <summary>Whether the Blender spruces are in the project.</summary>
        public static bool Available =>
            File.Exists($"{Root}/SpruceTree.fbx") && File.Exists(BranchTexture);

        /// <summary>The spruce of this name as one mesh with four sub-meshes, or null if missing.</summary>
        public static Mesh Load(string name)
        {
            string path = $"{Root}/{name}.fbx";
            if (!File.Exists(path)) return null;
            if (AssetImporter.GetAtPath(path) is ModelImporter importer
                && (!importer.isReadable || importer.importNormals != ModelImporterNormals.Import || importer.materialImportMode != ModelImporterMaterialImportMode.None))
            {
                importer.isReadable = true;
                importer.importNormals = ModelImporterNormals.Import;    // the cards' bent foliage normals
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) return null;

            var each = new List<CombineInstance>();
            foreach (string part in Parts)
            {
                MeshFilter found = null;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                    if (filter.name.StartsWith(part) && filter.sharedMesh) { found = filter; break; }
                if (!found)
                {
                    Debug.LogWarning($"{path} has no {part} mesh: using the built-in pines.");
                    return null;
                }
                // Baked with the import transform (Blender's Z up turned to Unity's Y up).
                var one = new Mesh { indexFormat = IndexFormat.UInt32 };
                one.CombineMeshes(new[] { new CombineInstance { mesh = found.sharedMesh, transform = found.transform.localToWorldMatrix } }, true, true);
                each.Add(new CombineInstance { mesh = one });
            }
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(each.ToArray(), false, false);
            mesh.RecalculateBounds();
            foreach (var one in each) Object.DestroyImmediate(one.mesh);
            if (mesh.vertexCount > 65535) mesh.indexFormat = IndexFormat.UInt32;
            return mesh;
        }

        /// <summary>The cut-out needle material for the cards.</summary>
        public static Material NeedleMaterial(string folder)
        {
            if (AssetImporter.GetAtPath(BranchTexture) is TextureImporter importer
                && (!importer.alphaIsTransparency || importer.maxTextureSize != 1024 || !importer.mipmapEnabled))
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;       // bleeds the colour out, so no dark fringe
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true;  // far cards keep their body instead of thinning out
                importer.alphaTestReferenceValue = 0.45f;
                importer.maxTextureSize = 1024;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }
            string path = $"{folder}/SpruceNeedles.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Mountain/Surface"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = Shader.Find("Mountain/Surface");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BranchTexture));
            material.SetColor("_BaseColor", new Color(1.3f, 1.38f, 1.3f));     // the render is shade-dark; lift it a little
            material.SetFloat("_Smoothness", 0.12f);
            material.SetFloat("_AlphaClip", 1f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cutoff", 0.45f);
            material.SetFloat("_Cull", (float)CullMode.Off);       // boughs are seen from above and below
            material.renderQueue = (int)RenderQueue.AlphaTest;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
