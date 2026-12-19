using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Builds runtime headwear meshes (slouchy knit beanie and full-scalp hair cap when bareheaded)
    /// and switches the rider's head group between Helmet, Beanie and None while keeping existing hair intact.
    /// </summary>
    public static class HeadwearBuilder
    {
        const string BeanieName = "RuntimeBeanie";
        const string CrownHairName = "RuntimeCrownHair";

        static Mesh beanieMeshMale, beanieMeshFemale;
        static Mesh crownHairMale, crownHairFemale;
        static Texture2D knitTexture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            beanieMeshMale = beanieMeshFemale = null;
            crownHairMale = crownHairFemale = null;
            knitTexture = null;
        }

        // Modelled headwear (Blender: rider_gear.py), each a group the figure's builder made under the head group.
        public const string GearHelmetName = "GearHelmet", GearGogglesName = "GearGoggles",
                            GearBeanieName = "GearBeanie", GearPomBeanieName = "GearBeaniePom", GearGaiterName = "GearGaiter";

        /// <summary>Hair made on the head itself: the whole of it, and what shows below a hat.</summary>
        public const string HairName = "Hair Whole", NapeName = "Nape Whole";

        /// <summary>Applies headwear visibility on an outfit's head group (the GameObject stored in Outfit.hair).</summary>
        public static void Apply(GameObject headGroup, HeadwearStyle style, bool female,
                                 Material accentMat, ref Material beanieMatInstance) =>
            Apply(headGroup, style, female, accentMat, ref beanieMatInstance, false);

        /// <summary>
        /// Same, with the neck gaiter. A head group that carries the modelled gear (a child named
        /// GearHelmet) switches those groups: helmet or beanie or pom beanie or none, goggles over
        /// whatever is worn on the head but bare hair, gaiter on its own. Any other head group keeps
        /// the older built-in helmet and knit beanie.
        /// </summary>
        public static void Apply(GameObject headGroup, HeadwearStyle style, bool female,
                                 Material accentMat, ref Material beanieMatInstance, bool neckGaiter)
        {
            if (!headGroup) return;
            var root = headGroup.transform;
            if (FindChild(root, GearHelmetName))
            {
                ApplyModelled(root, style, female, neckGaiter);
                return;
            }

            Material hairMat = null;
            bool showHelmet = style == HeadwearStyle.Helmet;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                string n = child.name;
                if (n == BeanieName || n == CrownHairName) continue;

                // Hair volume on the head is hidden under a helmet or beanie; the nape and ponytail hang out below.
                if (IsHairPart(n))
                {
                    if (!hairMat && child.TryGetComponent(out Renderer hr)) hairMat = hr.sharedMaterial;
                    child.gameObject.SetActive(!(style != HeadwearStyle.None && HidesUnderHat(n)));
                    continue;
                }
                if (IsHelmetOrGogglePart(n))
                    child.gameObject.SetActive(showHelmet);
            }

            // Knit beanie (shown only for HeadwearStyle.Beanie).
            var beanieGo = FindChild(root, BeanieName);
            if (style == HeadwearStyle.Beanie || style == HeadwearStyle.PomBeanie)
            {
                if (!beanieGo)
                {
                    beanieGo = new GameObject(BeanieName, typeof(MeshFilter), typeof(MeshRenderer));
                    beanieGo.transform.SetParent(root, false);
                    beanieGo.GetComponent<MeshFilter>().sharedMesh = GetBeanieMesh(female);
                }
                beanieGo.SetActive(true);
                var mr = beanieGo.GetComponent<MeshRenderer>();
                EnsureBeanieMaterial(accentMat, ref beanieMatInstance);
                if (beanieMatInstance) mr.sharedMaterial = beanieMatInstance;
            }
            else if (beanieGo)
            {
                beanieGo.SetActive(false);
            }

            // When both helmet and beanie are off, add a scalp hair cap matching the character's hair
            // so the upper skull isn't bare above the nape/ponytail.
            var crownGo = FindChild(root, CrownHairName);
            if (style == HeadwearStyle.None && hairMat)
            {
                if (!crownGo)
                {
                    crownGo = new GameObject(CrownHairName, typeof(MeshFilter), typeof(MeshRenderer));
                    crownGo.transform.SetParent(root, false);
                    crownGo.GetComponent<MeshFilter>().sharedMesh = GetCrownHairMesh(female);
                }
                crownGo.SetActive(true);
                crownGo.GetComponent<MeshRenderer>().sharedMaterial = hairMat;
            }
            else if (crownGo)
            {
                crownGo.SetActive(false);
            }
        }

        /// <summary>Which of the modelled groups show for a headwear choice (pure, for tests).</summary>
        public static void Visible(HeadwearStyle style, bool neckGaiter,
                                   out bool helmet, out bool goggles, out bool beanie, out bool pom, out bool gaiter)
        {
            helmet = style == HeadwearStyle.Helmet;
            beanie = style == HeadwearStyle.Beanie;
            pom = style == HeadwearStyle.PomBeanie;
            goggles = style != HeadwearStyle.None;      // over the helmet's brim or over a beanie
            gaiter = neckGaiter;
        }

        static void ApplyModelled(Transform root, HeadwearStyle style, bool female, bool neckGaiter)
        {
            Visible(style, neckGaiter, out bool helmet, out bool goggles, out bool beanie, out bool pom, out bool gaiter);
            Show(root, GearHelmetName, helmet);
            Show(root, GearGogglesName, goggles);
            Show(root, GearBeanieName, beanie);
            Show(root, GearPomBeanieName, pom);
            Show(root, GearGaiterName, gaiter);
            // Worn round the neck, under the chin: pulled up over the mouth the face came through it.
            var scarf = FindChild(root, GearGaiterName);
            if (scarf)
            {
                scarf.transform.localPosition = new Vector3(0f, -0.185f, -0.012f);
                scarf.transform.localScale = new Vector3(1.04f, 0.9f, 1.1f);
            }

            if (FindChild(root, HairName))
            {
                Show(root, HairName, style == HeadwearStyle.None);
                Show(root, NapeName, style != HeadwearStyle.None);
                return;
            }

            // Bare-headed: a scalp of the character's own hair so the skull is not bald above the nape.
            Material hairMat = null;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (!IsHairPart(child.name)) continue;
                if (!hairMat && child.TryGetComponent(out Renderer hr)) hairMat = hr.sharedMaterial;
                bool show = !(style != HeadwearStyle.None && HidesUnderHat(child.name));
                if (child.gameObject.activeSelf != show) child.gameObject.SetActive(show);
            }
            var crownGo = FindChild(root, CrownHairName);
            if (style == HeadwearStyle.None && hairMat)
            {
                if (!crownGo)
                {
                    crownGo = new GameObject(CrownHairName, typeof(MeshFilter), typeof(MeshRenderer));
                    crownGo.transform.SetParent(root, false);
                    crownGo.GetComponent<MeshFilter>().sharedMesh = GetCrownHairMesh(female);
                }
                crownGo.SetActive(true);
                crownGo.GetComponent<MeshRenderer>().sharedMaterial = hairMat;
            }
            else if (crownGo)
            {
                crownGo.SetActive(false);
            }
        }

        static void Show(Transform root, string name, bool on)
        {
            var go = FindChild(root, name);
            if (go && go.activeSelf != on) go.SetActive(on);
        }

        static GameObject FindChild(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == name) return c.gameObject;
            }
            return null;
        }

        /// <summary>Hair that sits on the skull (hidden under a helmet or beanie); the nape and ponytail stay.</summary>
        public static bool HidesUnderHat(string name) =>
            name.StartsWith("Hair", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Lock", System.StringComparison.OrdinalIgnoreCase);

        static bool IsHairPart(string name) =>
            name.StartsWith("Hair", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Nape", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Lock", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Ponytail", System.StringComparison.OrdinalIgnoreCase);

        static bool IsHelmetOrGogglePart(string name) =>
            name.StartsWith("Helmet", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Dark", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Buckle", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Goggle", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Accent", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Shell", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Peak", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Vent", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Ear", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Chin", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Strap", System.StringComparison.OrdinalIgnoreCase);

        static void EnsureBeanieMaterial(Material accentMat, ref Material beanieMat)
        {
            if (!beanieMat)
            {
                var shader = accentMat ? accentMat.shader : Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) return;
                beanieMat = new Material(shader) { name = "Beanie Knit" };
                beanieMat.SetFloat("_Smoothness", 0.08f);
                beanieMat.SetTexture("_BaseMap", GetKnitTexture());
            }
            var colour = accentMat && accentMat.HasProperty("_BaseColor")
                ? accentMat.GetColor("_BaseColor")
                : new Color(0.16f, 0.18f, 0.22f);
            beanieMat.SetColor("_BaseColor", colour);
        }

        /// <summary>Ribbed knit wool texture (white, tinted by material colour).</summary>
        public static Texture2D GetKnitTexture()
        {
            if (knitTexture) return knitTexture;
            const int w = 128, h = 128;
            knitTexture = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "Beanie Knit",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                // Vertical knit ribs + fine horizontal stitch loops.
                float rib = 0.86f + 0.14f * Mathf.Sin(u * Mathf.PI * 48f);
                float stitch = 0.94f + 0.06f * Mathf.Sin(v * Mathf.PI * 64f + Mathf.Sin(u * Mathf.PI * 48f) * 1.4f);
                float shade = rib * stitch;
                px[y * w + x] = new Color(shade, shade, shade, 1f);
            }
            knitTexture.SetPixels(px);
            knitTexture.Apply(true);
            return knitTexture;
        }

        /// <summary>Procedural slouchy freestyle beanie with folded ribbed cuff.</summary>
        public static Mesh GetBeanieMesh(bool female)
        {
            ref var cached = ref (female ? ref beanieMeshFemale : ref beanieMeshMale);
            if (cached) return cached;

            const int rows = 20, cols = 28;
            float rx = female ? 0.098f : 0.104f;
            float ry = female ? 0.122f : 0.128f;
            float rz = female ? 0.112f : 0.118f;
            var centre = new Vector3(0f, 0.022f, -0.012f);

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int width = cols + 1;

            for (int r = 0; r < rows; r++)
            {
                float v = r / (rows - 1f);
                for (int c = 0; c < width; c++)
                {
                    float u = c / (float)cols;
                    float a = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(a), sz = Mathf.Sin(a);    // +z is front, -z is back

                    // Lower rim curves up over forehead (+z) and dips lower over ears and nape.
                    float rimLat = sz > 0f
                        ? Mathf.Lerp(-0.22f, 0.24f, Mathf.Pow(sz, 1.2f))
                        : Mathf.Lerp(-0.22f, -0.44f, -sz);

                    float lat;
                    float radScale;
                    float slouchZ = 0f, slouchY = 0f;

                    if (r == 0)
                    {
                        // Inner cuff tuck inside the head rim.
                        lat = rimLat + 0.06f;
                        radScale = 0.88f;
                    }
                    else if (r <= 5)
                    {
                        // Folded thick ribbed cuff around the lower perimeter.
                        float cuffT = (r - 1f) / 4f;
                        lat = Mathf.Lerp(rimLat, rimLat + 0.34f, cuffT);
                        float puff = Mathf.Sin(cuffT * Mathf.PI);
                        radScale = 1.045f + 0.042f * puff;
                    }
                    else
                    {
                        // Main dome with gentle freeride slouch toward the back crown.
                        float crownT = (r - 5f) / (rows - 6f);
                        lat = Mathf.Lerp(rimLat + 0.34f, 0.995f, crownT);
                        radScale = Mathf.Lerp(1.015f, 0.98f, crownT);
                        // Subtle slouch pulling the top slightly backward and up.
                        slouchZ = -0.042f * crownT * crownT;
                        slouchY = 0.022f * Mathf.Sin(crownT * Mathf.PI * 0.85f);
                    }

                    float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - lat * lat));
                    var dir = new Vector3(cx * flat, lat, sz * flat);
                    var p = centre + new Vector3(dir.x * rx * radScale, dir.y * ry * radScale + slouchY, dir.z * rz * radScale + slouchZ);
                    verts.Add(p);
                    uvs.Add(new Vector2(u * 2f, v * 1.5f));
                }
            }

            for (int r = 0; r < rows - 1; r++)
            for (int c = 0; c < cols; c++)
            {
                int a = r * width + c, b = a + 1;
                tris.Add(a); tris.Add(a + width); tris.Add(b);
                tris.Add(b); tris.Add(a + width); tris.Add(b + width);
            }

            // Cap crown top.
            var topMid = Vector3.zero;
            int topRow = (rows - 1) * width;
            for (int c = 0; c < cols; c++) topMid += verts[topRow + c];
            int topCentre = verts.Count;
            verts.Add(topMid / cols);
            uvs.Add(new Vector2(0.5f, 1.5f));
            for (int c = 0; c < cols; c++)
            {
                int a = topRow + c, b = a + 1;
                tris.Add(topCentre); tris.Add(b); tris.Add(a);
            }

            cached = BuildCleanMesh(female ? "Beanie Female" : "Beanie Male", verts, uvs, tris, rows, width, cols);
            return cached;
        }

        /// <summary>Fitted scalp hair cap used only when wearing neither helmet nor beanie.</summary>
        public static Mesh GetCrownHairMesh(bool female)
        {
            ref var cached = ref (female ? ref crownHairFemale : ref crownHairMale);
            if (cached) return cached;

            const int rows = 14, cols = 24;
            float rx = female ? 0.094f : 0.099f;
            float ry = female ? 0.119f : 0.124f;
            float rz = female ? 0.108f : 0.113f;
            var centre = new Vector3(0f, 0.012f, -0.006f);

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int width = cols + 1;

            for (int r = 0; r < rows; r++)
            {
                float v = r / (rows - 1f);
                for (int c = 0; c < width; c++)
                {
                    float u = c / (float)cols;
                    float a = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(a), sz = Mathf.Sin(a);
                    // Natural hairline: high on forehead, curving down behind temples and low at nape.
                    float edge = sz > 0f
                        ? Mathf.Lerp(0.02f, 0.42f, Mathf.Pow(sz, 1.15f))
                        : Mathf.Lerp(0.02f, -0.46f, -sz);
                    float lat = Mathf.Lerp(edge, 0.992f, v);
                    float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - lat * lat));
                    // Subtle layered volume on top.
                    float loft = 1f + 0.045f * Mathf.Sin(v * Mathf.PI) + 0.015f * Mathf.Sin(a * 7f) * (1f - v);
                    var p = centre + new Vector3(cx * flat * rx * loft, lat * ry * loft, sz * flat * rz * loft);
                    verts.Add(p);
                    uvs.Add(new Vector2(u, v));
                }
            }

            for (int r = 0; r < rows - 1; r++)
            for (int c = 0; c < cols; c++)
            {
                int a = r * width + c, b = a + 1;
                tris.Add(a); tris.Add(a + width); tris.Add(b);
                tris.Add(b); tris.Add(a + width); tris.Add(b + width);
            }

            var topMid = Vector3.zero;
            int topRow = (rows - 1) * width;
            for (int c = 0; c < cols; c++) topMid += verts[topRow + c];
            int topCentre = verts.Count;
            verts.Add(topMid / cols);
            uvs.Add(new Vector2(0.5f, 1f));
            for (int c = 0; c < cols; c++)
            {
                int a = topRow + c, b = a + 1;
                tris.Add(topCentre); tris.Add(b); tris.Add(a);
            }

            cached = BuildCleanMesh(female ? "CrownHair Female" : "CrownHair Male", verts, uvs, tris, rows, width, cols);
            return cached;
        }

        static Mesh BuildCleanMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris, int rows, int width, int cols)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var normals = new List<Vector3>();
            mesh.GetNormals(normals);
            for (int r = 0; r < rows; r++)
            {
                int a = r * width, b = a + cols;
                var n = (normals[a] + normals[b]).normalized;
                normals[a] = normals[b] = n;
            }
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
