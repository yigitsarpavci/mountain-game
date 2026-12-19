using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Gives every window the room behind it (see LampGlow.shader): panes that belong together look into one room, its
    /// floor and ceiling where that storey has them. Laid out on one grid for the whole world, floors ran across the
    /// middle of the windows. Works on the finished pictures, so every builder's windows are covered.
    /// </summary>
    public static class WindowRooms
    {
        class Pane { public float left, right, low, high, plane; public Vector3 normal; public List<int> corners = new(); public int group; }

        public static int Fit()
        {
            int rooms = 0;
            var dressed = new HashSet<Mesh>();
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                var materials = renderer.sharedMaterials;
                for (int sub = 0; sub < materials.Length && sub < filter.sharedMesh.subMeshCount; sub++)
                {
                    if (!materials[sub] || materials[sub].name != "WindowGlow") continue;
                    var mesh = filter.sharedMesh;
                    bool own = AssetDatabase.GetAssetPath(mesh).Contains("/Merged-");
                    if (!own && !dressed.Contains(mesh))
                    {
                        mesh = Object.Instantiate(mesh);
                        mesh.name = "Window";
                        filter.sharedMesh = mesh;
                    }
                    dressed.Add(mesh);
                    rooms += Fit(mesh, sub, renderer.transform.localToWorldMatrix);
                    if (own) EditorUtility.SetDirty(mesh);
                }
            }
            return rooms;
        }

        static int Fit(Mesh mesh, int sub, Matrix4x4 toWorld)
        {
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++) points[i] = toWorld.MultiplyPoint3x4(points[i]);
            var triangles = mesh.GetTriangles(sub);
            var panes = Panes(points, triangles);
            Join(panes);

            Vector2[] Channel(int at) { var list = new List<Vector2>(); mesh.GetUVs(at, list); return list.Count == points.Length ? list.ToArray() : new Vector2[points.Length]; }
            Vector2[] place = Channel(0), size = Channel(1), seed = Channel(2);
            var groups = new Dictionary<int, Pane>();
            foreach (var pane in panes)
            {
                if (!groups.TryGetValue(pane.group, out var all)) { groups[pane.group] = all = new Pane { left = pane.left, right = pane.right, low = pane.low, high = pane.high }; continue; }
                all.left = Mathf.Min(all.left, pane.left); all.right = Mathf.Max(all.right, pane.right);
                all.low = Mathf.Min(all.low, pane.low); all.high = Mathf.Max(all.high, pane.high);
            }
            foreach (var pane in panes)
            {
                var all = groups[pane.group];
                var (corner, room) = RoomOf(all.left, all.right, all.low, all.high);
                var across = Vector3.Cross(Vector3.up, pane.normal);
                float number = Mathf.Repeat(Mathf.Round(all.left * 3.1f) + Mathf.Round(all.low * 1.7f) * 13f + Mathf.Round(pane.plane * 0.7f) * 29f, 97f);
                foreach (int i in pane.corners)
                {
                    place[i] = new Vector2(Vector3.Dot(points[i], across) - corner.x, points[i].y - corner.y);
                    size[i] = room;
                    seed[i] = new Vector2(number, 1f);
                }
            }
            mesh.SetUVs(0, place); mesh.SetUVs(1, size); mesh.SetUVs(2, seed);
            return groups.Count;
        }

        /// <summary>The room behind an opening: its low left corner on the wall, and how wide and high it is. Glass over several
        /// storeys, or along several rooms, is divided into whole ones.</summary>
        public static (Vector2 corner, Vector2 size) RoomOf(float left, float right, float low, float high)
        {
            float wide = right - left, tall = high - low;
            int storeys = Mathf.Max(1, Mathf.RoundToInt(tall / 2.9f)), along = wide <= 4.4f ? 1 : Mathf.RoundToInt(wide / 3.4f);
            Vector2 corner, size;
            if (along > 1) { corner.x = left - 0.02f; size.x = (wide + 0.04f) / along; }
            else { size.x = Mathf.Max(wide + 1f, 2.6f); corner.x = (left + right - size.x) * 0.5f; }
            if (storeys > 1) { corner.y = low - 0.02f; size.y = (tall + 0.04f) / storeys; }
            else
            {
                // A sill at table height, the ceiling a hand over the window.
                corner.y = low - Mathf.Clamp(2.3f - tall, 0.04f, 0.95f);
                size.y = Mathf.Max(high + 0.3f - corner.y, 2.25f);
            }
            return (corner, size);
        }

        /// <summary>The flat outward faces of every separate pane.</summary>
        static List<Pane> Panes(Vector3[] points, int[] triangles)
        {
            var parent = new Dictionary<Vector3Int, Vector3Int>();
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 200f);
            Vector3Int Root(Vector3Int k)
            {
                if (!parent.TryGetValue(k, out var up)) { parent[k] = k; return k; }
                while (up != parent[up]) up = parent[up] = parent[parent[up]];
                return up;
            }
            for (int t = 0; t < triangles.Length; t += 3)
            {
                var a = Root(Key(points[triangles[t]]));
                parent[Root(Key(points[triangles[t + 1]]))] = a;
                parent[Root(Key(points[triangles[t + 2]]))] = Root(a);
            }
            // Which way each pane's biggest upright face looks.
            var facing = new Dictionary<Vector3Int, Dictionary<int, float>>();
            Vector3 Area(int t) => Vector3.Cross(points[triangles[t + 1]] - points[triangles[t]], points[triangles[t + 2]] - points[triangles[t]]);
            for (int t = 0; t < triangles.Length; t += 3)
            {
                var n = Area(t);
                float size = n.magnitude;
                if (size < 1e-7f || Mathf.Abs(n.y) > 0.5f * size) continue;
                var root = Root(Key(points[triangles[t]]));
                if (!facing.TryGetValue(root, out var angles)) facing[root] = angles = new Dictionary<int, float>();
                int angle = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg, 90f) * 2f) % 180;      // the four sides of a box count together
                angles[angle] = angles.GetValueOrDefault(angle) + size;
            }
            var panes = new Dictionary<(Vector3Int, int), Pane>();
            var taken = new HashSet<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                var root = Root(Key(points[triangles[t]]));
                if (!facing.TryGetValue(root, out var angles)) continue;
                int best = 0; float most = -1f;
                foreach (var pair in angles) if (pair.Value > most) { most = pair.Value; best = pair.Key; }
                var n = Area(t);
                int side = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg - best * 0.5f, 360f) / 90f) % 4;
                if (!panes.TryGetValue((root, side), out var pane))
                    panes[(root, side)] = pane = new Pane { normal = Quaternion.Euler(0f, best * 0.5f + side * 90f, 0f) * Vector3.forward, left = 1e9f, right = -1e9f, low = 1e9f, high = -1e9f, plane = -1e9f };
                var across = Vector3.Cross(Vector3.up, pane.normal);
                for (int c = 0; c < 3; c++)
                {
                    int i = triangles[t + c];
                    float x = Vector3.Dot(points[i], across);
                    pane.left = Mathf.Min(pane.left, x); pane.right = Mathf.Max(pane.right, x);
                    pane.low = Mathf.Min(pane.low, points[i].y); pane.high = Mathf.Max(pane.high, points[i].y);
                    pane.plane = Mathf.Max(pane.plane, Vector3.Dot(points[i], pane.normal));
                    if (taken.Add(i)) pane.corners.Add(i);
                }
            }
            var list = new List<Pane>(panes.Values);
            for (int i = 0; i < list.Count; i++) list[i].group = i;
            return list;
        }

        /// <summary>Panes of one wall with no more than a frame between them look into the same room.</summary>
        static void Join(List<Pane> panes)
        {
            int Root(int i) { while (panes[i].group != i) i = panes[i].group; return i; }
            for (int i = 0; i < panes.Count; i++)
                for (int j = i + 1; j < panes.Count; j++)
                {
                    Pane a = panes[i], b = panes[j];
                    if (Mathf.Abs(a.plane - b.plane) > 0.2f || Vector3.Dot(a.normal, b.normal) < 0.99f) continue;
                    if (a.right - a.left < 0.15f || b.right - b.left < 0.15f) continue;      // the thin sides
                    if (Mathf.Max(a.left, b.left) - Mathf.Min(a.right, b.right) > 0.3f || Mathf.Max(a.low, b.low) - Mathf.Min(a.high, b.high) > 0.3f) continue;
                    panes[Root(j)].group = Root(i);
                }
            for (int i = 0; i < panes.Count; i++) panes[i].group = Root(i);
        }
    }
}
