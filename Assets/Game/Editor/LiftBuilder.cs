using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>Builds the stations, wheels, towers, ropes, fences and every kind of carrier.</summary>
    static class LiftBuilder
    {
        public struct Look
        {
            public Material steel, paint, wood, dark, glass, seat, pad;
        }

        // Parts modelled in Blender (Tools/Blender/lift_parts.py), in the carrier's own space;
        // null when missing, and then the primitives below are used instead.
        static Mesh chairSeat, chairPaint, chairSteel, chairDark, cabinPaint, cabinGlass, cabinDark, cabinSteel,
                    sheaveDark, sheaveSteel, bullwheel;
        static bool ChairModel => chairSeat && chairPaint && chairSteel && chairDark;
        static bool CabinModel => cabinPaint && cabinGlass && cabinDark && cabinSteel;

        static void LoadModels()
        {
            chairSeat = SpruceModels.LoadSingle("LiftChairSeat");
            chairPaint = SpruceModels.LoadSingle("LiftChairPaint");
            chairSteel = SpruceModels.LoadSingle("LiftChairSteel");
            chairDark = SpruceModels.LoadSingle("LiftChairDark");
            cabinPaint = SpruceModels.LoadSingle("LiftCabinPaint");
            cabinGlass = SpruceModels.LoadSingle("LiftCabinGlass");
            cabinDark = SpruceModels.LoadSingle("LiftCabinDark");
            cabinSteel = SpruceModels.LoadSingle("LiftCabinSteel");
            sheaveDark = SpruceModels.LoadSingle("LiftSheaveDark");
            sheaveSteel = SpruceModels.LoadSingle("LiftSheaveSteel");
            bullwheel = SpruceModels.LoadSingle("LiftBullwheelDark");
        }

        /// <summary>A modelled mesh as a child, placed in the parent's space.</summary>
        static Transform Model(Transform parent, Mesh mesh, Material material, Vector3 at, Quaternion turn)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        public static void Build(RiderMotor rider, FollowCamera view, Look look)
        {
            LoadModels();
            var root = new GameObject("Lifts").transform;
            var system = root.gameObject.AddComponent<LiftSystem>();
            system.rider = rider;
            system.view = view;

            var lines = new List<LiftLine>();
            for (int index = 0; index < MountainShape.Lifts.Length; index++)
            {
                var def = MountainShape.Lifts[index];
                var go = new GameObject(def.Name);
                go.transform.SetParent(root, false);
                var line = go.AddComponent<LiftLine>();
                line.lift = index;

                var loop = new LiftLoop(index);
                var fixedParts = new GameObject("Structure").transform;
                fixedParts.SetParent(go.transform, false);
                BuildStructure(index, loop, fixedParts, look);
                BuildFences(loop, go.transform, look);

                int count = Mathf.Max(3, Mathf.FloorToInt(loop.Period / LiftLayout.Headway(def.Kind)));
                line.carriers = new Transform[count];
                for (int i = 0; i < count; i++)
                {
                    line.carriers[i] = Carrier(def.Kind, go.transform, look);
                    FuseCarrier(def.Kind, line.carriers[i]);
                }
                lines.Add(line);
            }
            system.lines = lines.ToArray();
            rider.GetComponent<PrototypeHud>().lifts = system;
        }

        static Transform Part(Transform parent, PrimitiveType type, Material material, Vector3 at, Vector3 size) =>
            PrototypeSceneBuilder.Part(type, parent, material, at, size);

        /// <summary>A rod between two points of the world.</summary>
        static Transform Rod(Transform parent, Material material, Vector3 from, Vector3 to, float thickness)
        {
            var rod = Part(parent, PrimitiveType.Cube, material, Vector3.zero, Vector3.one);
            rod.position = (from + to) * 0.5f;
            rod.rotation = Quaternion.LookRotation(to - from);
            rod.localScale = new Vector3(thickness, thickness, Vector3.Distance(from, to));
            return rod;
        }

        /// <summary>A round tube between two points of the world.</summary>
        static Transform Tube(Transform parent, Material material, Vector3 from, Vector3 to, float diameter)
        {
            var tube = Part(parent, PrimitiveType.Cylinder, material, Vector3.zero, Vector3.one);
            tube.position = (from + to) * 0.5f;
            tube.rotation = Quaternion.FromToRotation(Vector3.up, to - from);
            tube.localScale = new Vector3(diameter, Vector3.Distance(from, to) * 0.5f, diameter);
            return tube;
        }

        static Vector3 OnSnow(Vector3 p) => new(p.x, MountainShape.Height(p.x, p.z), p.z);

        static void BuildStructure(int lift, LiftLoop loop, Transform parent, Look look)
        {
            var kind = loop.Kind;
            var cable = LiftLayout.Cable(lift);
            var direction = LiftLayout.Direction(lift);
            var side = Vector3.Cross(Vector3.up, direction);
            bool drag = LiftLayout.OnSnowAllTheWay(kind);

            // The rope itself, following the loop: straights and both wheels.
            var points = loop.Path.Points;
            for (int i = 1; i < points.Count; i++)
                Rod(parent, kind == LiftKind.RopeTow ? look.wood : look.steel, points[i - 1], points[i],
                    kind == LiftKind.RopeTow ? 0.07f : 0.06f);

            // A big wheel at each end, on a mast.
            foreach (var end in new[] { cable[0], cable[cable.Length - 1] })
            {
                if (bullwheel)
                    Model(parent, bullwheel, look.dark, Vector3.zero, Quaternion.identity).position = end + Vector3.up * 0.16f;
                else
                {
                    var wheel = Part(parent, PrimitiveType.Cylinder, look.dark, Vector3.zero,
                                     new Vector3(LiftLoop.HalfGap * 1.9f, 0.09f, LiftLoop.HalfGap * 1.9f));
                    wheel.position = end + Vector3.up * 0.16f;
                }
                var mast = Rod(parent, look.steel, OnSnow(end) + Vector3.down * 0.35f, end + Vector3.up * 0.3f, kind == LiftKind.RopeTow ? 0.25f : 0.5f);
                mast.gameObject.AddComponent<BoxCollider>();
                mast.gameObject.AddComponent<Obstacle>();
            }

            // Towers stand in the middle for hanging lifts; a drag's rider needs the track
            // clear, so its towers stand outside.
            for (int i = 1; i + 1 < cable.Length; i++)
            {
                var top = cable[i];
                // Under a station roof the cable needs no tower of its own.
                if (!drag && LiftLayout.UnderStation(lift, top)) continue;
                if (kind == LiftKind.RopeTow)
                {
                    // One post between the two ropes with a short arm out to each, so nothing
                    // crosses the track on the outside, where the passenger is.
                    var mast = Rod(parent, look.steel, OnSnow(top) + Vector3.down * 0.35f, top + Vector3.up * 0.12f, 0.16f);
                    mast.gameObject.AddComponent<BoxCollider>();
                    mast.gameObject.AddComponent<Obstacle>();
                    Rod(parent, look.steel, top - side * LiftLoop.HalfGap, top + side * LiftLoop.HalfGap, 0.08f);
                }
                else if (!drag)
                {
                    // A round steel tube, as the towers of real detachable lifts are.
                    var mast = Tube(parent, look.steel, OnSnow(top) + Vector3.down * 0.35f, top + Vector3.up * 0.3f, 0.55f);
                    mast.gameObject.AddComponent<BoxCollider>();
                    mast.gameObject.AddComponent<Obstacle>();
                    // The thick foam pad wrapped round a tower's foot, as on every run a tower stands beside.
                    if (look.pad) Tube(parent, look.pad, OnSnow(top) + Vector3.down * 0.1f, OnSnow(top) + Vector3.up * 2.2f, 1.05f);
                    Rod(parent, look.steel, top - side * 3f + Vector3.up * 0.2f, top + side * 3f + Vector3.up * 0.2f, 0.26f);
                    // Under each end of the crossarm, the sheave train the rope runs over: two side
                    // plates hung from the arm with a row of wheels inside each. The middle stays
                    // open, so a carrier's hanger passes between them without touching.
                    var ropeWay = (cable[i + 1] - cable[i - 1]).normalized;
                    var trainTurn = Quaternion.LookRotation(ropeWay);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var rope = top + side * (s * LiftLoop.HalfGap);
                        if (sheaveDark && sheaveSteel)
                        {
                            // Side plates, a row of grooved, rubber-lined wheels and the yoke, in one piece.
                            Model(parent, sheaveDark, look.dark, Vector3.zero, Quaternion.identity).SetPositionAndRotation(rope, trainTurn);
                            Model(parent, sheaveSteel, look.steel, Vector3.zero, Quaternion.identity).SetPositionAndRotation(rope, trainTurn);
                            continue;
                        }
                        foreach (float lateral in new[] { -1f, 1f })
                        {
                            var plateAt = rope + side * (lateral * 0.2f);
                            Rod(parent, look.steel, plateAt + Vector3.up * 0.08f, plateAt + Vector3.up * 0.3f, 0.07f);
                            var plate = Part(parent, PrimitiveType.Cube, look.dark, Vector3.zero, new Vector3(0.03f, 0.22f, 2.1f));
                            plate.SetPositionAndRotation(plateAt + Vector3.down * 0.03f, trainTurn);
                            foreach (float along in new[] { -0.75f, -0.25f, 0.25f, 0.75f })
                            {
                                var sheave = Part(parent, PrimitiveType.Cylinder, look.steel, Vector3.zero, new Vector3(0.34f, 0.03f, 0.34f));
                                sheave.SetPositionAndRotation(rope + side * (lateral * 0.12f) + ropeWay * along + Vector3.down * 0.13f,
                                                              trainTurn * Quaternion.Euler(0f, 0f, 90f));
                            }
                        }
                    }
                }
                else
                {
                    var foot = OnSnow(top + side * 5.2f);
                    var head = new Vector3(foot.x, top.y + 0.2f, foot.z);
                    var mast = Rod(parent, look.steel, foot + Vector3.down * 0.35f, head, 0.32f);
                    mast.gameObject.AddComponent<BoxCollider>();
                    mast.gameObject.AddComponent<Obstacle>();
                    Rod(parent, look.steel, head, top - side * 3f + Vector3.up * 0.2f, 0.14f);
                }
            }

            // Station roofs for the big lifts; drags and ropes have only their wheels.
            if (drag) return;
            foreach (var (station, end) in new[] { (LiftLayout.BottomStation(lift), cable[0]), (LiftLayout.TopStation(lift), cable[cable.Length - 1]) })
            {
                float baseY = Mathf.Max(station.y, end.y - LiftLayout.StationCableHeight);
                float roof = baseY + (kind == LiftKind.Gondola ? 5.6f : 6.2f);
                foreach (float x in new[] { -5.4f, 5.4f })
                foreach (float z in new[] { -4.2f, 3f })
                {
                    var corner = station + side * x + direction * z;
                    var post = Rod(parent, look.wood, OnSnow(corner) + Vector3.down * 0.35f, new Vector3(corner.x, roof + 0.14f, corner.z), 0.3f);
                    post.gameObject.AddComponent<BoxCollider>();
                }
                var centre = new Vector3(station.x, roof + 0.2f, station.z) - direction * 0.6f;
                var slab = Part(parent, PrimitiveType.Cube, look.wood, Vector3.zero, Vector3.one);
                slab.SetPositionAndRotation(centre, Quaternion.LookRotation(direction));
                slab.localScale = new Vector3(11.6f, 0.28f, 8.4f);
                var snow = Part(parent, PrimitiveType.Cube, look.seat, Vector3.zero, Vector3.one);
                snow.SetPositionAndRotation(centre + Vector3.up * 0.22f, Quaternion.LookRotation(direction));
                snow.localScale = new Vector3(11.2f, 0.16f, 8f);
                // A painted fascia all the way round the roof's edge, as a station's canopy has.
                foreach (float edge in new[] { -1f, 1f })
                {
                    var band = Part(parent, PrimitiveType.Cube, look.paint, Vector3.zero, Vector3.one);
                    band.SetPositionAndRotation(centre + Vector3.up * 0.2f + direction * (edge * 4.2f), Quaternion.LookRotation(direction));
                    band.localScale = new Vector3(11.8f, 0.55f, 0.3f);
                    var flank = Part(parent, PrimitiveType.Cube, look.paint, Vector3.zero, Vector3.one);
                    flank.SetPositionAndRotation(centre + Vector3.up * 0.2f + side * (edge * 5.8f), Quaternion.LookRotation(direction));
                    flank.localScale = new Vector3(0.3f, 0.55f, 8.1f);
                }
            }
        }

        /// <summary>
        /// Solid fences wherever cabins or chairs pass lower than a person's head, on both
        /// sides of both cables and across the ends, so nobody can walk into their path.
        /// </summary>
        static void BuildFences(LiftLoop loop, Transform parent, Look look)
        {
            if (LiftLayout.OnSnowAllTheWay(loop.Kind)) return;
            var fences = new GameObject("Fences").transform;
            fences.SetParent(parent, false);

            var ways = new List<(Vector3 gate, Vector3 line)> { (LiftSystem.Gate(loop, false), loop.Path.PointAt(loop.BoardUp)) };
            if (loop.Kind == LiftKind.Gondola) ways.Add((LiftSystem.Gate(loop, true), loop.Path.PointAt(loop.BoardDown)));

            foreach (var segment in LiftFence.Segments(loop))
            {
                Vector3 from = segment.from, to = segment.to;
                bool opening = ways.Exists(w => LiftFence.Crosses(from, to, w.gate, w.line));
                if (!opening)
                {
                    foreach (float height in new[] { 0.55f, 1.05f })
                        Rod(fences, look.wood, from + Vector3.up * height, to + Vector3.up * height, 0.07f);
                    Rod(fences, look.wood, from + Vector3.down * 0.2f, from + Vector3.up * 1.15f, 0.11f);
                }
                else
                    foreach (var post in new[] { from, to })
                        Rod(fences, look.paint, post + Vector3.down * 0.2f, post + Vector3.up * 1.35f, 0.14f);

                var wall = new GameObject("Fence Wall");
                wall.transform.SetParent(fences, false);
                var middle = (from + to) * 0.5f;
                wall.transform.SetPositionAndRotation(middle + Vector3.up * 1.1f, Quaternion.LookRotation(to - from));
                var box = wall.AddComponent<BoxCollider>();
                // Tall and steep-sided: it cannot be jumped or stood on.
                box.size = new Vector3(0.2f, 2.6f, Vector3.Distance(from, to) + 0.1f);
                wall.AddComponent<Barrier>();
            }
        }

        /// <summary>
        /// Each carrier is drawn from one mesh, plus one for each piece of it that moves by
        /// itself: a chair's bar, a cabin's four door leaves, a drag's hanger. Those keep their
        /// names and places, and the hanger stays the first child, for LiftLine to find.
        /// </summary>
        static void FuseCarrier(LiftKind kind, Transform carrier)
        {
            static bool Moves(Transform part) => part.name == "Bar" || part.name == "Hanger" || part.name.StartsWith("Door");
            foreach (Transform part in carrier)
            {
                if (!Moves(part)) continue;
                var drawn = StaticMerger.Fuse($"{kind} {part.name}", part);
                // A rope tow's grip is no bigger than a fist: its shadow can't be seen.
                if (drawn && kind == LiftKind.RopeTow) drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            StaticMerger.Fuse($"{kind} Body", carrier, Moves);
        }

        /// <summary>A carrier's origin is where it grips the rope.</summary>
        static Transform Carrier(LiftKind kind, Transform parent, Look look)
        {
            var root = new GameObject(LiftLayout.KindName(kind)).transform;
            root.SetParent(parent, false);
            void Box(Transform on, Material m, Vector3 at, Vector3 size) => Part(on, PrimitiveType.Cube, m, at, size);

            if (kind == LiftKind.Gondola)
            {
                float floor = -LiftLayout.CabinDrop;
                // The hanger runs from the grip right down into the roof (whose dome tops out at
                // floor + 2.56): stopping short, the cabin hung in the air below it.
                float roofTop = floor + 2.5f;
                if (CabinModel)
                {
                    // Bowed front and back walls, rounded corner posts, a domed roof and the hanger.
                    Model(root, cabinPaint, look.paint, Vector3.zero, Quaternion.identity);
                    Model(root, cabinGlass, look.glass, Vector3.zero, Quaternion.identity);
                    Model(root, cabinDark, look.dark, Vector3.zero, Quaternion.identity);
                    Model(root, cabinSteel, look.steel, Vector3.zero, Quaternion.identity);
                }
                else
                {
                Box(root, look.steel, new Vector3(0f, roofTop * 0.5f, 0f), new Vector3(0.14f, -roofTop, 0.14f));
                Box(root, look.dark, new Vector3(0f, -0.08f, 0f), new Vector3(0.2f, 0.2f, 0.5f));     // the grip
                Box(root, look.paint, new Vector3(0f, floor + 2.3f, 0f), new Vector3(2.15f, 0.2f, 2.15f));     // roof
                Part(root, PrimitiveType.Sphere, look.paint, new Vector3(0f, floor + 2.36f, 0f), new Vector3(2f, 0.4f, 2f));
                Box(root, look.dark, new Vector3(0f, floor - 0.06f, 0f), new Vector3(2.05f, 0.1f, 2.05f));     // floor
                foreach (float x in new[] { -1f, 1f })
                {
                    foreach (float z in new[] { -1f, 1f })
                        Box(root, look.dark, new Vector3(x, floor + 1.15f, z), new Vector3(0.09f, 2.3f, 0.09f));
                    Box(root, look.paint, new Vector3(0f, floor + 0.36f, x), new Vector3(2f, 0.72f, 0.07f));
                    // Closed with glass all round, with a bar across the middle.
                    Box(root, look.glass, new Vector3(0f, floor + 1.46f, x * 0.995f), new Vector3(1.96f, 1.48f, 0.025f));
                    Box(root, look.dark, new Vector3(x * 0.34f, floor + 1.45f, 1f), new Vector3(0.04f, 1.5f, 0.04f));
                }
                }
                // Each side is a pair of sliding doors that part in the middle.
                int door = 0;
                foreach (float x in new[] { -1f, 1f })
                foreach (float half in new[] { 1f, -1f })
                {
                    var leaf = new GameObject("Door" + door++).transform;
                    leaf.SetParent(root, false);
                    leaf.localPosition = new Vector3(x, floor, half * 0.5f);
                    Box(leaf, look.paint, new Vector3(0f, 0.36f, 0f), new Vector3(0.07f, 0.72f, 0.99f));
                    Box(leaf, look.glass, new Vector3(-x * 0.005f, 1.46f, 0f), new Vector3(0.025f, 1.48f, 0.97f));
                    Box(leaf, look.dark, new Vector3(0f, 1.05f, 0f), new Vector3(0.05f, 0.05f, 0.99f));
                    Box(leaf, look.dark, new Vector3(0f, 1.46f, -half * 0.48f), new Vector3(0.05f, 1.48f, 0.035f));
                }
                // Benches front and back; the passenger sits on the rear one, facing ahead.
                Box(root, look.seat, new Vector3(0f, floor + 0.43f, -0.3f), new Vector3(1.8f, 0.1f, 0.46f));       // right under the sitter's hips
                Box(root, look.dark, new Vector3(0f, floor + 0.19f, -0.46f), new Vector3(1.8f, 0.38f, 0.07f));
                Box(root, look.seat, new Vector3(0f, floor + 0.43f, 0.72f), new Vector3(1.8f, 0.1f, 0.3f));
                Box(root, look.seat, new Vector3(0f, floor + 0.82f, -0.53f), new Vector3(1.8f, 0.62f, 0.08f));
            }
            else if (kind == LiftKind.Chair)
            {
                float feet = -LiftLayout.ChairDrop;
                float seat = feet + 0.45f;
                bool modelled = ChairModel && Mathf.Approximately(feet, -4f);      // modelled for a 4 m drop
                if (modelled)
                {
                    // Padded seats and backs, a moulded shell, a curved hanger and a tubular frame.
                    Model(root, chairSeat, look.seat, Vector3.zero, Quaternion.identity);
                    Model(root, chairPaint, look.paint, Vector3.zero, Quaternion.identity);
                    Model(root, chairSteel, look.steel, Vector3.zero, Quaternion.identity);
                    Model(root, chairDark, look.dark, Vector3.zero, Quaternion.identity);
                }
                else
                {
                Box(root, look.steel, new Vector3(0f, (seat + 1.3f) * 0.5f, -0.52f), new Vector3(0.1f, -(seat + 1.3f), 0.1f));
                Box(root, look.steel, new Vector3(0f, -0.1f, -0.26f), new Vector3(0.09f, 0.09f, 0.6f));
                Box(root, look.seat, new Vector3(0f, seat, -0.24f), new Vector3(2.3f, 0.09f, 0.46f));
                Box(root, look.paint, new Vector3(0f, seat + 0.42f, -0.5f), new Vector3(2.3f, 0.62f, 0.07f));
                foreach (float x in new[] { -1.16f, 0f, 1.16f })
                    Box(root, look.steel, new Vector3(x * 1f, seat + 0.62f, -0.5f), new Vector3(0.05f, 1.3f, 0.05f));
                Box(root, look.steel, new Vector3(0f, seat + 1.28f, -0.5f), new Vector3(2.4f, 0.07f, 0.07f));
                }
                // The safety bar hangs from pivots high on the back, so it can swing up over
                // your head as you get on and off.
                var pivot = new Vector3(0f, seat + 1.1f, -0.5f);
                var bar = new GameObject("Bar").transform;
                bar.SetParent(root, false);
                bar.localPosition = pivot;
                bar.localRotation = Quaternion.Euler(LiftLine.BarRaised, 0f, 0f);
                var rest = new Vector3(0f, seat + 0.34f, 0.24f) - pivot;
                Box(bar, look.dark, rest, new Vector3(2.4f, 0.05f, 0.05f));
                // From the bar, struts run down to the rail your boots or skis rest on.
                var footrest = new Vector3(0f, feet + RiderPoser.FootrestTop - 0.025f, RiderPoser.FootrestForward) - pivot;
                Box(bar, look.dark, footrest, new Vector3(2.2f, 0.05f, 0.07f));
                foreach (float x in new[] { -0.62f, 0.62f })
                {
                    var strut = footrest - rest;
                    Part(bar, PrimitiveType.Cube, look.dark, new Vector3(x, 0f, 0f) + (rest + footrest) * 0.5f, new Vector3(0.035f, 0.035f, strut.magnitude))
                        .localRotation = Quaternion.LookRotation(strut);
                }
                // The ski rack on the right-hand end: two clips on arms from the frame.
                var rack = RiderPoser.ChairRack;
                foreach (float height in new[] { rack.y - 0.32f, rack.y + 0.34f })
                {
                    float y = feet + height;
                    Box(root, look.steel, new Vector3((1.18f + rack.x) * 0.5f, y, rack.z - 0.2f), new Vector3(rack.x - 1.18f + 0.04f, 0.035f, 0.035f));
                    Box(root, look.steel, new Vector3(1.18f, y, (-0.5f + rack.z - 0.2f) * 0.5f), new Vector3(0.035f, 0.035f, Mathf.Abs(rack.z - 0.2f + 0.5f) + 0.03f));
                    Box(root, look.dark, new Vector3(rack.x + 0.055f, y, rack.z), new Vector3(0.025f, 0.07f, 0.42f));
                    Box(root, look.dark, new Vector3(rack.x - 0.055f, y, rack.z), new Vector3(0.025f, 0.07f, 0.42f));
                    Box(root, look.dark, new Vector3(rack.x, y, rack.z - 0.2f), new Vector3(0.13f, 0.07f, 0.025f));
                }
                foreach (float x in new[] { -1.2f, 1.2f })
                    Part(bar, PrimitiveType.Cube, look.dark, new Vector3(x, rest.y * 0.5f, rest.z * 0.5f), new Vector3(0.04f, 0.04f, rest.magnitude))
                        .localRotation = Quaternion.LookRotation(rest);
                if (!modelled)
                    foreach (float x in new[] { -1.18f, 1.18f })
                        Box(root, look.steel, new Vector3(x, seat + 0.2f, -0.12f), new Vector3(0.045f, 0.045f, 0.74f));
            }
            else
            {
                // The first child is the hanging part, which winds up when nobody is on it.
                var hanger = new GameObject("Hanger").transform;
                hanger.SetParent(root, false);
                float length = LiftLayout.CableHeight(kind) - LiftLayout.DragBarHeight;
                if (kind == LiftKind.RopeTow)
                {
                    // Just a grip knotted onto the rope.
                    Part(hanger, PrimitiveType.Cylinder, look.paint, Vector3.zero, new Vector3(0.11f, 0.2f, 0.11f))
                        .localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
                else if (kind == LiftKind.TBar)
                {
                    Box(hanger, look.steel, new Vector3(0f, -length * 0.5f, -RiderPoser.DragPoleBehind), new Vector3(0.045f, length, 0.045f));
                    Box(hanger, look.wood, new Vector3(0f, -length, -0.19f), new Vector3(0.94f, 0.085f, 0.085f));
                }
                else
                {
                    // Platter: pole angles back from the cable grip down between the rider's legs,
                    // with the disc behind the thighs.
                    var poleEnd = new Vector3(0f, -length, -0.66f);
                    Part(hanger, PrimitiveType.Cube, look.steel, poleEnd * 0.5f, new Vector3(0.042f, 0.042f, poleEnd.magnitude))
                        .localRotation = Quaternion.LookRotation(poleEnd);
                    Part(hanger, PrimitiveType.Cylinder, look.dark, new Vector3(0f, -length, -0.82f), new Vector3(0.34f, 0.035f, 0.34f));
                }
            }
            return root;
        }
    }
}
