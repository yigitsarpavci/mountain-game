using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The rider's gear modelled in Blender (Tools/Blender/rider_gear.py, "Gear*" FBX in
    /// Models/Blender, one file per material). Loaded the same way as the other Blender models
    /// (SpruceModels.LoadSingle) and baked into scene meshes by CharacterBuilder, so a build
    /// never touches the AssetDatabase.
    /// </summary>
    static class GearModels
    {
        const string Root = "Assets/Game/Models/Blender";

        // One file of each model: if these are there the set is.
        static readonly string[] Needed =
        {
            "GearBootLShell", "GearBootRShell", "GearBindingDark", "GearPoleShaft", "GearHelmetShell",
            "GearGogglesLens", "GearBeanieFabric", "GearBeaniePomFabric", "GearNeckGaiterFabric",
            "GearGloveLShell", "GearGloveRShell", "GearBackpackFabric"
        };

        /// <summary>Whether the modelled gear is in the project (otherwise the built-in shapes are made).</summary>
        public static bool Available
        {
            get
            {
                foreach (string name in Needed)
                    if (!File.Exists($"{Root}/{name}.fbx")) return false;
                return true;
            }
        }

        /// <summary>
        /// One part of a model as a fresh, readable mesh in Unity's axes, optionally moved by a
        /// matrix; null if its file is missing. The caller owns the mesh.
        /// </summary>
        public static Mesh Load(string name, Matrix4x4? bake = null)
        {
            string path = $"{Root}/{name}.fbx";
            if (!File.Exists(path)) return null;
            // A model dropped in since the last refresh is imported now.
            if (!AssetDatabase.LoadMainAssetAtPath(path)) AssetDatabase.ImportAsset(path);
            var mesh = SpruceModels.LoadSingle(name);
            if (!mesh) return null;
            if (bake.HasValue) Bake(mesh, bake.Value);
            return mesh;
        }

        /// <summary>Moves a mesh's points and turns its normals with the matrix (which may stretch it).</summary>
        public static void Bake(Mesh mesh, Matrix4x4 matrix)
        {
            var points = mesh.vertices;
            var normals = mesh.normals;
            var normalMatrix = matrix.inverse.transpose;
            for (int i = 0; i < points.Length; i++) points[i] = matrix.MultiplyPoint3x4(points[i]);
            for (int i = 0; i < normals.Length; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
            mesh.vertices = points;
            if (normals.Length == points.Length) mesh.normals = normals;
            mesh.RecalculateBounds();
        }
    }
}
