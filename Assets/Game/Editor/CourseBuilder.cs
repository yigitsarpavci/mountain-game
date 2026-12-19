using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Sets out the race courses: a start house with its banner, the gates as red and blue
    /// pairs of poles (with a panel between them on the faster disciplines), and a finish arch.
    /// </summary>
    static class CourseBuilder
    {
        public const string Group = "Race Gates";

        public static void Build(System.Func<string, Color, float, Material> makeMaterial)
        {
            var poles = new GameObject(Group).transform;
            var dressing = new GameObject("Race Courses").transform;
            var courses = MountainShape.Map.Courses;
            if (courses.Length == 0) return;

            var red = makeMaterial("GateRed", new Color(0.72f, 0.06f, 0.05f), 0.55f);
            var blue = makeMaterial("GateBlue", new Color(0.04f, 0.16f, 0.62f), 0.55f);
            var white = makeMaterial("GateWhite", new Color(0.86f, 0.87f, 0.88f), 0.4f);
            var steel = makeMaterial("LampSteel", new Color(0.3f, 0.33f, 0.38f), 0.5f);
            var banner = makeMaterial("RaceBanner", new Color(0.62f, 0.05f, 0.06f), 0.2f);

            foreach (var course in courses)
            {
                var run = MountainShape.Pistes[course.Piste];
                var gates = RaceGates.For(course, run);
                var holder = new GameObject(course.Name).transform;
                holder.SetParent(dressing, false);
                Arch(holder, gates[0], course.Name.ToUpper(new System.Globalization.CultureInfo("tr-TR")), steel, banner);
                Arch(holder, gates[gates.Length - 1], "BİTİŞ", steel, banner);
                bool panels = course.Kind != CourseKind.Slalom;
                for (int i = 1; i < gates.Length - 1; i++)
                {
                    var gate = gates[i];
                    var colour = gate.Red ? red : blue;
                    Pole(poles, gate.LeftPole, colour, white);
                    Pole(poles, gate.RightPole, colour, white);
                    if (panels) Panel(holder, gate, colour);
                }
            }
        }

        /// <summary>A race pole: hinged at the foot, so it can be knocked aside and spring back.</summary>
        static void Pole(Transform parent, Vector2 at, Material colour, Material white)
        {
            var root = new GameObject("Gate Pole").transform;
            root.SetParent(parent, false);
            root.position = MountainShape.OnSnow(at);
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, colour, new Vector3(0f, 0.92f, 0f), new Vector3(0.032f, 0.92f, 0.032f));
            // A white band near the top, as the plastic poles have.
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, white, new Vector3(0f, 1.7f, 0f), new Vector3(0.034f, 0.06f, 0.034f));
            Occupancy.Claim(at, 0.6f);
        }

        /// <summary>The cloth panel between the poles of a giant slalom or super-G gate.</summary>
        static void Panel(Transform parent, Gate gate, Material colour)
        {
            float width = Mathf.Min(0.75f, gate.HalfWidth * 0.3f);
            foreach (var foot in new[] { gate.LeftPole, gate.RightPole })
            {
                var inward = (gate.Centre - foot).normalized;
                var at = foot + inward * (width * 0.5f + 0.05f);
                var cloth = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, FlagCloth.Of(colour), Vector3.zero, new Vector3(width, 0.75f, 1f));
                Object.DestroyImmediate(cloth.GetComponent<Collider>());
                cloth.GetComponent<MeshFilter>().sharedMesh = FlagCloth.Banner();
                cloth.position = MountainShape.OnSnow(at) + Vector3.up * 1.25f;
                cloth.rotation = Quaternion.LookRotation(new Vector3(gate.Forward.x, 0f, gate.Forward.y));
            }
        }

        /// <summary>Two posts across the run and a banner over it, its name read from either side.</summary>
        static void Arch(Transform parent, Gate gate, string words, Material steel, Material banner)
        {
            var left = MountainShape.OnSnow(gate.LeftPole);
            var right = MountainShape.OnSnow(gate.RightPole);
            float top = Mathf.Max(left.y, right.y) + 5.2f;
            foreach (var foot in new[] { left, right })
            {
                var post = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, steel, Vector3.zero, new Vector3(0.22f, (top - foot.y) * 0.5f, 0.22f));
                post.position = new Vector3(foot.x, (top + foot.y) * 0.5f, foot.z);
                Occupancy.Claim(new Vector2(foot.x, foot.z), 0.8f);
            }
            var middle = (left + right) * 0.5f;
            var across = right - left;
            across.y = 0f;
            var face = Quaternion.LookRotation(new Vector3(gate.Forward.x, 0f, gate.Forward.y));
            var sheet = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, FlagCloth.Of(banner), Vector3.zero, new Vector3(across.magnitude - 0.5f, 1.1f, 1f));
            Object.DestroyImmediate(sheet.GetComponent<Collider>());
            sheet.GetComponent<MeshFilter>().sharedMesh = FlagCloth.Banner();
            sheet.SetPositionAndRotation(new Vector3(middle.x, top - 0.7f, middle.z), face);
            // Laced to the posts: a rope along its top and bottom hems and a tie from each corner.
            foreach (float y in new[] { 0.55f, -0.55f })
            {
                var rope = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, steel, Vector3.zero, new Vector3(0.028f, across.magnitude * 0.5f, 0.028f));
                Object.DestroyImmediate(rope.GetComponent<Collider>());
                rope.SetPositionAndRotation(sheet.position + Vector3.up * y, face * Quaternion.Euler(0f, 0f, 90f));
            }
            float yaw = face.eulerAngles.y;
            float size = Mathf.Min(0.9f, across.magnitude / Mathf.Max(4f, words.Length * 0.7f));
            var front = sheet.position - face * Vector3.forward * 0.075f;
            var back = sheet.position + face * Vector3.forward * 0.075f;
            SignBuilder.Text(parent, words, front, yaw, size, across.magnitude - 0.4f, Color.white);
            SignBuilder.Text(parent, words, back, yaw + 180f, size, across.magnitude - 0.4f, Color.white);
        }
    }
}
