using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Wayfinding across the whole mountain: a gate at the top of each run, a fingerpost
    /// wherever runs meet that points down each of them, distance markers, the park, the
    /// lifts and the village.
    /// </summary>
    static class SignBuilder
    {
        static Material[] colours;
        static Material frame, cap, neutral, timber;
        static List<Vector2[]> fences;

        /// <summary>
        /// A spot for a sign near the wanted one: out of fenced stations, not in the middle of
        /// a run and not inside anything already built. Null if there is none close by.
        /// </summary>
        static Vector2? Spot(Vector2 wanted, float radius)
        {
            for (int ring = 0; ring <= 4; ring++)
                for (int a = 0; a < (ring == 0 ? 1 : 8); a++)
                {
                    float angle = a * Mathf.PI / 4f;
                    var at = wanted + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ring * 2.4f);
                    if (LiftFence.Fenced(fences, at, radius) || PisteLighting.NearLift(at, radius + 3.2f)) continue;
                    if (!Occupancy.Free(at, radius)) continue;
                    return at;
                }
            return null;
        }

        static readonly System.Globalization.CultureInfo Turkish = new("tr-TR");

        static string GradeName(Grade grade) => grade switch
        {
            Grade.Blue => "Mavi • Kolay", Grade.Red => "Kırmızı • Orta", Grade.Black => "Siyah • Zor",
            Grade.Park => "Park • Atlayışlar", _ => "Bağlantı yolu"
        };

        static Material Colour(Grade grade) => grade == Grade.Road ? colours[0] : colours[(int)grade];

        /// <param name="runColours">Blue, red, black, park.</param>
        public static void Build(Material[] runColours, Material post, Material green, Material snowCap,
                                 Material planks)
        {
            timber = planks;
            colours = runColours;
            frame = post;
            cap = snowCap;
            neutral = green;
            var parent = new GameObject("Signs").transform;
            var posts = new List<Vector2>();        // so signs don't crowd each other
            fences = LiftFence.All();

            StartSign(parent, posts);
            Gates(parent, posts);
            Junctions(parent, posts);
            Markers(parent, posts);
            Park(parent, posts);
            Lifts(parent, posts);
        }

        static Texture2D wood;
        static string woodFolder;

        /// <summary>Weathered dark planks: long grain with knots, drawn in code.</summary>
        public static Texture2D WoodTexture(string folder)
        {
            if (wood && woodFolder == folder) return wood;
            const int width = 512, height = 128;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = "Planks", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float warp = Mathf.PerlinNoise(x * 0.012f, y * 0.05f) * 9f;
                float grain = Mathf.PerlinNoise(x * 0.016f + warp * 0.12f, y * 0.19f + warp);
                float fine = Mathf.PerlinNoise(x * 0.09f, y * 0.55f);
                float knot = Mathf.Clamp01(1f - new Vector2((x % 197 - 92) / 17f, (y - 55 - (x / 197) * 23 % 60) / 8f).magnitude);
                var colour = Color.Lerp(new Color(0.23f, 0.15f, 0.085f), new Color(0.43f, 0.3f, 0.18f), grain * 0.75f + fine * 0.25f);
                colour = Color.Lerp(colour, new Color(0.13f, 0.08f, 0.05f), knot * knot);
                // Frost and wear along the top edge.
                colour = Color.Lerp(colour, new Color(0.55f, 0.54f, 0.52f), Mathf.Clamp01(Mathf.PerlinNoise(x * 0.07f, y * 0.11f) - 0.68f) * 1.6f);
                pixels[y * width + x] = colour;
            }
            texture.SetPixels(pixels);
            texture.Apply();
            string path = $"{folder}/Planks.asset";
            UnityEditor.AssetDatabase.DeleteAsset(path);
            UnityEditor.AssetDatabase.CreateAsset(texture, path);
            woodFolder = folder;
            return wood = texture;
        }

        static bool Free(List<Vector2> taken, Vector2 at, float room)
        {
            foreach (var other in taken)
                if ((other - at).sqrMagnitude < room * room) return false;
            taken.Add(at);
            return true;
        }

        /// <summary>A banner over the start of each run, high enough to ski under.</summary>
        static void Gates(Transform parent, List<Vector2> taken)
        {
            for (int p = 0; p < MountainShape.Pistes.Length; p++)
            {
                var piste = MountainShape.Pistes[p];
                if (piste.Grade == Grade.Road) continue;
                float distance = piste.Points[0].magnitude < 90f && MountainShape.Map.Id == MapId.Zirve ? 46f : 34f;
                var at = piste.PointAt(distance);
                if (!Free(taken, at, 15f) || LiftFence.Fenced(fences, at, 7f) || PisteLighting.NearLift(at, 8f)) continue;
                var side_ = new Vector2(piste.DirectionAt(distance).y, -piste.DirectionAt(distance).x);
                Occupancy.Claim(at + side_ * 6.5f, 1.5f);
                Occupancy.Claim(at - side_ * 6.5f, 1.5f);
                var root = Root(parent, "Gate " + piste.Name, at, MountainShape.PisteDirection(p, distance));
                const float half = 6.5f;
                // Each post reaches down to its own snow (the run may fall away across the
                // gate) and up to the top of the banner it carries.
                foreach (float x in new[] { -half, half })
                    GroundPost(root, PrimitiveType.Cylinder, x, 0f, 6.1f, 0.22f);
                Panel(root, Colour(piste.Grade), new Vector3(0f, 4.9f, 0f), half * 2f, 2.4f,
                      $"{piste.Name.ToUpper(Turkish)}\n{GradeName(piste.Grade)}", 0.8f);
            }
        }

        /// <summary>
        /// Wherever two runs come together or cross, a fingerpost a little way before it,
        /// at the edge of the snow, with an arm down each run.
        /// </summary>
        static void Junctions(Transform parent, List<Vector2> taken)
        {
            var pistes = MountainShape.Pistes;
            for (int i = 0; i < pistes.Length; i++)
            for (int j = 0; j < pistes.Length; j++)
            {
                if (i == j) continue;
                bool near = false;
                for (float s = 60f; s < pistes[i].Length - 20f; s += 6f)
                {
                    var at = pistes[i].PointAt(s);
                    pistes[j].Project(at, out float other, out float sideways);
                    bool close = Mathf.Abs(sideways) < 11f && other > 4f && other < pistes[j].Length - 20f;
                    if (close && !near) Fingerpost(parent, taken, i, s, j, other);
                    near = close;
                }
            }
        }

        static void Fingerpost(Transform parent, List<Vector2> taken, int mine, float myDistance, int theirs, float theirDistance)
        {
            var piste = MountainShape.Pistes[mine];
            float before = Mathf.Max(20f, myDistance - 26f);
            var d = piste.DirectionAt(before);
            var at = piste.PointAt(before) + new Vector2(d.y, -d.x) * (piste.HalfWidth * 0.82f);
            if (!Free(taken, at, 34f)) return;
            var spot = Spot(at, 2.8f);
            if (spot == null) return;
            at = spot.Value;
            Occupancy.Claim(at, 2.8f);

            var root = Root(parent, "Fingerpost", at, new Vector3(d.x, 0f, d.y));
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, frame, new Vector3(0f, 1.7f, 0f), new Vector3(0.18f, 1.9f, 0.18f));
            float y = 3.3f;
            Arrow(root, ref y, piste.Name, MountainShape.PisteDirection(mine, Mathf.Min(piste.Length, myDistance + 30f)), Colour(piste.Grade));
            var joined = MountainShape.Pistes[theirs];
            Arrow(root, ref y, joined.Name, MountainShape.PisteDirection(theirs, Mathf.Min(joined.Length, theirDistance + 30f)), Colour(joined.Grade));

            // And the way to the nearest lift, if one is close.
            int closest = -1;
            float best = 170f;
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                float distance = Vector2.Distance(MountainShape.Lifts[l].Bottom, at);
                if (distance < best) { best = distance; closest = l; }
            }
            if (closest < 0) return;
            var way = MountainShape.Lifts[closest].Bottom - at;
            Arrow(root, ref y, $"{MountainShape.Lifts[closest].Name} {best:0} m", new Vector3(way.x, 0f, way.y).normalized, neutral);
        }

        /// <summary>Along each run, now and then, its name at the edge.</summary>
        static void Markers(Transform parent, List<Vector2> taken)
        {
            for (int p = 0; p < MountainShape.Pistes.Length; p++)
            {
                var piste = MountainShape.Pistes[p];
                for (float s = 190f; s < piste.Length - 60f; s += 230f)
                {
                    var d = piste.DirectionAt(s);
                    var at = piste.PointAt(s) + new Vector2(d.y, -d.x) * (piste.HalfWidth + 0.8f);
                    if (!Free(taken, at, 24f)) continue;
                    var clear = Spot(at, 2.8f);
                    if (clear == null) continue;
                    at = clear.Value;
                    Standing(parent, at, new Vector3(d.x, 0f, d.y), $"{piste.Name}\n{piste.Length - s:0} m kaldı",
                             Colour(piste.Grade), 5f, 1.6f, 0.5f);
                }
            }
        }

        static void Park(Transform parent, List<Vector2> taken)
        {
            foreach (int park in MountainShape.Map.Parks)
            {
                var run = MountainShape.Pistes[park];
                float entry = park == MountainShape.Map.ParkPiste ? 174f : 28f;
                Board(park, entry, $"{run.Name.ToUpper(Turkish)}\nDönüş: A / D  •  Atlama: Boşluk");
            }
            foreach (var (piste, start, _) in MountainShape.Map.Pipes) Board(piste, start - 12f, "HALFPIPE\nDuvardan duvara");
            void Board(int park, float distance, string text)
            {
                var along = MountainShape.PisteDirection(park, distance);
                var at = MountainShape.Pistes[park].PointAt(distance) + new Vector2(along.z, -along.x) * (MountainShape.Pistes[park].HalfWidthAt(distance) - 5f);
                taken.Add(at);
                Standing(parent, at, along, text, colours[3], 7.2f, 1.9f, 0.58f);
            }
        }

        static void Lifts(Transform parent, List<Vector2> taken)
        {
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                var def = MountainShape.Lifts[l];
                var down = LiftLayout.Direction(l);
                var side = Vector3.Cross(Vector3.up, down);
                var wantedBottom = LiftLayout.BottomStation(l) - side * 8.4f + down * 3f;
                var wantedTop = LiftLayout.TopStation(l) - side * 8f - down * 2f;
                var bottomSpot = Spot(new Vector2(wantedBottom.x, wantedBottom.z), 3f) ?? new Vector2(wantedBottom.x, wantedBottom.z);
                var topSpot = Spot(new Vector2(wantedTop.x, wantedTop.z), 2.6f) ?? new Vector2(wantedTop.x, wantedTop.z);
                var bottom = new Vector3(bottomSpot.x, 0f, bottomSpot.y);
                var top = new Vector3(topSpot.x, 0f, topSpot.y);
                taken.Add(new Vector2(bottom.x, bottom.z));
                Standing(parent, new Vector2(bottom.x, bottom.z), -down,
                         $"{def.Name.ToUpper(Turkish)}\n{LiftLayout.KindName(def.Kind)} • Biniş: F", neutral, 6.4f, 1.8f, 0.52f);
                Standing(parent, new Vector2(top.x, top.z), down,
                         def.Kind == LiftKind.Gondola ? $"{def.Name}\nVadiye iniş" : $"{def.Name}\nSon durak", neutral, 5.4f, 1.6f, 0.48f);
            }
        }

        /// <summary>At the start: one arm for every run and lift that leaves from nearby.</summary>
        static void StartSign(Transform parent, List<Vector2> taken)
        {
            var map = MountainShape.Map;
            var from = Vector2.zero;
            var at = new Vector2(5.5f, 13f);
            taken.Add(at);
            var root = Root(parent, "Start Signpost", at, Vector3.forward);
            // The pole carries the name board: it runs up to the board's lower frame, not short of it.
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, frame, new Vector3(0f, 3.02f, 0f), new Vector3(0.2f, 3.42f, 0.2f));
            Panel(root, neutral, new Vector3(0f, 6.9f, 0f), 5.2f, 0.9f,
                  $"{map.SpawnName.ToUpper(Turkish)}  {map.Altitude(MountainShape.Height(from.x, from.y)):0} m", 0.5f);

            float y = 6f;
            int arms = 0;
            for (int p = 0; p < MountainShape.Pistes.Length && arms < 7; p++)
            {
                var piste = MountainShape.Pistes[p];
                if (piste.Grade == Grade.Road || Vector2.Distance(piste.Points[0], from) > 95f) continue;
                Arrow(root, ref y, piste.Name, MountainShape.PisteDirection(p, 70f), Colour(piste.Grade));
                arms++;
            }
            for (int l = 0; l < MountainShape.Lifts.Length && arms < 8; l++)
            {
                var lift = MountainShape.Lifts[l];
                var way = (Vector2.Distance(lift.Bottom, from) < 90f ? lift.Bottom
                           : Vector2.Distance(lift.Top, from) < 60f ? lift.Top : from) - from;
                if (way.sqrMagnitude < 1f) continue;
                Arrow(root, ref y, lift.Name, new Vector3(way.x, 0f, way.y).normalized, neutral);
                arms++;
            }
        }

        static void Arrow(Transform root, ref float y, string label, Vector3 direction, Material colour)
        {
            var arm = new GameObject("Arrow").transform;
            arm.SetParent(root, false);
            arm.localPosition = new Vector3(0f, y, 0f);
            // The board's length runs along the direction it points.
            arm.rotation = Quaternion.LookRotation(Vector3.Cross(direction, Vector3.up));
            bool pointsRight = Vector3.Dot(arm.right, direction) > 0f;
            float length = Mathf.Clamp(label.Length * 0.23f + 0.9f, 2.8f, 5.2f);
            var centre = new Vector3((length * 0.5f + 0.15f) * (pointsRight ? 1f : -1f), 0f, 0f);
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, arm, timber, centre, new Vector3(length, 0.52f, 0.08f));
            // A pointed, painted tip in the run's colour.
            float far = pointsRight ? 1f : -1f;
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, arm, colour, centre + new Vector3(far * (length * 0.5f - 0.12f), 0f, 0f),
                                       new Vector3(0.26f, 0.53f, 0.092f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, arm, colour, centre + new Vector3(far * (length * 0.5f + 0.01f), 0f, 0f),
                                       new Vector3(0.37f, 0.37f, 0.08f)).localRotation = Quaternion.Euler(0f, 0f, 45f);
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, arm, colour, centre + new Vector3(0f, -0.235f, 0f), new Vector3(length, 0.06f, 0.092f));
            float room = length - 0.75f;       // the pointed tip and the board's end take some
            Text(arm, pointsRight ? $"{label}  →" : $"←  {label}", centre + new Vector3(0f, 0f, -0.055f), 0f, 0.36f, room);
            Text(arm, pointsRight ? $"←  {label}" : $"{label}  →", centre + new Vector3(0f, 0f, 0.055f), 180f, 0.36f, room);
            y -= 0.62f;
        }

        static Transform Root(Transform parent, string name, Vector2 at, Vector3 forward)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent);
            root.SetPositionAndRotation(MountainShape.OnSnow(at), Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up)));
            return root;
        }

        /// <summary>How wide the widest line of a text comes out at this letter size, m.</summary>
        public static float WidthOf(string text, float size)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            float widest = 0f;
            foreach (var line in text.Split('\n'))
            {
                font.RequestCharactersInTexture(line, 96, FontStyle.Bold);
                float px = 0f;
                foreach (char c in line)
                    if (font.GetCharacterInfo(c, out var info, 96, FontStyle.Bold)) px += info.advance;
                widest = Mathf.Max(widest, px);
            }
            return widest * size / 92.16f;
        }

        /// <summary>Cream lettering that is made smaller, if need be, to fit the board it is on.</summary>
        public static void Text(Transform parent, string text, Vector3 position, float yaw, float size, float maxWidth, Color? colour = null)
        {
            // Both languages must fit the board, so the longer of the two sets the size.
            float width = Mathf.Max(WidthOf(text, size), WidthOf(SignTranslations.English(text), size));
            if (maxWidth > 0f && width > maxWidth) size *= maxWidth / width;
            Text(parent, text, position, yaw, size, colour);
        }

        /// <summary>Cream lettering, readable when looking along the given local direction.</summary>
        public static void Text(Transform parent, string text, Vector3 position, float yaw, float size, Color? colour = null)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.text = text;
            string english = SignTranslations.English(text);
            if (english != text) go.AddComponent<LocalizedSign>().Set(text, english);
            mesh.fontSize = 96;
            mesh.characterSize = size / 9.6f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = FontStyle.Bold;
            mesh.color = colour ?? new Color(0.9f, 0.87f, 0.78f);      // weathered cream paint, not pure white
            var lettering = go.AddComponent<SignText>();
            lettering.shader = Shader.Find("Mountain/SignText");
            lettering.enabled = false;
            lettering.enabled = true;       // apply the material now that the shader is set
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Panel(Transform root, Material colour, Vector3 centre, float width, float height, string text, float letter)
        {
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, timber, centre, new Vector3(width, height, 0.09f));
            // The run's colour is a painted stripe along the bottom and a blaze at each end.
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, colour, centre + new Vector3(0f, -height * 0.36f, 0f),
                                       new Vector3(width - 0.2f, height * 0.13f, 0.105f));
            foreach (float x in new[] { -1f, 1f })
                PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, colour, centre + new Vector3(x * (width * 0.5f - height * 0.2f), height * 0.16f, 0f),
                                           new Vector3(height * 0.2f, 0.055f, height * 0.2f)).localRotation = Quaternion.Euler(90f, 0f, 0f);
            // A timber frame, with a little snow settled along the top.
            foreach (float y in new[] { -1f, 1f })
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, frame, centre + new Vector3(0f, y * height * 0.5f, 0f),
                                           new Vector3(width + 0.14f, 0.12f, 0.15f));
            foreach (float x in new[] { -1f, 1f })
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, frame, centre + new Vector3(x * width * 0.5f, 0f, 0f),
                                           new Vector3(0.12f, height + 0.12f, 0.15f));
            PrototypeSceneBuilder.Part(PrimitiveType.Capsule, root, cap, centre + new Vector3(0f, height * 0.5f + 0.09f, 0f),
                                       new Vector3(0.17f, width * 0.5f, 0.17f)).localRotation = Quaternion.Euler(0f, 0f, 90f);
            Text(root, text, centre + new Vector3(0f, height * 0.08f, -0.065f), 0f, letter * 0.82f, width - 0.5f);
            Text(root, text, centre + new Vector3(0f, height * 0.08f, 0.065f), 180f, letter * 0.82f, width - 0.5f);
        }

        static void Standing(Transform parent, Vector2 at, Vector3 forward, string text, Material colour,
                             float width, float height, float letter)
        {
            var flat = new Vector2(forward.z, -forward.x).normalized * (width * 0.5f);
            Occupancy.ClaimLine(at - flat, at + flat, 1.2f);
            var root = Root(parent, "Sign", at, forward);
            foreach (float x in new[] { -width * 0.42f, width * 0.42f })
                GroundPost(root, PrimitiveType.Cube, x, 0.08f, 2.1f, 0.12f);
            Panel(root, colour, new Vector3(0f, 2.6f, 0f), width, height, text, letter);
        }

        /// <summary>
        /// A post under a sign whose root stands on the snow at its middle: it goes from a little
        /// below the snow where it itself stands (lower or higher than the middle on a slope)
        /// up to <paramref name="top"/>.
        /// </summary>
        static void GroundPost(Transform root, PrimitiveType type, float x, float z, float top, float thick)
        {
            var foot = root.TransformPoint(new Vector3(x, 0f, z));
            float bottom = Mathf.Min(MountainShape.Height(foot.x, foot.z) - root.position.y, 0.6f) - 0.3f;
            float length = top - bottom;
            // Unity's cylinder is two units tall, its cube one.
            float scaleY = type == PrimitiveType.Cylinder ? length * 0.5f : length;
            PrototypeSceneBuilder.Part(type, root, frame, new Vector3(x, (top + bottom) * 0.5f, z), new Vector3(thick, scaleY, thick));
        }
    }
}
