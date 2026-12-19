using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>Draws the resort piste map from the mountain's shape. North (+z) is up.</summary>
    public static class MapData
    {
        /// <summary>Metres from the centre to the edge of the resort map.</summary>
        public static float Extent => MountainShape.HalfSize - 70f;
        public static float MinX => -Extent - MountainShape.Map.WestExtra;
        public static float MaxX => Extent + MountainShape.Map.EastExtra;
        public static float MinZ => -Extent - MountainShape.Map.SouthExtra;
        public static float MaxZ => Extent + MountainShape.Map.NorthExtra;
        public static float Aspect => (MaxX - MinX) / (MaxZ - MinZ);

        public static Color RunColour(Grade grade) => grade switch
        {
            Grade.Blue => new Color(0.10f, 0.42f, 0.92f),
            Grade.Red => new Color(0.88f, 0.14f, 0.15f),
            Grade.Black => new Color(0.09f, 0.10f, 0.13f),
            Grade.Park => new Color(0.96f, 0.48f, 0.06f),
            _ => new Color(0.42f, 0.62f, 0.86f)
        };

        /// <summary>World position to map position, 0..1 from the bottom left.</summary>
        public static Vector2 ToMap(Vector3 world) =>
            new(Mathf.InverseLerp(MinX, MaxX, world.x), Mathf.InverseLerp(MinZ, MaxZ, world.z));

        /// <summary>Normalized map UV (0..1 from bottom left) back to world XZ metres.</summary>
        public static Vector2 FromMap(Vector2 uv) =>
            new(Mathf.Lerp(MinX, MaxX, uv.x), Mathf.Lerp(MinZ, MaxZ, uv.y));

        public static Color[] Paint(int size) => Paint(size, size);

        public static Color[] Paint(int width, int height)
        {
            var c32 = Paint32(width, height, null);
            var result = new Color[c32.Length];
            for (int i = 0; i < c32.Length; i++) result[i] = c32[i];
            return result;
        }

        /// <summary>
        /// Renders a resort piste map into RGBA32 pixels: alpine hillshade relief,
        /// topographic contour hints, treeline forests, village footprint, smooth cased
        /// pistes with downhill chevrons, and lifts with real towers and station terminals.
        /// </summary>
        public static Color32[] Paint32(int width, int height, Vector2[][] liftTowers = null)
        {
            width = Mathf.Max(2, width);
            height = Mathf.Max(2, height);
            var map = MountainShape.Map;
            float minX = MinX, maxX = MaxX, minZ = MinZ, maxZ = MaxZ;
            float spanX = maxX - minX, spanZ = maxZ - minZ;
            float stepX = spanX / width, stepZ = spanZ / height;
            float pxPerMetreX = width / spanX;
            float pxPerMetreZ = height / spanZ;
            float pxScale = height / 640f;

            // 1. Sample MountainShape.Height on a terrain grid (capped, so it is quick).
            int gridH = Mathf.Min(height, 240);
            int gridW = Mathf.Min(width, Mathf.Max(2, Mathf.RoundToInt(gridH * Aspect)));
            float gStepX = spanX / gridW, gStepZ = spanZ / gridH;
            var heights = new float[(gridW + 1) * (gridH + 1)];
            float lowest = float.MaxValue, highest = float.MinValue;
            for (int gy = 0; gy <= gridH; gy++)
            {
                float wz = minZ + gy * gStepZ;
                int row = gy * (gridW + 1);
                for (int gx = 0; gx <= gridW; gx++)
                {
                    float h = MountainShape.Height(minX + gx * gStepX, wz);
                    heights[row + gx] = h;
                    if (h < lowest) lowest = h;
                    if (h > highest) highest = h;
                }
            }
            if (highest - lowest < 1f) highest = lowest + 1f;

            // Linear altitude conversion (matches MapDefinition.Altitude).
            float alt0 = map.Altitude(0f);
            float altPerY = (map.Altitude(100f) - alt0) * 0.01f;

            // 2. Build vector clearance mask so forests never cover pistes, lift corridors or village.
            var clearMask = new byte[width * height];
            StampClearance(clearMask, width, height, map, minX, minZ, pxPerMetreX, pxPerMetreZ);

            // 3. Paint shaded alpine relief, rock crags, contours, backcountry tint and forests.
            var pixels = new Color32[width * height];
            var sunDir = new Vector3(-0.62f, 0.56f, 0.54f).normalized;
            var fillDir = new Vector3(0.35f, 0.82f, -0.45f).normalized;
            float invSpanH = 1f / (highest - lowest);
            float gxScale = gridW / (float)width;
            float gyScale = gridH / (float)height;
            float invTwoGStepX = 0.5f / gStepX;
            float invTwoGStepZ = 0.5f / gStepZ;

            for (int y = 0; y < height; y++)
            {
                float wz = minZ + (y + 0.5f) * stepZ;
                float fy = (y + 0.5f) * gyScale;
                int gy0 = Mathf.Clamp((int)fy, 0, gridH - 1);
                float ty = fy - gy0;
                int row0 = gy0 * (gridW + 1);
                int row1 = row0 + (gridW + 1);
                int gyPrev = Mathf.Max(0, gy0 - 1);
                int gyNext = Mathf.Min(gridH, gy0 + 1);
                int rowPrev = gyPrev * (gridW + 1);
                int rowNext = gyNext * (gridW + 1);
                int outRow = y * width;

                for (int x = 0; x < width; x++)
                {
                    float wx = minX + (x + 0.5f) * stepX;
                    float fx = (x + 0.5f) * gxScale;
                    int gx0 = Mathf.Clamp((int)fx, 0, gridW - 1);
                    float tx = fx - gx0;

                    // Bilinear terrain height.
                    float h00 = heights[row0 + gx0];
                    float h10 = heights[row0 + gx0 + 1];
                    float h01 = heights[row1 + gx0];
                    float h11 = heights[row1 + gx0 + 1];
                    float h = Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), ty);

                    // Central-difference terrain slope (smooth across grid cells).
                    int gxPrev = Mathf.Max(0, gx0 - 1);
                    int gxNext = Mathf.Min(gridW, gx0 + 1);
                    float dhdx0 = (heights[row0 + gxNext] - heights[row0 + gxPrev]) * invTwoGStepX;
                    float dhdx1 = (heights[row1 + gxNext] - heights[row1 + gxPrev]) * invTwoGStepX;
                    float dhdx = Mathf.Lerp(dhdx0, dhdx1, ty);

                    float dhdz0 = (heights[rowNext + gx0] - heights[rowPrev + gx0]) * invTwoGStepZ;
                    float dhdz1 = (heights[rowNext + gx0 + 1] - heights[rowPrev + gx0 + 1]) * invTwoGStepZ;
                    float dhdz = Mathf.Lerp(dhdz0, dhdz1, tx);

                    // Unit normal.
                    float invLen = 1f / Mathf.Sqrt(dhdx * dhdx + 1f + dhdz * dhdz);
                    float nx = -dhdx * invLen;
                    float ny = invLen;
                    float nz = -dhdz * invLen;

                    float ndotl1 = Mathf.Clamp01(nx * sunDir.x + ny * sunDir.y + nz * sunDir.z);
                    float ndotl2 = Mathf.Clamp01(nx * fillDir.x + ny * fillDir.y + nz * fillDir.z);
                    float shade = Mathf.SmoothStep(0.10f, 0.92f, ndotl1 * 0.82f + ndotl2 * 0.18f);
                    float elev = Mathf.Clamp01((h - lowest) * invSpanH);

                    // Swiss-style alpine snow palette: cool glacial shadows, crisp warm-white highlights.
                    float sr = Mathf.Lerp(0.60f, 0.75f, elev);
                    float sg = Mathf.Lerp(0.71f, 0.83f, elev);
                    float sb = Mathf.Lerp(0.86f, 0.94f, elev);
                    float lr = Mathf.Lerp(0.91f, 0.995f, elev);
                    float lg = Mathf.Lerp(0.94f, 0.997f, elev);
                    float lb = Mathf.Lerp(0.98f, 1.000f, elev);
                    float r = Mathf.Lerp(sr, lr, shade);
                    float g = Mathf.Lerp(sg, lg, shade);
                    float b = Mathf.Lerp(sb, lb, shade);

                    byte clear = clearMask[outRow + x];

                    // Subtle groomed snow brightening on pistes.
                    if ((clear & 1) != 0)
                    {
                        r = Mathf.Lerp(r, 1f, 0.14f);
                        g = Mathf.Lerp(g, 1f, 0.14f);
                        b = Mathf.Lerp(b, 1f, 0.12f);
                    }
                    else if (ny < 0.77f)
                    {
                        // Exposed slate-granite rock on steep ridges and couloirs.
                        float rockW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.77f, 0.56f, ny)) * 0.62f;      // only on steep ground
                        float rkL = Mathf.Lerp(0.36f, 0.66f, ndotl1);
                        r = Mathf.Lerp(r, rkL * 0.95f, rockW);
                        g = Mathf.Lerp(g, rkL * 0.98f, rockW);
                        b = Mathf.Lerp(b, rkL * 1.06f, rockW);
                    }

                    // Backcountry powder zone tint on the heli-ski peak.
                    if (map.Heli != null)
                    {
                        float wild = map.Heli.Wild(wx, wz);
                        if (wild > 0.12f)
                        {
                            float pw = Mathf.Clamp01((wild - 0.12f) * 1.15f) * 0.22f;
                            r = Mathf.Lerp(r, 0.80f, pw);
                            g = Mathf.Lerp(g, 0.89f, pw);
                            b = Mathf.Lerp(b, 1.00f, pw);
                        }
                    }

                    // Subtle out-of-bounds muting beyond the resort boundary net.
                    float edgeDist = map.EdgeDistance(wx, wz);
                    if (edgeDist > map.Boundary)
                    {
                        float outW = Mathf.SmoothStep(map.Boundary, map.Boundary + 130f, edgeDist) * 0.32f;
                        r = Mathf.Lerp(r, 0.72f, outW);
                        g = Mathf.Lerp(g, 0.79f, outW);
                        b = Mathf.Lerp(b, 0.88f, outW);
                    }

                    // Gradient-normalized topographic contour hints (every 50 m minor, 200 m major).
                    float gradAltPx = Mathf.Sqrt(dhdx * stepX * (dhdx * stepX) + dhdz * stepZ * (dhdz * stepZ)) * altPerY;
                    if (gradAltPx > 0.55f)
                    {
                        float alt = alt0 + h * altPerY;
                        float slopeVis = Mathf.SmoothStep(0.55f, 2.6f, gradAltPx);
                        float d50 = Mathf.Abs(alt - Mathf.Round(alt / 50f) * 50f) / gradAltPx;
                        float c50 = Mathf.Clamp01(1f - (d50 - 0.15f) / 0.85f) * slopeVis * 0.19f;
                        float d200 = Mathf.Abs(alt - Mathf.Round(alt / 200f) * 200f) / gradAltPx;
                        float c200 = Mathf.Clamp01(1f - (d200 - 0.35f) / 0.90f) * slopeVis * 0.36f;
                        float ca = Mathf.Max(c50, c200);
                        if (ca > 0.005f)
                        {
                            r = Mathf.Lerp(r, 0.34f, ca);
                            g = Mathf.Lerp(g, 0.46f, ca);
                            b = Mathf.Lerp(b, 0.62f, ca);
                        }
                    }

                    // Alpine spruce forests below the treeline, cleared around runs, lifts and village.
                    if (clear == 0 && ny > 0.70f && map.Treeline(wx, wz))
                    {
                        // The same cover the trees were planted by (ForestCover): hollowness from the
                        // height grid about 32 m round, treeline share from four points 55 m out.
                        float around = 0f;
                        int ring = Mathf.Max(1, Mathf.RoundToInt(32f / gStepX));
                        around += heights[row0 + Mathf.Clamp(gx0 - ring, 0, gridW)] + heights[row0 + Mathf.Clamp(gx0 + ring, 0, gridW)];
                        around += heights[Mathf.Clamp(gy0 - ring, 0, gridH) * (gridW + 1) + gx0] + heights[Mathf.Clamp(gy0 + ring, 0, gridH) * (gridW + 1) + gx0];
                        float below = (map.Treeline(wx + 55f, wz) ? 1f : 0f) + (map.Treeline(wx - 55f, wz) ? 1f : 0f)
                                      + (map.Treeline(wx, wz + 55f) ? 1f : 0f) + (map.Treeline(wx, wz - 55f) ? 1f : 0f);
                        float cover = ForestCover.Density(wx, wz, ny, around * 0.25f - h, below * 0.25f);
                        if (cover > 0.02f)
                        {
                            float crown = Mathf.PerlinNoise(wx * 0.048f + 13.7f, wz * 0.048f + 29.2f);
                            // How far into the wood this spot is: nothing at its edge, all of it a little way in.
                            float clump = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.45f, cover));
                            float canopy = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, crown));
                            float forestW = clump * Mathf.Lerp(0.68f, 0.98f, canopy);
                            // Sunlit NW spruce vs shaded SE spruce + snowy crown speckle.
                            float fShade = Mathf.Clamp01(ndotl1 * 0.75f + canopy * 0.25f);
                            float fr = Mathf.Lerp(0.12f, 0.26f, fShade);
                            float fg = Mathf.Lerp(0.28f, 0.46f, fShade);
                            float fb = Mathf.Lerp(0.20f, 0.34f, fShade);
                            if (crown > 0.74f)
                            {
                                float dust = (crown - 0.74f) * 2.2f;
                                fr = Mathf.Lerp(fr, 0.86f, dust * 0.45f);
                                fg = Mathf.Lerp(fg, 0.92f, dust * 0.45f);
                                fb = Mathf.Lerp(fb, 0.96f, dust * 0.45f);
                            }
                            r = Mathf.Lerp(r, fr, forestW);
                            g = Mathf.Lerp(g, fg, forestW);
                            b = Mathf.Lerp(b, fb, forestW);
                        }
                    }

                    pixels[outRow + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255),
                        255);
                }
            }

            Vector2 WorldToPx(Vector2 world) =>
                new((world.x - minX) * pxPerMetreX, (world.y - minZ) * pxPerMetreZ);

            // 4. Village chalets, main street, skating rink and helipad footprint.
            PaintVillage(pixels, width, height, map, minX, minZ, pxPerMetreX, pxPerMetreZ, pxScale);

            // 5. Smooth anti-aliased pistes: all white casings first so junctions merge cleanly, then cores + chevrons.
            var pisteOrder = PisteDrawOrder(map.Pistes);
            var casingCol = new Color(0.99f, 0.995f, 1f, 1f);
            foreach (int p in pisteOrder)
            {
                var piste = map.Pistes[p];
                bool road = piste.Grade == Grade.Road;
                float radius = (road ? 2.5f : 3.9f) * pxScale;
                DrawPolyline(pixels, width, height, piste.Points, WorldToPx, radius, casingCol, dashed: false, 0f, 0f);
            }
            foreach (int p in pisteOrder)
            {
                var piste = map.Pistes[p];
                bool road = piste.Grade == Grade.Road;
                float radius = (road ? 1.55f : 2.55f) * pxScale;
                var colour = RunColour(piste.Grade);
                DrawPolyline(pixels, width, height, piste.Points, WorldToPx, radius, colour,
                             dashed: road, dashPx: 8f * pxScale, gapPx: 4.5f * pxScale);
                if (!road) DrawPisteChevrons(pixels, width, height, piste, WorldToPx, pxScale);
            }

            // 6. Lifts: light casing, typed cable stroke, real towers, and station terminals.
            var cableHalo = new Color(1f, 1f, 1f, 0.72f);
            var cableDark = new Color(0.11f, 0.15f, 0.21f, 0.96f);
            var gondolaAccent = new Color(0.76f, 0.14f, 0.14f, 0.96f);
            var stationFill = new Color(0.97f, 0.98f, 1f, 1f);

            for (int l = 0; l < map.Lifts.Length; l++)
            {
                var lift = map.Lifts[l];
                var a = WorldToPx(lift.Bottom);
                var b = WorldToPx(lift.Top);
                var ab = b - a;
                float lenPx = ab.magnitude;
                if (lenPx < 1f) continue;
                var dir = ab / lenPx;
                var perp = new Vector2(-dir.y, dir.x);

                bool isGondola = lift.Kind == LiftKind.Gondola;
                bool isDrag = LiftLayout.OnSnowAllTheWay(lift.Kind);
                float lineR = (isGondola ? 1.9f : isDrag ? 1.25f : 1.55f) * pxScale;

                DrawSegment(pixels, width, height, a, b, lineR + 1.2f * pxScale, cableHalo);
                if (isDrag)
                {
                    float dash = (lift.Kind == LiftKind.RopeTow ? 5.5f : 9.5f) * pxScale;
                    float gap = (lift.Kind == LiftKind.RopeTow ? 4.5f : 5.0f) * pxScale;
                    DrawDashedSegment(pixels, width, height, a, b, lineR, cableDark, dash, gap);
                }
                else
                {
                    DrawSegment(pixels, width, height, a, b, lineR, cableDark);
                    if (isGondola) DrawSegment(pixels, width, height, a, b, lineR * 0.45f, gondolaAccent);
                }

                // Tower crossbars along the lift line.
                var towers = liftTowers != null && l < liftTowers.Length ? liftTowers[l] : ComputeTowers(l);
                float halfBar = (isGondola ? 4.4f : isDrag ? 2.8f : 3.6f) * pxScale;
                float barThick = (isDrag ? 0.95f : 1.2f) * pxScale;
                for (int t = 0; t < towers.Length; t++)
                {
                    var tp = WorldToPx(towers[t]);
                    DrawSegment(pixels, width, height, tp - perp * (halfBar + 0.8f * pxScale), tp + perp * (halfBar + 0.8f * pxScale),
                                barThick + 0.9f * pxScale, cableHalo);
                    DrawSegment(pixels, width, height, tp - perp * halfBar, tp + perp * halfBar, barThick, cableDark);
                }

                // Bottom and top station terminal rings.
                float botR = (isGondola ? 5.2f : 4.2f) * pxScale;
                float topR = (isGondola ? 4.2f : 3.3f) * pxScale;
                DrawDisc(pixels, width, height, a, botR + 1.1f * pxScale, cableHalo);
                DrawDisc(pixels, width, height, a, botR, cableDark);
                DrawDisc(pixels, width, height, a, botR * 0.52f, isGondola ? gondolaAccent : stationFill);

                DrawDisc(pixels, width, height, b, topR + 1.0f * pxScale, cableHalo);
                DrawDisc(pixels, width, height, b, topR, cableDark);
                DrawDisc(pixels, width, height, b, topR * 0.46f, stationFill);
            }

            return pixels;
        }

        // ----- Helpers -----

        static int[] PisteDrawOrder(Piste[] pistes)
        {
            var order = new int[pistes.Length];
            for (int i = 0; i < pistes.Length; i++) order[i] = i;
            System.Array.Sort(order, (a, b) => GradeLayer(pistes[a].Grade).CompareTo(GradeLayer(pistes[b].Grade)));
            return order;
        }

        static int GradeLayer(Grade g) => g switch
        {
            Grade.Road => 0,
            Grade.Blue => 1,
            Grade.Red => 2,
            Grade.Black => 3,
            _ => 4
        };

        static Vector2[] ComputeTowers(int lift)
        {
            bool drag = LiftLayout.OnSnowAllTheWay(MountainShape.Lifts[lift].Kind);
            var cable = LiftLayout.Cable(lift);
            var list = new List<Vector2>(cable.Length);
            for (int i = 1; i + 1 < cable.Length; i++)
            {
                if (!drag && LiftLayout.UnderStation(lift, cable[i])) continue;
                list.Add(new Vector2(cable[i].x, cable[i].z));
            }
            return list.ToArray();
        }

        static void StampClearance(byte[] mask, int width, int height, MapDefinition map,
                                   float minX, float minZ, float pxPerMetreX, float pxPerMetreZ)
        {
            float pxPerMetre = (pxPerMetreX + pxPerMetreZ) * 0.5f;

            // Pistes
            foreach (var piste in map.Pistes)
            {
                float rPx = (piste.HalfWidth + 6f) * pxPerMetre;
                var pts = piste.Points;
                for (int i = 0; i + 1 < pts.Length; i += 2)
                {
                    int next = Mathf.Min(i + 2, pts.Length - 1);
                    var a = new Vector2((pts[i].x - minX) * pxPerMetreX, (pts[i].y - minZ) * pxPerMetreZ);
                    var b = new Vector2((pts[next].x - minX) * pxPerMetreX, (pts[next].y - minZ) * pxPerMetreZ);
                    StampMaskSegment(mask, width, height, a, b, rPx, 1);
                }
            }

            // Lift corridors
            foreach (var lift in map.Lifts)
            {
                var a = new Vector2((lift.Bottom.x - minX) * pxPerMetreX, (lift.Bottom.y - minZ) * pxPerMetreZ);
                var b = new Vector2((lift.Top.x - minX) * pxPerMetreX, (lift.Top.y - minZ) * pxPerMetreZ);
                StampMaskSegment(mask, width, height, a, b, 20f * pxPerMetre, 2);
            }

            // Village, helipad, heli-drop
            foreach (var site in map.Sites)
                StampMaskDisc(mask, width, height, new Vector2((site.At.x - minX) * pxPerMetreX, (site.At.y - minZ) * pxPerMetreZ),
                              (site.Radius + 24f) * pxPerMetre, 4);
            StampMaskDisc(mask, width, height,
                          new Vector2((map.Helipad.x - minX) * pxPerMetreX, (map.Helipad.y - minZ) * pxPerMetreZ),
                          26f * pxPerMetre, 4);
            if (map.Heli != null)
                StampMaskDisc(mask, width, height,
                              new Vector2((map.HeliDrop.x - minX) * pxPerMetreX, (map.HeliDrop.y - minZ) * pxPerMetreZ),
                              22f * pxPerMetre, 4);
        }

        static void StampMaskSegment(byte[] mask, int width, int height, Vector2 a, Vector2 b, float r, byte bit)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r));
            float r2 = r * r;
            float abx = b.x - a.x, aby = b.y - a.y;
            float len2 = abx * abx + aby * aby;
            float invLen2 = len2 > 1e-5f ? 1f / len2 : 0f;

            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                int row = y * width;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    float t = invLen2 > 0f ? Mathf.Clamp01(((px - a.x) * abx + (py - a.y) * aby) * invLen2) : 0f;
                    float dx = px - (a.x + abx * t);
                    float dy = py - (a.y + aby * t);
                    if (dx * dx + dy * dy <= r2) mask[row + x] |= bit;
                }
            }
        }

        static void StampMaskDisc(byte[] mask, int width, int height, Vector2 c, float r, byte bit)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - r));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(c.x + r));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - r));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(c.y + r));
            float r2 = r * r;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - c.y;
                float dy2 = dy * dy;
                int row = y * width;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - c.x;
                    if (dx * dx + dy2 <= r2) mask[row + x] |= bit;
                }
            }
        }

        static void PaintVillage(Color32[] pixels, int width, int height, MapDefinition map,
                                 float minX, float minZ, float pxPerMetreX, float pxPerMetreZ, float pxScale)
        {
            foreach (var site in map.Sites) PaintHouses(pixels, width, height, site, minX, minZ, pxPerMetreX, pxPerMetreZ, pxScale);
            // Helipad ring beside the village.
            var pad = new Vector2((map.Helipad.x - minX) * pxPerMetreX, (map.Helipad.y - minZ) * pxPerMetreZ);
            DrawDisc(pixels, width, height, pad, 4.0f * pxScale, new Color(0.18f, 0.22f, 0.28f, 0.88f));
            DrawDisc(pixels, width, height, pad, 2.7f * pxScale, new Color(0.95f, 0.76f, 0.14f, 0.92f));
        }

        static void PaintHouses(Color32[] pixels, int width, int height, VillageSite site,
                                float minX, float minZ, float pxPerMetreX, float pxPerMetreZ, float pxScale)
        {
            Vector2 ToPx(float lx, float lz)
            {
                var w = site.ToWorld(new Vector2(lx, lz));
                return new Vector2((w.x - minX) * pxPerMetreX, (w.y - minZ) * pxPerMetreZ);
            }

            // Warm snow-cleared plaza & street.
            var centre = ToPx(0f, 0f);
            float padR = site.Radius * (pxPerMetreX + pxPerMetreZ) * 0.45f;
            DrawDisc(pixels, width, height, centre, padR, new Color(0.95f, 0.93f, 0.89f, 0.55f));
            var plan = VillagePlan.Of(site);
            foreach (var lane in plan.Lanes)
                DrawSegment(pixels, width, height, ToPx(lane.From.x, lane.From.y), ToPx(lane.To.x, lane.To.y), 2.2f * pxScale, new Color(0.76f, 0.72f, 0.66f, 0.85f));

            // Every house by the width of its front.
            var chaletRoof = new Color(0.56f, 0.30f, 0.18f, 0.92f);
            var casinoRoof = new Color(0.68f, 0.16f, 0.18f, 0.95f);
            var rinkIce = new Color(0.42f, 0.72f, 0.92f, 0.88f);

            void Footprint(Vector2 at, float yaw, float half, float radius, Color colour)
            {
                var a = at + VillagePlan.Turn(new Vector2(-half, 0f), yaw);
                var b = at + VillagePlan.Turn(new Vector2(half, 0f), yaw);
                DrawSegment(pixels, width, height, ToPx(a.x, a.y), ToPx(b.x, b.y), radius * pxScale, colour);
            }
            if (plan.HasCasino) Footprint(plan.Casino.At, plan.Casino.Yaw, 9f, 2.8f, casinoRoof);
            Footprint(plan.Rink.At, plan.Rink.Yaw + 90f, 8f, 2.0f, rinkIce);
            foreach (var house in plan.Houses) Footprint(house.At, house.Yaw, Mathf.Max(0.5f, house.Width * 0.5f - 2f), 1.5f, chaletRoof);
        }

        static void DrawPolyline(Color32[] pixels, int width, int height, Vector2[] worldPoints,
                                 System.Func<Vector2, Vector2> toPx, float radius, Color colour,
                                 bool dashed, float dashPx, float gapPx)
        {
            if (worldPoints == null || worldPoints.Length < 2) return;
            float phase = 0f;
            float period = dashPx + gapPx;
            Vector2 prev = toPx(worldPoints[0]);
            for (int i = 1; i < worldPoints.Length; i++)
            {
                Vector2 curr = toPx(worldPoints[i]);
                float segLen = Vector2.Distance(prev, curr);
                if (segLen > 0.05f)
                {
                    if (!dashed)
                    {
                        DrawSegment(pixels, width, height, prev, curr, radius, colour);
                    }
                    else
                    {
                        float walked = 0f;
                        while (walked < segLen)
                        {
                            float inPeriod = phase % period;
                            bool on = inPeriod < dashPx;
                            float step = on ? Mathf.Min(segLen - walked, dashPx - inPeriod)
                                            : Mathf.Min(segLen - walked, period - inPeriod);
                            // Rounding can leave a sliver of a dash that is too small to move on from.
                            step = Mathf.Max(step, 0.01f);
                            if (on && step > 0.1f)
                            {
                                var s0 = Vector2.Lerp(prev, curr, walked / segLen);
                                var s1 = Vector2.Lerp(prev, curr, (walked + step) / segLen);
                                DrawSegment(pixels, width, height, s0, s1, radius, colour);
                            }
                            walked += step;
                            phase += step;
                        }
                    }
                }
                prev = curr;
            }
        }

        static void DrawPisteChevrons(Color32[] pixels, int width, int height, Piste piste,
                                      System.Func<Vector2, Vector2> toPx, float pxScale)
        {
            var chevronCol = new Color(1f, 1f, 1f, 0.88f);
            float arm = 3.2f * pxScale;
            float thick = 0.85f * pxScale;
            for (float s = 120f; s < piste.Length - 90f; s += 190f)
            {
                var p0 = toPx(piste.PointAt(s));
                var p1 = toPx(piste.PointAt(Mathf.Min(piste.Length, s + 8f)));
                var dir = p1 - p0;
                if (dir.sqrMagnitude < 1e-4f) continue;
                dir.Normalize();
                var perp = new Vector2(-dir.y, dir.x);
                var tip = p0 + dir * (arm * 0.55f);
                var backL = p0 - dir * (arm * 0.55f) + perp * (arm * 0.65f);
                var backR = p0 - dir * (arm * 0.55f) - perp * (arm * 0.65f);
                DrawSegment(pixels, width, height, backL, tip, thick, chevronCol);
                DrawSegment(pixels, width, height, backR, tip, thick, chevronCol);
            }
        }

        static void DrawDashedSegment(Color32[] pixels, int width, int height, Vector2 a, Vector2 b,
                                      float radius, Color colour, float dashPx, float gapPx)
        {
            float len = Vector2.Distance(a, b);
            if (len < 0.1f) return;
            float period = dashPx + gapPx;
            for (float d = 0f; d < len; d += period)
            {
                float d1 = Mathf.Min(len, d + dashPx);
                DrawSegment(pixels, width, height, Vector2.Lerp(a, b, d / len), Vector2.Lerp(a, b, d1 / len), radius, colour);
            }
        }

        static void DrawSegment(Color32[] pixels, int width, int height, Vector2 a, Vector2 b, float radius, Color colour)
        {
            const float feather = 1.05f;
            float outer = radius + feather;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - outer));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + outer));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - outer));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + outer));

            float abx = b.x - a.x, aby = b.y - a.y;
            float len2 = abx * abx + aby * aby;
            float invLen2 = len2 > 1e-5f ? 1f / len2 : 0f;
            float sr = colour.r * 255f, sg = colour.g * 255f, sb = colour.b * 255f, sa = colour.a;

            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                int row = y * width;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    float t = invLen2 > 0f ? Mathf.Clamp01(((px - a.x) * abx + (py - a.y) * aby) * invLen2) : 0f;
                    float dx = px - (a.x + abx * t);
                    float dy = py - (a.y + aby * t);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d >= outer) continue;
                    float cov = Mathf.Clamp01((outer - d) / feather) * sa;
                    BlendPixel(pixels, row + x, sr, sg, sb, cov);
                }
            }
        }

        static void DrawDisc(Color32[] pixels, int width, int height, Vector2 c, float radius, Color colour)
        {
            const float feather = 1.05f;
            float outer = radius + feather;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - outer));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(c.x + outer));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - outer));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(c.y + outer));
            float sr = colour.r * 255f, sg = colour.g * 255f, sb = colour.b * 255f, sa = colour.a;

            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - c.y;
                float dy2 = dy * dy;
                int row = y * width;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - c.x;
                    float d = Mathf.Sqrt(dx * dx + dy2);
                    if (d >= outer) continue;
                    float cov = Mathf.Clamp01((outer - d) / feather) * sa;
                    BlendPixel(pixels, row + x, sr, sg, sb, cov);
                }
            }
        }

        static void BlendPixel(Color32[] pixels, int index, float sr, float sg, float sb, float alpha)
        {
            if (alpha <= 0.004f) return;
            var dst = pixels[index];
            float inv = 1f - alpha;
            pixels[index] = new Color32(
                (byte)(dst.r * inv + sr * alpha + 0.5f),
                (byte)(dst.g * inv + sg * alpha + 0.5f),
                (byte)(dst.b * inv + sb * alpha + 0.5f),
                255);
        }
    }
}
