using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A jumpable alpine cliff band: a clean downhill rollover run-in above, a sharp vertical
    /// rock drop, and a steep (35-40 deg) deep-powder landing that runs out smoothly below.
    /// Static metadata is exposed for the map UI, editor builders, and runtime height/powder queries.
    /// </summary>
    public readonly struct Cliff
    {
        public readonly string Name;          // Turkish display name including drop, e.g. "Kartal Kayası 15 m"
        public readonly Vector2 Position;     // World XZ at the centre of the cliff lip edge (m)
        public readonly float Height;         // Nominal vertical drop height (m): 4, 8, 15, or 25
        public readonly Vector2 Direction;    // Unit XZ launch direction pointing straight downhill
        public readonly Vector2 Right;        // Unit XZ vector to the right looking downhill
        public readonly float HalfWidth;      // Half-width of the jumpable cliff lip (m)
        public readonly bool OnHeli;          // True when placed on the heli-ski massif
        public readonly bool NearLift;        // True when visible from a nearby lift line
        public readonly float Seed;           // Deterministic phase for subtle organic lip waviness

        public Cliff(string name, Vector2 position, float height, Vector2 direction, float halfWidth,
                     bool onHeli = false, bool nearLift = false)
        {
            Name = name;
            Position = position;
            Height = height;
            Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector2.up;
            Right = new Vector2(Direction.y, -Direction.x);
            HalfWidth = halfWidth;
            OnHeli = onHeli;
            NearLift = nearLift;

            int hash = 23;
            if (!string.IsNullOrEmpty(name))
                for (int i = 0; i < name.Length; i++) hash = hash * 31 + name[i];
            Seed = (hash & 0xFFFF) * 0.0173f;
        }
    }

    /// <summary>
    /// Static catalogue and zero-allocation terrain shaping for jumpable cliffs on every mountain
    /// (Zirve, Akdoruk, Karadoruk, Gündoğdu and the heli-ski massif).
    /// </summary>
    public static class Cliffs
    {
        // ----- static cliff tables (available for map UI without loading a scene) -----

        static Vector2 PolarZirve(float angleDeg, float radiusMetres) =>
            new(Mathf.Sin(angleDeg * Mathf.Deg2Rad) * radiusMetres,
                Mathf.Cos(angleDeg * Mathf.Deg2Rad) * radiusMetres);

        static Vector2 DirDeg(float angleDeg) =>
            new(Mathf.Sin(angleDeg * Mathf.Deg2Rad), Mathf.Cos(angleDeg * Mathf.Deg2Rad));

        static Cliff PeakCliff(string name, Vector2 peak, float angleDeg, float radiusMetres,
                               float height, float halfWidth, bool nearLift = false)
        {
            var dir = DirDeg(angleDeg);
            return new Cliff(name, peak + dir * radiusMetres, height, dir, halfWidth, onHeli: false, nearLift: nearLift);
        }

        static Cliff HeliCliff(string name, Vector2 outlet, float compassDeg, float d, float phiDeg,
                               float height, float halfWidth)
        {
            float a = compassDeg * Mathf.Deg2Rad;
            var axis = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            var side = new Vector2(axis.y, -axis.x);
            float p = phiDeg * Mathf.Deg2Rad;
            var pos = outlet + axis * (d * Mathf.Cos(p)) + side * (d * Mathf.Sin(p));
            var dir = (outlet - pos).normalized;    // straight down the fall line toward the outlet
            return new Cliff(name, pos, height, dir, halfWidth, onHeli: true, nearLift: false);
        }

        static readonly Vector2 ZirveHeliOutlet =
            new(1120f * Mathf.Sin(110f * Mathf.Deg2Rad), 1120f * Mathf.Cos(110f * Mathf.Deg2Rad));

        /// <summary>Jumpable cliffs on Zirve Dağı (Zirve, Akdoruk, Karadoruk and the heli massif).</summary>
        public static readonly Cliff[] Zirve =
        {
            // Zirve main mountain: beside runs, in open powder bowls, and visible from lifts.
            PeakCliff("Gondol Kayası 8 m", Vector2.zero, 51f, 680f, 8f, 10f, nearLift: true),
            PeakCliff("Kartal Kayası 15 m", Vector2.zero, 105f, 760f, 15f, 13f, nearLift: true),
            PeakCliff("Uçurum Eşiği 4 m", Vector2.zero, 202f, 720f, 4f, 9f),
            PeakCliff("Rüzgar Sekisi 4 m", Vector2.zero, 323f, 680f, 4f, 9f),

            // Akdoruk: western peak bowls & beside Dere Telesiyej.
            PeakCliff("Akdoruk Çanağı 15 m", ZirveMap.AkPeak, 273f, 580f, 15f, 14f, nearLift: true),
            PeakCliff("Buzul Kırığı 8 m", ZirveMap.AkPeak, 114f, 520f, 8f, 11f),

            // Karadoruk: steepest big-mountain faces (including a 25 m drop).
            PeakCliff("Karadoruk Duvarı 25 m", ZirveMap.KaPeak, 218f, 520f, 25f, 16f),
            PeakCliff("Şahin Uçurumu 15 m", ZirveMap.KaPeak, 354f, 500f, 15f, 13f),

            // Zirve heli-ski massif: backcountry powder bowls.
            HeliCliff("Heli Büyük Kaya 25 m", ZirveHeliOutlet, 110f, 640f, 11f, 25f, 15f),
            HeliCliff("Güney Kuluvar 8 m", ZirveHeliOutlet, 110f, 490f, -11f, 8f, 11f),

            // Gündoğdu: headwalls and bowls beside the runs.
            new("Sarp Duvarı 25 m", ZirveMap.GunPeak + new Vector2(-690f, -760f), 25f, new Vector2(0.22f, 0.975f), 15f),
            new("Gündoğdu Balkonu 15 m", ZirveMap.GunPeak + new Vector2(-110f, -880f), 15f, new Vector2(0.10f, 0.995f), 13f),
            new("Kurt Kayası 15 m", ZirveMap.GunPeak + new Vector2(-560f, -290f), 15f, new Vector2(0.18f, 0.984f), 13f),
            new("Yayla Çıkıntısı 8 m", ZirveMap.GunPeak + new Vector2(240f, -780f), 8f, new Vector2(-0.12f, 0.993f), 11f, nearLift: true),
            new("Gözcü Kayası 8 m", ZirveMap.GunPeak + new Vector2(700f, -380f), 8f, new Vector2(0f, 1f), 11f, nearLift: true),
            new("Dereboyu Sekisi 4 m", ZirveMap.GunPeak + new Vector2(-490f, 20f), 4f, new Vector2(0.15f, 0.989f), 9f)
        };

        /// <summary>All jumpable cliffs defined for a map.</summary>
        public static Cliff[] For(MapId id) => Zirve;

        /// <summary>All jumpable cliffs on the currently active map.</summary>
        public static Cliff[] Current => For(MountainShape.Map.Id);

        // ----- precomputed runtime geometry per cliff (zero allocations during Height/Powder) -----

        struct BoundCliff
        {
            public Cliff Def;
            public float FaceLen;
            public float LipRoll;
            public float LipDrop;
            public float LandLen;
            public float RunInLen;
            public float RampLen;
            public float RunOutLen;
            public float SideBlend;
            public float HTop;
            public float HLip;
            public float HFoot;
            public float HScoop;
            public float DgLand;
            public float MinX, MaxX, MinZ, MaxZ;
            public float CalmMinX, CalmMaxX, CalmMinZ, CalmMaxZ;
        }

        static MapId boundId = (MapId)(-1);
        static BoundCliff[] bound = System.Array.Empty<BoundCliff>();

        /// <summary>
        /// Precomputes terrain shaping parameters for the active map's cliffs using the map's
        /// natural base slope at each site. Called by <see cref="MountainShape.Use"/>.
        /// </summary>
        public static void Bind(MapDefinition map)
        {
            var list = For(map.Id);
            var built = new BoundCliff[list.Length];
            for (int i = 0; i < list.Length; i++)
                built[i] = BuildBound(map, list[i]);
            bound = built;
            boundId = map.Id;
        }

        static void EnsureBound()
        {
            var map = MountainShape.Map;
            if (boundId != map.Id) Bind(map);
        }

        static BoundCliff BuildBound(MapDefinition map, Cliff c)
        {
            float h = c.Height;

            // Measure natural downhill slopes uphill (run-in) and downhill (landing) from map.Base.
            Vector2 pIn = c.Position - c.Direction * 42f;
            Vector2 p0 = c.Position;
            Vector2 pDn = c.Position + c.Direction * 28f;
            float gIn = Mathf.Clamp((map.Base(pIn.x, pIn.y) - map.Base(p0.x, p0.y)) / 42f, 0.22f, 0.90f);
            float gLandNat = Mathf.Clamp((map.Base(p0.x, p0.y) - map.Base(pDn.x, pDn.y)) / 28f, 0.22f, 0.90f);

            float faceLen = 1.8f + 0.11f * h;         // 2.24 m (4 m) .. 4.55 m (25 m)
            float lipRoll = 2.8f + 0.12f * h;         // smooth snow rollover before the drop
            float lipDrop = 0.35f + 0.045f * h;       // subtle downward curl at the lip edge
            float landLen = 10f + 1.15f * h;          // 14.6 m .. 38.75 m steep powder landing
            float sideBlend = 11f + 0.55f * h;        // lateral feather into surrounding hillside

            // Target 38 deg (~0.78 gradient, dead centre of 35-40 deg) across the primary landing zone.
            const float targetLandSlope = 0.78f;
            float dgLand = Mathf.Clamp(targetLandSlope - gLandNat, 0f, 0.56f);

            // Cubic landing curve has effective gradient 1.32 * landFall / landLen across the touchdown zone.
            float landFall = dgLand * landLen / 1.32f;
            float maxScoop = gLandNat * 0.40f * (22f + 1.1f * h) / 1.5f;
            float hScoop = Mathf.Min(landFall * 0.48f, maxScoop);
            float hFoot = landFall - hScoop;
            float runOutLen = hScoop > 0.05f
                ? Mathf.Clamp(1.5f * hScoop / Mathf.Max(0.10f, gLandNat * 0.38f), 18f, 56f)
                : 18f;

            // Exact nominal drop across [0, faceLen]: (gLandNat * faceLen) + (hLip - hFoot) == h.
            float faceDelta = Mathf.Max(h * 0.70f, h - gLandNat * faceLen);
            float hLip = hFoot + faceDelta;
            float hTop = hLip + lipDrop;

            // Trapezoid smooth ramp has peak derivative 4/3 * hTop / rampLen; keep strictly downhill
            // (<= 0.65 * gIn) so every run-in flows naturally down to the rollover lip without traps.
            float rampLen = Mathf.Clamp(1.34f * hTop / Mathf.Max(0.14f, gIn * 0.65f), 18f, 130f);
            float runInLen = rampLen + lipRoll;

            float back = runInLen + 2.5f;
            float front = faceLen + landLen + runOutLen + 2.5f;
            float halfW = c.HalfWidth + sideBlend + 2.5f;

            void ExpandBounds(float b, float f, float w, out float minX, out float maxX, out float minZ, out float maxZ)
            {
                minX = minZ = float.MaxValue;
                maxX = maxZ = float.MinValue;
                foreach (float s in new[] { -b, f })
                foreach (float u in new[] { -w, w })
                {
                    var pt = c.Position + c.Direction * s + c.Right * u;
                    if (pt.x < minX) minX = pt.x;
                    if (pt.x > maxX) maxX = pt.x;
                    if (pt.y < minZ) minZ = pt.y;
                    if (pt.y > maxZ) maxZ = pt.y;
                }
            }

            ExpandBounds(back, front, halfW, out float minX, out float maxX, out float minZ, out float maxZ);
            const float calmPad = 24f;
            ExpandBounds(back + calmPad, front + calmPad, halfW + calmPad,
                         out float cMinX, out float cMaxX, out float cMinZ, out float cMaxZ);

            return new BoundCliff
            {
                Def = c,
                FaceLen = faceLen,
                LipRoll = lipRoll,
                LipDrop = lipDrop,
                LandLen = landLen,
                RunInLen = runInLen,
                RampLen = rampLen,
                RunOutLen = runOutLen,
                SideBlend = sideBlend,
                HTop = hTop,
                HLip = hLip,
                HFoot = hFoot,
                HScoop = hScoop,
                DgLand = dgLand,
                MinX = minX,
                MaxX = maxX,
                MinZ = minZ,
                MaxZ = maxZ,
                CalmMinX = cMinX,
                CalmMaxX = cMaxX,
                CalmMinZ = cMinZ,
                CalmMaxZ = cMaxZ
            };
        }

        /// <summary>
        /// Organic lip waviness along lateral coordinate <paramref name="u"/> (in metres), shared by
        /// the terrain step, rock-face mesh placement, and orange warning poles.
        /// </summary>
        public static float LipWave(in Cliff cliff, float u)
        {
            float absU = Mathf.Abs(u);
            float sideBlend = 11f + 0.55f * cliff.Height;
            float latW = absU <= cliff.HalfWidth ? 1f : 1f - TerrainNoise.Smooth01((absU - cliff.HalfWidth) / sideBlend);
            if (latW <= 0f) return 0f;
            return (Mathf.Sin(u * 0.21f + cliff.Seed) * 0.72f + Mathf.Sin(u * 0.43f - cliff.Seed * 1.6f) * 0.30f) * latW;
        }

        /// <summary>World XZ point on the curving cliff lip edge at lateral offset <paramref name="u"/>.</summary>
        public static Vector2 LipPoint(in Cliff cliff, float u, float alongOffset = 0f) =>
            cliff.Position + cliff.Right * u + cliff.Direction * (LipWave(cliff, u) + alongOffset);

        /// <summary>Horizontal span of the cliff's rock face step (m).</summary>
        public static float FaceSpan(in Cliff cliff) => 1.8f + 0.11f * cliff.Height;

        /// <summary>Length of the cliff's steep 35-40 deg deep-powder landing zone (m).</summary>
        public static float LandingSpan(in Cliff cliff) => 10f + 1.15f * cliff.Height;

        /// <summary>
        /// C1-continuous ramp on [0, 1] with zero end derivatives and a low peak derivative (4/3),
        /// keeping cliff run-ins compact while strictly sloping downhill.
        /// </summary>
        static float TrapezoidSmooth(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            if (t < 0.25f) return (8f / 3f) * t * t;
            if (t <= 0.75f) return (1f / 6f) + (4f / 3f) * (t - 0.25f);
            float r = 1f - t;
            return 1f - (8f / 3f) * r * r;
        }

        static float ProfileDelta(in BoundCliff c, float s)
        {
            if (s <= -c.RunInLen) return 0f;

            // 1. Clean downhill approach ramp rising smoothly above natural grade.
            if (s < -c.LipRoll)
            {
                float t = (s + c.RunInLen) / c.RampLen;
                return c.HTop * TrapezoidSmooth(t);
            }

            // 2. Smooth snow rollover lip curling into the drop.
            if (s <= 0f)
            {
                float t = (s + c.LipRoll) / c.LipRoll;
                return c.HTop - c.LipDrop * (t * t);
            }

            // 3. Sharp vertical cliff drop (C1 Hermite matching lip rollover and steep landing).
            if (s <= c.FaceLen)
            {
                float t = s / c.FaceLen;
                float dropSpan = c.HLip - c.HFoot;
                float m0 = -Mathf.Min(2f * c.LipDrop / c.LipRoll * c.FaceLen, dropSpan * 0.85f);
                float m1 = -Mathf.Min(c.DgLand * c.FaceLen, dropSpan * 0.85f);
                float t2 = t * t, t3 = t2 * t;
                float h00 = 2f * t3 - 3f * t2 + 1f;
                float h10 = t3 - 2f * t2 + t;
                float h01 = -2f * t3 + 3f * t2;
                float h11 = t3 - t2;
                return h00 * c.HLip + h10 * m0 + h01 * c.HFoot + h11 * m1;
            }

            // 4. Steep 35-40 deg deep-powder landing with smooth concave flare into the run-out.
            float landEnd = c.FaceLen + c.LandLen;
            if (s <= landEnd)
            {
                float t = (s - c.FaceLen) / c.LandLen;
                float t2 = t * t, t3 = t2 * t;
                float q = 1.35f * t + 0.30f * t2 - 0.65f * t3;
                return Mathf.Lerp(c.HFoot, -c.HScoop, q);
            }

            // 5. Smooth downhill run-out blending back into the natural mountain slope.
            float outEnd = landEnd + c.RunOutLen;
            if (s < outEnd)
            {
                float t = (s - landEnd) / c.RunOutLen;
                return -c.HScoop * (1f - TerrainNoise.Smooth01(t));
            }
            return 0f;
        }

        /// <summary>
        /// Evaluates the combined cliff height offset and noise-calming mask (0..1) at world (x, z).
        /// Zero allocations; early-outs immediately via precomputed bounding boxes.
        /// </summary>
        public static void Evaluate(float x, float z, out float heightOffset, out float calm)
        {
            EnsureBound();
            heightOffset = 0f;
            calm = 0f;
            var list = bound;
            for (int i = 0; i < list.Length; i++)
            {
                ref readonly var c = ref list[i];
                if (x < c.CalmMinX || x > c.CalmMaxX || z < c.CalmMinZ || z > c.CalmMaxZ) continue;

                float dx = x - c.Def.Position.x, dz = z - c.Def.Position.y;
                float s = dx * c.Def.Direction.x + dz * c.Def.Direction.y;
                float u = dx * c.Def.Right.x + dz * c.Def.Right.y;
                float absU = Mathf.Abs(u);

                // Smooth calming mask around the cliff footprint so chaotic off-piste noise never
                // distorts the rollover lip or flattens the 35-40 deg landing.
                float calmLat = 1f - TerrainNoise.Smooth01((absU - (c.Def.HalfWidth + c.SideBlend * 0.5f)) / 22f);
                float calmBack = TerrainNoise.Smooth01((s + c.RunInLen + 20f) / 22f);
                float calmFwd = 1f - TerrainNoise.Smooth01((s - (c.FaceLen + c.LandLen + c.RunOutLen)) / 22f);
                float cMask = calmLat * calmBack * calmFwd;
                if (cMask > calm) calm = cMask;

                if (x < c.MinX || x > c.MaxX || z < c.MinZ || z > c.MaxZ) continue;
                float latW = absU <= c.Def.HalfWidth
                    ? 1f
                    : 1f - TerrainNoise.Smooth01((absU - c.Def.HalfWidth) / c.SideBlend);
                if (latW <= 0f) continue;

                float wave = (Mathf.Sin(u * 0.21f + c.Def.Seed) * 0.72f
                            + Mathf.Sin(u * 0.43f - c.Def.Seed * 1.6f) * 0.30f) * latW;
                heightOffset += ProfileDelta(c, s - wave) * latW;
            }
        }

        /// <summary>
        /// 0..0.96 deep-powder boost across each cliff's steep landing apron so every drop lands
        /// in soft backcountry powder.
        /// </summary>
        public static float LandingPowder(float x, float z)
        {
            EnsureBound();
            float best = 0f;
            var list = bound;
            for (int i = 0; i < list.Length; i++)
            {
                ref readonly var c = ref list[i];
                if (x < c.MinX || x > c.MaxX || z < c.MinZ || z > c.MaxZ) continue;

                float dx = x - c.Def.Position.x, dz = z - c.Def.Position.y;
                float s = dx * c.Def.Direction.x + dz * c.Def.Direction.y;
                if (s < -2f || s > c.FaceLen + c.LandLen + 14f) continue;
                float u = Mathf.Abs(dx * c.Def.Right.x + dz * c.Def.Right.y);
                float lat = 1f - TerrainNoise.Smooth01((u - (c.Def.HalfWidth + 4f)) / 10f);
                if (lat <= 0f) continue;

                float start = TerrainNoise.Smooth01((s - (c.FaceLen - 1.5f)) / 3.5f);
                float end = 1f - TerrainNoise.Smooth01((s - (c.FaceLen + c.LandLen)) / 14f);
                float p = 0.96f * lat * start * end;
                if (p > best) best = p;
            }
            return best;
        }

        /// <summary>
        /// True when a terrain chunk overlaps a cliff's rollover lip, face, or upper landing zone,
        /// requesting fine 1 m terrain tessellation in <see cref="MountainShape.NeedsFineSnow"/>.
        /// </summary>
        public static bool OverlapsFineZone(MapId id, Rect chunk)
        {
            var list = For(id);
            for (int i = 0; i < list.Length; i++)
            {
                var c = list[i];
                float face = FaceSpan(c);
                float land = LandingSpan(c);
                float pad = c.HalfWidth + 14f;
                // Sample key points along the lip, face, and landing corridor against the expanded chunk.
                var expanded = new Rect(chunk.xMin - pad, chunk.yMin - pad, chunk.width + pad * 2f, chunk.height + pad * 2f);
                if (expanded.Contains(c.Position)
                    || expanded.Contains(c.Position - c.Direction * 12f)
                    || expanded.Contains(c.Position + c.Direction * (face + land * 0.5f))
                    || expanded.Contains(c.Position + c.Direction * (face + land)))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// True when world (x, z) lies in a cliff's clean run-in, rollover lip, rock face, or
        /// deep-powder landing chute where trees, stumps, and random scatter rocks must stay out.
        /// </summary>
        public static bool InClearZone(float x, float z, float margin = 0f)
        {
            EnsureBound();
            var list = bound;
            for (int i = 0; i < list.Length; i++)
            {
                ref readonly var c = ref list[i];
                if (x < c.MinX - margin || x > c.MaxX + margin || z < c.MinZ - margin || z > c.MaxZ + margin) continue;

                float dx = x - c.Def.Position.x, dz = z - c.Def.Position.y;
                float s = dx * c.Def.Direction.x + dz * c.Def.Direction.y;
                float u = Mathf.Abs(dx * c.Def.Right.x + dz * c.Def.Right.y);

                float clearBack = Mathf.Min(c.RunInLen, 28f + c.Def.Height * 1.4f) + margin;
                float clearFront = c.FaceLen + c.LandLen + 14f + margin;
                float clearHalfW = c.Def.HalfWidth + 4.5f + margin;
                if (s >= -clearBack && s <= clearFront && u <= clearHalfW)
                    return true;
            }
            return false;
        }
    }
}
