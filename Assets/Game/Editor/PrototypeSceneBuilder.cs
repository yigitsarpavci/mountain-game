using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Builds a playable mountain from code, so it can be reviewed and recreated.
    /// Rebuilding overwrites that map's scene, including hand edits made to it.
    /// </summary>
    public static class PrototypeSceneBuilder
    {
        static string Folder = "Assets/Game/Generated/Zirve";
        public static string ScenePath(string name) => $"Assets/Game/{name}.unity";
        const float SnowTileMetres = 9f;
        const float VillageDetail = 50f;    // m: finely modelled snow and trim this near, plainer beyond
        /// <summary>Village cell, m. Small, because a cell is drawn in full detail as a whole: at 140 m most of the village was.</summary>
        const float VillageCell = 80f;
        const float LiftDetail = 120f;      // m: full tower and station detail this near
        const float RockDetail = 70f;       // m: scanned rocks this near, plain ones beyond
        const float WoodCell = 190f;        // m: woods are fused in squares this wide
        const float TreeDetail = 170f;      // m: full spruces this near, plain ones beyond

        [MenuItem("Mountain/Build All Maps")]
        public static void BuildAll()
        {
            SkinDresser.Forget();
            Build(MapId.Zirve);         // left open: it is the map the game starts on
        }

        [MenuItem("Mountain/Build Zirve")]
        public static void BuildZirve() => Build(MapId.Zirve);

        static void Build(MapId id)
        {
            MountainShape.Use(id);
            var map = MountainShape.Map;
            Folder = $"Assets/Game/Generated/{map.SceneName}";
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            ResortMapPicture.Draw();
            StaticMerger.Begin(Folder);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Map").AddComponent<MapSelector>().map = id;

            // Real snow sends back about 85 % of the light, not all of it: whiter than this and the
            // whole hill burned out to one glaring white, its shading lost.
            var snow = MakeMaterial("Snow", new Color(0.84f, 0.87f, 0.93f), 0.15f);
            var bark = MakeMaterial("Bark", new Color(0.28f, 0.18f, 0.11f), 0f);
            var pine = MakeMaterial("Pine", new Color(0.075f, 0.17f, 0.13f), 0f);      // deep, greyed green
            var jacket = MakeMaterial("Jacket", new Color(0.95f, 0.35f, 0.08f), 0.3f);
            var dark = MakeMaterial("Dark", new Color(0.08f, 0.09f, 0.12f), 0.4f);
            var flag = MakeMaterial("Flag", new Color(0.85f, 0.08f, 0.12f), 0.2f);

            snow.SetTexture("_BaseMap", MakeSnowTexture());
            snow.SetTexture("_RockMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Textures/Scanned/rock_face/rock_face_albedo.jpg"));
            snow.SetTexture("_RockNormal", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Textures/Scanned/rock_face/rock_face_normal.jpg"));
            var track = MakeMaterial("Track", new Color(0.6f, 0.7f, 0.84f), 0.35f);
            // Tracks and prints are grooves pressed into the snow, lit like it, not paint on top.
            track.shader = Shader.Find("Mountain/SnowTrack");
            track.SetColor("_BaseColor", new Color(0.85f, 0.875f, 0.93f));
            EditorUtility.SetDirty(track);
            var flake = MakeParticleMaterial("Flake", MakeFlakeTexture());

            var sun = BuildLight();
            var posts = PisteLighting.Posts();
            VisualBuilder.SetUpSnow(Folder, snow, posts);
            VisualBuilder.SetUpTracks(track, snow);
            VisualBuilder.MakeSky(Folder);
            var peaks = MakeMaterial("FarPeaks", new Color(0.5f, 0.58f, 0.72f), 0.05f);
            peaks.shader = Shader.Find("Mountain/DistantPeaks");     // snow on the shelves, rock on the faces
            EditorUtility.SetDirty(peaks);
            VisualBuilder.BuildDistantPeaks(Folder, peaks);
            VisualBuilder.SetUpQuality();
            WorldBuilder.BuildTerrain(Folder, snow, SnowTileMetres);
            Bedding.Begin();
            TerrainLightBaker.Build(Folder);
            Occupancy.Clear();
            foreach (var (foot, _) in posts) Occupancy.Claim(foot, 1.3f);
            WorldBuilder.BuildPisteMarkers(Folder, new[]
            {
                MakeMaterial("MarkerBlue", new Color(0.1f, 0.35f, 0.95f), 0.2f),
                MakeMaterial("MarkerRed", new Color(0.9f, 0.1f, 0.1f), 0.2f),
                MakeMaterial("MarkerBlack", new Color(0.04f, 0.04f, 0.05f), 0.2f),
                MakeMaterial("Marker", new Color(1f, 0.45f, 0.05f), 0.2f),
                MakeMaterial("MarkerBlue", new Color(0.1f, 0.35f, 0.95f), 0.2f)
            }, dark, MakeMaterial("MarkerPaint", Color.white, 0.25f));
            WorldBuilder.BuildFlags(flag, dark);
            var rider = BuildRider(jacket, dark);
            var effects = rider.gameObject.AddComponent<SkiEffects>();
            var animator = rider.GetComponent<RiderAnimator>();
            effects.motor = rider;
            effects.skiL = animator.skiL;
            effects.skiR = animator.skiR;
            effects.board = animator.board;
            effects.atv = animator.atv.GetComponent<AtvVisual>();
            effects.car = animator.car.GetComponent<AtvVisual>();
            effects.snowmobile = animator.snowmobile.GetComponent<AtvVisual>();
            effects.trackMaterial = track;
            effects.sprayMaterial = flake;
            effects.chunkMaterial = MakeClodMaterial();
            rider.gameObject.AddComponent<RiderAudio>().motor = rider;
            BuildCamera(rider, flake);
            CourseBuilder.Build(MakeMaterial);
            rider.gameObject.AddComponent<RaceCourses>().rider = rider;
            Bedding.Fit(0.5f, "Flags", "Piste Markers");       // before their places are read
            MakePolesBendable(rider, "Flags", "Piste Markers", CourseBuilder.Group);
            BuildEnvironment(rider, sun, flake);
            VisualBuilder.SetUpPicture(Folder, Camera.main);
            var environment = Object.FindAnyObjectByType<EnvironmentController>();
            environment.flare = SunBuilder.Build(Folder, sun);
            VisualBuilder.BuildFloodlights(Folder, posts, rider, environment,
                                           MakeMaterial("LampSteel", new Color(0.3f, 0.33f, 0.38f), 0.5f));
            SignBuilder.Build(new[]
            {
                // Matte, slightly faded paint.
                MakeMaterial("SignBlue", new Color(0.08f, 0.17f, 0.38f), 0.04f),
                MakeMaterial("SignRed", new Color(0.4f, 0.09f, 0.07f), 0.04f),
                MakeMaterial("SignBlack", new Color(0.05f, 0.05f, 0.055f), 0.04f),
                MakeMaterial("SignOrange", new Color(0.55f, 0.27f, 0.06f), 0.04f)
            }, MakeMaterial("SignPost", new Color(0.24f, 0.17f, 0.1f), 0.1f),
               MakeMaterial("SignGreen", new Color(0.08f, 0.2f, 0.15f), 0.04f),
               MakeMaterial("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f), MakePlanks());
            rider.gameObject.AddComponent<MapView>().rider = rider;
            ParkBuilder.Build(MakeMaterial("RailSteel", new Color(0.72f, 0.76f, 0.8f), 0.82f),
                              MakeMaterial("RailPaint", new Color(0.95f, 0.55f, 0.05f), 0.6f),
                              MakeMaterial("BoxTop", new Color(0.08f, 0.45f, 0.85f), 0.75f),
                              MakeMaterial("LampSteel", new Color(0.3f, 0.33f, 0.38f), 0.5f), MakeMaterial("StationWood", new Color(0.42f, 0.26f, 0.13f), 0.1f));
            LiftBuilder.Build(rider, Camera.main.GetComponent<FollowCamera>(), new LiftBuilder.Look
            {
                steel = MakeMaterial("LiftSteel", new Color(0.22f, 0.25f, 0.3f), 0.45f),
                paint = MakeMaterial("Cabin", new Color(0.8f, 0.12f, 0.1f), 0.55f),
                wood = MakeMaterial("StationWood", new Color(0.42f, 0.26f, 0.13f), 0.1f),
                dark = dark,
                glass = MakeGlass("CabinGlass", new Color(0.62f, 0.8f, 0.95f, 0.18f)),
                seat = MakeMaterial("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f),
                pad = MakeMaterial("TowerPad", new Color(0.82f, 0.1f, 0.08f), 0.2f)
            });

            var seats = VillageBuilder.Build(Folder, MakeMaterial, out var casinoFloor);
            var smoke = rider.gameObject.AddComponent<SmokeEffects>();
            smoke.motor = rider;
            smoke.material = flake;
            var doing = rider.gameObject.AddComponent<InteractionSystem>();
            doing.rider = rider;
            rider.gameObject.AddComponent<VillageMenu>();
            rider.gameObject.AddComponent<CasinoMenu>();
            rider.GetComponent<PrototypeHud>().village = doing;
            casinoFloor.crowd = NpcBuilder.Build(Folder, MakeMaterial, rider.transform, seats);
            var wing = rider.gameObject.AddComponent<WingVisual>();
            wing.motor = rider;
            wing.first = MakeMaterial("WingA", new Color(0.95f, 0.35f, 0.05f), 0.25f);
            wing.second = MakeMaterial("WingB", new Color(0.05f, 0.3f, 0.62f), 0.25f);
            wing.line = dark;
            var suit = rider.gameObject.AddComponent<WingsuitVisual>();
            suit.motor = rider;
            suit.cloth = MakeMaterial("WingsuitCloth", new Color(0.95f, 0.78f, 0.05f), 0.3f);
            BuildOnlineFigure(casinoFloor.crowd.template, wing, suit.cloth, jacket, dark);
            BuildHeli(rider, flake, casinoFloor.crowd);
            SummitBuilder.Build(Folder, MakeMaterial, MakeGlass, MakePlanks(), casinoFloor.crowd);
            PisteKitBuilder.Build(MakeMaterial, flake);

            // Mounted last, so woods and boulders keep clear of everything built above.
            var snowCap = MakeMaterial("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f);
            WorldBuilder.BuildForest(Folder, bark, pine, snowCap, SpruceModels.NeedleMaterial(Folder),
                                     MakeMaterial("TreeSnow", new Color(0.86f, 0.9f, 0.96f), 0.1f));
            WorldBuilder.BuildRocks(Folder, MakeMaterial("Stone", new Color(0.3f, 0.31f, 0.34f), 0.1f));
            WorldBuilder.BuildStumps(Folder, bark, snowCap, MakeMaterial);
            // The same snow, carried on past the edge of the map.
            BeyondBuilder.Build(Folder, snow, SnowTileMetres, bark, pine, snowCap);
            WorldBuilder.BuildBoundary(MakeMaterial("Net", new Color(0.9f, 0.36f, 0.03f), 0.1f),
                                       MakeMaterial("SignPost", new Color(0.24f, 0.17f, 0.1f), 0.1f));

            int fitted = Bedding.Fit(1.2f, "Trees", "Signs", "Summit", "Piste Kit", "Boundary", "Floodlights");
            Debug.Log($"Set down on the drawn snow: {fitted} things. Natural jumps: {NaturalJumps.All.Count}.");

            // Fuse everything that stands still, so thousands of objects draw as a few hundred.
            int meshes = 0;
            // Rocks are scans of thousands of triangles each: beyond RockDetail a plain stand-in takes over.
            {
                var rocks = GameObject.Find("Rocks");
                if (rocks)
                    meshes += StaticMerger.Merge(Folder, "Rocks", new[] { rocks.transform }, 160f,
                                                 farMesh: RockModels.Far, farDistance: RockDetail, farCasts: false,
                                                 instance: _ => true, instanceFar: true,
                                                 instanceSplit: RockDetail * 1.6f);   // per rock, not per 160 m cell: only close ones keep the scan; a list of places, not 1.4 GB of fused rocks
            }
            // The village's snow, icicles and balconies are modelled in fine detail: beyond VillageDetail plainer copies take over.
            foreach (var name in new[] { "Village", "Old Village" })
            {
                var village = GameObject.Find(name);
                if (village)
                {
                    var plainer = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
                    meshes += StaticMerger.Merge(Folder, name, new[] { village.transform }, VillageCell,
                                                 farMesh: mesh => plainer.TryGetValue(mesh, out var p) ? p : plainer[mesh] = RockModels.Plainer(mesh),   // null: left out beyond the distance
                                                 farDistance: VillageDetail, shadowProxy: true, shadowMinSize: 1.3f);   // beams, shutters and trim leave no shadow worth drawing
                }
            }
            // The piste kit must be among them: its groomers are drawn with the summit's own
            // meshes, which only exist in the scene once fused.
            foreach (var group in new[] { "Floodlights", "Signs", "Park Rails", "Boundary", "Summit", "Helipad", "Piste Kit" })
            {
                var root = GameObject.Find(group);
                if (!root) continue;
                var made = new System.Collections.Generic.List<Renderer>();
                meshes += StaticMerger.Merge(Folder, group, new[] { root.transform }, 320f, made: made, shadowMinSize: 0.5f);   // nothing under half a metre casts a shadow
                // Poles, signs and nets are less than a pixel wide from the next mountainside.
                float seen = group switch { "Signs" => 380f, "Piste Kit" or "Boundary" => 480f, "Park Rails" => 600f, _ => 0f };
                // The summit: its people are a few pixels tall at 400 m, its huts at a kilometre. From the village,
                // kilometres below, all of it used to be drawn.
                foreach (var piece in made)
                {
                    float reach = group != "Summit" ? seen : piece.sharedMaterial && piece.sharedMaterial.name.StartsWith("Body") ? 420f : 1100f;
                    if (reach > 0f) StaticMerger.Cull(piece.bounds, new[] { piece }, reach);
                }
            }
            {
                var gates = GameObject.Find(CourseBuilder.Group);
                if (gates)
                    foreach (Transform gate in gates.transform)
                    {
                        var drawn = gate.GetComponentsInChildren<MeshRenderer>(false);
                        if (drawn.Length > 0 && !System.Array.Exists(drawn, StaticMerger.IsZoned)) StaticMerger.Cull(drawn, 420f);
                    }
            }
            // Far woods are drawn with plainer pines.
            DistantWoods.Gather(GameObject.Find("Trees").transform, WoodCell);
            meshes += StaticMerger.Merge(Folder, "Trees", new[] { GameObject.Find("Trees").transform }, WoodCell,
                                         farMesh: WorldBuilder.PlainPine, farDistance: TreeDetail,
                                         instance: WorldBuilder.IsInstancedTree, compress: true);
            meshes += DistantWoods.Build(Folder);
            meshes += CasinoBuilder.Optimise(Folder, casinoFloor);
            // Every lift's towers, ropes, stations and fences together, so neighbours share draws.
            var lifts = new System.Collections.Generic.List<Transform>();
            foreach (var line in Object.FindObjectsByType<LiftLine>(FindObjectsInactive.Include))
                foreach (var part in new[] { "Structure", "Fences" })
                {
                    var still = line.transform.Find(part);
                    if (still) lifts.Add(still);        // drags and ropes have no fences
                }
            {
                var plainerLift = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
                meshes += StaticMerger.Merge(Folder, "Lifts", lifts, 256f,
                                             farMesh: mesh => plainerLift.TryGetValue(mesh, out var p) ? p : plainerLift[mesh] = RockModels.Plainer(mesh),
                                             farDistance: LiftDetail, shadowProxy: true, shadowMinSize: 0.8f);
            }
            CullLettering();
            Debug.Log($"Windows: {WindowRooms.Fit()} rooms");
            ShopInsides.Build(Folder, casinoFloor.crowd);
            StaticMerger.Finish();

            // A mesh that has gone missing makes a part silently invisible, so look for it.
            var lost = new System.Collections.Generic.List<string>();
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
                if (!filter.sharedMesh && !filter.GetComponent<SkiShape>() && !filter.GetComponent<TextMesh>()
                    && !filter.GetComponent<BodyTube>())       // these two make their mesh while running
                    lost.Add(filter.name);
            if (lost.Count > 0) Debug.LogError($"{map.Name}: {lost.Count} objects lost their mesh, e.g. {string.Join(", ", lost.GetRange(0, Mathf.Min(8, lost.Count)))}");

            if (EditorSceneManager.SaveScene(scene, ScenePath(map.SceneName))) StaticMerger.Keep();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath("Zirve"), true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log($"Built {map.Name}: {ScenePath(map.SceneName)} ({meshes} merged meshes)");
        }

        /// <summary>
        /// Lettering is dropped once it is far too small to read: at five hundred times its
        /// own height a letter is under three dots tall on a sharp screen.
        /// </summary>
        static void CullLettering()
        {
            foreach (var text in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude))
            {
                var renderer = text.GetComponent<MeshRenderer>();
                if (StaticMerger.IsZoned(renderer) || text.GetComponentInParent<CasinoStation>(true)) continue;
                float letter = text.characterSize * 9.6f;
                StaticMerger.Cull(new Bounds(text.transform.position, Vector3.zero), new Renderer[] { renderer },
                                  Mathf.Clamp(letter * 500f, 80f, 350f));
            }
        }

        /// <summary>Clear, slightly tinted and shiny, seen from both sides.</summary>
        internal static Material MakeGlass(string name, Color colour)
        {
            var material = MakeMaterial(name, colour, 0.72f);      // 0.92 flared hard in sun, floodlights and the headlamp
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Cull", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        static Material MakePlanks()
        {
            var material = MakeMaterial("SignWood", Color.white, 0.05f);
            material.SetTexture("_BaseMap", SignBuilder.WoodTexture(Folder));
            return material;
        }

        static Material MakeMaterial(string name, Color color, float smoothness)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// A repeating speckle-and-patch pattern. Plain white snow gives the eye nothing to
        /// measure speed against; detail streaming past is the strongest speed cue.
        /// </summary>
        static Texture2D MakeSnowTexture()
        {
            const int size = 512;
            var random = new System.Random(3);
            float[,] Lattice(int cells)
            {
                var values = new float[cells, cells];
                for (int a = 0; a < cells; a++)
                for (int b = 0; b < cells; b++) values[a, b] = (float)random.NextDouble();
                return values;
            }
            // Value noise whose lattice wraps around, so the texture tiles without seams.
            float Noise(float[,] lattice, float u, float v)
            {
                int cells = lattice.GetLength(0);
                float x = u * cells, y = v * cells;
                int x0 = (int)x % cells, y0 = (int)y % cells, x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                float tx = Mathf.SmoothStep(0f, 1f, x - (int)x), ty = Mathf.SmoothStep(0f, 1f, y - (int)y);
                return Mathf.Lerp(Mathf.Lerp(lattice[x0, y0], lattice[x1, y0], tx),
                                  Mathf.Lerp(lattice[x0, y1], lattice[x1, y1], tx), ty);
            }

            var patches = Lattice(5);
            var clumps = Lattice(23);
            var grain = Lattice(97);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float shade = Noise(patches, u, v) * 0.35f + Noise(clumps, u, v) * 0.4f + Noise(grain, u, v) * 0.25f;
                float value = Mathf.Lerp(0.86f, 1.08f, shade);
                if (random.NextDouble() < 0.006) value -= 0.16f;
                value = Mathf.Min(value, 1f);
                pixels[y * size + x] = new Color(value * 0.98f, value * 0.99f, Mathf.Min(1f, value * 1.02f));
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "SnowDetail", wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            texture.SetPixels(pixels);
            texture.Apply();
            return SaveTexture(texture, "SnowDetail");
        }

        static Texture2D MakeFlakeTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "FlakeDot", wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude / (size / 2f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 2f)));
            }
            texture.Apply();
            return SaveTexture(texture, "FlakeDot");
        }

        static Texture2D SaveTexture(Texture2D texture, string name)
        {
            string path = $"{Folder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>A see-through, unlit material for snow particles.</summary>
        static Material MakeParticleMaterial(string name, Texture2D dot)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", dot);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Opaque lit particle material for 3D snow clods (kept as an asset so builds include the shader).</summary>
        static Material MakeClodMaterial()
        {
            string path = $"{Folder}/SnowClod.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Simple Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", new Color(0.93f, 0.95f, 1f));
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_ZWrite", 1f);
            material.SetFloat("_Smoothness", 0.18f);
            material.SetColor("_SpecColor", new Color(0.25f, 0.25f, 0.25f));
            material.EnableKeyword("_SPECULAR_COLOR");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Opaque");
            material.renderQueue = (int)RenderQueue.Geometry;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void BuildEnvironment(RiderMotor rider, Light sun, Material flake)
        {
            var lamp = new GameObject("Headlamp").AddComponent<Light>();
            lamp.transform.SetParent(rider.visual, false);
            lamp.transform.localPosition = new Vector3(0f, 1.9f, 0.3f);
            lamp.transform.localRotation = Quaternion.Euler(17f, 0f, 0f);
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.93f, 0.8f);
            lamp.range = 48f;
            lamp.spotAngle = 75f;
            lamp.innerSpotAngle = 40f;
            lamp.enabled = false;

            var environment = new GameObject("Environment").AddComponent<EnvironmentController>();
            environment.rider = rider;
            environment.sun = sun;
            environment.headlamp = lamp;
            environment.view = Camera.main;
            environment.flakeMaterial = flake;
            rider.GetComponent<PrototypeHud>().environment = environment;
        }

        static void MakePolesBendable(RiderMotor rider, params string[] groups)
        {
            var poles = new System.Collections.Generic.List<BendablePole>();
            foreach (var group in groups)
            foreach (Transform root in GameObject.Find(group).transform)
                poles.Add(root.gameObject.AddComponent<BendablePole>());
            var field = new GameObject("Bendable Poles").AddComponent<BendableField>();
            field.rider = rider;
            field.poles = poles.ToArray();
        }

        static Light BuildLight()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -50f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.55f, 0.7f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.62f, 0.75f, 0.9f);
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 1400f;
            return sun;
        }

        static RiderMotor BuildRider(Material jacket, Material dark)
        {
            var go = new GameObject("Rider");
            var (start, startHeading) = Stations.Get(0);
            go.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, startHeading, 0f));

            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.35f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            go.AddComponent<Rigidbody>().mass = 80f;
            var motor = go.AddComponent<RiderMotor>();   // also adds the input reader

            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            motor.visual = visual;
            BuildBody(go, motor, visual, jacket, dark);
            go.AddComponent<PrototypeHud>().rider = motor;
            return motor;
        }

        /// <summary>A jointed figure made of primitives. RiderAnimator positions every part.</summary>
        static void BuildBody(GameObject rider, RiderMotor motor, Transform visual, Material jacket, Material dark)
        {
            var body = new GameObject("Body").transform;
            body.SetParent(visual, false);
            CharacterBuilder.Build(Folder, rider, motor, body, MakeMaterial);
            var animator = rider.GetComponent<RiderAnimator>();

            BuildMounts(animator, motor, visual, jacket, dark);
        }

        /// <summary>The horse, sledge and vehicles, hidden until ridden. No motor: another player's figure.</summary>
        static void BuildMounts(RiderAnimator animator, RiderMotor motor, Transform visual, Material jacket, Material dark)
        {
            // The ATV sits on the visual root, not on the body, so tricks never flip it.
            animator.atv = BuildAtv(motor, visual, jacket, dark);
            animator.car = BuildCar(motor, visual,
                                    MakeMaterial("CarPaint", new Color(0.1f, 0.38f, 0.62f), 0.5f), dark);
            animator.sledge = BuildSledge(visual, MakeMaterial("StationWood", new Color(0.42f, 0.26f, 0.13f), 0.1f),
                                          MakeMaterial("RailSteel", new Color(0.72f, 0.76f, 0.8f), 0.82f));
            animator.horse = BuildHorse(animator, motor, visual, MakeMaterial("HorseCoat", new Color(0.3f, 0.15f, 0.06f), 0.2f),
                                        MakeMaterial("HorseMane", new Color(0.07f, 0.045f, 0.03f), 0.15f),
                                        MakeMaterial("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f),
                                        MakeMaterial("Saddle", new Color(0.45f, 0.07f, 0.06f), 0.2f));
            animator.snowmobile = BuildSnowmobile(motor, visual,
                                                  MakeMaterial("SledPaint", new Color(0.78f, 0.04f, 0.05f), 0.72f),
                                                  MakeMaterial("SledGlass", new Color(0.1f, 0.14f, 0.2f), 0.72f), dark);
        }

        /// <summary>
        /// A model from Tools/Blender laid in as children, one mesh per material, standing at a
        /// point with a scale; false (and nothing added) if any part is missing.
        /// </summary>
        internal static bool Placed(Transform parent, Vector3 at, Vector3 scale, params (string name, Material material)[] parts)
        {
            var meshes = new Mesh[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!(meshes[i] = SpruceModels.LoadSingle(parts[i].name))) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                var go = new GameObject(parts[i].name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = at;
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                var drawn = go.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = parts[i].material;
                // Small see-through things cast no shadow worth drawing.
                if (parts[i].material && parts[i].material.renderQueue >= 3000) drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return true;
        }

        /// <summary>Clear glass for drinks, and drink colours, made once per map.</summary>
        internal static Material DrinkGlass => Tableware(MakeGlass("DrinkGlass", new Color(0.06f, 0.065f, 0.07f, 0.08f)));

        /// <summary>
        /// Glass for drinks shows what is in it: no sky mirrored all over it (it turned every
        /// glass and bottle milky white, indoors too), only the lamps' and the sun's glints.
        /// </summary>
        static Material Tableware(Material glass)
        {
            glass.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            glass.SetFloat("_EnvironmentReflections", 0f);
            // Plain alpha blending: with URP's "preserve specular" the stand-in for the missing
            // reflection was added at full strength over the whole glass and greyed it white.
            glass.SetFloat("_BlendModePreserveSpecular", 0f);
            glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            // A glass or bottle is closed, so only its outside is drawn. Its inside faces were lit
            // as if seen edge-on, which painted the full sky colour over the drink.
            glass.SetFloat("_Cull", (float)CullMode.Back);
            return glass;
        }

        /// <summary>A pint of beer under its head, foot at a point.</summary>
        internal static bool Beer(Transform parent, Vector3 foot, float scale = 1f) =>
            Placed(parent, foot, Vector3.one * scale, ("DrinkBeerGlass", DrinkGlass),
                   ("DrinkBeerLiquid", MakeMaterial("BeerLiquid", new Color(0.9f, 0.55f, 0.08f), 0.7f)),
                   ("DrinkBeerFoam", MakeMaterial("BeerFoam", new Color(0.96f, 0.93f, 0.85f), 0.25f)));

        /// <summary>A mug with coffee in it, foot at a point, handle to +x.</summary>
        internal static bool Coffee(Transform parent, Vector3 foot, Material mug, float scale = 1f) =>
            Placed(parent, foot, Vector3.one * scale, ("DrinkMugCeramic", mug),
                   ("DrinkMugCoffee", MakeMaterial("CoffeeTop", new Color(0.11f, 0.055f, 0.025f), 0.55f)));

        /// <summary>A bottle filled to the shoulder: tinted glass, its drink, a label and a cap.</summary>
        internal static bool Bottle(Transform parent, Vector3 foot, float scale, int kind)
        {
            // Thin glass hardly hides what is in it: the drink gives a bottle most of its colour.
            // Glass itself is nearly black to diffuse light (it lets it through): a light colour
            // here glowed white wherever the sun reached it.
            Color[] tints = { new(0.02f, 0.08f, 0.03f, 0.3f), new(0.1f, 0.05f, 0.01f, 0.28f), new(0.06f, 0.01f, 0.015f, 0.32f), new(0.06f, 0.065f, 0.07f, 0.08f) };
            Color[] drinks = { new(0.25f, 0.3f, 0.06f), new(0.6f, 0.3f, 0.04f), new(0.28f, 0.02f, 0.05f), new(0.82f, 0.84f, 0.8f) };
            Color[] labels = { new(0.92f, 0.88f, 0.75f), new(0.12f, 0.12f, 0.14f), new(0.85f, 0.8f, 0.62f), new(0.9f, 0.9f, 0.92f) };
            int k = ((kind % 4) + 4) % 4;
            return Placed(parent, foot, Vector3.one * scale,
                          ("DrinkBottleGlass", Tableware(MakeGlass("BottleGlass" + k, tints[k]))),
                          ("DrinkBottleLiquid", MakeMaterial("BottleDrink" + k, drinks[k], 0.85f)),
                          ("DrinkBottleLabel", MakeMaterial("BottleLabel" + k, labels[k], 0.15f)),
                          ("DrinkBottleCap", MakeMaterial("BottleCap", new Color(0.72f, 0.58f, 0.22f), 0.6f)));
        }

        /// <summary>A vehicle body modelled in Blender (Tools/Blender/vehicles.py), one mesh per material; false if missing.</summary>
        static bool VehicleBody(Transform root, params (string name, Material material)[] parts)
        {
            var meshes = new Mesh[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!(meshes[i] = SpruceModels.LoadSingle(parts[i].name))) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                var go = new GameObject(parts[i].name);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                go.AddComponent<MeshRenderer>().sharedMaterial = parts[i].material;
            }
            return true;
        }

        static GameObject BuildAtv(RiderMotor motor, Transform parent, Material paint, Material dark)
        {
            var root = new GameObject("ATV").transform;
            root.SetParent(parent, false);
            var visual = root.gameObject.AddComponent<AtvVisual>();
            visual.motor = motor;

            void Box(Material material, Vector3 position, Vector3 size) =>
                Part(PrimitiveType.Cube, root, material, position, size);
            // Fenders, racks, tank, seat and footboards modelled; the boxes only if the model is missing.
            if (!VehicleBody(root, ("VehAtvPaint", paint), ("VehAtvDark", dark)))
            {
            Box(dark, new Vector3(0f, 0.46f, 0f), new Vector3(0.5f, 0.22f, 1.35f));        // frame
            Box(paint, new Vector3(0f, 0.66f, 0.55f), new Vector3(0.92f, 0.12f, 0.46f));    // front guard
            Box(paint, new Vector3(0f, 0.64f, -0.55f), new Vector3(0.96f, 0.12f, 0.5f));    // rear guard
            Box(paint, new Vector3(0f, 0.72f, 0.14f), new Vector3(0.44f, 0.22f, 0.46f));    // tank
            Box(dark, new Vector3(0f, 0.74f, -0.3f), new Vector3(0.36f, 0.13f, 0.68f));     // seat
            Box(dark, new Vector3(-0.38f, 0.32f, 0.14f), new Vector3(0.24f, 0.05f, 0.5f));  // footboards
            Box(dark, new Vector3(0.38f, 0.32f, 0.14f), new Vector3(0.24f, 0.05f, 0.5f));
            Box(paint, new Vector3(0f, 0.82f, 0.74f), new Vector3(0.22f, 0.12f, 0.08f));    // headlight
            }

            var handlebar = new GameObject("Handlebar").transform;
            handlebar.SetParent(root, false);
            handlebar.localPosition = new Vector3(0f, 1.08f, 0.38f);
            Part(PrimitiveType.Cube, handlebar, dark, new Vector3(0f, -0.18f, 0.02f), new Vector3(0.08f, 0.36f, 0.08f));
            Part(PrimitiveType.Cube, handlebar, dark, Vector3.zero, new Vector3(0.74f, 0.05f, 0.05f));
            visual.handlebar = handlebar;

            BuildWheels(visual, root, paint, dark, 0.5f, 0.27f, 0.55f, 0.54f, 0.13f);
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>An open-topped snow jeep, so the driver stays visible.</summary>
        static GameObject BuildCar(RiderMotor motor, Transform parent, Material paint, Material dark)
        {
            var root = new GameObject("Car").transform;
            root.SetParent(parent, false);
            var visual = root.gameObject.AddComponent<AtvVisual>();
            visual.motor = motor;
            visual.wheelRadius = 0.4f;

            void Box(Material material, Vector3 position, Vector3 size) =>
                Part(PrimitiveType.Cube, root, material, position, size);
            if (!VehicleBody(root, ("VehCarPaint", paint), ("VehCarDark", dark)))
            {
            Box(dark, new Vector3(0f, 0.46f, 0f), new Vector3(1.3f, 0.14f, 2.7f));         // floor
            foreach (float side in new[] { -0.72f, 0.72f })
            {
                Box(paint, new Vector3(side, 0.74f, -0.05f), new Vector3(0.12f, 0.42f, 2.5f));   // sides
                Box(dark, new Vector3(side * 1.04f, 1.02f, 0.86f), new Vector3(0.34f, 0.09f, 0.95f));  // mudguards
                Box(dark, new Vector3(side * 1.04f, 1.02f, -0.88f), new Vector3(0.34f, 0.09f, 0.95f));
                Box(dark, new Vector3(side * 0.96f, 1.38f, 0.48f), new Vector3(0.07f, 0.72f, 0.07f));  // screen posts
                Box(dark, new Vector3(side * 0.96f, 1.48f, -0.62f), new Vector3(0.09f, 0.92f, 0.09f)); // roll bar
                Box(paint, new Vector3(side * 0.62f, 0.9f, 1.46f), new Vector3(0.2f, 0.14f, 0.06f));   // headlights
            }
            Box(paint, new Vector3(0f, 0.82f, 1.08f), new Vector3(1.38f, 0.34f, 0.72f));    // bonnet
            Box(paint, new Vector3(0f, 0.78f, -1.3f), new Vector3(1.38f, 0.5f, 0.12f));     // tail
            Box(dark, new Vector3(0f, 1.75f, 0.48f), new Vector3(1.42f, 0.07f, 0.07f));     // screen frame
            Box(dark, new Vector3(0f, 1.94f, -0.62f), new Vector3(1.42f, 0.09f, 0.09f));    // roll bar top
            Box(dark, new Vector3(0f, 0.72f, -0.42f), new Vector3(0.9f, 0.18f, 0.5f));      // seat
            Box(dark, new Vector3(0f, 1.05f, -0.68f), new Vector3(0.9f, 0.55f, 0.12f));     // seat back
            }

            var wheel = new GameObject("Steering Wheel").transform;
            wheel.SetParent(root, false);
            wheel.localPosition = new Vector3(0f, 1.08f, 0.38f);
            Part(PrimitiveType.Cube, wheel, dark, Vector3.zero, new Vector3(0.66f, 0.05f, 0.05f));
            Part(PrimitiveType.Cube, wheel, dark, new Vector3(0f, -0.1f, 0.16f), new Vector3(0.06f, 0.06f, 0.36f));
            visual.handlebar = wheel;

            BuildWheels(visual, root, paint, dark, 0.92f, 0.4f, 0.88f, 0.8f, 0.17f);
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>Two steering skis in front, a driven belt behind, a cowl and a windscreen.</summary>
        static GameObject BuildSnowmobile(RiderMotor motor, Transform parent, Material paint, Material glass, Material dark)
        {
            var root = new GameObject("Snowmobile").transform;
            root.SetParent(parent, false);
            var visual = root.gameObject.AddComponent<AtvVisual>();
            visual.motor = motor;
            visual.wheelRadius = 0.2f;

            Transform Add(PrimitiveType type, Material material, Vector3 position, Vector3 size, float pitch = 0f)
            {
                var part = Part(type, root, material, position, size);
                part.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                return part;
            }
            if (!VehicleBody(root, ("VehSledPaint", paint), ("VehSledDark", dark), ("VehSledGlass", glass)))
            {
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.22f, -0.45f), new Vector3(0.5f, 0.26f, 1.15f));        // belt
            Add(PrimitiveType.Cube, paint, new Vector3(0f, 0.48f, -0.5f), new Vector3(0.58f, 0.18f, 1.25f));       // tunnel
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.72f, -0.36f), new Vector3(0.34f, 0.18f, 0.85f));       // seat
            Add(PrimitiveType.Sphere, paint, new Vector3(0f, 0.58f, 0.56f), new Vector3(0.74f, 0.52f, 1.12f));    // nose
            Add(PrimitiveType.Cube, paint, new Vector3(0f, 0.7f, 0.26f), new Vector3(0.52f, 0.3f, 0.5f), -12f);
            Add(PrimitiveType.Cube, glass, new Vector3(0f, 1.02f, 0.62f), new Vector3(0.46f, 0.34f, 0.03f), -38f); // windscreen
            Add(PrimitiveType.Sphere, glass, new Vector3(0f, 0.66f, 1.04f), new Vector3(0.26f, 0.13f, 0.14f));    // headlight
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.55f, -1.16f), new Vector3(0.56f, 0.12f, 0.14f));       // rear bumper
            foreach (float side in new[] { -0.37f, 0.37f })
                Add(PrimitiveType.Cube, dark, new Vector3(side, 0.32f, 0.1f), new Vector3(0.22f, 0.05f, 0.62f));   // running boards
            }

            var spins = new System.Collections.Generic.List<Transform>();
            foreach (float z in new[] { 0.02f, -0.45f, -0.92f })
            foreach (float x in new[] { -0.27f, 0.27f })
            {
                var spin = new GameObject("Roller").transform;
                spin.SetParent(root, false);
                spin.localPosition = new Vector3(x, 0.2f, z);
                var disc = Part(PrimitiveType.Cylinder, spin, dark, Vector3.zero, new Vector3(0.36f, 0.025f, 0.36f));
                disc.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Part(PrimitiveType.Cube, spin, paint, new Vector3(Mathf.Sign(x) * 0.028f, 0f, 0f), new Vector3(0.012f, 0.26f, 0.045f));
                spins.Add(spin);
                if (z < -0.9f) { if (x < 0f) visual.rearLeft = spin; else visual.rearRight = spin; }
            }

            var fronts = new System.Collections.Generic.List<Transform>();
            foreach (float x in new[] { -0.45f, 0.45f })
            {
                var pivot = new GameObject("Front Ski").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(x, 0.06f, 0.82f);
                Part(PrimitiveType.Cube, pivot, dark, Vector3.zero, new Vector3(0.16f, 0.045f, 0.95f));
                var tip = Part(PrimitiveType.Cube, pivot, dark, new Vector3(0f, 0.07f, 0.55f), new Vector3(0.16f, 0.04f, 0.22f));
                tip.localRotation = Quaternion.Euler(-34f, 0f, 0f);
                Part(PrimitiveType.Cube, pivot, paint, new Vector3(-Mathf.Sign(x) * 0.07f, 0.26f, 0f), new Vector3(0.06f, 0.48f, 0.09f));
                fronts.Add(pivot);
            }

            var bar = new GameObject("Handlebar").transform;
            bar.SetParent(root, false);
            bar.localPosition = new Vector3(0f, 1.08f, 0.38f);
            Part(PrimitiveType.Cube, bar, dark, new Vector3(0f, -0.17f, 0.03f), new Vector3(0.08f, 0.34f, 0.08f));
            Part(PrimitiveType.Cube, bar, dark, Vector3.zero, new Vector3(0.74f, 0.05f, 0.05f));

            visual.handlebar = bar;
            visual.wheelSpin = spins.ToArray();
            visual.frontPivots = fronts.ToArray();
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>A wooden sledge on two curled runners.</summary>
        static GameObject BuildSledge(Transform parent, Material wood, Material steel)
        {
            var root = new GameObject("Sledge").transform;
            root.SetParent(parent, false);
            foreach (float x in new[] { -0.26f, 0.26f })
            {
                Part(PrimitiveType.Cube, root, steel, new Vector3(x, 0.035f, -0.02f), new Vector3(0.045f, 0.05f, 1.15f));
                Part(PrimitiveType.Cube, root, steel, new Vector3(x, 0.13f, 0.62f), new Vector3(0.045f, 0.045f, 0.24f)).localRotation = Quaternion.Euler(-48f, 0f, 0f);
                foreach (float z in new[] { -0.45f, 0.02f, 0.45f })
                    Part(PrimitiveType.Cube, root, wood, new Vector3(x, 0.17f, z), new Vector3(0.05f, 0.24f, 0.05f));
            }
            for (int i = 0; i < 5; i++)
                Part(PrimitiveType.Cube, root, wood, new Vector3(-0.22f + i * 0.11f, 0.31f, -0.12f), new Vector3(0.09f, 0.03f, 0.94f));
            Part(PrimitiveType.Cube, root, wood, new Vector3(0f, 0.26f, 0.56f), new Vector3(0.62f, 0.05f, 0.06f));
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>A horse: continuous skins that HorseVisual reshapes, with hooves, tack and a face.</summary>
        static GameObject BuildHorse(RiderAnimator riderAnimator, RiderMotor motor, Transform parent, Material coat, Material mane, Material hoof, Material tack)
        {
            var root = new GameObject("Horse").transform;
            root.SetParent(parent, false);
            var visual = root.gameObject.AddComponent<HorseVisual>();
            visual.motor = motor;

            BodyTube Tube(string name, Material material, params float[] sizes)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                var tube = go.AddComponent<BodyTube>();
                // sizes are pairs: half width, half depth.
                tube.profile = new Vector2[sizes.Length / 2];
                for (int i = 0; i < tube.profile.Length; i++) tube.profile[i] = new Vector2(sizes[i * 2], sizes[i * 2 + 1]);
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                return tube;
            }
            visual.barrel = Tube("Barrel", coat, 0.17f, 0.2f, 0.31f, 0.32f, 0.31f, 0.33f, 0.28f, 0.31f, 0.29f, 0.33f, 0.31f, 0.34f, 0.2f, 0.25f);
            visual.neck = Tube("Neck", coat, 0.18f, 0.29f, 0.14f, 0.24f, 0.11f, 0.19f, 0.09f, 0.14f, 0.085f, 0.12f);
            visual.head = Tube("Head", coat, 0.1f, 0.135f, 0.11f, 0.15f, 0.085f, 0.11f, 0.062f, 0.075f, 0.058f, 0.066f);
            visual.mane = Tube("Mane", mane, 0.03f, 0.05f, 0.045f, 0.09f, 0.04f, 0.085f, 0.03f, 0.05f);
            visual.tail = Tube("Tail", mane, 0.06f, 0.06f, 0.11f, 0.1f, 0.12f, 0.1f, 0.085f, 0.07f, 0.02f, 0.02f);
            visual.legs = new BodyTube[4];
            visual.hooves = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                visual.legs[i] = front
                    ? Tube("Foreleg", coat, 0.12f, 0.16f, 0.082f, 0.1f, 0.056f, 0.066f, 0.066f, 0.078f, 0.042f, 0.048f, 0.04f, 0.046f, 0.054f, 0.062f)
                    : Tube("Hindleg", coat, 0.15f, 0.22f, 0.105f, 0.14f, 0.065f, 0.082f, 0.062f, 0.082f, 0.043f, 0.05f, 0.04f, 0.047f, 0.055f, 0.063f);
                var foot = new GameObject("Hoof").transform;
                foot.SetParent(root, false);
                Part(PrimitiveType.Cylinder, foot, hoof, Vector3.zero, new Vector3(0.13f, 0.05f, 0.145f));
                Part(PrimitiveType.Sphere, foot, mane, new Vector3(0f, 0.065f, -0.015f), new Vector3(0.11f, 0.08f, 0.11f));
                visual.hooves[i] = foot;
            }

            // The face rides on the poll: ears, eyes, nostrils, forelock and bridle.
            var skull = new GameObject("Skull").transform;
            skull.SetParent(root, false);
            visual.skull = skull;
            foreach (float x in new[] { -1f, 1f })
            {
                Part(PrimitiveType.Capsule, skull, coat, new Vector3(x * 0.07f, 0.15f, -0.01f), new Vector3(0.055f, 0.085f, 0.04f))
                    .localRotation = Quaternion.Euler(-18f, 0f, -x * 14f);
                Part(PrimitiveType.Sphere, skull, hoof, new Vector3(x * 0.098f, 0.055f, 0.14f), Vector3.one * 0.045f);
                Part(PrimitiveType.Sphere, skull, hoof, new Vector3(x * 0.037f, 0.012f, 0.545f), Vector3.one * 0.03f);
                Part(PrimitiveType.Cube, skull, tack, new Vector3(x * 0.093f, 0.02f, 0.27f), new Vector3(0.012f, 0.022f, 0.42f))
                    .localRotation = Quaternion.Euler(0f, -x * 5f, 0f);
            }
            Part(PrimitiveType.Capsule, skull, mane, new Vector3(0f, 0.11f, 0.07f), new Vector3(0.09f, 0.09f, 0.05f)).localRotation = Quaternion.Euler(58f, 0f, 0f);
            Part(PrimitiveType.Cube, skull, tack, new Vector3(0f, 0.01f, 0.45f), new Vector3(0.14f, 0.15f, 0.022f));

            var reins = root.gameObject.AddComponent<HorseReins>();
            reins.horse = visual;
            reins.rider = riderAnimator;
            reins.leather = tack;

            var saddle = new GameObject("Saddle").transform;
            saddle.SetParent(root, false);
            visual.saddle = saddle;
            SaddleModel.Add(saddle, tack, MakeMaterial("SaddleTrim", new Color(0.82f, 0.76f, 0.62f), 0.1f),
                            MakeMaterial("SaddleLeather", new Color(0.3f, 0.135f, 0.055f), 0.48f),
                            MakeMaterial("SaddleStrap", new Color(0.12f, 0.06f, 0.035f), 0.4f),
                            MakeMaterial("RailSteel", new Color(0.72f, 0.76f, 0.8f), 0.82f));
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>The pattern for other players online: a live-posed person who also owns every
        /// mount and a wing, all hidden until their owner uses them.</summary>
        static void BuildOnlineFigure(Puppet person, WingVisual wing, Material suitCloth, Material jacket, Material dark)
        {
            var copy = Object.Instantiate(person);
            copy.name = "Online Figure";
            BuildMounts(copy.animator, null, copy.transform, jacket, dark);
            var theirs = copy.gameObject.AddComponent<WingVisual>();
            theirs.first = wing.first;
            theirs.second = wing.second;
            theirs.line = wing.line;
            copy.gameObject.AddComponent<WingsuitVisual>().cloth = suitCloth;
            RemoteRider.MakeHarmless(copy.gameObject);
            copy.gameObject.SetActive(false);
            new GameObject("Online Figures").AddComponent<OnlineFigures>().template = copy;
        }

        static void BuildHeli(RiderMotor rider, Material flakes, NpcCrowd crowd)
        {
            var heli = HeliBuilder.Build(Folder, rider, MakeMaterial, MakeGlass);
            heli.snowMaterial = flakes;
            // The craft is drawn as three pieces: the hull and its two rotors.
            StaticMerger.Fuse("Heli Hull", heli.craft.Find("Hull"));
            // The pilot: one of the crowd, sitting, in the same body and clothes as everyone else.
            if (crowd && crowd.wardrobes != null && crowd.wardrobes.Length > 0)
            {
                var clothes = crowd.wardrobes[Mathf.Min(crowd.wardrobes.Length - 1, 16)];
                if (clothes.sit != null && clothes.sit.mesh)
                {
                    var pilot = new GameObject("Pilot");
                    pilot.transform.SetParent(heli.craft, false);
                    // Hips on the seat (its top 0.6 up), feet on the cabin floor behind the nose's curve.
                    pilot.transform.localPosition = new Vector3(0.36f, 0.6f - RiderPoser.SeatHeight, 1.02f);
                    pilot.AddComponent<MeshFilter>().sharedMesh = clothes.sit.mesh;
                    var drawn = pilot.AddComponent<MeshRenderer>();
                    drawn.sharedMaterials = clothes.sit.materials;
                    drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            StaticMerger.Fuse("Heli Main Rotor", heli.mainRotor);
            StaticMerger.Fuse("Heli Tail Rotor", heli.tailRotor);
            rider.GetComponent<InteractionSystem>().heli = heli;

            // The landing pad, with its painted H and a sign.
            var (pad, _) = HeliSki.Ends();
            var ground = new GameObject("Helipad").transform;
            ground.position = pad + Vector3.down * 0.39f;
            Transform Add(Transform under, PrimitiveType type, Material m, Vector3 at, Vector3 size)
                => Part(type, under, m, at, size);
            var dark = MakeMaterial("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f);
            var yellow = MakeMaterial("PadPaint", new Color(0.95f, 0.75f, 0.1f), 0.2f);
            Add(ground, PrimitiveType.Cylinder, dark, Vector3.zero, new Vector3(12f, 0.03f, 12f));
            foreach (float x in new[] { -1.4f, 1.4f }) Add(ground, PrimitiveType.Cube, yellow, new Vector3(x, 0.045f, 0f), new Vector3(0.45f, 0.012f, 4f));
            Add(ground, PrimitiveType.Cube, yellow, new Vector3(0f, 0.045f, 0f), new Vector3(2.8f, 0.012f, 0.45f));
            for (int i = 0; i < 36; i++)
            {
                var dash = Add(ground, PrimitiveType.Cube, yellow, Quaternion.Euler(0f, i * 10f, 0f) * new Vector3(0f, 0.045f, 5.4f), new Vector3(0.6f, 0.012f, 0.16f));
                dash.localRotation = Quaternion.Euler(0f, i * 10f, 0f);
            }
            // A flat pad and its paint have no shadows worth drawing.
            foreach (var flat in ground.GetComponentsInChildren<MeshRenderer>()) flat.shadowCastingMode = ShadowCastingMode.Off;
            var board = new GameObject("Heli Sign").transform;
            board.SetParent(ground, false);
            board.localPosition = new Vector3(-7.4f, 0f, 0f);
            board.localRotation = Quaternion.Euler(0f, 90f, 0f);
            Add(board, PrimitiveType.Cube, MakePlanks(), new Vector3(0f, 2f, 0f), new Vector3(4.4f, 1.1f, 0.1f));
            Add(board, PrimitiveType.Cube, MakeMaterial("SignPost", new Color(0.24f, 0.17f, 0.1f), 0.1f), new Vector3(0f, 0.9f, 0.1f), new Vector3(0.14f, 2f, 0.14f));
            SignBuilder.Text(board, "HELİ-SKİ\nBiniş: F", new Vector3(0f, 2f, -0.07f), 0f, 0.36f);
            SignBuilder.Text(board, "HELİ-SKİ\nBiniş: F", new Vector3(0f, 2f, 0.07f), 180f, 0.36f);     // seen from the pad side too

            var use = new GameObject("Use Helicopter").AddComponent<Interactable>();
            use.transform.position = pad + new Vector3(2.4f, -0.3f, 0f);
            use.kind = PlaceKind.Heli;
            use.title = "Helikopter";
            use.reach = 3.8f;
        }

        static void BuildWheels(AtvVisual visual, Transform root, Material paint, Material dark,
                                float halfTrack, float radius, float axle, float diameter, float halfWidth)
        {
            var spins = new System.Collections.Generic.List<Transform>();
            var fronts = new System.Collections.Generic.List<Transform>();
            foreach (float z in new[] { axle, -axle })
            foreach (float x in new[] { -halfTrack, halfTrack })
            {
                var pivot = new GameObject("Wheel").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(x, radius, z);
                var spin = new GameObject("Spin").transform;
                spin.SetParent(pivot, false);
                var treadMesh = SpruceModels.LoadSingle("VehTyreDark");
                var rimMesh = SpruceModels.LoadSingle("VehTyrePaint");
                if (treadMesh && rimMesh)
                {
                    // A treaded tyre on a rim with its nuts (unit size, scaled to this wheel).
                    foreach (var (m, mat) in new[] { (treadMesh, dark), (rimMesh, paint) })
                    {
                        var piece = new GameObject(m.name).transform;
                        piece.SetParent(spin, false);
                        piece.localScale = new Vector3(halfWidth * 2f * Mathf.Sign(x), diameter, diameter);
                        piece.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
                        piece.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    }
                }
                else
                {
                var tyre = Part(PrimitiveType.Cylinder, spin, dark, Vector3.zero, new Vector3(diameter, halfWidth, diameter));
                tyre.localRotation = Quaternion.Euler(0f, 0f, 90f);
                // A bar across the hub, so the spinning can be seen.
                Part(PrimitiveType.Cube, spin, paint, new Vector3(Mathf.Sign(x) * (halfWidth + 0.01f), 0f, 0f),
                     new Vector3(0.02f, radius * 1.25f, 0.07f));
                }
                spins.Add(spin);
                if (z > 0f) fronts.Add(pivot);
                else if (x < 0f) visual.rearLeft = pivot;
                else visual.rearRight = pivot;
            }
            visual.wheelSpin = spins.ToArray();
            visual.frontPivots = fronts.ToArray();
        }

        static void BuildCamera(RiderMotor rider, Material flake)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.farClipPlane = 30000f;
            go.AddComponent<AudioListener>();
            go.AddComponent<FollowCamera>().target = rider;
            var streaks = go.AddComponent<SpeedStreaks>();
            streaks.target = rider;
            streaks.material = flake;
            var focus = rider.transform.position;
            go.transform.position = focus + new Vector3(0f, 4f, -7f);
            go.transform.LookAt(focus + Vector3.up);
        }

        /// <summary>A visual-only primitive: its collider is removed.</summary>
        internal static Transform Part(PrimitiveType type, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            var part = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            // Boxes get softly rounded edges sized to what they will be in the world.
            if (type == PrimitiveType.Cube)
            {
                var soft = SoftBox.For(Vector3.Scale(scale, parent ? parent.lossyScale : Vector3.one));
                if (soft) part.GetComponent<MeshFilter>().sharedMesh = soft;
            }
            return part.transform;
        }
    }
}
