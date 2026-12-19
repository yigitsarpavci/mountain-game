using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>The skis and boards standing in racks (Tools/Blender/rack_parts.py): sidecut, curled tips, bindings, printed graphics.</summary>
    static class RackGear
    {
        static readonly Dictionary<string, Mesh> meshes = new();

        /// <summary>Hands the models to the game itself, which puts up racks of its own when a map opens.</summary>
        public static void Publish()
        {
            const string folder = "Assets/Game/Resources/Props", path = folder + "/RackProps.asset";
            if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) UnityEditor.AssetDatabase.CreateFolder("Assets/Game/Resources", "Props");
            var props = UnityEditor.AssetDatabase.LoadAssetAtPath<RackProps>(path);
            if (!props) UnityEditor.AssetDatabase.CreateAsset(props = ScriptableObject.CreateInstance<RackProps>(), path);
            props.skiPaint = Load("RackSkiPaint"); props.skiDark = Load("RackSkiDark"); props.skiMark = Load("RackSkiMark");
            props.boardPaint = Load("RackBoardPaint"); props.boardDark = Load("RackBoardDark"); props.boardMark = Load("RackBoardMark");
            UnityEditor.EditorUtility.SetDirty(props);
        }

        static Mesh Load(string name)
        {
            if (!meshes.TryGetValue(name, out var mesh) || !mesh) meshes[name] = mesh = SpruceModels.LoadSingle(name);
            return mesh;
        }

        /// <summary>A ski, its tip up and its bindings toward +z; false when the model is missing.</summary>
        public static bool Ski(Transform parent, Material paint, Material mark, Material dark, Vector3 at, Quaternion turn, Vector3 scale) =>
            Add("RackSki", parent, paint, mark, dark, at, turn, scale);

        /// <summary>A snowboard standing up, its bindings toward -z.</summary>
        public static bool Board(Transform parent, Material paint, Material mark, Material dark, Vector3 at, Quaternion turn) =>
            Add("RackBoard", parent, paint, mark, dark, at, turn, Vector3.one);

        static bool Add(string kind, Transform parent, Material paint, Material mark, Material dark, Vector3 at, Quaternion turn, Vector3 scale)
        {
            Mesh body = Load(kind + "Paint"), trim = Load(kind + "Dark"), print = Load(kind + "Mark");
            if (!body || !trim) return false;
            Piece(parent, body, paint, at, turn, scale);
            Piece(parent, trim, dark, at, turn, scale);
            if (print) Piece(parent, print, mark, at, turn, scale);
            return true;
        }

        static void Piece(Transform parent, Mesh mesh, Material material, Vector3 at, Quaternion turn, Vector3 scale)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
