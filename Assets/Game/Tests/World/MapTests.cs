using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class MapViewportTests
    {
        static readonly Rect View = new(0f, 0f, 960f, 700f);
        const float Aspect = 1.3768f;

        [Test]
        public void UvAndLocalCoordinatesRoundTripAcrossZoomLevels()
        {
            var vp = MapViewport.CreateDefault();
            var sample = new Vector2(0.32f, 0.74f);
            foreach (float z in new[] { 1f, 1.8f, 3.2f, 4.5f })
            {
                vp.FocusOn(new Vector2(0.42f, 0.58f), z, View, Aspect);
                var local = vp.UvToLocal(sample, View, Aspect);
                var back = vp.LocalToUv(local, View, Aspect);
                Assert.AreEqual(sample.x, back.x, 1e-4f, $"zoom {z}");
                Assert.AreEqual(sample.y, back.y, 1e-4f, $"zoom {z}");
            }
        }

        [Test]
        public void ZoomAroundKeepsCursorPointAnchored()
        {
            var vp = MapViewport.CreateDefault();
            vp.FocusOn(new Vector2(0.5f, 0.5f), 2.0f, View, Aspect);
            var cursor = new Vector2(610f, 280f);
            var before = vp.LocalToUv(cursor, View, Aspect);

            vp.ApplyScroll(-2f, cursor, View, Aspect);
            var after = vp.LocalToUv(cursor, View, Aspect);

            Assert.Greater(vp.Zoom, 2.0f);
            Assert.AreEqual(before.x, after.x, 1e-3f);
            Assert.AreEqual(before.y, after.y, 1e-3f);
        }

        [Test]
        public void PanAndZoomStayClampedWithinMapBounds()
        {
            var vp = MapViewport.CreateDefault();
            vp.ZoomAround(100f, new Vector2(480f, 350f), View, Aspect);
            Assert.AreEqual(MapViewport.MaxZoom, vp.Zoom, 1e-4f);

            vp.PanBy(new Vector2(99999f, -99999f), View, Aspect);
            var img = vp.ImageRectLocal(View, Aspect);
            Assert.LessOrEqual(img.xMin, 0.01f);
            Assert.GreaterOrEqual(img.yMax, View.height - 0.01f);

            vp.PanBy(new Vector2(-99999f, 99999f), View, Aspect);
            img = vp.ImageRectLocal(View, Aspect);
            Assert.GreaterOrEqual(img.xMax, View.width - 0.01f);
            Assert.LessOrEqual(img.yMin, 0.01f);

            vp.ZoomAround(0.01f, new Vector2(480f, 350f), View, Aspect);
            Assert.AreEqual(MapViewport.MinZoom, vp.Zoom, 1e-4f);
            Assert.AreEqual(0.5f, vp.CenterUv.x, 1e-4f);
            Assert.AreEqual(0.5f, vp.CenterUv.y, 1e-4f);
        }

        [Test]
        public void ScaleBarChoosesCleanMetreIntervals()
        {
            var vp = MapViewport.CreateDefault();
            vp.ScaleBar(View, Aspect, 3508f, 110f, out int m1, out float px1);
            CollectionAssert.Contains(new[] { 50, 100, 200, 250, 500, 1000 }, m1);
            Assert.Greater(px1, 20f);

            vp.ZoomAround(3.5f, new Vector2(480f, 350f), View, Aspect);
            vp.ScaleBar(View, Aspect, 3508f, 110f, out int m2, out float px2);
            CollectionAssert.Contains(new[] { 50, 100, 200, 250, 500, 1000 }, m2);
            Assert.Less(m2, m1);
            Assert.Greater(px2, 20f);
        }

        [Test]
        public void RotateMatrixRotatesHeadingClockwiseUnderScaledGui()
        {
            float scale = 0.65f;
            var baseMat = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var pivot = new Vector2(300f, 200f);

            var rot = MapViewport.RotateMatrix(baseMat, pivot, 90f);
            var pivoted = rot.MultiplyPoint3x4(new Vector3(pivot.x, pivot.y, 0f));
            Assert.AreEqual(pivot.x * scale, pivoted.x, 1e-3f);
            Assert.AreEqual(pivot.y * scale, pivoted.y, 1e-3f);

            // An upward arrow tip (0, -20 in GUI) rotated +90 deg clockwise points right (+20, 0 = East).
            var tip = rot.MultiplyPoint3x4(new Vector3(pivot.x, pivot.y - 20f, 0f));
            Assert.AreEqual((pivot.x + 20f) * scale, tip.x, 1e-3f);
            Assert.AreEqual(pivot.y * scale, tip.y, 1e-3f);
        }

        [Test]
        public void ProceduralIconsAreCachedAndNonEmpty()
        {
            var arrowA = MapIcons.PlayerArrow;
            var arrowB = MapIcons.PlayerArrow;
            Assert.IsNotNull(arrowA);
            Assert.AreSame(arrowA, arrowB);

            foreach (LiftKind kind in System.Enum.GetValues(typeof(LiftKind)))
            {
                var tex = MapIcons.ForLift(kind);
                Assert.IsNotNull(tex, kind.ToString());
                Assert.IsTrue(HasVisiblePixels(tex), kind.ToString());
            }

            foreach (MapLandmarkKind kind in System.Enum.GetValues(typeof(MapLandmarkKind)))
            {
                var tex = MapIcons.ForLandmark(kind);
                Assert.IsNotNull(tex, kind.ToString());
                Assert.IsTrue(HasVisiblePixels(tex), kind.ToString());
            }

            Assert.IsTrue(HasVisiblePixels(MapIcons.Compass));
            Assert.IsTrue(HasVisiblePixels(MapIcons.Circle));
            Assert.IsTrue(HasVisiblePixels(MapIcons.Ring));
        }

        static bool HasVisiblePixels(Texture2D tex)
        {
            var pixels = tex.GetPixels32();
            int opaque = 0;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a > 128) opaque++;
            return opaque > 20 && opaque < pixels.Length;
        }
    }

    [TestFixture(MapId.Zirve)]
    public class MapTests
    {
        readonly MapId id;
        public MapTests(MapId id) => this.id = id;

        [SetUp]
        public void UseMap() => MountainShape.Use(id);

        [OneTimeTearDown]
        public void Restore() => MountainShape.Use(MapId.Zirve);

        [Test]
        public void FromMapInvertsToMap()
        {
            var p = MountainShape.Map.Village;
            var uv = MapData.ToMap(new Vector3(p.x, 0f, p.y));
            var back = MapData.FromMap(uv);
            Assert.AreEqual(p.x, back.x, 1e-2f);
            Assert.AreEqual(p.y, back.y, 1e-2f);
        }

        [Test]
        public void CatalogCapturesEveryPisteLiftTowerAndVillageLandmark()
        {
            var catalog = MapCatalog.Build();
            Assert.AreEqual(id, catalog.Id);
            Assert.AreEqual(MountainShape.Pistes.Length, catalog.Pistes.Length);
            Assert.AreEqual(MountainShape.Lifts.Length, catalog.Lifts.Length);
            Assert.AreEqual(catalog.Pistes.Length,
                            catalog.BlueCount + catalog.RedCount + catalog.BlackCount + catalog.ParkCount + catalog.RoadCount);
            Assert.Greater(catalog.MaxAltitude, catalog.MinAltitude + 100);

            foreach (var piste in catalog.Pistes)
            {
                Assert.Greater(piste.LengthMetres, 50f, piste.Name);
                Assert.Greater(piste.DropMetres, 5f, piste.Name);
                Assert.That(piste.StationIndex, Is.InRange(1, Stations.FirstLift - 1), piste.Name);
                Assert.That(piste.LabelUv.x, Is.InRange(0f, 1f), piste.Name);
                Assert.That(piste.LabelUv.y, Is.InRange(0f, 1f), piste.Name);
                Assert.That(piste.LabelAngleDeg, Is.InRange(-55f, 55f), piste.Name);
                Assert.IsNotEmpty(piste.GradeLabel, piste.Name);
                Assert.IsNotEmpty(piste.LengthText, piste.Name);
                Assert.IsNotEmpty(piste.DropText, piste.Name);
            }

            foreach (var lift in catalog.Lifts)
            {
                Assert.GreaterOrEqual(lift.TowerCount, 1, lift.Name);
                Assert.Greater(lift.RiseMetres, 2f, lift.Name);
                Assert.Greater(lift.LengthMetres, 50f, lift.Name);
                Assert.That(lift.StationIndex, Is.InRange(Stations.FirstLift, Stations.VillageIndex - 1), lift.Name);
                foreach (var tower in lift.TowerUvs)
                {
                    Assert.That(tower.x, Is.InRange(0f, 1f), lift.Name);
                    Assert.That(tower.y, Is.InRange(0f, 1f), lift.Name);
                }
            }

            bool hasVillage = false, hasCasino = false, hasCafe = false, hasHeliDrop = false;
            Vector2 casinoUv = default, cafeUv = default;
            foreach (var lm in catalog.Landmarks)
            {
                Assert.That(lm.Uv.x, Is.InRange(0f, 1f), lm.Name);
                Assert.That(lm.Uv.y, Is.InRange(0f, 1f), lm.Name);
                if (lm.Kind == MapLandmarkKind.Village) hasVillage = true;
                if (lm.Kind == MapLandmarkKind.Casino) { hasCasino = true; casinoUv = lm.Uv; }
                if (lm.Kind == MapLandmarkKind.Cafe) { hasCafe = true; cafeUv = lm.Uv; }
                if (lm.Kind == MapLandmarkKind.HeliDrop) hasHeliDrop = true;
            }
            Assert.IsTrue(hasVillage, "village landmark missing");
            Assert.IsTrue(hasCasino, "casino landmark missing");
            Assert.IsTrue(hasCafe, "cafe landmark missing");
            Assert.IsTrue(hasHeliDrop, "heli drop landmark missing");
            Assert.Greater(Vector2.Distance(casinoUv, cafeUv), 0.005f, "casino and cafe should sit on opposite sides of the street");
        }

        [Test]
        public void HoverDetectsLandmarksLiftsAndPistesWithTeleportTargets()
        {
            var catalog = MapCatalog.Build();
            var view = new Rect(0f, 0f, 960f, 700f);
            float aspect = MapData.Aspect;
            var vp = MapViewport.CreateDefault();

            // Outside viewport returns no hover.
            Assert.IsFalse(catalog.FindHover(new Vector2(-10f, 10f), view, aspect, vp).Valid);

            // Hovering directly on Casino, Cafe, Village and HeliDrop landmarks.
            for (int i = 0; i < catalog.Landmarks.Length; i++)
            {
                var lm = catalog.Landmarks[i];
                var pos = catalog.LandmarkLocalPosition(i, view, aspect, vp);
                var hit = catalog.FindHover(pos, view, aspect, vp);
                Assert.IsTrue(hit.Valid, lm.Name);
                Assert.AreEqual(MapHoverKind.Landmark, hit.Kind, lm.Name);
                Assert.IsTrue(hit.CanTeleport, lm.Name);          // the heli drop too, since it became a place
            }

            // Hovering on a zoomed-in lift bottom station finds a lift.
            var firstLift = catalog.Lifts[0];
            vp.FocusOn(firstLift.BottomUv, 2.8f, view, aspect);
            var liftPos = vp.UvToLocal(firstLift.BottomUv, view, aspect);
            var liftHit = catalog.FindHover(liftPos, view, aspect, vp);
            Assert.IsTrue(liftHit.Valid);
            Assert.AreEqual(MapHoverKind.Lift, liftHit.Kind);
            Assert.IsTrue(liftHit.CanTeleport);
            Assert.AreEqual(firstLift.StationIndex, liftHit.StationIndex);

            // Hovering on a zoomed-in piste midpoint finds a piste with length and drop info.
            var firstPiste = catalog.Pistes[0];
            vp.FocusOn(firstPiste.LabelUv, 3.0f, view, aspect);
            var pistePos = vp.UvToLocal(firstPiste.LabelUv, view, aspect);
            var pisteHit = catalog.FindHover(pistePos, view, aspect, vp);
            Assert.IsTrue(pisteHit.Valid);
            Assert.AreEqual(MapHoverKind.Piste, pisteHit.Kind);
            Assert.IsTrue(pisteHit.CanTeleport);
            Assert.AreEqual(firstPiste.StationIndex, pisteHit.StationIndex);
            Assert.IsNotEmpty(pisteHit.Metric1Value);
            Assert.IsNotEmpty(pisteHit.Metric2Value);
        }

        [Test]
        public void PaintedResortMapHasShadedReliefForestsAndColouredPistes()
        {
            const int w = 110, h = 80;
            var pixels = MapData.Paint(w, h);
            Assert.AreEqual(w * h, pixels.Length);

            float minLum = 1f, maxLum = 0f;
            int forestLike = 0, redPisteLike = 0, bluePisteLike = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                Assert.AreEqual(1f, c.a, 1e-3f);
                float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                if (lum < minLum) minLum = lum;
                if (lum > maxLum) maxLum = lum;
                if (c.g > c.r + 0.05f && c.g > c.b + 0.02f) forestLike++;
                if (c.r > 0.65f && c.g < 0.35f && c.b < 0.35f) redPisteLike++;
                if (c.b > 0.65f && c.r < 0.35f) bluePisteLike++;
            }

            Assert.Greater(maxLum - minLum, 0.25f, "relief shading should span light and shadow");
            Assert.Greater(forestLike, 20, "treeline forests should appear on the map");
            Assert.Greater(redPisteLike, 5, "red pistes should be visibly painted");
            Assert.Greater(bluePisteLike, 5, "blue pistes should be visibly painted");
        }

        [Test]
        public void OverviewIconsAndLabelsDoNotOverlap()
        {
            var catalog = MapCatalog.Build();
            var view = new Rect(0f, 0f, 1280f, 840f);
            float aspect = MapData.Aspect;
            var vp = MapViewport.CreateDefault();
            catalog.EnsureLayout(view, aspect, vp);

            var boxes = new System.Collections.Generic.List<(string name, MapObb obb)>();

            for (int i = 0; i < catalog.Landmarks.Length; i++)
            {
                var lm = catalog.Landmarks[i];
                var pos = catalog.LandmarkLocalPosition(i, view, aspect, vp);
                bool major = lm.Kind is MapLandmarkKind.Summit or MapLandmarkKind.Village or MapLandmarkKind.HeliDrop;
                float size = major ? 26f : 22f;
                boxes.Add(($"LandmarkIcon:{lm.Name}", new MapObb(pos, size, size, 0f)));
            }

            for (int l = 0; l < catalog.Lifts.Length; l++)
            {
                var bot = catalog.LiftLocalPosition(l, view, aspect, vp);
                boxes.Add(($"LiftIcon:{catalog.Lifts[l].Name}", new MapObb(bot, 19f, 19f, 0f)));
            }

            for (int i = 0; i < catalog.LandmarkLabels.Length; i++)
            {
                var p = catalog.LandmarkLabels[i];
                if (p.Visible)
                    boxes.Add(($"LandmarkLabel:{catalog.Landmarks[i].ShortLabel}", new MapObb(p.Center, p.Width, p.Height, p.AngleDeg)));
            }

            for (int l = 0; l < catalog.LiftLabels.Length; l++)
            {
                var p = catalog.LiftLabels[l];
                if (p.Visible)
                    boxes.Add(($"LiftLabel:{catalog.Lifts[l].Name}", new MapObb(p.Center, p.Width, p.Height, p.AngleDeg)));
            }

            for (int i = 0; i < catalog.PisteLabels.Length; i++)
            {
                var p = catalog.PisteLabels[i];
                if (p.Visible)
                    boxes.Add(($"PisteLabel:{catalog.Pistes[i].Name}", new MapObb(p.Center, p.Width, p.Height, p.AngleDeg)));
            }

            for (int a = 0; a < boxes.Count; a++)
            for (int b = a + 1; b < boxes.Count; b++)
            {
                Assert.IsFalse(MapObb.Overlaps(boxes[a].obb, boxes[b].obb),
                               $"{id} map elements overlap: {boxes[a].name} and {boxes[b].name}");
            }
        }

        [Test]
        public void PistesVaryWidthRealisticallyWithinIndexedBounds()
        {
            bool sawVariation = false;
            foreach (var piste in MountainShape.Pistes)
            {
                Assert.AreEqual(piste.HalfWidth, piste.HalfWidthAt(0f), 1e-3f, $"{piste.Name} keeps nominal width at summit start");
                float minW = float.MaxValue, maxW = 0f;
                for (float s = 0f; s <= piste.Length; s += 20f)
                {
                    float w = piste.HalfWidthAt(s);
                    Assert.Greater(w, piste.HalfWidth * 0.8f, piste.Name);
                    Assert.LessOrEqual(w, piste.MaxHalfWidth + 1e-3f, piste.Name);
                    if (w < minW) minW = w;
                    if (w > maxW) maxW = w;
                }
                if (piste.Grade != Grade.Park && piste.Length > 300f && maxW - minW > 2f)
                    sawVariation = true;
            }
            Assert.IsTrue(sawVariation, $"{id}: expected pistes to vary naturally in width along their length");
        }
    }
}
