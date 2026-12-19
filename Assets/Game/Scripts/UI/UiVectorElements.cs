using UnityEngine;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// 270-degree circular arc speedometer (matching 06_oyun_hud.png) drawn via Unity 6 Painter2D.
    /// Repaints only when the normalized fill changes by more than epsilon.
    /// </summary>
    public sealed class SpeedArcElement : VisualElement
    {
        float fill;
        Color accent = AlpinePalette.Orange;
        Color track = new(0.957f, 0.969f, 0.980f, 0.24f);

        public SpeedArcElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnDraw;
        }

        public void SetFill(float normalized, Color? activeColor = null)
        {
            normalized = float.IsNaN(normalized) ? 0f : Mathf.Clamp01(normalized);
            var col = activeColor ?? AlpinePalette.Orange;
            if (Mathf.Abs(normalized - fill) < 0.002f && col == accent) return;
            fill = normalized;
            accent = col;
            MarkDirtyRepaint();
        }

        void OnDraw(MeshGenerationContext mgc)
        {
            var rect = contentRect;
            if (rect.width < 8f || rect.height < 8f) return;

            var p = mgc.painter2D;
            var center = rect.center;
            float stroke = Mathf.Clamp(Mathf.Min(rect.width, rect.height) * 0.03f, 3f, 5f);
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f - stroke;

            const float startDeg = 135f;
            const float sweepDeg = 270f;

            p.lineWidth = stroke;
            p.lineCap = LineCap.Round;

            // Remainder track (subtle snow-white arc).
            p.strokeColor = track;
            p.BeginPath();
            p.Arc(center, radius, Angle.Degrees(startDeg), Angle.Degrees(startDeg + sweepDeg), ArcDirection.Clockwise);
            p.Stroke();

            // Active speed progress arc (safety orange -> hot amber near peak).
            if (fill > 0.004f)
            {
                p.strokeColor = accent;
                p.BeginPath();
                p.Arc(center, radius, Angle.Degrees(startDeg), Angle.Degrees(startDeg + sweepDeg * fill), ArcDirection.Clockwise);
                p.Stroke();
            }
        }
    }

    /// <summary>
    /// Sleek vertical altitude progress bar with circular position marker (matching 06_oyun_hud.png).
    /// </summary>
    public sealed class AltitudeBarElement : VisualElement
    {
        float progress = 0.5f;

        public AltitudeBarElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnDraw;
        }

        public void SetProgress(float normalized)
        {
            normalized = float.IsNaN(normalized) ? 0f : Mathf.Clamp01(normalized);
            if (Mathf.Abs(normalized - progress) < 0.003f) return;
            progress = normalized;
            MarkDirtyRepaint();
        }

        void OnDraw(MeshGenerationContext mgc)
        {
            var rect = contentRect;
            if (rect.width < 4f || rect.height < 16f) return;

            var p = mgc.painter2D;
            float cx = rect.center.x;
            float top = 8f;
            float bottom = rect.height - 8f;
            float dotY = Mathf.Lerp(bottom, top, progress);

            p.lineCap = LineCap.Round;
            p.lineWidth = 6f;

            // Background rail.
            p.strokeColor = new Color(0.957f, 0.969f, 0.980f, 0.22f);
            p.BeginPath();
            p.MoveTo(new Vector2(cx, top));
            p.LineTo(new Vector2(cx, bottom));
            p.Stroke();

            // Ice-blue filled lower segment up to current altitude.
            p.strokeColor = AlpinePalette.Ice;
            p.BeginPath();
            p.MoveTo(new Vector2(cx, bottom));
            p.LineTo(new Vector2(cx, dotY));
            p.Stroke();

            // Snow-white altitude marker dot.
            p.fillColor = Color.white;
            p.BeginPath();
            p.Arc(new Vector2(cx, dotY), 6.5f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }
    }

    /// <summary>
    /// Color-blind-safe piste difficulty badge icon (circle = blue, square = red, diamond = black,
    /// triangle = park). In standard mode draws a crisp circle; in color-blind mode uses distinct shapes.
    /// </summary>
    public sealed class PisteShapeElement : VisualElement
    {
        Grade grade = Grade.Blue;
        GameSettings.ColorBlindMode cbMode = GameSettings.ColorBlindMode.Off;
        bool onPiste;

        public PisteShapeElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnDraw;
        }

        public void SetState(Grade g, bool piste, GameSettings.ColorBlindMode mode)
        {
            if (grade == g && onPiste == piste && cbMode == mode) return;
            grade = g;
            onPiste = piste;
            cbMode = mode;
            MarkDirtyRepaint();
        }

        void OnDraw(MeshGenerationContext mgc)
        {
            var rect = contentRect;
            if (rect.width < 4f || rect.height < 4f) return;
            var p = mgc.painter2D;
            var c = rect.center;
            float r = Mathf.Min(rect.width, rect.height) * 0.44f;

            Color fill = onPiste ? AlpinePalette.PisteColor(grade, cbMode) : AlpinePalette.Orange;
            bool needRim = onPiste && grade == Grade.Black;
            bool shapes = onPiste && cbMode != GameSettings.ColorBlindMode.Off;

            p.fillColor = fill;
            p.strokeColor = Color.white;
            p.lineWidth = 1.6f;

            p.BeginPath();
            if (!shapes || grade == Grade.Blue)
            {
                p.Arc(c, r, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            }
            else if (grade == Grade.Red)
            {
                float h = r * 0.92f;
                p.MoveTo(new Vector2(c.x - h, c.y - h));
                p.LineTo(new Vector2(c.x + h, c.y - h));
                p.LineTo(new Vector2(c.x + h, c.y + h));
                p.LineTo(new Vector2(c.x - h, c.y + h));
            }
            else if (grade == Grade.Black)
            {
                p.MoveTo(new Vector2(c.x, c.y - r));
                p.LineTo(new Vector2(c.x + r, c.y));
                p.LineTo(new Vector2(c.x, c.y + r));
                p.LineTo(new Vector2(c.x - r, c.y));
            }
            else
            {
                p.MoveTo(new Vector2(c.x, c.y - r));
                p.LineTo(new Vector2(c.x + r, c.y + r * 0.85f));
                p.LineTo(new Vector2(c.x - r, c.y + r * 0.85f));
            }
            p.ClosePath();
            p.Fill();
            if (needRim) p.Stroke();
        }
    }

    /// <summary>
    /// Crisp vector radial wheel renderer (matching 05_arac_secim.png) using Unity 6 Painter2D.
    /// Draws separated dark alpine slices, safety-orange selected wedge with outer pointer triangle,
    /// center dark disc with auto-commit arc, and clean white line-art vehicle/flight icons.
    /// </summary>
    public sealed class RadialWheelCanvasElement : VisualElement
    {
        public const float OuterFraction = 0.46f;
        public const float InnerFraction = 0.195f;
        const float GapDegrees = 2.6f;
        const float IconSize = 44f, WordGap = 6f, WordHigh = 20f, CapHigh = 24f;

        /// <summary>Icon, word and key are one stack, centred in the slice as a whole: its height with or without a key.</summary>
        static float Stack(bool key) => IconSize + WordGap + WordHigh + (key ? CapHigh : 0f);
        /// <summary>Where the word starts, measured down from the middle of the slice.</summary>
        public static float LabelTop(bool key) => -Stack(key) * 0.5f + IconSize + WordGap;
        static float IconMiddle(bool key) => (IconSize - Stack(key)) * 0.5f;

        WheelEntry[] entries = WheelCatalog.Vehicle;
        readonly bool[] enabledFlags = new bool[8];
        readonly bool[] activeFlags = new bool[8];
        int highlight;
        float spinDegrees;
        float autoCommitProgress;
        bool highlightEnabled = true;

        public RadialWheelCanvasElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnDraw;
        }

        public void SetWheelState(WheelEntry[] items, int lit, float spin, bool[] enabled, bool[] active, float commitProgress)
        {
            entries = items ?? WheelCatalog.Vehicle;
            highlight = Mathf.Clamp(lit, 0, Mathf.Max(0, entries.Length - 1));
            spinDegrees = spin;
            autoCommitProgress = Mathf.Clamp01(commitProgress);
            highlightEnabled = enabled != null && highlight < enabled.Length ? enabled[highlight] : true;
            for (int i = 0; i < enabledFlags.Length; i++)
            {
                enabledFlags[i] = enabled != null && i < enabled.Length && enabled[i];
                activeFlags[i] = active != null && i < active.Length && active[i];
            }
            MarkDirtyRepaint();
        }

        void OnDraw(MeshGenerationContext mgc)
        {
            var rect = contentRect;
            if (rect.width < 32f || rect.height < 32f || entries == null || entries.Length == 0) return;

            var p = mgc.painter2D;
            var center = rect.center;
            float dim = Mathf.Min(rect.width, rect.height);
            float outerR = dim * OuterFraction;
            float innerR = dim * InnerFraction;
            int count = entries.Length;
            float step = 360f / count;
            float half = step * 0.5f - GapDegrees * 0.5f;

            // Subtle drop shadow ring behind wheel.
            p.fillColor = new Color(0.01f, 0.02f, 0.05f, 0.36f);
            p.BeginPath();
            p.Arc(center, outerR + 8f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();

            // Draw individual slices.
            for (int i = 0; i < count; i++)
            {
                float cDeg = RadialMath.CenterAngle(i, count) - 90f;
                float a0 = cDeg - half;
                float a1 = cDeg + half;
                bool ok = enabledFlags[i];

                p.fillColor = ok
                    ? new Color(0.055f, 0.090f, 0.149f, 0.88f)
                    : new Color(0.055f, 0.082f, 0.125f, 0.56f);
                p.BeginPath();
                p.Arc(center, outerR, Angle.Degrees(a0), Angle.Degrees(a1), ArcDirection.Clockwise);
                p.Arc(center, innerR + 3f, Angle.Degrees(a1), Angle.Degrees(a0), ArcDirection.CounterClockwise);
                p.ClosePath();
                p.Fill();
            }

            // Smoothly rotating active slice highlight (safety orange, or slate when unavailable).
            float litCenter = spinDegrees - 90f;
            float lit0 = litCenter - half;
            float lit1 = litCenter + half;
            Color litCol = highlightEnabled
                ? new Color(AlpinePalette.Orange.r, AlpinePalette.Orange.g, AlpinePalette.Orange.b, 0.96f)
                : new Color(0.38f, 0.44f, 0.54f, 0.72f);

            p.fillColor = litCol;
            p.BeginPath();
            p.Arc(center, outerR + 4f, Angle.Degrees(lit0), Angle.Degrees(lit1), ArcDirection.Clockwise);
            p.Arc(center, innerR + 3f, Angle.Degrees(lit1), Angle.Degrees(lit0), ArcDirection.CounterClockwise);
            p.ClosePath();
            p.Fill();

            // Outer triangular pointer tip on the active slice (matching 05_arac_secim.png).
            float tipRad = litCenter * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(tipRad), Mathf.Sin(tipRad));
            var perp = new Vector2(-dir.y, dir.x);
            p.fillColor = litCol;
            p.BeginPath();
            p.MoveTo(center + dir * (outerR + 18f));
            p.LineTo(center + dir * (outerR + 2f) + perp * 12f);
            p.LineTo(center + dir * (outerR + 2f) - perp * 12f);
            p.ClosePath();
            p.Fill();

            // Center dark disc + crisp rim.
            p.fillColor = new Color(0.043f, 0.071f, 0.122f, 0.94f);
            p.BeginPath();
            p.Arc(center, innerR, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();

            p.lineWidth = 1.6f;
            p.strokeColor = new Color(0.957f, 0.969f, 0.980f, 0.30f);
            p.BeginPath();
            p.Arc(center, innerR, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            // Auto-commit timer arc around the center disc.
            if (autoCommitProgress > 0.005f)
            {
                p.lineWidth = 4f;
                p.lineCap = LineCap.Round;
                p.strokeColor = highlightEnabled ? AlpinePalette.Orange : AlpinePalette.Slate;
                p.BeginPath();
                p.Arc(center, innerR - 3f, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * autoCommitProgress), ArcDirection.Clockwise);
                p.Stroke();
            }

            // Crisp line-art icons inside each slice.
            float iconR = (outerR + innerR) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float rad = (RadialMath.CenterAngle(i, count) - 90f) * Mathf.Deg2Rad;
                var pos = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * iconR;
                pos.y += IconMiddle(entries[i].Key.Length > 0);
                bool ok = enabledFlags[i];
                var col = ok ? Color.white : new Color(0.8f, 0.85f, 0.92f, 0.38f);
                DrawItemIcon(p, entries[i].Item, pos, 22f, col);

                // Green active indicator dot if currently riding/using this item.
                if (activeFlags[i])
                {
                    p.fillColor = AlpinePalette.Success;
                    p.BeginPath();
                    p.Arc(pos + new Vector2(22f, -14f), 5f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
                    p.ClosePath();
                    p.Fill();
                }
            }
        }

        /// <summary>Draws minimalist high-contrast white line-art icons for every radial wheel item.</summary>
        static void DrawItemIcon(Painter2D p, WheelItem item, Vector2 c, float s, Color col)
        {
            p.strokeColor = col;
            p.fillColor = col;
            p.lineWidth = 2.6f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            switch (item)
            {
                case WheelItem.Atv:
                    Circle(p, c + new Vector2(-s * 0.60f, s * 0.32f), s * 0.28f);
                    Circle(p, c + new Vector2(s * 0.60f, s * 0.32f), s * 0.28f);
                    p.BeginPath();
                    p.MoveTo(c + new Vector2(-s * 0.72f, -s * 0.05f));
                    p.LineTo(c + new Vector2(s * 0.52f, -s * 0.05f));
                    p.LineTo(c + new Vector2(s * 0.30f, -s * 0.48f));
                    p.LineTo(c + new Vector2(s * 0.52f, -s * 0.52f));
                    p.MoveTo(c + new Vector2(-s * 0.36f, -s * 0.05f));
                    p.LineTo(c + new Vector2(-s * 0.16f, -s * 0.32f));
                    p.LineTo(c + new Vector2(s * 0.32f, -s * 0.32f));
                    p.Stroke();
                    break;

                case WheelItem.Car:
                    Circle(p, c + new Vector2(-s * 0.52f, s * 0.30f), s * 0.22f);
                    Circle(p, c + new Vector2(s * 0.52f, s * 0.30f), s * 0.22f);
                    p.BeginPath();
                    p.MoveTo(c + new Vector2(-s * 0.85f, s * 0.22f));
                    p.LineTo(c + new Vector2(-s * 0.80f, -s * 0.10f));
                    p.LineTo(c + new Vector2(-s * 0.45f, -s * 0.45f));
                    p.LineTo(c + new Vector2(s * 0.42f, -s * 0.45f));
                    p.LineTo(c + new Vector2(s * 0.78f, -s * 0.10f));
                    p.LineTo(c + new Vector2(s * 0.85f, s * 0.22f));
                    p.LineTo(c + new Vector2(-s * 0.85f, s * 0.22f));
                    p.Stroke();
                    break;

                case WheelItem.Snowmobile:
                    p.BeginPath();
                    // Track + front ski runner
                    p.MoveTo(c + new Vector2(-s * 0.80f, s * 0.36f));
                    p.LineTo(c + new Vector2(s * 0.35f, s * 0.36f));
                    p.MoveTo(c + new Vector2(s * 0.25f, s * 0.36f));
                    p.LineTo(c + new Vector2(s * 0.85f, s * 0.36f));
                    p.LineTo(c + new Vector2(s * 0.96f, s * 0.16f));
                    // Hull & windshield
                    p.MoveTo(c + new Vector2(-s * 0.72f, s * 0.08f));
                    p.LineTo(c + new Vector2(s * 0.55f, s * 0.08f));
                    p.LineTo(c + new Vector2(s * 0.22f, -s * 0.26f));
                    p.LineTo(c + new Vector2(-s * 0.58f, -s * 0.14f));
                    p.ClosePath();
                    p.MoveTo(c + new Vector2(s * 0.15f, -s * 0.24f));
                    p.LineTo(c + new Vector2(s * 0.36f, -s * 0.56f));
                    p.Stroke();
                    break;

                case WheelItem.Horse:
                    p.BeginPath();
                    // Body + neck + head + legs
                    p.MoveTo(c + new Vector2(-s * 0.58f, -s * 0.08f));
                    p.LineTo(c + new Vector2(s * 0.25f, -s * 0.08f));
                    p.LineTo(c + new Vector2(s * 0.56f, -s * 0.56f));
                    p.LineTo(c + new Vector2(s * 0.80f, -s * 0.42f));
                    p.MoveTo(c + new Vector2(-s * 0.58f, -s * 0.08f));
                    p.LineTo(c + new Vector2(-s * 0.78f, s * 0.22f));
                    p.MoveTo(c + new Vector2(-s * 0.42f, -s * 0.04f));
                    p.LineTo(c + new Vector2(-s * 0.46f, s * 0.46f));
                    p.MoveTo(c + new Vector2(-s * 0.18f, -s * 0.04f));
                    p.LineTo(c + new Vector2(-s * 0.18f, s * 0.46f));
                    p.MoveTo(c + new Vector2(s * 0.18f, -s * 0.04f));
                    p.LineTo(c + new Vector2(s * 0.22f, s * 0.46f));
                    p.Stroke();
                    break;

                case WheelItem.Sledge:
                    p.BeginPath();
                    p.MoveTo(c + new Vector2(-s * 0.80f, s * 0.34f));
                    p.LineTo(c + new Vector2(s * 0.62f, s * 0.34f));
                    p.LineTo(c + new Vector2(s * 0.88f, s * 0.04f));
                    p.MoveTo(c + new Vector2(-s * 0.68f, -s * 0.12f));
                    p.LineTo(c + new Vector2(s * 0.48f, -s * 0.12f));
                    p.MoveTo(c + new Vector2(-s * 0.45f, -s * 0.12f));
                    p.LineTo(c + new Vector2(-s * 0.45f, s * 0.34f));
                    p.MoveTo(c + new Vector2(s * 0.28f, -s * 0.12f));
                    p.LineTo(c + new Vector2(s * 0.28f, s * 0.34f));
                    p.Stroke();
                    break;

                case WheelItem.Skis:
                    p.BeginPath();
                    // Two crossed skis with curved tips
                    p.MoveTo(c + new Vector2(-s * 0.56f, s * 0.56f));
                    p.LineTo(c + new Vector2(s * 0.50f, -s * 0.50f));
                    p.LineTo(c + new Vector2(s * 0.62f, -s * 0.44f));
                    p.MoveTo(c + new Vector2(s * 0.56f, s * 0.56f));
                    p.LineTo(c + new Vector2(-s * 0.50f, -s * 0.50f));
                    p.LineTo(c + new Vector2(-s * 0.62f, -s * 0.44f));
                    p.Stroke();
                    break;

                case WheelItem.Snowboard:
                    p.BeginPath();
                    p.MoveTo(c + new Vector2(-s * 0.56f, s * 0.42f));
                    p.LineTo(c + new Vector2(s * 0.42f, -s * 0.56f));
                    p.LineTo(c + new Vector2(s * 0.62f, -s * 0.36f));
                    p.LineTo(c + new Vector2(-s * 0.36f, s * 0.62f));
                    p.ClosePath();
                    p.Stroke();
                    break;

                case WheelItem.Wing:
                    p.BeginPath();
                    // Paraglider canopy arc + suspension lines
                    p.Arc(c + new Vector2(0f, s * 0.20f), s * 0.80f, Angle.Degrees(210f), Angle.Degrees(330f), ArcDirection.Clockwise);
                    p.MoveTo(c + new Vector2(-s * 0.68f, -s * 0.18f));
                    p.LineTo(c + new Vector2(0f, s * 0.46f));
                    p.LineTo(c + new Vector2(s * 0.68f, -s * 0.18f));
                    p.MoveTo(c + new Vector2(0f, -s * 0.58f));
                    p.LineTo(c + new Vector2(0f, s * 0.46f));
                    p.Stroke();
                    break;

                case WheelItem.Wingsuit:
                    p.BeginPath();
                    // Delta wingsuit silhouette
                    p.MoveTo(c + new Vector2(0f, -s * 0.64f));
                    p.LineTo(c + new Vector2(s * 0.82f, s * 0.16f));
                    p.LineTo(c + new Vector2(s * 0.32f, s * 0.56f));
                    p.LineTo(c + new Vector2(0f, s * 0.24f));
                    p.LineTo(c + new Vector2(-s * 0.32f, s * 0.56f));
                    p.LineTo(c + new Vector2(-s * 0.82f, s * 0.16f));
                    p.ClosePath();
                    p.Stroke();
                    break;

                case WheelItem.Carry:
                    p.BeginPath();
                    // Backpack outline + ski diagonal
                    p.MoveTo(c + new Vector2(-s * 0.42f, -s * 0.36f));
                    p.LineTo(c + new Vector2(s * 0.42f, -s * 0.36f));
                    p.LineTo(c + new Vector2(s * 0.48f, s * 0.48f));
                    p.LineTo(c + new Vector2(-s * 0.48f, s * 0.48f));
                    p.ClosePath();
                    p.MoveTo(c + new Vector2(-s * 0.24f, -s * 0.36f));
                    p.LineTo(c + new Vector2(-s * 0.24f, -s * 0.58f));
                    p.LineTo(c + new Vector2(s * 0.24f, -s * 0.58f));
                    p.LineTo(c + new Vector2(s * 0.24f, -s * 0.36f));
                    p.Stroke();
                    break;
            }
        }

        static void Circle(Painter2D p, Vector2 c, float r)
        {
            p.BeginPath();
            p.Arc(c, r, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Stroke();
        }
    }
}
