using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Zoom and pan state for the interactive piste map, plus coordinate conversions
    /// between normalized map UV (0..1, bottom-left = south-west) and GUI viewport space.
    /// Pure math so it can be verified directly in EditMode tests.
    /// </summary>
    public struct MapViewport
    {
        public const float MinZoom = 1f;
        public const float MaxZoom = 4.5f;

        /// <summary>Current zoom factor (1 = whole map fits inside viewport).</summary>
        public float Zoom;

        /// <summary>Normalized map UV (0..1) currently centered in the viewport.</summary>
        public Vector2 CenterUv;

        public static MapViewport CreateDefault() => new()
        {
            Zoom = MinZoom,
            CenterUv = new Vector2(0.5f, 0.5f)
        };

        public void Reset()
        {
            Zoom = MinZoom;
            CenterUv = new Vector2(0.5f, 0.5f);
        }

        /// <summary>Size of the map at Zoom == 1 when letterboxed cleanly inside the viewport.</summary>
        public static Vector2 BaseSize(Rect viewport, float mapAspect)
        {
            if (viewport.width <= 0f || viewport.height <= 0f || mapAspect <= 0f) return Vector2.one;
            float viewAspect = viewport.width / viewport.height;
            if (viewAspect >= mapAspect)
                return new Vector2(viewport.height * mapAspect, viewport.height);
            return new Vector2(viewport.width, viewport.width / mapAspect);
        }

        /// <summary>Size of the map texture in viewport units at the current zoom.</summary>
        public Vector2 DrawnSize(Rect viewport, float mapAspect) => BaseSize(viewport, mapAspect) * Mathf.Clamp(Zoom, MinZoom, MaxZoom);

        /// <summary>Clamps zoom and center UV so the map never pans into empty void.</summary>
        public void Clamp(Rect viewport, float mapAspect)
        {
            Zoom = Mathf.Clamp(Zoom <= 0f ? MinZoom : Zoom, MinZoom, MaxZoom);
            var size = DrawnSize(viewport, mapAspect);

            // Half of the visible viewport expressed in normalized map UV units.
            float halfVisU = size.x > 0f ? Mathf.Min(0.5f, viewport.width * 0.5f / size.x) : 0.5f;
            float halfVisV = size.y > 0f ? Mathf.Min(0.5f, viewport.height * 0.5f / size.y) : 0.5f;

            CenterUv.x = halfVisU >= 0.5f ? 0.5f : Mathf.Clamp(CenterUv.x, halfVisU, 1f - halfVisU);
            CenterUv.y = halfVisV >= 0.5f ? 0.5f : Mathf.Clamp(CenterUv.y, halfVisV, 1f - halfVisV);
        }

        /// <summary>
        /// Draws the cached map texture at this rect in viewport-local coordinates
        /// (0, 0 = top-left of the viewport, suitable inside GUI.BeginGroup).
        /// </summary>
        public Rect ImageRectLocal(Rect viewport, float mapAspect)
        {
            var size = DrawnSize(viewport, mapAspect);
            float x = viewport.width * 0.5f - CenterUv.x * size.x;
            float y = viewport.height * 0.5f - (1f - CenterUv.y) * size.y;
            return new Rect(x, y, size.x, size.y);
        }

        /// <summary>Converts normalized map UV (0..1, bottom-left origin) to viewport-local GUI coordinates.</summary>
        public Vector2 UvToLocal(Vector2 uv, Rect viewport, float mapAspect)
        {
            var img = ImageRectLocal(viewport, mapAspect);
            return new Vector2(img.x + uv.x * img.width, img.y + (1f - uv.y) * img.height);
        }

        /// <summary>Converts viewport-local GUI coordinates to normalized map UV (0..1, bottom-left origin).</summary>
        public Vector2 LocalToUv(Vector2 localPos, Rect viewport, float mapAspect)
        {
            var img = ImageRectLocal(viewport, mapAspect);
            if (img.width <= 1e-4f || img.height <= 1e-4f) return new Vector2(0.5f, 0.5f);
            float u = (localPos.x - img.x) / img.width;
            float v = 1f - (localPos.y - img.y) / img.height;
            return new Vector2(u, v);
        }

        /// <summary>Normalized UV width per 1 viewport GUI unit (useful for consistent pixel hit-testing).</summary>
        public Vector2 UvPerUnit(Rect viewport, float mapAspect)
        {
            var size = DrawnSize(viewport, mapAspect);
            return new Vector2(size.x > 1e-4f ? 1f / size.x : 1f, size.y > 1e-4f ? 1f / size.y : 1f);
        }

        /// <summary>Zooms smoothly around a cursor position in viewport-local coordinates.</summary>
        public void ZoomAround(float factor, Vector2 localCursor, Rect viewport, float mapAspect)
        {
            if (factor <= 0f) return;
            var beforeUv = LocalToUv(localCursor, viewport, mapAspect);
            Zoom = Mathf.Clamp(Zoom * factor, MinZoom, MaxZoom);
            var size = DrawnSize(viewport, mapAspect);
            if (size.x > 1e-4f && size.y > 1e-4f)
            {
                // Keep beforeUv anchored at localCursor after zooming.
                CenterUv.x = beforeUv.x - (localCursor.x - viewport.width * 0.5f) / size.x;
                CenterUv.y = beforeUv.y + (localCursor.y - viewport.height * 0.5f) / size.y;
            }
            Clamp(viewport, mapAspect);
        }

        /// <summary>Applies a mouse scroll delta (negative delta.y = scroll up = zoom in).</summary>
        public void ApplyScroll(float scrollDeltaY, Vector2 localCursor, Rect viewport, float mapAspect)
        {
            if (Mathf.Approximately(scrollDeltaY, 0f)) return;
            float clamped = Mathf.Clamp(scrollDeltaY, -6f, 6f);
            float factor = Mathf.Pow(1.14f, -clamped);
            ZoomAround(factor, localCursor, viewport, mapAspect);
        }

        /// <summary>Pans the map by a pointer drag delta in viewport GUI units.</summary>
        public void PanBy(Vector2 localDelta, Rect viewport, float mapAspect)
        {
            var size = DrawnSize(viewport, mapAspect);
            if (size.x <= 1e-4f || size.y <= 1e-4f) return;
            CenterUv.x -= localDelta.x / size.x;
            CenterUv.y += localDelta.y / size.y;
            Clamp(viewport, mapAspect);
        }

        /// <summary>Centers the viewport on a target UV, keeping at least the given zoom level.</summary>
        public void FocusOn(Vector2 targetUv, float minZoom, Rect viewport, float mapAspect)
        {
            Zoom = Mathf.Clamp(Mathf.Max(Zoom, minZoom), MinZoom, MaxZoom);
            CenterUv = targetUv;
            Clamp(viewport, mapAspect);
        }

        /// <summary>
        /// Picks a clean round scale-bar distance in metres (e.g. 100, 200, 250, 500, 1000)
        /// and returns its width in viewport GUI units for the current zoom.
        /// </summary>
        public void ScaleBar(Rect viewport, float mapAspect, float worldWidthMetres, float targetUnits,
                             out int metres, out float barUnits)
        {
            var size = DrawnSize(viewport, mapAspect);
            float unitsPerMetre = worldWidthMetres > 1f ? size.x / worldWidthMetres : 0.1f;
            float idealMetres = unitsPerMetre > 1e-5f ? targetUnits / unitsPerMetre : 250f;

            // Snap to clean alpine map intervals.
            if (idealMetres < 75f) metres = 50;
            else if (idealMetres < 150f) metres = 100;
            else if (idealMetres < 225f) metres = 200;
            else if (idealMetres < 375f) metres = 250;
            else if (idealMetres < 750f) metres = 500;
            else metres = 1000;

            barUnits = metres * unitsPerMetre;
        }

        /// <summary>
        /// Builds a rotation matrix around a pivot in GUI design space that works reliably
        /// under a scaled GUI.matrix (unlike GUIUtility.RotateAroundPivot) and inside GUI.BeginGroup.
        /// Pass designPivot = viewport.position + localPivot.
        /// </summary>
        public static Matrix4x4 RotateMatrix(Matrix4x4 baseMatrix, Vector2 designPivot, float clockwiseDeg)
        {
            var pivot = new Vector3(designPivot.x, designPivot.y, 0f);
            return baseMatrix
                   * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, clockwiseDeg), Vector3.one)
                   * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
        }
    }
}
