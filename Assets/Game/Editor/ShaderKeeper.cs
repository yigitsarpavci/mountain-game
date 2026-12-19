using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Shaders that are only looked up by name at run time (Shader.Find) are not referenced by any
    /// material, so a player build leaves them out and the effect silently vanishes (or shows pink).
    /// This adds them to Graphics Settings > Always Included Shaders before every build, and from the menu.
    /// </summary>
    public class ShaderKeeper : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        /// <summary>Shaders that code finds by name and no asset points at.</summary>
        public static readonly string[] Names =
        {
            "Mountain/HeadlampBeam", "Mountain/SnowParticle", "Mountain/ValleyCloud", "Mountain/Ghost", "Mountain/GroundArrow", "Mountain/Flame", "Mountain/Jet"
        };

        /// <summary>
        /// URP's own shaders that code finds by name. Always Included would build every variant of them (thousands),
        /// so each is carried in by one plain material instead. Lit needs none: scene materials already use it.
        /// </summary>
        public static readonly string[] ByMaterial =
        {
            "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Unlit"
        };

        public void OnPreprocessBuild(BuildReport report) => Keep();

        [MenuItem("Mountain/Keep Runtime Shaders In Builds")]
        public static void KeepFromMenu()
        {
            int added = Keep();
            Debug.Log("ShaderKeeper: " + added + " shader(s) added to Always Included Shaders.");
        }

        const string KeepFolder = "Assets/Game/Resources/ShaderKeep";
        const string KeepPath = KeepFolder + "/SurfaceNormalMapKeep.mat";

        /// <summary>
        /// The Surface shader's normal map is a shader_feature, which a build strips unless a material
        /// in it has the keyword on. The fabric prints switch it on at run time, so one material in a
        /// Resources folder carries it into the build.
        /// </summary>
        static int KeepNormalMapVariant()
        {
            var shader = Shader.Find("Mountain/Surface");
            if (!shader) return 0;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(KeepPath);
            if (mat && mat.shader == shader && mat.IsKeywordEnabled("_NORMALMAP")) return 0;
            if (!AssetDatabase.IsValidFolder(KeepFolder)) AssetDatabase.CreateFolder("Assets/Game/Resources", "ShaderKeep");
            if (!mat)
            {
                mat = new Material(shader) { name = "SurfaceNormalMapKeep" };
                AssetDatabase.CreateAsset(mat, KeepPath);
            }
            mat.shader = shader;
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return 1;
        }

        static int KeepByMaterial(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) return 0;
            string path = KeepFolder + "/" + shaderName.Replace("Universal Render Pipeline/", "Urp").Replace("/", "") + "Keep.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            // The game's own particles are see-through: without the keyword a build would drop that variant.
            const string clear = "_SURFACE_TYPE_TRANSPARENT";
            if (mat && mat.shader == shader && mat.IsKeywordEnabled(clear)) return 0;
            if (mat) { mat.shader = shader; mat.EnableKeyword(clear); EditorUtility.SetDirty(mat); }
            else
            {
                mat = new Material(shader);
                mat.EnableKeyword(clear);
                AssetDatabase.CreateAsset(mat, path);
            }
            AssetDatabase.SaveAssets();
            return 1;
        }

        /// <summary>Adds the missing ones; returns how many were added.</summary>
        public static int Keep()
        {
            var all = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (all == null || all.Length == 0) return 0;
            var asset = all[0];
            var so = new SerializedObject(asset);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null) return 0;
            int added = KeepNormalMapVariant();
            foreach (var name in ByMaterial) added += KeepByMaterial(name);
            foreach (var name in Names)
            {
                var shader = Shader.Find(name);
                if (!shader) continue;
                bool have = false;
                for (int i = 0; i < list.arraySize && !have; i++)
                    have = list.GetArrayElementAtIndex(i).objectReferenceValue == shader;
                if (have) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                added++;
            }
            if (so.hasModifiedProperties) { so.ApplyModifiedProperties(); AssetDatabase.SaveAssets(); }
            return added;
        }
    }
}
