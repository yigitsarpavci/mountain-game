using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// A helicopter with a proper shape: the fuselage and tail boom are skinned over
    /// cross-sections, with a glazed nose, an open side door, a stripe, curved skids,
    /// tail surfaces, a hub with tapered blades and a blur disc.
    /// </summary>
    static class HeliBuilder
    {
        // Cross-sections from nose to the end of the boom: z, half width, bottom, top.
        static readonly Vector4[] Body =
        {
            new(2.62f, 0.04f, 0.78f, 0.86f), new(2.48f, 0.34f, 0.56f, 1.14f), new(2.15f, 0.64f, 0.34f, 1.46f),
            new(1.65f, 0.88f, 0.16f, 1.76f), new(1.05f, 1.0f, 0.05f, 2.02f), new(0.82f, 1.02f, 0.03f, 2.1f),
            new(-0.72f, 1.02f, 0.03f, 2.16f), new(-0.95f, 1.0f, 0.06f, 2.14f), new(-1.5f, 0.78f, 0.3f, 2.02f),
            new(-2.05f, 0.42f, 0.82f, 1.84f), new(-2.6f, 0.23f, 1.2f, 1.7f), new(-3.7f, 0.17f, 1.34f, 1.7f),
            new(-4.9f, 0.09f, 1.48f, 1.7f), new(-5.15f, 0.02f, 1.56f, 1.66f)
        };
        const int Around = 28;

        // The boom behind the cabin is drawn this much longer than its sections say: as first
        // laid out the whole craft was under 8 m, where a light helicopter of this kind (an
        // AS350) is near 11 m from nose to tail rotor. The cabin, where people sit, is unchanged.
        const float TailStart = -2.05f, TailStretch = 1.73f;
        static float Aft(float z) => z < TailStart ? TailStart + (z - TailStart) * TailStretch : z;
        /// <summary>How far the parts at the end of the boom (fin, tail rotor) move back.</summary>
        static readonly float TailShift = Aft(-5.15f) + 5.15f, PlaneShift = Aft(-3.95f) + 3.95f;
        static Vector3[] Back(float shift, params Vector3[] points)
        {
            for (int i = 0; i < points.Length; i++) points[i].z += shift;
            return points;
        }

        static Mesh Save(string folder, string name, Mesh mesh)
        {
            mesh.name = name;
            string path = $"{folder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Vector3 SkinPoint(int section, int k, float shrink)
        {
            var s = Body[section];
            float angle = k / (float)Around * Mathf.PI * 2f;
            float c = Mathf.Cos(angle), si = Mathf.Sin(angle);
            // A rounded box: flatter sides and floor than an ellipse.
            float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.72f) * s.y * shrink;
            float middle = (s.z + s.w) * 0.5f, half = (s.w - s.z) * 0.5f * shrink;
            float y = middle + Mathf.Sign(si) * Mathf.Pow(Mathf.Abs(si), 0.72f) * half;
            return new Vector3(x, y, Aft(s.x));
        }

        /// <summary>The outer skin (and a lining inside it), split into paint, glass and stripe.</summary>
        static Mesh Fuselage()
        {
            var vertices = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool flip)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                parts[part].AddRange(flip ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            for (int s = 0; s + 1 < Body.Length; s++)
            for (int k = 0; k < Around; k++)
            {
                Vector3 a = SkinPoint(s, k, 1f), b = SkinPoint(s, k + 1, 1f), c = SkinPoint(s + 1, k + 1, 1f), d = SkinPoint(s + 1, k, 1f);
                var centre = (a + b + c + d) * 0.25f;
                float height = Mathf.InverseLerp(Body[s].z, Body[s].w, centre.y);
                bool side = Mathf.Abs(centre.x) > Body[s].y * 0.74f;
                // The door on each side stays open, so the passenger can be seen and step out.
                if (side && centre.z < 0.82f && centre.z > -0.72f && height > 0.16f && height < 0.86f) continue;
                int part = centre.z > 0.95f && height > 0.47f ? 1                     // windscreen and roof glass
                         : centre.z > 1.2f && height > 0.12f && height < 0.4f && side ? 1    // chin windows
                         : centre.z < -1.05f && centre.z > -1.5f && height > 0.46f && height < 0.76f && side ? 1
                         : height > 0.3f && height < 0.41f && centre.z < 2.2f ? 2 : 0;
                Quad(part, a, b, c, d, true);
                if (part != 1)
                    Quad(3, SkinPoint(s, k, 0.94f), SkinPoint(s, k + 1, 0.94f), SkinPoint(s + 1, k + 1, 0.94f), SkinPoint(s + 1, k, 0.94f), false);
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 4;
            for (int i = 0; i < 4; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A flat tapered surface with some thickness, from an outline seen from the side or above.</summary>
        static Mesh Surface(Vector3[] outline, Vector3 thickness)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            int n = outline.Length;
            // Every triangle has its own corners, once facing each way. Sharing corners between
            // the two ways would cancel their normals and the surface would come out black.
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = vertices.Count;
                vertices.AddRange(new[] { a, b, c, a, c, b });
                for (int k = 0; k < 6; k++) triangles.Add(i + k);
            }
            var half = thickness * 0.5f;
            for (int i = 1; i + 1 < n; i++)
            {
                Face(outline[0] - half, outline[i] - half, outline[i + 1] - half);
                Face(outline[0] + half, outline[i + 1] + half, outline[i] + half);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Face(outline[i] - half, outline[j] - half, outline[j] + half);
                Face(outline[i] - half, outline[j] + half, outline[i] + half);
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A single flat fan, for see-through things whose material shows both sides.</summary>
        static Mesh Sheet(Vector3[] outline)
        {
            var triangles = new List<int>();
            for (int i = 1; i + 1 < outline.Length; i++) triangles.AddRange(new[] { 0, i + 1, i });
            var mesh = new Mesh();
            mesh.SetVertices(outline);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Transform Shaped(Transform parent, string name, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return go.transform;
        }

        /// <summary>A round tube along a line of points.</summary>
        static void Pipe(Transform parent, Material material, float radius, params Vector3[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                PrototypeSceneBuilder.Part(PrimitiveType.Sphere, parent, material, points[i], Vector3.one * radius * 2f);
                if (i == 0) continue;
                var along = points[i] - points[i - 1];
                var tube = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, material, (points[i] + points[i - 1]) * 0.5f,
                                                      new Vector3(radius * 2f, along.magnitude * 0.5f, radius * 2f));
                tube.localRotation = Quaternion.FromToRotation(Vector3.up, along);
            }
        }

        public static HeliSki Build(string folder, RiderMotor rider, System.Func<string, Color, float, Material> material,
                                    System.Func<string, Color, Material> glassMaterial)
        {
            var paint = material("HeliRed", new Color(0.66f, 0.045f, 0.04f), 0.72f);
            var stripe = material("HeliStripe", new Color(0.93f, 0.93f, 0.9f), 0.7f);
            var lining = material("HeliLining", new Color(0.09f, 0.095f, 0.11f), 0.2f);
            var metal = material("RailSteel", new Color(0.72f, 0.76f, 0.8f), 0.82f);
            var black = material("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f);
            var glass = glassMaterial("HeliGlass", new Color(0.16f, 0.3f, 0.44f, 0.46f));
            var disc = glassMaterial("RotorBlur", new Color(0.08f, 0.09f, 0.1f, 0.1f));
            // A blur has no shine of its own: glossy, it would turn into a white plate.
            disc.SetFloat("_Smoothness", 0f);
            disc.SetFloat("_SpecularHighlights", 0f);
            disc.SetFloat("_EnvironmentReflections", 0f);
            disc.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            disc.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(disc);

            var root = new GameObject("Helicopter").transform;
            // The craft's origin is where the passenger's feet are: the cabin floor.
            var hull = new GameObject("Hull").transform;
            hull.SetParent(root, false);
            Shaped(hull, "Fuselage", Save(folder, "HeliFuselage", Fuselage()), paint, glass, stripe, lining);

            Transform Add(Transform under, PrimitiveType type, Material m, Vector3 at, Vector3 size, Vector3 turn = default)
            {
                var part = PrototypeSceneBuilder.Part(type, under, m, at, size);
                part.localRotation = Quaternion.Euler(turn);
                return part;
            }
            // Cabin floor, bench, bulkhead, pilot and panel.
            Add(hull, PrimitiveType.Cube, lining, new Vector3(0f, 0.09f, 0.2f), new Vector3(1.72f, 0.07f, 2.1f));
            Add(hull, PrimitiveType.Cube, black, new Vector3(0f, 0.46f, -0.36f), new Vector3(1.5f, 0.12f, 0.48f));      // under the passenger's hips
            Add(hull, PrimitiveType.Cube, black, new Vector3(0f, 0.95f, -0.76f), new Vector3(1.5f, 0.95f, 0.1f));
            Add(hull, PrimitiveType.Cube, black, new Vector3(0f, 0.62f, 1.72f), new Vector3(1.15f, 0.36f, 0.24f), new Vector3(-18f, 0f, 0f));
            // The pilot's seat; the pilot (a crowd figure sitting) is put on it once the crowd exists.
            Add(hull, PrimitiveType.Cube, black, new Vector3(0.36f, 0.55f, 0.84f), new Vector3(0.5f, 0.1f, 0.46f));
            Add(hull, PrimitiveType.Cube, black, new Vector3(0.36f, 0.93f, 0.58f), new Vector3(0.5f, 0.7f, 0.08f), new Vector3(-8f, 0f, 0f));
            // Door frames.
            foreach (float x in new[] { -0.97f, 0.97f })
            {
                Add(hull, PrimitiveType.Cube, black, new Vector3(x, 1.05f, 0.82f), new Vector3(0.07f, 1.5f, 0.07f));
                Add(hull, PrimitiveType.Cube, black, new Vector3(x, 1.08f, -0.74f), new Vector3(0.07f, 1.52f, 0.07f));
                Add(hull, PrimitiveType.Cube, black, new Vector3(x * 1.015f, 0.37f, 0.04f), new Vector3(0.05f, 0.06f, 1.6f));
                // Exhaust.
                Add(hull, PrimitiveType.Cylinder, black, new Vector3(x * 0.34f, 2.26f, -1.45f), new Vector3(0.2f, 0.2f, 0.2f), new Vector3(70f, 0f, 0f));
            }
            // Engine cowling and rotor mast.
            Add(hull, PrimitiveType.Capsule, paint, new Vector3(0f, 2.22f, -0.5f), new Vector3(0.92f, 0.82f, 0.56f), new Vector3(90f, 0f, 0f));
            Add(hull, PrimitiveType.Cylinder, metal, new Vector3(0f, 2.55f, -0.08f), new Vector3(0.17f, 0.2f, 0.17f));

            // Skids: curled up at the front, on two curved cross tubes.
            foreach (float x in new[] { -1.08f, 1.08f })
                Pipe(hull, black, 0.062f, new Vector3(x, -0.37f, -1.5f), new Vector3(x, -0.38f, 1.35f), new Vector3(x, -0.32f, 1.68f), new Vector3(x, -0.15f, 1.9f));
            foreach (float z in new[] { -0.62f, 0.9f })
                Pipe(hull, metal, 0.045f, new Vector3(-1.08f, -0.36f, z), new Vector3(-0.82f, -0.05f, z), new Vector3(-0.5f, 0.06f, z),
                     new Vector3(0.5f, 0.06f, z), new Vector3(0.82f, -0.05f, z), new Vector3(1.08f, -0.36f, z));

            // Fin, tailplane and the tail rotor's guard.
            Shaped(hull, "Fin", Save(folder, "HeliFin", Surface(Back(TailShift,
                new Vector3(0f, 1.62f, -4.35f), new Vector3(0f, 2.72f, -5.15f), new Vector3(0f, 2.72f, -5.5f), new Vector3(0f, 1.58f, -5.1f)
            ), new Vector3(0.08f, 0f, 0f))), paint);
            Shaped(hull, "Lower Fin", Save(folder, "HeliKeel", Surface(Back(TailShift,
                new Vector3(0f, 1.52f, -4.55f), new Vector3(0f, 1.52f, -5.05f), new Vector3(0f, 0.98f, -5.3f), new Vector3(0f, 0.98f, -5.02f)
            ), new Vector3(0.07f, 0f, 0f))), stripe);
            Shaped(hull, "Tailplane", Save(folder, "HeliTailplane", Surface(Back(PlaneShift,
                new Vector3(-1.15f, 1.52f, -3.82f), new Vector3(-0.1f, 1.52f, -3.55f), new Vector3(0.1f, 1.52f, -3.55f), new Vector3(1.15f, 1.52f, -3.82f),
                new Vector3(1.15f, 1.52f, -4.08f), new Vector3(-1.15f, 1.52f, -4.08f)
            ), new Vector3(0f, 0.055f, 0f))), paint);
            foreach (float x in new[] { -1.15f, 1.15f })
                Add(hull, PrimitiveType.Cube, stripe, new Vector3(x, 1.62f, -3.96f + PlaneShift), new Vector3(0.045f, 0.42f, 0.3f), new Vector3(-12f, 0f, 0f));

            // Navigation lights.
            foreach (var (x, colour) in new[] { (-1.04f, new Color(1f, 0.05f, 0.05f)), (1.04f, new Color(0.05f, 1f, 0.2f)) })
            {
                var lamp = material(x < 0 ? "NavRed" : "NavGreen", colour, 0.5f);
                lamp.EnableKeyword("_EMISSION");
                lamp.SetColor("_EmissionColor", colour * 3f);
                EditorUtility.SetDirty(lamp);
                Add(hull, PrimitiveType.Sphere, lamp, new Vector3(x, 0.62f, -0.95f), Vector3.one * 0.09f);
            }
            var beacon = new GameObject("Beacon").AddComponent<Light>();
            beacon.transform.SetParent(hull, false);
            beacon.transform.localPosition = new Vector3(0f, 2.9f, -5.35f + TailShift);
            beacon.type = LightType.Point;
            beacon.color = new Color(1f, 0.12f, 0.08f);
            beacon.range = 9f;
            beacon.intensity = 5f;
            beacon.enabled = false;

            // Rotors: tapered blades with pale tips on a hub, drooping a little.
            var blade = Save(folder, "HeliBlade", Surface(new[]
            {
                new Vector3(0.25f, 0f, 0.13f), new Vector3(4.95f, -0.12f, 0.1f), new Vector3(4.95f, -0.12f, -0.12f), new Vector3(0.25f, 0f, -0.2f)
            }, new Vector3(0f, 0.035f, 0f)));
            var tip = Save(folder, "HeliBladeTip", Surface(new[]
            {
                new Vector3(4.95f, -0.12f, 0.1f), new Vector3(5.35f, -0.13f, 0.08f), new Vector3(5.35f, -0.13f, -0.12f), new Vector3(4.95f, -0.12f, -0.12f)
            }, new Vector3(0f, 0.036f, 0f)));
            var main = new GameObject("Main Rotor").transform;
            main.SetParent(root, false);
            main.localPosition = new Vector3(0f, 2.78f, -0.08f);
            Add(main, PrimitiveType.Cylinder, metal, Vector3.zero, new Vector3(0.42f, 0.07f, 0.42f));
            Add(main, PrimitiveType.Sphere, black, new Vector3(0f, 0.09f, 0f), new Vector3(0.24f, 0.16f, 0.24f));
            for (int i = 0; i < 4; i++)
            {
                var arm = new GameObject("Blade").transform;
                arm.SetParent(main, false);
                arm.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                Shaped(arm, "Span", blade, black);
                Shaped(arm, "Tip", tip, stripe);
            }
            var blur = new GameObject("Rotor Disc").transform;
            blur.SetParent(root, false);
            blur.localPosition = new Vector3(0f, 2.7f, -0.08f);
            var ring = new Vector3[40];
            for (int i = 0; i < ring.Length; i++)
                ring[i] = new Vector3(Mathf.Cos(i * Mathf.PI * 2f / ring.Length), 0f, Mathf.Sin(i * Mathf.PI * 2f / ring.Length)) * 5.35f;
            var blurRenderer = Shaped(blur, "Disc", Save(folder, "HeliDisc", Sheet(ring)), disc).GetComponent<MeshRenderer>();
            blurRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            blurRenderer.enabled = false;

            var tail = new GameObject("Tail Rotor").transform;
            tail.SetParent(root, false);
            tail.localPosition = new Vector3(0.17f, 1.82f, -5.12f + TailShift);
            Add(tail, PrimitiveType.Cylinder, metal, Vector3.zero, new Vector3(0.18f, 0.06f, 0.18f), new Vector3(0f, 0f, 90f));
            foreach (float turn in new[] { 0f, 90f })
            {
                Add(tail, PrimitiveType.Cube, black, Vector3.zero, new Vector3(0.025f, 1.66f, 0.11f), new Vector3(turn, 0f, 0f));
                foreach (float end in new[] { -0.86f, 0.86f })
                    Add(tail, PrimitiveType.Cube, stripe, Quaternion.Euler(turn, 0f, 0f) * new Vector3(0f, end, 0f), new Vector3(0.027f, 0.13f, 0.1f), new Vector3(turn, 0f, 0f));
            }

            var heli = new GameObject("Heli Ski").AddComponent<HeliSki>();
            heli.rider = rider;
            heli.view = Camera.main.GetComponent<FollowCamera>();
            heli.craft = root;
            heli.mainRotor = main;
            heli.tailRotor = tail;
            heli.rotorBlur = blurRenderer;
            heli.beacon = beacon;
            return heli;
        }
    }
}
