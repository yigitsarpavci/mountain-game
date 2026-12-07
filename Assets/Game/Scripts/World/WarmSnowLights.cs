using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Soft warm pools cast on the snow by village street lamps, chalet and casino windows, and
    /// summit huts at dusk and night. Baked once per map into a small village light texture plus
    /// a fixed global array for summit huts, so existing built scenes show the pools with no
    /// extra real-time lights and no per-frame allocations.
    /// </summary>
    public static class WarmSnowLights
    {
        public const int TextureSize = 256;
        public const float VillageHalfSpan = 92f;
        public const int MaxSummitPools = 16;

        public readonly struct Pool
        {
            public readonly Vector2 Centre;
            public readonly float Radius;
            public readonly float Strength;

            public Pool(Vector2 centre, float radius, float strength)
            {
                Centre = centre;
                Radius = radius;
                Strength = strength;
            }
        }

        readonly struct Chalet
        {
            public readonly float X, Z, Yaw, Width, Depth;
            public readonly bool Tall;

            public Chalet(float x, float z, float yaw, float width, float depth, bool tall = false)
            {
                X = x; Z = z; Yaw = yaw; Width = width; Depth = depth; Tall = tall;
            }
        }

        // Matches VillageBuilder.Build and VillageBuilder.BackStreets in village-local space.
        static readonly Chalet[] Chalets =
        {
            new(19f, 22f, -90f, 11f, 8f),
            new(19f, 3f, -90f, 10f, 8f),
            new(-19f, 3f, 90f, 11f, 8f),
            new(-19f, -16f, 90f, 10f, 8f),
            new(19f, -28f, -90f, 9f, 7.5f),
            new(-19f, -33f, 90f, 8f, 7f),
            new(19f, -45f, -90f, 8f, 7f),
            new(-19f, 40f, 90f, 9f, 7f),
            new(19f, 40f, -90f, 9f, 7f),
            new(42f, 36f, -90f, 14f, 9f, true),
            new(42f, 18f, -90f, 9f, 7.5f),
            new(42f, -18f, -90f, 9f, 7.5f),
            new(42f, -34f, -90f, 10f, 7.5f),
            new(-44f, 38f, 90f, 10f, 8f),
            new(-44f, 20f, 90f, 9f, 7.5f),
            new(-44f, 2f, 90f, 10f, 8f),
            new(-44f, -17f, 90f, 9f, 7.5f),
            new(-44f, -35f, 90f, 9f, 7.5f)
        };

        static readonly int VillageMapId = Shader.PropertyToID("_VillageLight");
        static readonly int VillageRectId = Shader.PropertyToID("_VillageLightRect");
        static readonly int VillageGroundYId = Shader.PropertyToID("_VillageGroundY");
        static readonly int WarmPoolsId = Shader.PropertyToID("_WarmLightPools");
        static readonly int WarmPlanesId = Shader.PropertyToID("_WarmLightPlanes");
        static readonly int WarmCountId = Shader.PropertyToID("_WarmLightCount");

        static Texture2D villageTexture;
        static MapId bakedMap = (MapId)(-1);
        static bool hooked;
        static readonly Vector4[] poolBuffer = new Vector4[MaxSummitPools];
        static readonly Vector4[] planeBuffer = new Vector4[MaxSummitPools];
        static readonly List<Pool> lampScratch = new(128);
        static readonly List<Pool> windowScratch = new(160);
        static readonly List<Pool> summitScratch = new(MaxSummitPools);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            if (villageTexture) Object.DestroyImmediate(villageTexture);
            villageTexture = null;
            bakedMap = (MapId)(-1);
            if (hooked)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                hooked = false;
            }
            Shader.SetGlobalVector(VillageRectId, Vector4.zero);
            Shader.SetGlobalFloat(VillageGroundYId, 0f);
            Shader.SetGlobalFloat(WarmCountId, 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (!hooked)
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                hooked = true;
            }
            ApplyForCurrentMap();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyForCurrentMap();

        /// <summary>Uploads the village warm-light map and summit hut pools for the active mountain.</summary>
        public static void ApplyForCurrentMap()
        {
            var map = MountainShape.Map;
            if (map == null) return;

            if (!villageTexture || bakedMap != map.Id)
            {
                if (villageTexture)
                {
                    if (Application.isPlaying) Object.Destroy(villageTexture);
                    else Object.DestroyImmediate(villageTexture);
                }
                villageTexture = BakeVillageTexture(map, out var rect);
                bakedMap = map.Id;
                Shader.SetGlobalTexture(VillageMapId, villageTexture);
                Shader.SetGlobalVector(VillageRectId, rect);
            }
            Shader.SetGlobalFloat(VillageGroundYId, MountainShape.VillageHeight);

            summitScratch.Clear();
            CollectSummitPools(map, summitScratch, includeSceneHuts: true);
            int count = Mathf.Min(summitScratch.Count, MaxSummitPools);
            for (int i = 0; i < count; i++)
            {
                var p = summitScratch[i];
                float invR2 = 1f / Mathf.Max(p.Radius * p.Radius, 1e-4f);
                poolBuffer[i] = new Vector4(p.Centre.x, p.Centre.y, invR2, p.Strength);
                float gy = MountainShape.Height(p.Centre.x, p.Centre.y);
                var gn = MountainShape.Normal(p.Centre.x, p.Centre.y);
                float invNy = 1f / Mathf.Max(gn.y, 0.2f);
                planeBuffer[i] = new Vector4(gy, -gn.x * invNy, -gn.z * invNy, 0f);
            }
            for (int i = count; i < MaxSummitPools; i++)
            {
                poolBuffer[i] = Vector4.zero;
                planeBuffer[i] = Vector4.zero;
            }
            Shader.SetGlobalVectorArray(WarmPoolsId, poolBuffer);
            Shader.SetGlobalVectorArray(WarmPlanesId, planeBuffer);
            Shader.SetGlobalFloat(WarmCountId, count);
        }

        /// <summary>Converts a village-local XZ position into world XZ for the given map.</summary>
        public static Vector2 VillageToWorld(MapDefinition map, Vector2 localXZ)
        {
            float rad = map.VillageYaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            return new Vector2(map.Village.x + localXZ.x * cos + localXZ.y * sin,
                               map.Village.y - localXZ.x * sin + localXZ.y * cos);
        }

        static Vector2 LocalToParent(Vector2 origin, float yawDeg, Vector2 offset)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            return new Vector2(origin.x + offset.x * cos + offset.y * sin,
                               origin.y - offset.x * sin + offset.y * cos);
        }

        /// <summary>Populates street/lantern pools and chalet/casino window spill pools in world XZ.</summary>
        public static void CollectVillagePools(MapDefinition map, List<Pool> lamps, List<Pool> windows)
        {
            lamps.Clear();
            windows.Clear();

            void AddLamp(Vector2 villageLocal, float radius, float strength) =>
                lamps.Add(new Pool(VillageToWorld(map, villageLocal), radius, strength));

            void AddWindow(Vector2 villageLocal, float radius, float strength) =>
                windows.Add(new Pool(VillageToWorld(map, villageLocal), radius, strength));

            // Main street lamp posts and soft overhead string-light wash.
            for (float z = -48f; z <= 48f; z += 16f)
            {
                AddLamp(new Vector2(-9.4f, z), 10.5f, 0.88f);
                AddLamp(new Vector2(9.4f, z), 10.5f, 0.88f);
                AddLamp(new Vector2(-3.8f, z), 7.8f, 0.30f);
                AddLamp(new Vector2(3.8f, z), 7.8f, 0.30f);
            }

            // Back-lane lamp posts (matching VillageBuilder.BackStreets).
            for (float z = -42f; z <= 44f; z += 17f)
            {
                if (!(z > 6f && z < 38f)) AddLamp(new Vector2(-37.2f, z), 9.5f, 0.82f);
                AddLamp(new Vector2(27.5f, z), 9.5f, 0.82f);
            }

            // Skating rink corner lamps.
            foreach (float sx in new[] { -5.88f, 5.88f })
            foreach (float sz in new[] { -9.88f, 9.88f })
                AddLamp(new Vector2(34f + sx, 1f + sz), 8.0f, 0.80f);

            // Street arch lanterns at (0, 52) yaw 180.
            AddLamp(new Vector2(-7.1f, 52f), 8.5f, 0.78f);
            AddLamp(new Vector2(7.1f, 52f), 8.5f, 0.78f);

            // Cafe terrace outer corner lamps (Cafe at (19, 22), yaw -90).
            var cafeOrigin = new Vector2(19f, 22f);
            AddLamp(LocalToParent(cafeOrigin, -90f, new Vector2(-5.25f, 10.3f)), 7.5f, 0.72f);
            AddLamp(LocalToParent(cafeOrigin, -90f, new Vector2(5.25f, 10.3f)), 7.5f, 0.72f);

            // Food stand lanterns (Stand at (11.5, -13), yaw -90).
            var standOrigin = new Vector2(11.5f, -13f);
            AddLamp(LocalToParent(standOrigin, -90f, new Vector2(-1.575f, 0.8f)), 6.2f, 0.68f);
            AddLamp(LocalToParent(standOrigin, -90f, new Vector2(1.575f, 0.8f)), 6.2f, 0.68f);

            // Chalet door lanterns and warm window spills onto the snow outside each wall.
            for (int i = 0; i < Chalets.Length; i++)
            {
                var c = Chalets[i];
                var origin = new Vector2(c.X, c.Z);
                float hw = c.Width * 0.5f, hd = c.Depth * 0.5f;
                float frontStrength = c.Tall ? 0.84f : 0.70f;
                float frontRadius = c.Tall ? 6.8f : 5.8f;

                AddLamp(LocalToParent(origin, c.Yaw, new Vector2(1.18f, hd + 1.0f)), 5.4f, 0.54f);
                AddWindow(LocalToParent(origin, c.Yaw, new Vector2(-c.Width * 0.31f, hd + 2.2f)), frontRadius, frontStrength);
                AddWindow(LocalToParent(origin, c.Yaw, new Vector2(c.Width * 0.31f, hd + 2.2f)), frontRadius, frontStrength);

                AddWindow(LocalToParent(origin, c.Yaw, new Vector2(-c.Width * 0.27f, -hd - 2.0f)), 5.0f, 0.54f);
                AddWindow(LocalToParent(origin, c.Yaw, new Vector2(c.Width * 0.27f, -hd - 2.0f)), 5.0f, 0.54f);

                foreach (float side in new[] { -1f, 1f })
                {
                    AddWindow(LocalToParent(origin, c.Yaw, new Vector2(side * (hw + 1.9f), -c.Depth * 0.23f)), 4.8f, 0.50f);
                    AddWindow(LocalToParent(origin, c.Yaw, new Vector2(side * (hw + 1.9f), c.Depth * 0.23f)), 4.8f, 0.50f);
                }
            }

            // Casino front windows, doorway spill and entrance lanterns ((-23.6, 22), yaw 90, hd = 9).
            var casino = new Vector2(-23.6f, 22f);
            const float casinoFront = 9f;
            foreach (float x in new[] { -9f, -5.2f, 5.2f, 9f })
                AddWindow(LocalToParent(casino, 90f, new Vector2(x, casinoFront + 2.5f)), 6.4f, 0.84f);
            AddWindow(LocalToParent(casino, 90f, new Vector2(0f, casinoFront + 2.4f)), 6.8f, 0.74f);
            AddLamp(LocalToParent(casino, 90f, new Vector2(-3.6f, casinoFront + 1.2f)), 7.0f, 0.74f);
            AddLamp(LocalToParent(casino, 90f, new Vector2(3.6f, casinoFront + 1.2f)), 7.0f, 0.74f);

            // Clock tower slit windows at (0, -62) facing +z.
            AddWindow(new Vector2(0f, -58.6f), 6.0f, 0.46f);
        }

        /// <summary>Populates warm light pools around summit and station huts outside the village.</summary>
        public static void CollectSummitPools(MapDefinition map, List<Pool> into, bool includeSceneHuts = false)
        {
            into.Clear();

            void TryAddUnique(Vector2 pos, float radius, float strength)
            {
                if (into.Count >= MaxSummitPools) return;
                for (int i = 0; i < into.Count; i++)
                    if ((into[i].Centre - pos).sqrMagnitude < 64f) return;
                into.Add(new Pool(pos, radius, strength));
            }

            static Vector2 HutPoolCentre(Vector2 foot, float yawDeg)
            {
                float rad = yawDeg * Mathf.Deg2Rad;
                return foot + new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * 2.4f;
            }

            if (map.Id == MapId.Zirve)
            {
                TryAddUnique(HutPoolCentre(new Vector2(-15.5f, 13.8f), 135f), 13.5f, 0.86f);
                var akDir = new Vector2(Mathf.Sin(297f * Mathf.Deg2Rad), Mathf.Cos(297f * Mathf.Deg2Rad));
                TryAddUnique(HutPoolCentre(ZirveMap.AkPeak + akDir * 17f, 297f + 180f), 12.5f, 0.82f);
                var kaDir = new Vector2(Mathf.Sin(245f * Mathf.Deg2Rad), Mathf.Cos(245f * Mathf.Deg2Rad));
                TryAddUnique(HutPoolCentre(ZirveMap.KaPeak + kaDir * 17f, 245f + 180f), 12.5f, 0.82f);
            }
            else
            {
                TryAddUnique(HutPoolCentre(new Vector2(27.5f, 279.0f), 315f), 13.5f, 0.86f);
                TryAddUnique(HutPoolCentre(new Vector2(-436.0f, -1028.0f), 175f), 12.0f, 0.80f);
            }

            if (!includeSceneHuts) return;

            // Pick up any additional station kiosks present in the built scene (e.g. western lift huts).
            var spots = Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
            float villageSpanSq = (VillageHalfSpan - 8f) * (VillageHalfSpan - 8f);
            for (int i = 0; i < spots.Length && into.Count < MaxSummitPools; i++)
            {
                var spot = spots[i];
                if (!spot || spot.kind != PlaceKind.FoodStand) continue;
                var p = spot.transform.position;
                var xz = new Vector2(p.x, p.z);
                if ((xz - map.Village).sqrMagnitude < villageSpanSq) continue;
                TryAddUnique(xz, 13.0f, 0.82f);
            }
        }

        /// <summary>Evaluates village lamp (0..1) and window spill (0..1) light at a world XZ point.</summary>
        public static void EvaluateVillage(MapDefinition map, Vector2 worldXZ, out float lamp, out float window)
        {
            lampScratch.Clear();
            windowScratch.Clear();
            CollectVillagePools(map, lampScratch, windowScratch);
            lamp = SamplePools(lampScratch, worldXZ);
            window = SamplePools(windowScratch, worldXZ);
        }

        /// <summary>Bakes the village warm light texture: R = street lamps, G = window spill.</summary>
        public static Texture2D BakeVillageTexture(MapDefinition map, out Vector4 rect)
        {
            lampScratch.Clear();
            windowScratch.Clear();
            CollectVillagePools(map, lampScratch, windowScratch);

            float size = VillageHalfSpan * 2f;
            float minX = map.Village.x - VillageHalfSpan;
            float minZ = map.Village.y - VillageHalfSpan;
            rect = new Vector4(minX, minZ, 1f / size, 1f / size);

            var lampField = new float[TextureSize * TextureSize];
            var windowField = new float[TextureSize * TextureSize];
            Rasterise(lampScratch, lampField, minX, minZ, size);
            Rasterise(windowScratch, windowField, minX, minZ, size);

            var pixels = new Color32[TextureSize * TextureSize];
            float border = 8f / size;
            for (int y = 0; y < TextureSize; y++)
            {
                float v = (y + 0.5f) / TextureSize;
                float fadeY = SmoothEdge(v, border);
                for (int x = 0; x < TextureSize; x++)
                {
                    float u = (x + 0.5f) / TextureSize;
                    float edge = fadeY * SmoothEdge(u, border);
                    int idx = y * TextureSize + x;
                    byte r = (byte)(Mathf.Clamp01(lampField[idx] * edge) * 255f + 0.5f);
                    byte g = (byte)(Mathf.Clamp01(windowField[idx] * edge) * 255f + 0.5f);
                    pixels[idx] = new Color32(r, g, 0, 255);
                }
            }

            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, true)
            {
                name = "VillageWarmLights",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static void Rasterise(List<Pool> pools, float[] field, float minX, float minZ, float size)
        {
            float scale = TextureSize / size;
            float texel = size / TextureSize;
            for (int i = 0; i < pools.Count; i++)
            {
                var p = pools[i];
                float r = p.Radius;
                float invR = 1f / Mathf.Max(r, 1e-4f);
                float r2 = r * r;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((p.Centre.x - r - minX) * scale));
                int x1 = Mathf.Min(TextureSize - 1, Mathf.CeilToInt((p.Centre.x + r - minX) * scale));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((p.Centre.y - r - minZ) * scale));
                int y1 = Mathf.Min(TextureSize - 1, Mathf.CeilToInt((p.Centre.y + r - minZ) * scale));

                for (int y = y0; y <= y1; y++)
                {
                    float wz = minZ + (y + 0.5f) * texel;
                    float dz = wz - p.Centre.y;
                    float dz2 = dz * dz;
                    int row = y * TextureSize;
                    for (int x = x0; x <= x1; x++)
                    {
                        float wx = minX + (x + 0.5f) * texel;
                        float dx = wx - p.Centre.x;
                        float d2 = dx * dx + dz2;
                        if (d2 >= r2) continue;
                        float t = 1f - Mathf.Sqrt(d2) * invR;
                        float w = t * t * (3f - 2f * t) * p.Strength;
                        int idx = row + x;
                        field[idx] = 1f - (1f - field[idx]) * (1f - Mathf.Clamp01(w));
                    }
                }
            }
        }

        static float SamplePools(List<Pool> pools, Vector2 worldXZ)
        {
            float acc = 0f;
            for (int i = 0; i < pools.Count; i++)
            {
                var p = pools[i];
                float d2 = (worldXZ - p.Centre).sqrMagnitude;
                if (d2 >= p.Radius * p.Radius) continue;
                float t = 1f - Mathf.Sqrt(d2) / p.Radius;
                float w = t * t * (3f - 2f * t) * p.Strength;
                acc = 1f - (1f - acc) * (1f - Mathf.Clamp01(w));
            }
            return acc;
        }

        static float SmoothEdge(float uv, float border)
        {
            float d = Mathf.Min(uv, 1f - uv);
            float t = Mathf.Clamp01(d / border);
            return t * t * (3f - 2f * t);
        }
    }
}
