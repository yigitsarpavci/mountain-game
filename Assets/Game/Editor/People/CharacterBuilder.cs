using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The skier, made in code: continuous skins for the body and limbs with cloth panels laid
    /// over them, a sculpted face under a vented helmet with goggles pushed up on it, gloves,
    /// boots, a backpack and the poles. RiderAnimator moves the pieces every frame. Each group
    /// of pieces that moves as one is fused into a mesh per material, so a crowd stays cheap.
    /// </summary>
    static class CharacterBuilder
    {
        /// <summary>
        /// How finely a figure is made. Full is the player's own. Live is for other people posed
        /// every frame (under 12,000 triangles); Far for those frozen into one mesh (under
        /// 4,000, with the small things left off).
        /// </summary>
        public enum Detail { Full, Live, Far }

        // ---------------------------------------------------------------- shapes made in code

        static Mesh Save(string folder, Mesh mesh)
        {
            string path = $"{folder}/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// A smooth sheet of rows (v, 0 to 1) by columns (u, 0 to 1). Seen from the front, v runs
        /// up and u to the right. A wrapped sheet closes round on itself (its first column is
        /// repeated so a texture can wrap); caps close the first and last rows with a fan.
        /// </summary>
        static Mesh Grid(string name, int rows, int columns, System.Func<float, float, Vector3> point,
                         bool wrap, bool capStart = false, bool capEnd = false)
        {
            int width = wrap ? columns + 1 : columns;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < width; c++)
            {
                float u = wrap ? c / (float)columns : c / (columns - 1f), v = r / (rows - 1f);
                vertices.Add(point(u, v));
                uv.Add(new Vector2(u, v));
            }
            for (int r = 0; r + 1 < rows; r++)
            for (int c = 0; c + 1 < width; c++)
            {
                int a = r * width + c, b = a + 1;
                triangles.AddRange(new[] { a, a + width, b, b, a + width, b + width });
            }
            void Cap(int row, bool top)
            {
                var middle = Vector3.zero;
                for (int c = 0; c < columns; c++) middle += vertices[row * width + c];
                int centre = vertices.Count;
                vertices.Add(middle / columns);
                uv.Add(new Vector2(0.5f, top ? 1f : 0f));
                for (int c = 0; c + 1 < width; c++)
                {
                    int a = row * width + c, b = a + 1;
                    triangles.AddRange(top ? new[] { centre, b, a } : new[] { centre, a, b });
                }
            }
            if (capStart) Cap(0, false);
            if (capEnd) Cap(rows - 1, true);

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            if (wrap)
            {
                var normals = new List<Vector3>();
                mesh.GetNormals(normals);
                for (int r = 0; r < rows; r++)
                {
                    int a = r * width, b = a + columns;
                    normals[a] = normals[b] = (normals[a] + normals[b]).normalized;
                }
                mesh.SetNormals(normals);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A shape turned round the up axis from rings of (height, half width, half depth).</summary>
        static Mesh Revolve(string name, int sides, params Vector3[] rings) =>
            Grid(name, rings.Length, sides, (u, v) =>
            {
                var ring = rings[Mathf.RoundToInt(v * (rings.Length - 1))];
                float a = u * Mathf.PI * 2f;
                return new Vector3(Mathf.Cos(a) * ring.y, ring.x, Mathf.Sin(a) * ring.z);
            }, true, true, true);

        /// <summary>A shape made by pushing each direction from its middle out to a surface.</summary>
        static Mesh Sculpt(string name, int rows, int columns, System.Func<Vector3, Vector3> surface) =>
            Grid(name, rows, columns, (u, v) =>
            {
                float latitude = Mathf.Lerp(-89f, 89f, v) * Mathf.Deg2Rad, longitude = u * Mathf.PI * 2f;
                return surface(new Vector3(Mathf.Cos(longitude) * Mathf.Cos(latitude), Mathf.Sin(latitude),
                                           Mathf.Sin(longitude) * Mathf.Cos(latitude)));
            }, true, true, true);

        /// <summary>
        /// A tube along a path. Its cross-section is size(t).x wide toward "outward" (one
        /// direction per point, or the same for all) and size(t).y the other way; squareness above
        /// 1 makes it a rounded rectangle, for straps and soles.
        /// </summary>
        static Mesh Loft(string name, IList<Vector3> path, int sides, System.Func<float, Vector2> size,
                         Vector3 outward, IList<Vector3> outwards = null, float squareness = 1f, bool caps = true)
        {
            int n = path.Count;
            var sideAxes = new Vector3[n];
            var otherAxes = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var tangent = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                var side = Vector3.ProjectOnPlane(outwards != null ? outwards[i] : outward, tangent).normalized;
                if (side.sqrMagnitude < 0.5f) side = Vector3.ProjectOnPlane(Vector3.forward, tangent).normalized;
                sideAxes[i] = side;
                otherAxes[i] = Vector3.Cross(side, tangent);
            }
            return Grid(name, n, sides, (u, v) =>
            {
                int i = Mathf.RoundToInt(v * (n - 1));
                var at = Section(u * Mathf.PI * 2f, size(v), squareness);
                return path[i] + sideAxes[i] * at.x + otherAxes[i] * at.y;
            }, true, caps, caps);
        }

        static Vector2 Section(float angle, Vector2 size, float squareness)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle), e = 1f / squareness;
            return new Vector2(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e) * size.x, Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e) * size.y);
        }

        /// <summary>A smooth curve through some points (Catmull-Rom), as count points.</summary>
        static Vector3[] Curve(int count, params Vector3[] p)
        {
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float f = i / (count - 1f) * (p.Length - 1);
                int k = Mathf.Min((int)f, p.Length - 2);
                float t = f - k;
                Vector3 a = p[Mathf.Max(k - 1, 0)], b = p[k], c = p[k + 1], d = p[Mathf.Min(k + 2, p.Length - 1)];
                result[i] = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
            }
            return result;
        }

        /// <summary>The same through evenly spaced values, at f (0 to values.Length - 1).</summary>
        static float Spline(float f, params float[] y)
        {
            f = Mathf.Clamp(f, 0f, y.Length - 1.001f);
            int k = (int)f;
            float t = f - k;
            float a = y[Mathf.Max(k - 1, 0)], b = y[k], c = y[k + 1], d = y[Mathf.Min(k + 2, y.Length - 1)];
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
        }

        /// <summary>1 along the middle, rounding off to 0 over the last "end" of each end: a rounded tip.</summary>
        static float Ends(float t, float end)
        {
            float d = Mathf.Min(t, 1f - t);
            if (d >= end) return 1f;
            float k = 1f - d / end;
            return Mathf.Sqrt(Mathf.Max(0.0004f, 1f - k * k));
        }

        // ---------------------------------------------------------------- the head

        /// <summary>A direction from the middle of the head: degrees round (0 ahead, 90 to the right) and height (-1 to 1).</summary>
        static Vector3 Dir(float degrees, float height)
        {
            float a = degrees * Mathf.Deg2Rad, flat = Mathf.Sqrt(Mathf.Max(0f, 1f - height * height));
            return new Vector3(Mathf.Sin(a) * flat, height, Mathf.Cos(a) * flat);
        }

        static float Bump(Vector3 d, Vector3 centre, float width) => Mathf.Exp(-(d - centre.normalized).sqrMagnitude / (width * width));

        /// <summary>The skin of the head in a direction: skull, jaw, chin, eye sockets, brow and cheekbones.</summary>
        static Vector3 HeadPoint(Vector3 d, bool female)
        {
            d.Normalize();
            var radii = female ? new Vector3(0.087f, 0.114f, 0.1f) : new Vector3(0.092f, 0.118f, 0.104f);
            var p = Vector3.Scale(d, radii);
            float low = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.05f, -0.95f, d.y));     // 0 above the cheeks, 1 at the chin
            p.x *= 1f - low * (female ? 0.4f : 0.3f);                // the jaw narrows to the chin
            if (d.z < 0f) p.z *= 1f + (1f - low) * 0.07f - low * 0.45f;     // the skull reaches back, the nape tucks in
            else p.z += low * d.z * (female ? 0.008f : 0.015f);      // a chin that comes forward
            for (int s = -1; s <= 1; s += 2)
            {
                p -= d * (0.007f * Bump(d, new Vector3(s * 0.36f, 0.08f, 0.93f), 0.2f));      // eye sockets
                p += d * (0.005f * Bump(d, new Vector3(s * 0.33f, 0.3f, 0.89f), 0.22f));      // brow
                p += d * ((female ? 0.004f : 0.006f) * Bump(d, new Vector3(s * 0.62f, -0.12f, 0.77f), 0.25f));    // cheekbones
            }
            if (!female) p += d * (0.004f * Bump(d, new Vector3(0f, -0.75f, 0.65f), 0.3f));     // a squarer chin
            p.y -= 0.015f;
            return p;
        }

        static readonly Dictionary<bool, Vector3[]> headSkin = new();      // three corners a triangle, from the middle of the head

        /// <summary>The pack without its own stiff straps: each top brings straps laid on its cloth.</summary>
        static void Strapless(Transform piece)
        {
            if (!piece) return;
            var filter = piece.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var keep = new List<int>();
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                    if (v[t[i]].z < 0.062f && v[t[i + 1]].z < 0.062f && v[t[i + 2]].z < 0.062f) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                mesh.SetTriangles(keep, s);
            }
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
        }

        /// <summary>A part made on the modelled head, in metres from the middle of the head.</summary>
        static Mesh HeadPiece(string part, bool female, bool simple)
        {
            string who = female ? "Female" : "Male";
            var eyes = ClothesPattern.Load(who + "-eyes");
            var box = new Bounds(eyes.Vertices[0], Vector3.zero);
            foreach (var v in eyes.Vertices) box.Encapsulate(v);
            var middle = box.center - new Vector3(0f, 0.005f, 0.072f);      // as SkinDresser.HeadOrigin
            var pattern = ClothesPattern.Load($"{who}-{part}{(simple ? "-lo" : "")}");
            var points = new Vector3[pattern.Vertices.Length];
            for (int i = 0; i < points.Length; i++) points[i] = pattern.Vertices[i] - middle;
            var mesh = new Mesh { name = part, vertices = points, normals = pattern.Normals, uv = pattern.Uv, triangles = pattern.Triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Strands from a picture, cut out at their tips.</summary>
        static void DressHair(Material hair, bool female)
        {
            var strands = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Game/Models/Rider/Textures/RiderHair_{(female ? "Female" : "Male")}.png");
            if (!strands) return;
            hair.shader = Shader.Find("Mountain/Surface");
            hair.renderQueue = -1;
            hair.SetTexture("_BaseMap", strands);
            hair.SetColor("_BaseColor", female ? new Color(1.1f, 1.02f, 0.95f) : new Color(1.05f, 1f, 0.95f));
            hair.SetFloat("_Smoothness", 0.34f);
            hair.EnableKeyword("_ALPHATEST_ON");
            hair.SetFloat("_Cutoff", 0.4f);
            hair.SetFloat("_Cull", 0f);
            foreach (string none in new[] { "_DetailRelief", "_Variation", "_RoughVariation", "_SnowCover", "_Translucency", "_Scatter", "_Cavity", "_Metallic" }) hair.SetFloat(none, 0f);
            hair.SetFloat("_Sheen", 0.35f);
            EditorUtility.SetDirty(hair);
        }

        /// <summary>The skin of the modelled head in a direction, or of the old round one if there is no model.</summary>
        static Vector3 SkinPoint(Vector3 d, bool female)
        {
            d.Normalize();
            if (!headSkin.TryGetValue(female, out var corners))
            {
                string who = female ? "Female" : "Male";
                var skin = ClothesPattern.Load(who + "-skin");
                var eyes = ClothesPattern.Load(who + "-eyes");
                var near = new List<Vector3>();
                if (skin != null && eyes != null)
                {
                    var box = new Bounds(eyes.Vertices[0], Vector3.zero);
                    foreach (var v in eyes.Vertices) box.Encapsulate(v);
                    var middle = box.center - new Vector3(0f, 0.005f, 0.072f);      // as SkinDresser.HeadOrigin
                    for (int i = 0; i < skin.Triangles.Length; i += 3)
                    {
                        Vector3 a = skin.Vertices[skin.Triangles[i]] - middle, b = skin.Vertices[skin.Triangles[i + 1]] - middle, c = skin.Vertices[skin.Triangles[i + 2]] - middle;
                        if (a.sqrMagnitude < 0.05f) { near.Add(a); near.Add(b); near.Add(c); }
                    }
                }
                headSkin[female] = corners = near.ToArray();
            }
            float far = 0f;
            for (int i = 0; i < corners.Length; i += 3)
            {
                Vector3 a = corners[i], e1 = corners[i + 1] - a, e2 = corners[i + 2] - a, p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-12f) continue;
                float u = Vector3.Dot(-a, p) / det;
                var q = Vector3.Cross(-a, e1);
                float v = Vector3.Dot(d, q) / det;
                if (u < -0.001f || v < -0.001f || u + v > 1.001f) continue;
                far = Mathf.Max(far, Vector3.Dot(e2, q) / det);
            }
            return far > 0f ? d * far : HeadPoint(d, female);
        }

        /// <summary>The point on the front of the face at a height (m from the middle of the head).</summary>
        static Vector3 FaceAt(float y, bool female, float degrees = 0f)
        {
            float low = -1f, high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) * 0.5f;
                if (HeadPoint(Dir(degrees, mid), female).y > y) high = mid;
                else low = mid;
            }
            return HeadPoint(Dir(degrees, (low + high) * 0.5f), female);
        }

        // A ski helmet is padded: it stands well off the skull (about 3 cm), not a cap on it.
        static readonly Vector3 HelmetCentre = new(0f, 0.03f, -0.008f), HelmetRadii = new(0.123f, 0.127f, 0.138f);

        /// <summary>
        /// How low the helmet comes in a direction: just above the brows in front (where the
        /// goggles meet it), right down over the ears, and low round the back of the skull to the
        /// nape, as a ski helmet is cut (a bike helmet stops above the ears).
        /// </summary>
        static float HelmetEdge(Vector3 d)
        {
            var flat = new Vector2(d.x, d.z).normalized;
            if (flat.y > 0f)
            {
                // From the ear forward the rim rises in a smooth curve past the temple to the brow.
                float t = Mathf.Pow(flat.y, 1.25f);
                return Mathf.Lerp(-0.6f, 0.2f, Mathf.SmoothStep(0f, 1f, t));
            }
            return Mathf.Lerp(-0.6f, -0.66f, -flat.y);
        }

        /// <summary>The outside of the helmet shell, with vents grooved over the crown.</summary>
        static Vector3 HelmetPoint(Vector3 d)
        {
            d.Normalize();
            var p = HelmetCentre + Vector3.Scale(d, HelmetRadii);
            float crown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.72f, d.y));
            float grooves = 0f;
            foreach (float x in Vents) grooves += Mathf.Exp(-Mathf.Pow((d.x - x) / 0.045f, 2f));
            return p - d * (0.005f * crown * grooves);
        }

        static readonly float[] Vents = { -0.42f, -0.14f, 0.14f, 0.42f };

        static Vector3 HelmetNormal(Vector3 d)
        {
            d.Normalize();
            return new Vector3(d.x / HelmetRadii.x, d.y / HelmetRadii.y, d.z / HelmetRadii.z).normalized;
        }

        /// <summary>
        /// The helmet as rows that start inside the head, roll over the rim at the edge and then
        /// climb to the crown, so the rim is clean wherever the edge runs.
        /// </summary>
        static Mesh Helmet(int rows, int columns)
        {
            return Grid("Helmet Shell", rows, columns, (u, v) =>
            {
                int r = Mathf.RoundToInt(v * (rows - 1));
                float a = u * Mathf.PI * 2f;
                var flat = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float edge = HelmetEdge(flat);
                Vector3 At(float height) => flat * Mathf.Sqrt(1f - height * height) + Vector3.up * height;
                if (r == 0) return HelmetCentre + Vector3.Scale(At(edge + 0.02f), HelmetRadii * 0.84f);
                if (r == 1) return HelmetCentre + Vector3.Scale(At(edge - 0.012f), HelmetRadii * 0.93f);
                float latitude = Mathf.Lerp(Mathf.Asin(edge), 89f * Mathf.Deg2Rad, (r - 2f) / (rows - 3f));
                return HelmetPoint(At(Mathf.Sin(latitude)));
            }, true, false, true);
        }

        // ---------------------------------------------------------------- textures

        static Texture2D Paint(string folder, string name, int width, int height, System.Func<int, int, float, float, Color> colour, bool repeat)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = colour(x, y, (x + 0.5f) / width, (y + 0.5f) / height);
            texture.SetPixels(pixels);
            texture.Apply(true);
            string path = $"{folder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        static float Grain(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        /// <summary>White cloth to be tinted by the material: quilted down a jacket, a fine twill on trousers.</summary>
        static Texture2D Cloth(string folder, bool quilted) =>
            Paint(folder, quilted ? "Cloth Quilted" : "Cloth Twill", 128, 128, (x, y, u, v) =>
            {
                float shade = 1f - 0.035f * Grain(x, y);
                if (quilted)
                {
                    // Puffed between stitched seams, darker in the stitch lines.
                    float f = v * 8f - Mathf.Floor(v * 8f);
                    shade *= 0.84f + 0.16f * Mathf.Sqrt(Mathf.Sin(f * Mathf.PI));
                }
                else shade *= 0.97f + 0.03f * Mathf.Sin((x + y) * 1.6f);
                // Side seams.
                float seam = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Min(u, 1f - u));
                if (seam < 0.012f) shade *= 0.86f;
                return new Color(shade, shade, shade, 1f);
            }, true);

        /// <summary>The top sheet of a ski (or board) across u, tail to tip up v; the base and edges sit at the left.</summary>
        static Texture2D SkiPrint(string folder, string name, Color main, Color dark, Color light, bool board) =>
            Paint(folder, name, 64, 256, (x, y, u, v) =>
            {
                if (u < 0.1f) return new Color(0.05f, 0.05f, 0.06f);        // base
                if (u < 0.2f) return new Color(0.62f, 0.64f, 0.67f);        // edges and binding
                float across = (u - 0.2f) / 0.8f, middle = Mathf.Abs(across - 0.5f);
                Color c = main;
                if (!board)
                {
                    float chevron = v - 0.66f - middle * 0.35f;
                    if (v > 0.93f || v < 0.035f) c = dark;                               // tip and tail
                    else if (v > 0.44f && v < 0.58f) c = Color.Lerp(main, dark, 0.7f);  // under the binding
                    else if (chevron > 0f && chevron < 0.045f) c = light;
                    else if (chevron > 0.065f && chevron < 0.08f) c = dark;
                    else if (middle < 0.06f && v > 0.08f && v < 0.42f) c = light;        // a stripe down the tail
                    // A brand word along the tail: blocky letters as short bars in two rows.
                    else if (v > 0.16f && v < 0.38f && middle > 0.12f && middle < 0.3f
                             && Mathf.Repeat(v * 46f, 1f) < 0.62f && (Mathf.Repeat(v * 13f, 1f) < 0.8f || middle < 0.2f)) c = dark;
                    // Thin pinstripes either side, and a model number block near the tip.
                    else if (middle > 0.34f && middle < 0.365f && v > 0.05f && v < 0.9f) c = light;
                    else if (v > 0.84f && v < 0.9f && middle < 0.25f && Mathf.Repeat(across * 9f, 1f) < 0.7f) c = light;
                    else if (middle > 0.42f) c = Color.Lerp(main, dark, 0.35f);         // darker rims
                }
                else
                {
                    float end = Mathf.Abs(v - 0.5f);
                    float ring = Mathf.Abs(new Vector2(middle * 0.22f, v - 0.5f).magnitude - 0.06f);
                    if (end > 0.44f) c = dark;
                    else if (end > 0.3f && Mathf.Repeat(across * 0.6f + v * 4f, 0.25f) < 0.07f) c = dark;   // diagonal stripes
                    else if (ring < 0.012f) c = light;                                                    // a ring logo
                    else if (middle > 0.44f) c = Color.Lerp(main, dark, 0.35f);
                }
                return c * (0.96f + 0.04f * Grain(x, y));
            }, false);

        /// <summary>
        /// The ski's underside sheet, across u: black sintered base with its fine grind lines
        /// (to 0.28), a steel edge (to 0.4), then the sidewall up to the top sheet. With
        /// <paramref name="metal"/> it gives the metal (r) and gloss (a) map instead.
        /// </summary>
        static Color SkiUnderside(int x, int y, float u, float v, bool metal)
        {
            float grain = Grain(x, y);
            if (u < 0.28f)
            {
                // Stone-ground structure: fine lines running along the ski, a little wax sheen.
                float line = Mathf.Repeat(x * 0.73f + Mathf.Sin(v * 40f) * 0.6f, 2f) < 1f ? 1f : 0.86f;
                return metal ? new Color(0f, 0f, 0f, 0.42f + 0.1f * line)
                             : new Color(0.035f, 0.037f, 0.042f) * (0.9f + 0.1f * line + 0.06f * grain);
            }
            if (u < 0.4f)
                return metal ? new Color(1f, 1f, 1f, 0.78f + 0.08f * grain)
                             : new Color(0.72f, 0.73f, 0.75f) * (0.94f + 0.06f * grain);
            // Sidewall: dark ABS with a thin bright stripe near the top.
            bool stripe = u > 0.8f && u < 0.86f;
            return metal ? new Color(0f, 0f, 0f, stripe ? 0.7f : 0.55f)
                         : (stripe ? new Color(0.85f, 0.85f, 0.83f) : new Color(0.08f, 0.085f, 0.1f)) * (0.95f + 0.05f * grain);
        }

        // ---------------------------------------------------------------- the figure

        static Vector3 R(float y, float width, float depth) => new(y, width, depth);

        public static void Build(string folder, GameObject rider, RiderMotor motor, Transform body,
                                 System.Func<string, Color, float, Material> material, Detail detail = Detail.Full)
        {
            bool full = detail == Detail.Full, far = detail == Detail.Far;
            // How many sides, rows or points something is made with at each level of detail.
            int N(int own, int live, int frozen) => full ? own : far ? frozen : live;

            var jacket = material("Jacket", RiderLook.Own[0].jacket, 0.28f);
            var pants = material("Pants", RiderLook.Own[0].pants, 0.18f);
            var accent = material("Accent", RiderLook.Own[0].accent, 0.3f);
            var jacketF = material("JacketF", RiderLook.Own[1].jacket, 0.28f);
            var pantsF = material("PantsF", RiderLook.Own[1].pants, 0.18f);
            var accentF = material("AccentF", RiderLook.Own[1].accent, 0.3f);
            RiderLook.Sew(jacket, pants, RiderLook.Own[0]);
            RiderLook.Sew(jacketF, pantsF, RiderLook.Own[1]);
            var skin = material("Skin", new Color(0.84f, 0.62f, 0.5f), 0.38f);
            var skinF = material("SkinF", new Color(0.56f, 0.37f, 0.26f), 0.4f);
            var hair = material("Hair", new Color(0.16f, 0.1f, 0.06f), 0.25f);
            var hairF = material("HairF", new Color(0.05f, 0.035f, 0.03f), 0.45f);
            DressHair(hair, false);
            DressHair(hairF, true);
            var helmet = material("Helmet", new Color(0.13f, 0.14f, 0.17f), 0.75f);
            var helmetF = material("HelmetF", new Color(0.92f, 0.92f, 0.94f), 0.8f);
            var gear = material("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f);
            var boots = material("Boots", new Color(0.2f, 0.21f, 0.24f), 0.6f);
            var lens = material("GoggleLens", new Color(0.72f, 0.36f, 0.08f), 0.82f);
            lens.SetFloat("_Metallic", 0.7f);
            var lensF = material("GoggleLensF", new Color(0.22f, 0.32f, 0.72f), 0.82f);
            lensF.SetFloat("_Metallic", 0.7f);
            var eyeWhite = material("EyeWhite", new Color(0.86f, 0.84f, 0.8f), 0.9f);      // wet: it catches the light
            var iris = material("Iris", new Color(0.27f, 0.17f, 0.09f), 0.95f);
            var irisF = material("IrisF", new Color(0.1f, 0.07f, 0.05f), 0.95f);
            var lips = material("Lips", new Color(0.66f, 0.4f, 0.36f), 0.5f);
            var lipsF = material("LipsF", new Color(0.55f, 0.24f, 0.24f), 0.45f);
            var metal = material("Buckle", new Color(0.75f, 0.77f, 0.8f), 0.7f);
            metal.SetFloat("_Metallic", 0.8f);
            if (far) boots = gear;          // every colour is another draw for each of them
            // Boots, gloves, poles, helmet, goggles, headwear, gaiter, binding and pack modelled in
            // Blender (rider_gear.py) when they are in the project; far figures keep the cheap shapes.
            bool modelled = !far && GearModels.Available;

            // White cloth textures, tinted by the material colour, so the shop's colours still work.
            var quilted = Cloth(folder, true);
            var twill = Cloth(folder, false);
            foreach (var m in new[] { jacket, jacketF }) { m.SetTexture("_BaseMap", quilted); EditorUtility.SetDirty(m); }
            foreach (var m in new[] { pants, pantsF }) { m.SetTexture("_BaseMap", twill); EditorUtility.SetDirty(m); }

            // Profiles from the hem (a little below the hip) to the base of the neck. The arms
            // leave the body at the edge of the shoulder line, so it is carried out square.
            var torsoMaleProfile = new[]
            {
                new Vector2(0.176f, 0.13f), new Vector2(0.168f, 0.122f), new Vector2(0.16f, 0.115f), new Vector2(0.155f, 0.112f),
                new Vector2(0.158f, 0.113f), new Vector2(0.168f, 0.118f), new Vector2(0.182f, 0.125f), new Vector2(0.196f, 0.13f),
                new Vector2(0.207f, 0.127f), new Vector2(0.211f, 0.116f), new Vector2(0.168f, 0.097f), new Vector2(0.075f, 0.07f)
            };
            var torsoFemaleProfile = new[]
            {
                new Vector2(0.182f, 0.13f), new Vector2(0.172f, 0.124f), new Vector2(0.158f, 0.114f), new Vector2(0.143f, 0.104f),
                new Vector2(0.137f, 0.1f), new Vector2(0.145f, 0.11f), new Vector2(0.158f, 0.126f), new Vector2(0.17f, 0.134f),
                new Vector2(0.182f, 0.124f), new Vector2(0.19f, 0.108f), new Vector2(0.15f, 0.09f), new Vector2(0.068f, 0.062f)
            };

            var animator = rider.AddComponent<RiderAnimator>();
            animator.motor = motor;
            animator.body = body;

            var jacketParts = new List<Renderer>();
            var pantsParts = new List<Renderer>();
            var accentParts = new List<Renderer>();
            void Register(Renderer renderer, Material m)
            {
                if (m == jacket) jacketParts.Add(renderer);
                else if (m == pants) pantsParts.Add(renderer);
                else if (m == accent) accentParts.Add(renderer);
            }

            // Unity's own ball has 768 triangles, and a face is made of a couple of dozen.
            Mesh Round(string name, int rows, int columns) => Save(folder, Sculpt(name, rows, columns, d => d * 0.5f));
            Mesh ball = full ? null : Round("Ball Low", N(0, 7, 4), N(0, 10, 6));
            Mesh bead = full ? null : Round("Bead Low", N(0, 5, 4), N(0, 8, 6));
            Transform Make(string name, Transform parent, PrimitiveType type, Material m, Vector3 position, Vector3 scale)
            {
                var part = PrototypeSceneBuilder.Part(type, parent, m, position, scale);
                part.name = name;
                if (!full && type == PrimitiveType.Sphere)
                    part.GetComponent<MeshFilter>().sharedMesh = Mathf.Max(scale.x, scale.y, scale.z) < 0.06f ? bead : ball;
                Register(part.GetComponent<Renderer>(), m);
                return part;
            }
            Transform Ball(string name, Material m, float x, float y, float z) =>
                Make(name, body, PrimitiveType.Sphere, m, Vector3.zero, new Vector3(x, y, z));
            Transform Group(string name, Transform parent)
            {
                var group = new GameObject(name).transform;
                group.SetParent(parent, false);
                return group;
            }
            Transform Piece(string name, Transform parent, Mesh mesh, Material m, Vector3 position = default, Quaternion? rotation = null)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.transform.localPosition = position;
                go.transform.localRotation = rotation ?? Quaternion.identity;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = m;
                Register(renderer, m);
                return go.transform;
            }

            // One part of a modelled gear piece (one FBX per material) laid into a group.
            Transform Gear(Transform parent, string model, Material m, Matrix4x4? bake = null)
            {
                var mesh = GearModels.Load(model, bake);
                return mesh ? Piece(model, parent, mesh, m) : null;
            }

            // Fuses everything under a group that moves as one into a mesh per material.
            void Merge(Transform group, string name)
            {
                var toLocal = group.worldToLocalMatrix;
                var byMaterial = new List<(Material material, List<CombineInstance> parts)>();
                var temporary = new HashSet<Mesh>();
                foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    if (!mesh) continue;
                    if (!EditorUtility.IsPersistent(mesh)) temporary.Add(mesh);
                    int at = byMaterial.FindIndex(g => g.material == renderer.sharedMaterial);
                    if (at < 0)
                    {
                        at = byMaterial.Count;
                        byMaterial.Add((renderer.sharedMaterial, new List<CombineInstance>()));
                    }
                    byMaterial[at].parts.Add(new CombineInstance { mesh = mesh, transform = toLocal * renderer.transform.localToWorldMatrix });
                    jacketParts.Remove(renderer);
                    pantsParts.Remove(renderer);
                    accentParts.Remove(renderer);
                }
                for (int i = group.childCount - 1; i >= 0; i--) Object.DestroyImmediate(group.GetChild(i).gameObject);
                foreach (var (m, parts) in byMaterial)
                {
                    var mesh = new Mesh { name = $"{name} {m.name}" };
                    mesh.CombineMeshes(parts.ToArray(), true, true);
                    mesh.RecalculateBounds();
                    Piece(m.name, group, Save(folder, mesh), m);
                }
                foreach (var mesh in temporary) Object.DestroyImmediate(mesh);
            }

            // Makes a finished boot bend at the ankle: its meshes are skinned to the shell and to a cuff hinged on it.
            // All that keeps its colour becomes one mesh; the accent stays apart, for outfits recolour it.
            void Hinge(Transform boot, string name)
            {
                var cuff = new GameObject("Cuff Hinge").transform;
                cuff.SetParent(boot, false);
                cuff.localPosition = BootFit.Ankle;
                var plain = new List<MeshRenderer>();
                var apart = new List<MeshRenderer>();
                foreach (var r in boot.GetComponentsInChildren<MeshRenderer>(true)) (accentParts.Contains(r) ? apart : plain).Add(r);
                void Skin(string called, List<MeshRenderer> from)
                {
                    if (from.Count == 0) return;
                    var parts = new CombineInstance[from.Count];
                    var worn = new Material[from.Count];
                    for (int i = 0; i < from.Count; i++)
                    {
                        parts[i] = new CombineInstance { mesh = from[i].GetComponent<MeshFilter>().sharedMesh, transform = boot.worldToLocalMatrix * from[i].transform.localToWorldMatrix };
                        worn[i] = from[i].sharedMaterial;
                    }
                    var mesh = new Mesh { name = called };
                    mesh.CombineMeshes(parts, false, true);
                    var points = mesh.vertices;
                    var weights = new BoneWeight[points.Length];
                    for (int i = 0; i < points.Length; i++)
                    {
                        float share = BootFit.CuffShare(points[i]);
                        points[i] = BootFit.Slim(points[i]);
                        weights[i] = share >= 0.5f ? new BoneWeight { boneIndex0 = 1, weight0 = share, boneIndex1 = 0, weight1 = 1f - share }
                                                   : new BoneWeight { boneIndex0 = 0, weight0 = 1f - share, boneIndex1 = 1, weight1 = share };
                    }
                    mesh.vertices = points;
                    mesh.boneWeights = weights;
                    mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(-BootFit.Ankle) };
                    mesh.RecalculateBounds();
                    var go = new GameObject(called);
                    go.transform.SetParent(boot, false);
                    var skinned = go.AddComponent<SkinnedMeshRenderer>();
                    skinned.sharedMesh = Save(folder, mesh);
                    skinned.bones = new[] { boot, cuff };
                    skinned.rootBone = boot;
                    skinned.sharedMaterials = worn;
                    skinned.quality = SkinQuality.Bone2;
                    var bounds = mesh.bounds;
                    bounds.Expand(0.15f);
                    skinned.localBounds = bounds;
                    foreach (var old in from)
                    {
                        if (accentParts.Remove(old)) accentParts.Add(skinned);
                        Object.DestroyImmediate(old.gameObject);
                    }
                }
                Skin(name + " Shell", plain);
                Skin(name + " Trim", apart);
            }

            // ---------------------------------------------------------------- body and limbs

            // Strips of cloth over a skin share an (initially empty) mesh until the skin is shaped.
            var placeholder = Save(folder, new Mesh { name = "Cloth Strip" });
            BodyTube Tube(string name, Material m, Vector2[] profile)
            {
                var go = new GameObject(name);
                go.transform.SetParent(body, false);
                var tube = go.AddComponent<BodyTube>();
                tube.profile = profile;
                tube.sides = N(16, 10, 7);
                tube.rings = N(19, 11, 7);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = m;
                Register(renderer, m);
                return tube;
            }
            // The strips are listed with those that show furthest off first: other people's
            // figures keep only so many of them.
            void Strips(BodyTube tube, int live, int frozen,
                        params (Material m, float start, float end, float arcFrom, float arcTo, float lift, float swell)[] strips)
            {
                if (!full) System.Array.Resize(ref strips, Mathf.Min(strips.Length, N(0, live, frozen)));
                var filters = new Dictionary<Material, MeshFilter>();
                var bands = new List<BodyTube.Band>();
                foreach (var s in strips)
                {
                    if (!filters.TryGetValue(s.m, out var filter))
                    {
                        filter = Piece(s.m.name, tube.transform, placeholder, s.m).GetComponent<MeshFilter>();
                        filters[s.m] = filter;
                    }
                    bands.Add(new BodyTube.Band { filter = filter, from = s.start, to = s.end, arcFrom = s.arcFrom, arcTo = s.arcTo, lift = s.lift, swell = s.swell });
                }
                tube.bands = bands.ToArray();
            }

            // The jacket from its hem to the collar: waist, chest and square shoulders, with a
            // contrasting yoke, dark hem, side panels, a zip and pockets.
            animator.torso = Tube("Torso", jacket, torsoMaleProfile);
            animator.torso.squareness = 1.3f;
            Strips(animator.torso, 7, 3,
                (accent, 0.76f, 1f, 0f, 360f, 0.003f, 0f),  // yoke over the shoulders
                (gear, 0.42f, 1f, 64f, 76f, 0.008f, 0.002f),  // backpack shoulder straps, front
                (gear, 0.42f, 1f, 104f, 116f, 0.008f, 0.002f),
                (gear, 0f, 0.06f, 0f, 360f, 0.004f, 0f),  // elastic hem
                (pants, 0.06f, 0.76f, -16f, 16f, 0.002f, 0f),  // side panels
                (pants, 0.06f, 0.76f, 164f, 196f, 0.002f, 0f),
                (gear, 0f, 0.985f, 87.5f, 92.5f, 0.007f, 0f),  // the zip
                (jacket, 0.58f, 0.7f, 106f, 138f, 0.004f, 0.004f),  // chest pocket and its zip
                (gear, 0.685f, 0.697f, 108f, 136f, 0.0085f, 0f),
                (gear, 0.25f, 0.262f, 36f, 64f, 0.004f, 0f),  // hand pocket zips
                (gear, 0.25f, 0.262f, 116f, 144f, 0.004f, 0f),
                (gear, 0.62f, 1f, 244f, 256f, 0.008f, 0.002f),  // and over the back to the bag
                (gear, 0.62f, 1f, 284f, 296f, 0.008f, 0.002f),
                (gear, 0.64f, 0.66f, 66f, 114f, 0.01f, 0f),  // chest strap
                (accent, 0.635f, 0.665f, 85f, 95f, 0.012f, 0f));  // its buckle
            animator.pelvis = Ball("Pelvis", pants, 0.32f, 0.15f, 0.2f);

            // Hip to ankle: full thigh, slim knee, then the cuff of the trousers flares over the boot.
            var legProfile = new[]
            {
                new Vector2(0.083f, 0.086f), new Vector2(0.086f, 0.088f), new Vector2(0.082f, 0.084f), new Vector2(0.075f, 0.077f),
                new Vector2(0.067f, 0.069f), new Vector2(0.061f, 0.063f), new Vector2(0.062f, 0.066f), new Vector2(0.06f, 0.064f),
                new Vector2(0.064f, 0.066f), new Vector2(0.074f, 0.074f), new Vector2(0.083f, 0.083f)
            };
            // Shoulder to wrist: a padded sleeve that ends inside the glove's gauntlet.
            var armProfile = new[]
            {
                new Vector2(0.068f, 0.068f), new Vector2(0.066f, 0.066f), new Vector2(0.063f, 0.063f), new Vector2(0.059f, 0.059f),
                new Vector2(0.054f, 0.054f), new Vector2(0.051f, 0.051f), new Vector2(0.055f, 0.055f), new Vector2(0.054f, 0.054f),
                new Vector2(0.054f, 0.054f), new Vector2(0.05f, 0.05f), new Vector2(0.046f, 0.046f)
            };
            animator.legL = Tube("Leg L", pants, legProfile);
            animator.legR = Tube("Leg R", pants, legProfile);
            // Knees and elbows hinge: the bend is kept tight round the joint, not spread
            // along the whole limb like a rubber hose.
            animator.legL.softness = animator.legR.softness = 0.11f;
            // On a limb that hangs down, 0 degrees is to the right and 270 is the front.
            foreach (var (leg, outside, inside) in new[] { (animator.legL, 180f, 0f), (animator.legR, 0f, 180f) })
                Strips(leg, 1, 0,
                    (gear, 0.9f, 1f, 0f, 360f, 0.003f, 0f),                         // snow gaiter edge
                    (gear, 0.78f, 0.97f, inside - 32f, inside + 32f, 0.004f, 0f),   // kick patch
                    (pants, 0.16f, 0.36f, outside - 24f, outside + 24f, 0.005f, 0.006f),    // thigh pocket and its zip
                    (gear, 0.345f, 0.356f, outside - 22f, outside + 22f, 0.011f, 0f));
            // A knee guard rides on the front of each joint and turns with it.
            Transform Knee(string name)
            {
                var knee = Group(name, body);
                Make("Cap", knee, PrimitiveType.Sphere, pants, new Vector3(0f, 0f, 0.016f), new Vector3(0.11f, 0.13f, 0.1f));
                if (!far) Make("Patch", knee, PrimitiveType.Sphere, accent, new Vector3(0f, 0.004f, 0.066f), new Vector3(0.08f, 0.1f, 0.03f));
                Merge(knee, name);
                return knee;
            }
            animator.kneeL = Knee("Knee L");
            animator.kneeR = Knee("Knee R");

            animator.armL = Tube("Arm L", jacket, armProfile);
            animator.armR = Tube("Arm R", jacket, armProfile);
            animator.armL.softness = animator.armR.softness = 0.15f;
            foreach (var (arm, outside) in new[] { (animator.armL, 180f), (animator.armR, 0f) })
                Strips(arm, 2, 1,
                    (accent, 0f, 0.22f, 0f, 360f, 0.003f, 0f),                      // the yoke's colour runs onto the sleeve
                    (accent, 0.22f, 0.88f, outside - 6f, outside + 6f, 0.003f, 0f));     // piping down the outside
            // The point of each shoulder: the yoke's colour, filling the corner between the
            // square jacket and the sleeve.
            animator.joints = new[]
            {
                Ball("Shoulder L", accent, 0.122f, 0.118f, 0.122f), Ball("Shoulder R", accent, 0.122f, 0.118f, 0.122f)
            };

            // A glove continues the forearm: the fingers point down its local -y, the gauntlet
            // rises over the sleeve.
            Transform Hand(string name, float thumbSide)
            {
                var hand = Group(name, body);
                if (modelled)
                {
                    // A half-closed glove, turned about the forearm so its palm curls inward round
                    // the pole's grip (see GearFit). Its origin is the wrist, like the mitt's.
                    string side = thumbSide > 0f ? "L" : "R";
                    var roll = Matrix4x4.Rotate(Quaternion.Euler(0f, thumbSide > 0f ? GearFit.GloveRoll : -GearFit.GloveRoll, 0f));
                    Gear(hand, $"GearGlove{side}Shell", accent, roll);
                    Gear(hand, $"GearGlove{side}Dark", gear, roll);
                    Gear(hand, $"GearGlove{side}Accent", jacket, roll);
                    Merge(hand, name);
                    return hand;
                }
                Piece("Gauntlet", hand, Revolve("Gauntlet", N(14, 10, 6),
                    R(0.015f, 0.043f, 0.037f), R(0.055f, 0.05f, 0.045f), R(0.085f, 0.055f, 0.05f),
                    R(0.091f, 0.051f, 0.046f), R(0.084f, 0.045f, 0.04f), R(0.05f, 0.04f, 0.035f)), gear);
                if (!far)
                    Piece("Cinch", hand, Loft("Cinch", Curve(N(20, 10, 0), Ring(0.066f, 0.0535f, 0.0485f, 12)), N(6, 4, 0),
                        _ => new Vector2(0.004f, 0.007f), Vector3.zero, Outward(Ring(0.066f, 1f, 1f, 12), N(20, 10, 0))), accent);
                var mitt = Curve(N(14, 8, 6), new Vector3(0f, 0.035f, 0f), new Vector3(0f, -0.02f, 0.004f), new Vector3(0f, -0.07f, 0.014f),
                                 new Vector3(0f, -0.1f, 0.03f), new Vector3(0f, -0.112f, 0.047f));
                Piece("Mitt", hand, Loft("Mitt", mitt, N(14, 8, 6), t => new Vector2(Mathf.Lerp(0.043f, 0.049f, Mathf.Sin(t * 2f)) * Ends(t, 0.16f),
                    Mathf.Lerp(0.03f, 0.026f, t) * Ends(t, 0.16f)), Vector3.right, squareness: 1.25f), accent);
                if (!far)
                {
                    var thumb = Curve(N(8, 5, 0), new Vector3(thumbSide * 0.025f, -0.005f, 0.012f), new Vector3(thumbSide * 0.045f, -0.035f, 0.025f),
                                      new Vector3(thumbSide * 0.047f, -0.062f, 0.04f));
                    Piece("Thumb", hand, Loft("Thumb", thumb, N(10, 6, 0), t => Vector2.one * (0.0165f * Ends(t, 0.3f)), Vector3.forward), accent);
                    Make("Palm", hand, PrimitiveType.Sphere, gear, new Vector3(0f, -0.055f, -0.013f), new Vector3(0.078f, 0.07f, 0.04f));
                }
                Merge(hand, name);
                return hand;
            }
            animator.gloveL = Hand("Glove L", 1f);
            animator.gloveR = Hand("Glove R", -1f);
            animator.gloveGrip = modelled;

            // A high collar that hugs the jaw, with piping round its rolled top.
            var neck = Group("Collar", body);
            animator.neck = neck;
            Piece("Collar", neck, Revolve("Collar", N(18, 12, 8),
                R(-0.095f, 0.1f, 0.092f), R(-0.05f, 0.088f, 0.083f), R(-0.005f, 0.076f, 0.072f), R(0.022f, 0.073f, 0.069f),
                R(0.031f, 0.067f, 0.063f), R(0.025f, 0.06f, 0.056f), R(-0.03f, 0.057f, 0.053f)), jacket);
            if (!far)
                Piece("Piping", neck, Loft("Piping", Curve(N(26, 14, 0), Ring(0.029f, 0.071f, 0.067f, 16)), N(6, 4, 0), _ => Vector2.one * 0.0045f,
                    Vector3.zero, Outward(Ring(0.029f, 1f, 1f, 16), N(26, 14, 0)), caps: false), accent);
            Merge(neck, "Collar");

            // A ski boot: a curved lower shell, a cuff leaning forward, sole, lugs and buckles.
            // The boot's origin is a little below and ahead of the ankle; +z is the toe.
            float[] shellTop = { -0.005f, 0.048f, 0.024f, 0f, -0.016f };
            float[] shellWidth = { 0.056f, 0.07f, 0.071f, 0.066f, 0.05f };
            const float heel = -0.135f, toe = 0.188f, sole = -0.07f;
            float Along(float z) => (z - heel) / (toe - heel) * (shellTop.Length - 1);
            float ShellHalf(float z, float t) => (Spline(Along(z), shellTop) - sole) * 0.5f * Mathf.Lerp(0.45f, 1f, Ends(t, 0.16f));
            float ShellWide(float z, float t) => Spline(Along(z), shellWidth) * Mathf.Lerp(0.5f, 1f, Ends(t, 0.16f));
            Transform Boot(string name, float outside)
            {
                var boot = Group(name, body);
                if (modelled)
                {
                    // The modelled boot has the same origin, sole height and toe as the one below.
                    string side = outside < 0f ? "L" : "R";
                    Gear(boot, $"GearBoot{side}Shell", boots);
                    Gear(boot, $"GearBoot{side}Dark", gear);
                    Gear(boot, $"GearBoot{side}Metal", metal);
                    Gear(boot, $"GearBoot{side}Accent", accent);
                    Merge(boot, name);
                    Hinge(boot, name);
                    return boot;
                }
                var line = new Vector3[N(18, 10, 6)];
                for (int i = 0; i < line.Length; i++)
                {
                    float z = Mathf.Lerp(heel, toe, i / (line.Length - 1f));
                    // The toe and heel come in blunt, but always down onto the sole: a shell that
                    // lifted off it at the ends left the boot standing on a blade, like a skate.
                    line[i] = new Vector3(0f, sole + ShellHalf(z, i / (line.Length - 1f)), z);
                }
                Piece("Shell", boot, Loft($"{name} Shell", line, N(16, 10, 6), t =>
                {
                    float z = Mathf.Lerp(heel, toe, t);
                    return new Vector2(ShellWide(z, t), ShellHalf(z, t));
                }, Vector3.right, squareness: 1.5f), boots);
                Piece("Cuff", boot, Loft("Cuff", Curve(N(8, 4, 3), new Vector3(0f, -0.035f, -0.045f), new Vector3(0f, 0.155f, -0.012f)), N(16, 10, 6),
                    t => new Vector2(Mathf.Lerp(0.066f, 0.07f, t), Mathf.Lerp(0.076f, 0.079f, t)), Vector3.right, squareness: 1.3f), boots);
                // A thick, moulded sole following the shell's outline.
                Piece("Sole", boot, Loft("Sole", Curve(N(14, 8, 4), new Vector3(0f, sole + 0.008f, heel - 0.004f), new Vector3(0f, sole + 0.008f, toe + 0.004f)), N(12, 8, 4),
                    t => new Vector2(ShellWide(Mathf.Lerp(heel, toe, t), t) + 0.003f, 0.012f),
                    Vector3.right, squareness: 2.2f), gear);
                if (!far)
                {
                    foreach (float z in new[] { 0.035f, 0.105f })
                    {
                        float t = (z - heel) / (toe - heel), width = Spline(Along(z), shellWidth), half = ShellHalf(z, t);
                        // A buckle strap lying over the arch of the shell, from side to side.
                        var over = new Vector3[N(12, 8, 0)];
                        var outward = new Vector3[over.Length];
                        for (int i = 0; i < over.Length; i++)
                        {
                            float a = Mathf.Lerp(8f, 172f, i / (over.Length - 1f)) * Mathf.Deg2Rad;
                            float x = Mathf.Sign(Mathf.Cos(a)) * Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 1f / 1.5f), y = Mathf.Pow(Mathf.Sin(a), 1f / 1.5f);
                            over[i] = new Vector3(x * (width + 0.002f), sole + half + y * (half + 0.002f), z);
                            outward[i] = new Vector3(x / width, y / half, 0f).normalized;
                        }
                        Piece("Strap", boot, Loft("Boot Strap", over, N(6, 4, 0), _ => new Vector2(0.01f, 0.0035f), Vector3.zero, outward, 3f), accent);
                        Make("Lever", boot, PrimitiveType.Cube, metal, new Vector3(outside * (width + 0.001f), sole + half * 1.45f, z), new Vector3(0.012f, 0.024f, 0.032f));
                    }
                    // The power strap wraps the top of the cuff.
                    var wrap = new Vector3[N(24, 14, 0) + 1];
                    var away = new Vector3[wrap.Length];
                    for (int i = 0; i < wrap.Length; i++)
                    {
                        float a = i / (wrap.Length - 1f) * Mathf.PI * 2f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                        wrap[i] = new Vector3(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 1f / 1.3f) * 0.0715f, 0.133f,
                                              -0.0155f + Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 1f / 1.3f) * 0.0805f);
                        away[i] = new Vector3(c, 0f, s);
                    }
                    Piece("Power Strap", boot, Loft("Power Strap", wrap, N(6, 4, 0), _ => new Vector2(0.015f, 0.003f), Vector3.zero, away, 3f, false), accent);
                }
                Merge(boot, name);
                Hinge(boot, name);
                return boot;
            }
            animator.bootL = Boot("Boot L", -1f);
            animator.bootR = Boot("Boot R", 1f);
            animator.cuffL = animator.bootL.Find("Cuff Hinge");
            animator.cuffR = animator.bootR.Find("Cuff Hinge");

            // ---------------------------------------------------------------- head

            bool hasSkinnedBody = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/Quaternius/Superhero_Male_FullBody.fbx") != null;
            var head = Group("Head", body);
            animator.head = head;
            Transform Face(string name, bool female, Material skinTone, Material hairColour, Material helmetColour, Material irisColour,
                           Material lipColour, Material lensColour)
            {
                var face = Group(name, head);
                if (!hasSkinnedBody)
                {
                    Piece("Head", face, Sculpt("Head", N(26, 16, 8), N(32, 20, 10), d => HeadPoint(d, female)), skinTone);

                    // From far off a face is only the colour of its skin.
                    if (!far)
                    {
                        foreach (float s in new[] { -1f, 1f })
                        {
                            var socket = new Vector3(s * 0.36f, 0.08f, 0.93f).normalized;
                            var eye = HeadPoint(socket, female) - socket * 0.0105f;
                            Make("Eye", face, PrimitiveType.Sphere, eyeWhite, eye, Vector3.one * 0.031f);
                            Make("Iris", face, PrimitiveType.Sphere, irisColour, eye + new Vector3(0f, 0f, 0.0128f), new Vector3(0.0165f, 0.0165f, 0.007f));
                            if (full) Make("Pupil", face, PrimitiveType.Sphere, gear, eye + new Vector3(0f, 0f, 0.0152f), new Vector3(0.0075f, 0.0075f, 0.003f));
                            Make("Lid", face, PrimitiveType.Sphere, skinTone, eye + new Vector3(0f, 0.0122f, 0.0015f), new Vector3(0.035f, 0.02f, 0.032f));
                            Make("Lashes", face, PrimitiveType.Sphere, gear, eye + new Vector3(s * 0.002f, 0.0035f, 0.0155f),
                                 new Vector3(female ? 0.035f : 0.03f, female ? 0.0042f : 0.0026f, 0.005f)).localRotation = Quaternion.Euler(0f, 0f, female ? -s * 6f : 0f);
                            var browAt = new Vector3(s * 0.36f, 0.27f, 0.89f).normalized;
                            Make("Brow", face, PrimitiveType.Sphere, hairColour, HeadPoint(browAt, female) + browAt * 0.002f,
                                 new Vector3(0.04f, female ? 0.0065f : 0.0095f, 0.012f)).localRotation = Quaternion.LookRotation(browAt) * Quaternion.Euler(0f, 0f, -s * (female ? 9f : 5f));
                        }

                        var bridge = FaceAt(-0.002f, female);
                        var nose = Curve(N(12, 8, 0), bridge + new Vector3(0f, 0f, -0.006f), new Vector3(0f, -0.02f, bridge.z + 0.011f),
                                         new Vector3(0f, -0.036f, bridge.z + (female ? 0.018f : 0.021f)), new Vector3(0f, -0.045f, bridge.z + 0.01f));
                        Piece("Nose", face, Loft("Nose", nose, N(10, 6, 0), t => new Vector2(Mathf.Lerp(0.0055f, 0.0098f, t), Mathf.Lerp(0.006f, 0.0098f, t)) * Ends(t, 0.2f),
                            Vector3.forward), skinTone);
                        if (full)
                            foreach (float s in new[] { -1f, 1f })
                                Make("Nostril", face, PrimitiveType.Sphere, skinTone, new Vector3(s * 0.0095f, -0.04f, bridge.z + 0.005f), new Vector3(0.012f, 0.0095f, 0.013f));

                        var mouth = FaceAt(-0.076f, female);
                        Make("Upper Lip", face, PrimitiveType.Sphere, lipColour, mouth + new Vector3(0f, 0.0055f, -0.0015f),
                             new Vector3(female ? 0.044f : 0.046f, female ? 0.011f : 0.008f, 0.014f));
                        Make("Lower Lip", face, PrimitiveType.Sphere, lipColour, mouth + new Vector3(0f, -0.0065f, -0.0025f),
                             new Vector3(female ? 0.04f : 0.042f, female ? 0.013f : 0.01f, 0.015f));
                        Make("Mouth", face, PrimitiveType.Sphere, gear, mouth + new Vector3(0f, 0f, 0.002f), new Vector3(0.041f, 0.0022f, 0.008f));
                    }
                }

                // The helmet: shell, dark vent slots in the grooves, ear pads, a short peak and a chin strap.
                // A shell of its own for each head: merging a head uses up the shapes it was made from.
                // (Modelled gear replaces all of it, and the goggles, below: see after the merge.)
                if (!modelled)
                {
                Piece("Shell", face, Helmet(N(30, 15, 8), N(44, 22, 12)), helmetColour);
                foreach (float x in far ? System.Array.Empty<float>() : Vents)
                    foreach (var (front, back) in new[] { (0.55f, 0.12f), (-0.2f, -0.62f) })
                    {
                        var slot = new Vector3[N(6, 4, 0)];
                        var outward = new Vector3[slot.Length];
                        for (int i = 0; i < slot.Length; i++)
                        {
                            var d = new Vector3(x, 0.82f, Mathf.Lerp(front, back, i / (slot.Length - 1f))).normalized;
                            slot[i] = HelmetPoint(d) + HelmetNormal(d) * 0.0008f;
                            outward[i] = HelmetNormal(d);
                        }
                        Piece("Vent", face, Loft("Vent", slot, N(8, 5, 0), t => new Vector2(0.0018f, 0.0065f * Ends(t, 0.25f)), Vector3.zero, outward), gear);
                    }
                // The ears are under the shell's own covers now; only a flat grille shows where they are.
                if (!far)
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var d = new Vector3(s, -0.42f, -0.08f).normalized;
                        var grille = Make("Ear Grille", face, PrimitiveType.Cylinder, gear, HelmetPoint(d) + HelmetNormal(d) * 0.0012f, new Vector3(0.05f, 0.0015f, 0.058f));
                        grille.localRotation = Quaternion.FromToRotation(Vector3.up, HelmetNormal(d));
                    }
                var peak = new Vector3[N(16, 10, 6)];
                var peakOut = new Vector3[peak.Length];
                for (int i = 0; i < peak.Length; i++)
                {
                    var flat = Dir(Mathf.Lerp(-50f, 50f, i / (peak.Length - 1f)), 0f);
                    var d = flat * Mathf.Sqrt(1f - 0.0441f) + Vector3.up * 0.21f;
                    peak[i] = HelmetPoint(d) + flat * 0.008f + Vector3.down * 0.002f;
                    peakOut[i] = flat;
                }
                Piece("Peak", face, Loft("Peak", peak, N(8, 6, 4), t => new Vector2(0.014f, 0.0035f) * Ends(t, 0.2f), Vector3.zero, peakOut), helmetColour);
                if (!far)
                {
                    // Route the chin strap from the ear pads along the jaw and just under the chin, not across the throat.
                    float jawW = female ? 0.068f : 0.076f;
                    var strap = new List<Vector3>(Curve(N(22, 12, 0),
                        new Vector3(-0.096f, -0.05f, -0.008f),
                        new Vector3(-jawW, -0.08f, 0.03f),
                        new Vector3(-0.04f, -0.108f, 0.07f),
                        new Vector3(0f, -0.116f, 0.084f),
                        new Vector3(0.04f, -0.108f, 0.07f),
                        new Vector3(jawW, -0.08f, 0.03f),
                        new Vector3(0.096f, -0.05f, -0.008f)));
                    var strapOut = new List<Vector3>(strap.Count);
                    foreach (var p in strap) strapOut.Add(new Vector3(p.x, p.y - 0.02f, p.z).normalized);
                    Piece("Chin Strap", face, Loft("Chin Strap", strap, N(6, 4, 0), t => new Vector2(0.0022f, 0.0062f), Vector3.zero, strapOut, 2f), gear);
                    if (full)
                        Make("Strap Buckle", face, PrimitiveType.Cube, metal, strap[5] + strapOut[5] * 0.002f, new Vector3(0.011f, 0.014f, 0.007f))
                            .localRotation = Quaternion.LookRotation(strapOut[5]);
                }

                // Goggles pushed up onto the front of the helmet: a frame, a curved mirrored lens,
                // and the strap round the back in the trim colour.
                Vector3[] Arc(float from, float to, int count, float height, float off, out Vector3[] normals)
                {
                    var points = new Vector3[count];
                    normals = new Vector3[count];
                    for (int i = 0; i < count; i++)
                    {
                        var d = Dir(Mathf.Lerp(from, to, i / (count - 1f)), height);
                        normals[i] = HelmetNormal(d);
                        points[i] = HelmetPoint(d) + normals[i] * off;
                    }
                    return points;
                }
                if (!far)
                    Piece("Goggle Frame", face, Loft("Goggle Frame", Arc(-66f, 66f, N(26, 14, 0), 0.48f, 0.01f, out var frameOut), N(12, 8, 0),
                        t => new Vector2(0.0095f, 0.027f * Ends(t, 0.07f)), Vector3.zero, frameOut, 1.8f), gear);
                Piece("Goggle Lens", face, Loft("Goggle Lens", Arc(-60f, 60f, N(24, 14, 8), 0.48f, 0.0165f, out var lensOut), N(12, 8, 4),
                    t => new Vector2(0.006f, 0.021f * Ends(t, 0.06f)), Vector3.zero, lensOut, 1.6f), lensColour);
                Piece("Goggle Strap", face, Loft("Goggle Strap", Arc(60f, 300f, N(30, 16, 10), 0.48f, 0.004f, out var strapAround), N(6, 4, 4),
                    t => new Vector2(0.003f, 0.016f), Vector3.zero, strapAround, 2f), accent);
                }

                // Hair showing neatly below the back and sides of the helmet.
                // It thins out into the skin at its sides and foot.
                bool realHair = ClothesPattern.Load($"{(female ? "Female" : "Male")}-hair") != null;
                if (!realHair)
                Piece("Nape", face, Grid("Nape", N(10, 6, 3), N(20, 10, 6), (u, v) =>
                {
                    var d = Dir(Mathf.Lerp(242f, 118f, u), Mathf.Lerp(-0.46f, 0.12f, v));
                    float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(Mathf.Min(u, 1f - u) / 0.12f, v / 0.22f));
                    return SkinPoint(d, female) + d * Mathf.Lerp(-0.003f, 0.006f, edge);
                }, false), hairColour);
                if (female && !realHair)
                {
                    if (!hasSkinnedBody)
                    {
                        Piece("Fringe", face, Grid("Fringe", N(6, 4, 3), N(24, 14, 8), (u, v) =>
                        {
                            float low = 0.355f + 0.05f * Mathf.Abs(Mathf.Sin(u * Mathf.PI * 4.5f));
                            var d = Dir(Mathf.Lerp(44f, -44f, u), Mathf.Lerp(low, 0.6f, v));
                            return HeadPoint(d, true) + d * 0.005f;
                        }, false), hairColour);
                    }
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var points = new List<Vector3>();
                        foreach (var d in new[] { Dir(s * 74f, 0.34f), Dir(s * 78f, 0.16f), Dir(s * 79f, 0f), Dir(s * 77f, -0.16f) })
                            points.Add(SkinPoint(d, true) + d * 0.001f);
                        Piece("Lock", face, Loft("Lock", Curve(N(12, 8, 4), points.ToArray()), N(8, 6, 4),
                            t => new Vector2(Mathf.Lerp(0.0045f, 0.0015f, t), Mathf.Lerp(0.013f, 0.0025f, t * t)) * Ends(t, 0.12f),
                            new Vector3(s, 0f, 0f)), hairColour);
                    }
                    var tail = Curve(N(16, 10, 6), new Vector3(0f, -0.018f, -0.112f), new Vector3(0f, -0.042f, -0.148f), new Vector3(0f, -0.095f, -0.178f),
                                     new Vector3(0f, -0.17f, -0.188f), new Vector3(0f, -0.245f, -0.165f));
                    Piece("Ponytail", face, Loft("Ponytail", tail, N(12, 8, 6), t =>
                    {
                        float r = t < 0.15f ? Mathf.Lerp(0.024f, 0.02f, t / 0.15f) : Mathf.Lerp(0.03f, 0.008f, Mathf.Pow((t - 0.15f) / 0.85f, 1.4f));
                        return new Vector2(r * 1.15f, r) * Ends(t, 0.06f);
                    }, Vector3.right), hairColour);
                    if (!far) Make("Hair Band", face, PrimitiveType.Sphere, accent, tail[tail.Length * 3 / 16], new Vector3(0.048f, 0.028f, 0.042f));
                }
                Merge(face, name);
                // Hair made on the head itself (rider_hair.py): all of it for a bare head, what hangs out below for one with a hat on.
                if (realHair)
                    foreach (var (group, part) in new[] { (HeadwearBuilder.HairName, "hair"), (HeadwearBuilder.NapeName, "nape") })
                    {
                        var of = Group(group, face);
                        Piece(group, of, HeadPiece(part, female, !full), hairColour);
                        Merge(of, $"{group} {name}");
                        of.gameObject.SetActive(part == "nape");
                    }
                if (modelled)
                {
                    // Each piece of headwear is a group of its own (HeadwearBuilder switches them by
                    // name): the helmet and goggles (mirrored lens) first, then the beanies and the gaiter.
                    Transform Worn(string piece, Vector3 at, params (string model, Material material)[] parts)
                    {
                        var group = Group(piece, face);
                        group.localPosition = at;
                        foreach (var (model, m) in parts) Gear(group, model, m);
                        Merge(group, $"{piece} {name}");
                        return group;
                    }
                    Worn("GearHelmet", Vector3.zero, ("GearHelmetShell", helmetColour), ("GearHelmetDark", gear),
                         ("GearHelmetAccent", accent), ("GearHelmetMetal", metal));
                    Worn("GearGoggles", Vector3.zero, ("GearGogglesLens", lensColour), ("GearGogglesFrame", gear),
                         ("GearGogglesStrap", accent));
                    Worn("GearBeanie", Vector3.zero, ("GearBeanieFabric", accent), ("GearBeanieAccent", jacket)).gameObject.SetActive(false);
                    Worn("GearBeaniePom", Vector3.zero, ("GearBeaniePomFabric", accent), ("GearBeaniePomAccent", jacket),
                         ("GearBeaniePomPom", accent)).gameObject.SetActive(false);
                    // The gaiter's origin is mid-neck, 0.12 m under the head's.
                    Worn("GearGaiter", new Vector3(0f, -0.12f, 0f), ("GearNeckGaiterFabric", accent), ("GearNeckGaiterAccent", jacket),
                         ("GearNeckGaiterDark", gear)).gameObject.SetActive(false);
                }
                return face;
            }
            var faceMale = Face("Erkek", false, skin, hair, helmet, iris, lips, lens);
            var faceFemale = Face("Kadın", true, skinF, hairF, helmetF, irisF, lipsF, lensF);
            faceFemale.gameObject.SetActive(false);

            // ---------------------------------------------------------------- backpack

            // Against the back, turned with the torso. Its back face stays clear of skis carried
            // against it.
            var pack = Group("Backpack", body);
            animator.backpack = pack;
            if (modelled)
            {
                // A freeride pack (rider_gear.py) with the same origin and back as the one below.
                Gear(pack, "GearBackpackFabric", accent);
                Strapless(Gear(pack, "GearBackpackDark", gear));
                Strapless(Gear(pack, "GearBackpackAccent", jacket));
                Strapless(Gear(pack, "GearBackpackMetal", metal));
            }
            else
            {
            // Fuller at the foot, narrower and rounder at the top.
            Piece("Bag", pack, Loft("Bag", Curve(N(18, 8, 5), new Vector3(0f, -0.18f, -0.006f), new Vector3(0f, -0.02f, -0.012f), new Vector3(0f, 0.175f, 0f)), N(20, 10, 6),
                t => new Vector2(Mathf.Lerp(0.122f, 0.1f, t * t), Mathf.Lerp(0.062f, 0.046f, t)) * Ends(t, 0.17f),
                Vector3.right, squareness: 1.65f), accent);
            if (!far)
            {
                // The padded panel against the back, and a darker base that takes the wear.
                Piece("Back Panel", pack, Loft("Back Panel", Curve(N(10, 6, 0), new Vector3(0f, -0.155f, 0.046f), new Vector3(0f, 0.14f, 0.038f)), N(14, 8, 0),
                    t => new Vector2(0.088f, 0.016f) * Ends(t, 0.2f), Vector3.right, squareness: 1.8f), gear);
                Piece("Base", pack, Loft("Pack Base", Curve(N(6, 4, 0), new Vector3(0f, -0.187f, -0.008f), new Vector3(0f, -0.128f, -0.009f)), N(20, 10, 0),
                    t => new Vector2(0.123f, 0.065f) * Mathf.Lerp(0.72f, 1f, Mathf.Sqrt(t)), Vector3.right, squareness: 1.65f, caps: true), gear);
                // The lid, buckled down over the top.
                Piece("Lid", pack, Loft("Pack Lid", Curve(N(12, 8, 0), new Vector3(0f, 0.128f, -0.058f), new Vector3(0f, 0.19f, -0.034f), new Vector3(0f, 0.188f, 0.022f), new Vector3(0f, 0.15f, 0.036f)), N(14, 8, 0),
                    t => new Vector2(0.092f, 0.011f) * Ends(t, 0.14f), Vector3.right, squareness: 1.9f), accent);
                Piece("Pocket", pack, Loft("Pack Pocket", Curve(N(10, 6, 0), new Vector3(0f, -0.125f, -0.064f), new Vector3(0f, 0.055f, -0.062f)), N(14, 8, 0),
                    t => new Vector2(0.078f, 0.022f) * Ends(t, 0.22f), Vector3.right, squareness: 1.8f), accent);
                Piece("Zip", pack, Loft("Pack Zip", Curve(N(14, 8, 0), new Vector3(-0.062f, -0.01f, -0.081f), new Vector3(0f, 0.032f, -0.087f), new Vector3(0.062f, -0.01f, -0.081f)), N(6, 4, 0),
                    _ => new Vector2(0.0028f, 0.0028f), Vector3.forward, squareness: 2f, caps: true), gear);
                Make("Zip Pull", pack, PrimitiveType.Cube, metal, new Vector3(0.064f, -0.024f, -0.083f), new Vector3(0.007f, 0.024f, 0.004f));
                // Two straps down from the lid to the base, each with its buckle.
                foreach (float x in new[] { -0.05f, 0.05f })
                {
                    Piece("Lid Strap", pack, Loft("Lid Strap", Curve(N(14, 8, 0), new Vector3(x, 0.15f, -0.066f), new Vector3(x, 0.07f, -0.083f), new Vector3(x, -0.07f, -0.089f), new Vector3(x, -0.15f, -0.07f)), N(6, 4, 0),
                        _ => new Vector2(0.0085f, 0.0025f), Vector3.right, squareness: 3f, caps: true), gear);
                    Make("Lid Buckle", pack, PrimitiveType.Cube, gear, new Vector3(x, 0.084f, -0.087f), new Vector3(0.027f, 0.022f, 0.009f));
                }
                foreach (float s2 in new[] { -1f, 1f })
                {
                    // A stretch pocket on each side and a compression strap across it.
                    Piece("Side Pocket", pack, Loft("Side Pocket", Curve(N(8, 6, 0), new Vector3(s2 * 0.108f, -0.14f, -0.012f), new Vector3(s2 * 0.105f, -0.025f, -0.012f)), N(10, 6, 0),
                        t => new Vector2(0.017f, 0.038f) * Ends(t, 0.18f), Vector3.right, squareness: 1.8f), gear);
                    Piece("Side Strap", pack, Loft("Side Strap", Curve(N(10, 6, 0), new Vector3(s2 * 0.092f, 0.07f, -0.056f), new Vector3(s2 * 0.116f, 0.062f, -0.01f), new Vector3(s2 * 0.092f, 0.07f, 0.04f)), N(6, 4, 0),
                        _ => new Vector2(0.002f, 0.008f), Vector3.right, squareness: 3f, caps: true), gear);
                }
                Piece("Handle", pack, Loft("Handle", Curve(N(10, 6, 0), new Vector3(-0.034f, 0.168f, 0.026f), new Vector3(0f, 0.215f, 0.03f), new Vector3(0.034f, 0.168f, 0.026f)), N(6, 4, 0),
                    _ => new Vector2(0.004f, 0.01f), Vector3.forward, squareness: 2f, caps: true), gear);
            }
            }
            // The harness is part of the coat itself (SkinDresser.AddHarness), so it bends and
            // twists with it instead of cutting through it.
            Merge(pack, "Backpack");
            // Frozen far figures go without a pack: they are mostly seen without one, as in the wardrobe's default.
            if (far) pack.gameObject.SetActive(false);

            // Things to hold: beer, a hot drink, food and a cigarette.
            var amber = material("Beer", new Color(0.85f, 0.52f, 0.06f), 0.8f);
            var foam = material("Foam", new Color(0.97f, 0.95f, 0.88f), 0.2f);
            var cup = material("Cup", new Color(0.66f, 0.1f, 0.08f), 0.4f);
            var bun = material("Bun", new Color(0.75f, 0.5f, 0.22f), 0.15f);
            var meat = material("Sausage", new Color(0.55f, 0.2f, 0.1f), 0.4f);
            var paper = material("Paper", new Color(0.95f, 0.94f, 0.9f), 0.1f);
            var ember = material("Ember", new Color(1f, 0.35f, 0.04f), 0.2f);
            ember.EnableKeyword("_EMISSION");
            ember.SetColor("_EmissionColor", new Color(2.2f, 0.6f, 0.05f));
            Transform Held(string name)
            {
                var group = Group(name, body);
                group.gameObject.SetActive(false);
                return group;
            }
            // A real glass with beer and a head in it, and a mug of coffee (Tools/Blender/drinks.py);
            // the solid stand-ins only if the models are missing. Held by the middle.
            var beer = Held("Beer");
            if (!PrototypeSceneBuilder.Beer(beer, new Vector3(0f, -0.076f, 0f)))
            {
                Make("Glass", beer, PrimitiveType.Cylinder, amber, Vector3.zero, new Vector3(0.08f, 0.075f, 0.08f));
                Make("Foam", beer, PrimitiveType.Cylinder, foam, new Vector3(0f, 0.085f, 0f), new Vector3(0.083f, 0.014f, 0.083f));
            }
            var hot = Held("Hot Drink");
            if (!PrototypeSceneBuilder.Coffee(hot, new Vector3(0f, -0.053f, 0f), cup))
            {
                Make("Cup", hot, PrimitiveType.Cylinder, cup, Vector3.zero, new Vector3(0.085f, 0.055f, 0.085f));
                Make("Top", hot, PrimitiveType.Cylinder, boots, new Vector3(0f, 0.058f, 0f), new Vector3(0.072f, 0.004f, 0.072f));
            }
            var food = Held("Food");
            Make("Bun", food, PrimitiveType.Capsule, bun, Vector3.zero, new Vector3(0.075f, 0.09f, 0.065f)).localRotation = Quaternion.Euler(0f, 0f, 90f);
            Make("Filling", food, PrimitiveType.Capsule, meat, new Vector3(0f, 0.03f, 0f), new Vector3(0.04f, 0.11f, 0.04f)).localRotation = Quaternion.Euler(0f, 0f, 90f);
            var cigarette = Held("Cigarette");
            Make("Stick", cigarette, PrimitiveType.Cylinder, paper, new Vector3(0f, 0f, 0.03f), new Vector3(0.016f, 0.05f, 0.016f)).localRotation = Quaternion.Euler(90f, 0f, 0f);
            Make("Tip", cigarette, PrimitiveType.Sphere, ember, new Vector3(0f, 0f, 0.083f), Vector3.one * 0.018f);
            // Ice axes: a bent shaft with a rubber grip and a rest for the hand, a drooped pick with teeth, a hammer
            // behind. The origin is where the fist holds; the pick points along +z.
            var shaftPaint = material("Axe Shaft", new Color(0.80f, 0.20f, 0.05f), 0.5f);
            var steelTool = material("Axe Steel", new Color(0.34f, 0.36f, 0.39f), 0.62f);
            animator.axes = new Transform[2];
            for (int side = 0; side < 2; side++)
            {
                var axe = Held(side == 0 ? "Ice Axe L" : "Ice Axe R");
                Piece("Grip", axe, Loft("Axe Grip", Curve(8, new Vector3(0f, -0.06f, 0f), new Vector3(0f, 0.01f, 0.004f), new Vector3(0f, 0.09f, -0.004f)), 12,
                    t => new Vector2(0.0125f, 0.0165f) * (1f + 0.06f * Mathf.Sin(t * 40f)), Vector3.right, squareness: 2.4f, caps: true), gear);
                Piece("Rest", axe, Loft("Axe Rest", Curve(6, new Vector3(0f, -0.062f, -0.012f), new Vector3(0f, -0.068f, 0.022f), new Vector3(0f, -0.05f, 0.042f)), 8,
                    t => new Vector2(0.011f, 0.005f), Vector3.right, squareness: 2.5f, caps: true), gear);
                Piece("Shaft", axe, Loft("Axe Shaft", Curve(12, new Vector3(0f, 0.08f, -0.004f), new Vector3(0f, 0.2f, -0.032f), new Vector3(0f, 0.33f, -0.03f), new Vector3(0f, 0.45f, 0.004f)), 12,
                    t => new Vector2(0.0095f, 0.0145f), Vector3.right, squareness: 3f, caps: true), shaftPaint);
                Piece("Head", axe, Loft("Axe Head", Curve(8, new Vector3(0f, 0.452f, -0.052f), new Vector3(0f, 0.462f, 0.004f), new Vector3(0f, 0.458f, 0.05f)), 10,
                    t => new Vector2(0.009f, 0.014f), Vector3.right, squareness: 3f, caps: true), steelTool);
                Piece("Hammer", axe, Loft("Axe Hammer", Curve(4, new Vector3(0f, 0.452f, -0.078f), new Vector3(0f, 0.452f, -0.05f)), 12,
                    t => new Vector2(0.013f, 0.015f), Vector3.right, squareness: 2.6f, caps: true), steelTool);
                Piece("Pick", axe, Loft("Axe Pick", Curve(12, new Vector3(0f, 0.458f, 0.04f), new Vector3(0f, 0.456f, 0.1f), new Vector3(0f, 0.442f, 0.145f), new Vector3(0f, 0.418f, 0.186f)), 8,
                    t => new Vector2(0.0024f, Mathf.Lerp(0.0135f, 0.002f, t * t)), Vector3.right, squareness: 3f, caps: true), steelTool);
                for (int tooth = 0; tooth < 5; tooth++)
                    Make("Tooth", axe, PrimitiveType.Cube, steelTool, new Vector3(0f, 0.441f - tooth * tooth * 0.0012f, 0.085f + tooth * 0.018f), new Vector3(0.0035f, 0.008f, 0.008f)).localRotation = Quaternion.Euler(45f, 0f, 0f);
                animator.axes[side] = axe;
            }

            // A marshmallow on a long peeled stick, for the fire pit; the origin is the marshmallow.
            var roast = Held("Marshmallow Stick");
            Piece("Stick", roast, Loft("Roasting Stick", Curve(12, new Vector3(0f, 0f, -1.16f), new Vector3(0.008f, 0.005f, -0.72f), new Vector3(-0.005f, -0.002f, -0.34f), new Vector3(0f, 0f, 0.012f)), 8,
                t => Vector2.one * Mathf.Lerp(0.0075f, 0.0034f, t), Vector3.right, squareness: 2f, caps: true), material("Roasting Stick", new Color(0.50f, 0.35f, 0.20f), 0.12f));
            Piece("Marshmallow", roast, Loft("Marshmallow", Curve(14, new Vector3(0f, 0f, -0.021f), new Vector3(0f, 0f, 0.021f)), 20,
                t => Vector2.one * (0.018f * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(2f * t - 1f), 5f)), 0.2f)), Vector3.right, squareness: 2f, caps: true),
                material("Marshmallow", new Color(0.96f, 0.94f, 0.89f), 0.18f));
            animator.props = new[] { beer, hot, food, cigarette, roast };

            // ---------------------------------------------------------------- poles, skis, board

            // A pole is stretched like a 2-unit cylinder of radius 0.5 from the hand (-y) to the
            // tip (+y), 0.025 m across, so its shape is drawn in those units: a grip above the
            // hand, the shaft, a basket and a steel tip. Its colours come from a strip of texture.
            const float poleTop = -1.14f, poleBottom = 1.05f;
            var poleRings = far
                ? new[] { R(poleTop, 0.7f, 0.7f), R(-0.78f, 0.95f, 0.95f), R(-0.76f, 0.5f, 0.5f), R(0.86f, 1.5f, 1.5f), R(poleBottom, 0.04f, 0.04f) }
                : new[]
            {
                R(poleTop, 0.5f, 0.5f), R(-1.13f, 0.82f, 0.82f), R(-1.1f, 0.94f, 0.94f), R(-1.05f, 0.9f, 0.9f), R(-1f, 0.84f, 0.84f),
                R(-0.95f, 0.9f, 0.9f), R(-0.9f, 0.84f, 0.84f), R(-0.84f, 0.9f, 0.9f), R(-0.79f, 1f, 1f), R(-0.775f, 0.62f, 0.62f),
                R(-0.76f, 0.5f, 0.5f), R(0.82f, 0.46f, 0.46f), R(0.845f, 0.46f, 0.46f), R(0.85f, 1.9f, 1.9f), R(0.875f, 1.9f, 1.9f),
                R(0.88f, 0.42f, 0.42f), R(0.96f, 0.34f, 0.34f), R(1f, 0.2f, 0.2f), R(poleBottom, 0.04f, 0.04f)
            };
            var poleMesh = Revolve("Pole", N(10, 6, 4), poleRings);
            // Modelled poles: one mesh in the stretched unit space below (grip at the hand, tip at
            // +1) with a sub-mesh for each of the shaft, grip, trim and carbide tip.
            Mesh gearPole = null;
            if (modelled)
            {
                var toBone = GearFit.PoleToBone();
                var parts = new List<CombineInstance>();
                foreach (string part in new[] { "Shaft", "Dark", "Accent", "Metal" })
                {
                    var one = GearModels.Load("GearPole" + part, toBone);
                    if (one) parts.Add(new CombineInstance { mesh = one });
                }
                if (parts.Count == 4)
                {
                    gearPole = new Mesh { name = "Gear Pole" };
                    gearPole.CombineMeshes(parts.ToArray(), false, false);
                    gearPole.RecalculateBounds();
                    Save(folder, gearPole);
                }
                foreach (var one in parts) Object.DestroyImmediate(one.mesh);
            }
            var poleVertices = poleMesh.vertices;
            var poleUv = new Vector2[poleVertices.Length];
            for (int i = 0; i < poleVertices.Length; i++) poleUv[i] = new Vector2(0.5f, Mathf.InverseLerp(poleTop, poleBottom, poleVertices[i].y));
            poleMesh.uv = poleUv;
            Save(folder, poleMesh);
            var pole = material("Pole", Color.white, 0.6f);
            pole.SetFloat("_Metallic", 0.45f);
            pole.SetTexture("_BaseMap", Paint(folder, "Pole Colours", 4, 128, (x, y, u, v) =>
            {
                float at = Mathf.Lerp(poleTop, poleBottom, v);
                if (at < -0.77f) return new Color(0.07f, 0.07f, 0.08f);                       // rubber grip
                if (at < -0.62f) return new Color(0.85f, 0.12f, 0.08f);                       // a band of colour
                if (at > 0.835f && at < 0.885f) return new Color(0.06f, 0.06f, 0.07f);         // basket
                if (at > 0.9f) return new Color(0.4f, 0.41f, 0.43f);                          // tip
                return new Color(0.78f, 0.8f, 0.83f);                                         // aluminium
            }, false));
            EditorUtility.SetDirty(pole);
            Material[] poleParts = null;
            if (gearPole)
            {
                var shaft = material("PoleShaft", new Color(0.78f, 0.8f, 0.83f), 0.6f);
                shaft.SetFloat("_Metallic", 0.45f);
                var band = material("PoleTrim", new Color(0.85f, 0.12f, 0.08f), 0.5f);
                var tip = material("PoleTip", new Color(0.4f, 0.41f, 0.43f), 0.55f);
                tip.SetFloat("_Metallic", 0.8f);
                // Sub-mesh order: shaft, grip (dark), trim, carbide tip.
                poleParts = new[] { shaft, gear, band, tip };
            }
            for (int i = 0; i < 2; i++)
            {
                if (gearPole)
                {
                    var one = new GameObject(i == 0 ? "Pole L" : "Pole R", typeof(MeshFilter), typeof(MeshRenderer));
                    one.transform.SetParent(body, false);
                    one.GetComponent<MeshFilter>().sharedMesh = gearPole;
                    one.GetComponent<MeshRenderer>().sharedMaterials = poleParts;
                    if (i == 0) animator.poleL = one.transform;
                    else animator.poleR = one.transform;
                    continue;
                }
                var stick = Make(i == 0 ? "Pole L" : "Pole R", body, PrimitiveType.Cylinder, pole, Vector3.zero, Vector3.one);
                stick.GetComponent<MeshFilter>().sharedMesh = poleMesh;
                if (i == 0) animator.poleL = stick;
                else animator.poleR = stick;
            }

            // Underside: P-tex base, steel edges and sidewalls, with a metal/gloss map so the edges shine like steel.
            var skiUnder = material("SkiUnder", Color.white, 1f);
            skiUnder.SetTexture("_BaseMap", Paint(folder, "Ski Under", 64, 256, (x, y, u, v) => SkiUnderside(x, y, u, v, false), false));
            skiUnder.SetTexture("_MetallicGlossMap", Paint(folder, "Ski Under Metal", 64, 256, (x, y, u, v) => SkiUnderside(x, y, u, v, true), false));
            skiUnder.EnableKeyword("_METALLICSPECGLOSSMAP");
            skiUnder.SetFloat("_Smoothness", 1f);
            EditorUtility.SetDirty(skiUnder);
            var binding = material("SkiBinding", new Color(0.11f, 0.115f, 0.13f), 0.55f);

            SkiShape Ski(string name, Material m)
            {
                var ski = new GameObject(name);
                ski.transform.SetParent(body, false);
                var shape = ski.AddComponent<SkiShape>();
                ski.GetComponent<MeshRenderer>().sharedMaterials = new[] { m, skiUnder, binding };
                return shape;
            }
            // A clear lacquered top: glossy, so the sky and sun slide along it.
            var skiTop = material("SkiTop", Color.white, 0.88f);
            skiTop.SetTexture("_BaseMap", SkiPrint(folder, "Ski Print", new Color(0.86f, 0.13f, 0.08f), new Color(0.07f, 0.07f, 0.09f), new Color(0.96f, 0.95f, 0.92f), false));
            EditorUtility.SetDirty(skiTop);
            var boardTop = material("BoardTop", Color.white, 0.84f);
            boardTop.SetTexture("_BaseMap", SkiPrint(folder, "Board Print", new Color(0.96f, 0.73f, 0.06f), new Color(0.07f, 0.07f, 0.09f), new Color(0.97f, 0.96f, 0.93f), true));
            EditorUtility.SetDirty(boardTop);
            animator.skiL = Ski("Ski L", skiTop);
            animator.skiR = Ski("Ski R", skiTop);
            if (modelled)
            {
                // A modelled binding rides the deck under each boot (SkiShape.bindingModel); the
                // block binding in the ski's own mesh is left out. Sunk a little so the boot's
                // sole meets its pads.
                foreach (var ski in new[] { animator.skiL, animator.skiR })
                {
                    var mount = Group("Binding", ski.transform);
                    Gear(mount, "GearBindingDark", binding);
                    Gear(mount, "GearBindingMetal", metal);
                    Gear(mount, "GearBindingAccent", accent);
                    Merge(mount, ski.name + " Binding");
                    if (mount.childCount > 0) { ski.bindings = false; ski.bindingModel = mount; }
                    else Object.DestroyImmediate(mount.gameObject);
                }
            }
            animator.board = Ski("Snowboard", boardTop);
            animator.board.halfLength = 0.775f;         // a 155 cm all-mountain board
            animator.board.waistHalfWidth = 0.125f;
            animator.board.endHalfWidth = 0.15f;
            animator.board.mountOffset = 0f;
            animator.board.tipRise = animator.board.tailRise = 0.09f;
            animator.board.bindings = false;

            var look = rider.AddComponent<RiderLook>();
            look.torso = animator.torso;
            look.pelvis = animator.pelvis;
            look.jacketParts = jacketParts.ToArray();
            look.pantsParts = pantsParts.ToArray();
            look.accentParts = accentParts.ToArray();
            // On a live figure only the big parts cast shadows: each caster is another draw.
            if (detail == Detail.Live)
                foreach (var renderer in body.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var part = renderer.transform;
                    var m = renderer.sharedMaterial;
                    bool big = part.GetComponent<BodyTube>() || part.GetComponent<SkiShape>() || m == helmet || m == helmetF
                               || part.IsChildOf(animator.bootL) || part.IsChildOf(animator.bootR) || part.IsChildOf(pack);
                    if (!big) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

            look.outfits = new[]
            {
                new RiderLook.Outfit { name = "Erkek", jacket = jacket, pants = pants, accent = accent, torso = torsoMaleProfile, hair = faceMale.gameObject },
                new RiderLook.Outfit
                {
                    name = "Kadın", jacket = jacketF, pants = pantsF, accent = accentF, torso = torsoFemaleProfile,
                    pelvisScale = new Vector3(0.36f, 0.23f, 0.26f), hair = faceFemale.gameObject
                }
            };

            // The ready-made skinned bodies over the pose (see SkinDresser); the tube body and
            // the sculpted face give way to them, while helmet hair and ponytail stay visible.
            animator.skins = null;
            var skinMale = SkinDresser.Dress(folder, body, animator, false, jacket, pants, accent, gear, material, !far, far, !full);
            var skinFemale = SkinDresser.Dress(folder, body, animator, true, jacketF, pantsF, accentF, gear, material, !far, far, !full);
            if (skinMale && skinFemale)
            {
                look.outfits[0].skin = skinMale.GetComponentInChildren<SkinnedMeshRenderer>(true);
                foreach (var r in skinMale.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.sharedMesh && r.sharedMesh.subMeshCount >= 4) look.outfits[0].skin = r;
                foreach (var r in skinFemale.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.sharedMesh && r.sharedMesh.subMeshCount >= 4) look.outfits[1].skin = r;
                skinFemale.gameObject.SetActive(false);
                SkinDresser.HideOldBody(animator, new HashSet<Material> { skin, skinF, eyeWhite, iris, irisF, lips, lipsF });
            }
        }

        /// <summary>count points round a level ring at a height.</summary>
        static Vector3[] Ring(float y, float width, float depth, int count)
        {
            var points = new Vector3[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                points[i] = new Vector3(Mathf.Cos(a) * width, y, Mathf.Sin(a) * depth);
            }
            return points;
        }

        /// <summary>Directions straight out from the up axis through a ring, resampled to count.</summary>
        static Vector3[] Outward(Vector3[] ring, int count)
        {
            var points = Curve(count, ring);
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(points[i].x, 0f, points[i].z).normalized;
            return points;
        }
    }
}
