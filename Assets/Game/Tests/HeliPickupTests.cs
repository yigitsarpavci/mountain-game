using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    [TestFixture(MapId.Zirve)]
    public class HeliPickupTests
    {
        readonly MapId id;
        public HeliPickupTests(MapId id) => this.id = id;

        GameObject riderGo, heliGo, craftGo;
        RiderMotor rider;
        HeliSki heli;

        [SetUp]
        public void Setup()
        {
            MountainShape.Use(id);
            riderGo = new GameObject("TestRider");
            riderGo.AddComponent<Rigidbody>();
            var cap = riderGo.AddComponent<CapsuleCollider>();
            cap.height = 1.8f;
            cap.radius = 0.35f;
            riderGo.AddComponent<KeyboardInputReader>();
            rider = riderGo.AddComponent<RiderMotor>();
            typeof(RiderMotor).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(rider, null);

            craftGo = new GameObject("TestCraft");
            heliGo = new GameObject("TestHeli");
            heli = heliGo.AddComponent<HeliSki>();
            heli.rider = rider;
            heli.craft = craftGo.transform;
            var (pad, drop) = HeliSki.Ends();
            craftGo.transform.SetPositionAndRotation(pad, Quaternion.LookRotation(new Vector3(drop.x - pad.x, 0f, drop.z - pad.z)));
        }

        [TearDown]
        public void Teardown()
        {
            if (heliGo) Object.DestroyImmediate(heliGo);
            if (craftGo) Object.DestroyImmediate(craftGo);
            if (riderGo) Object.DestroyImmediate(riderGo);
        }

        void PlaceRiderAtPickup(int index, Vector2 extraOffset = default, bool onSkis = true)
        {
            var pk = MountainShape.Map.Heli.Pickups[index];
            var xz = pk.At + extraOffset;
            var pos = MountainShape.OnSnow(xz) + Vector3.up * 0.05f;
            rider.PlaceAt(pos, 0f);
            if (onSkis) rider.PutOnSkis();
        }

        [Test]
        public void PickupLandingPose_IsFlatInsidePadAndClearsMastAndSign()
        {
            var map = MountainShape.Map;
            var hm = map.Heli;
            Assert.GreaterOrEqual(hm.Pickups.Length, 2);

            for (int i = 0; i < hm.Pickups.Length; i++)
            {
                var pk = hm.Pickups[i];
                var spot = hm.PickupLandingSpot(i);
                var (pos, rot) = HeliSki.PickupLandingPose(pk);

                float distFromCenter = Vector2.Distance(spot, pk.At);
                Assert.Less(distFromCenter, HeliMountain.PickupPadRadius, $"{pk.Name} landing centre must sit inside flat pad");
                Assert.Greater(distFromCenter, 5.35f, $"{pk.Name} main rotor (5.35 m) must clear the centre flag mast");

                var signAt = pk.At + new Vector2(3.2f, 0f);
                Assert.Greater(Vector2.Distance(spot, signAt), 6.0f, $"{pk.Name} rotor must clear the east HELİ NOKTASI sign");

                float groundY = MountainShape.Height(spot.x, spot.y);
                Assert.AreEqual(pk.FloorY, groundY, 0.1f, $"{pk.Name} landing ground should match pad floor");
                Assert.AreEqual(groundY + 0.42f, pos.y, 0.02f, $"{pk.Name} skids should sit at pad height");
                Assert.Less(map.EdgeDistance(spot.x, spot.y), map.Boundary - 5f, $"{pk.Name} landing must be inside boundary");

                // Both open side doors (1.65 m left/right) sit on the flat pad.
                foreach (float side in new[] { -1f, 1f })
                {
                    var door = pos + rot * new Vector3(side * 1.65f, 0f, 0.05f);
                    Assert.AreEqual(pk.FloorY, MountainShape.Height(door.x, door.z), 0.15f, $"{pk.Name} door side {side} must be flat");
                }
            }
        }

        [TestCase(60f, 65f)]
        [TestCase(-75f, 85f)]
        public void InboundAndPickupRoutes_ClearTerrainOnBothDestinations(float bulge, float height)
        {
            var hm = MountainShape.Map.Heli;
            var (basePad, summitDrop) = HeliSki.Ends();

            for (int i = 0; i < hm.Pickups.Length; i++)
            {
                var land = HeliSki.PickupLandingPose(hm.Pickups[i]).position;

                var inbound = HeliSki.InboundRoute(basePad, i, bulge, height);
                Assert.Less(Vector3.Distance(inbound.PointAt(0f), basePad), 0.1f);
                Assert.Less(Vector3.Distance(inbound.PointAt(inbound.Length), land), 0.1f);
                AssertRouteClearsTerrain(inbound, $"{id} inbound->{i}");

                var toBase = HeliSki.PickupRoute(i, HeliSki.Destination.Base, bulge, height);
                Assert.Less(Vector3.Distance(toBase.PointAt(0f), land), 0.1f);
                Assert.Less(Vector3.Distance(toBase.PointAt(toBase.Length), basePad), 0.1f);
                AssertRouteClearsTerrain(toBase, $"{id} pickup {i}->Base");

                var toSummit = HeliSki.PickupRoute(i, HeliSki.Destination.Summit, bulge, height);
                Assert.Less(Vector3.Distance(toSummit.PointAt(0f), land), 0.1f);
                Assert.Less(Vector3.Distance(toSummit.PointAt(toSummit.Length), summitDrop), 0.1f);
                AssertRouteClearsTerrain(toSummit, $"{id} pickup {i}->Summit");
            }
        }

        static void AssertRouteClearsTerrain(LiftPath route, string label)
        {
            for (float s = 8f; s < route.Length - 8f; s += 5f)
            {
                var p = route.PointAt(s);
                Assert.Greater(p.y, MountainShape.Height(p.x, p.z) + 0.2f, $"{label} clipped terrain at s={s:F0}");
            }
        }

        [Test]
        public void PickupPrompts_ParseCleanlyAndCacheWithoutReallocation()
        {
            // Away from any pickup pad: no prompt, F is free.
            rider.PlaceAt(MountainShape.OnSnow(MountainShape.Map.Village) + Vector3.up * 0.1f, 0f);
            Assert.AreEqual(-1, heli.NearestCallablePickup());
            Assert.AreEqual("", heli.Prompt);
            Assert.IsFalse(heli.WantsF);

            // At pickup pad on skis: callable, F keycap present, cached string reference reused.
            PlaceRiderAtPickup(0, new Vector2(1.5f, 0f), onSkis: true);
            Assert.AreEqual(0, heli.NearestCallablePickup());
            Assert.IsTrue(heli.WantsF);
            string p1 = heli.Prompt;
            string p2 = heli.Prompt;
            Assert.IsTrue(ReferenceEquals(p1, p2), "Pickup call prompt must be cached to avoid per-frame allocations");
            StringAssert.Contains(MountainShape.Map.Heli.Pickups[0].Name, p1);
            CollectionAssert.AreEqual(new[] { "F" }, KeysOf(p1));

            // Passing through fast (> 5 m/s) should not trigger the call prompt.
            rider.Body.linearVelocity = new Vector3(8f, 0f, 0f);
            Assert.AreEqual(-1, heli.NearestCallablePickup());
            Assert.AreEqual("", heli.Prompt);
            rider.Body.linearVelocity = Vector3.zero;

            // Inbound prompt parses Z keycap.
            Assert.IsTrue(heli.CallPickup(0));
            Assert.AreEqual(HeliSki.PromptInbound, heli.Prompt);
            CollectionAssert.AreEqual(new[] { "Z" }, KeysOf(heli.Prompt));
            Assert.IsTrue(heli.WantsF);

            // Landed waiting prompt parses F (heli base) and Z (summit drop).
            Assert.IsTrue(heli.LandPickupNow());
            Assert.AreEqual(HeliSki.PromptChooseDestination, heli.Prompt);
            CollectionAssert.AreEqual(new[] { "F", "Z" }, KeysOf(heli.Prompt));
            Assert.IsTrue(heli.WantsF);
        }

        [Test]
        public void CallPickup_FliesInAndLandsAtPickupPad()
        {
            PlaceRiderAtPickup(0, new Vector2(2f, 0f), onSkis: true);
            var expectedLand = HeliSki.PickupLandingPose(MountainShape.Map.Heli.Pickups[0]).position;

            Assert.IsTrue(heli.CallPickup(0));
            Assert.IsTrue(heli.InboundToPickup);
            Assert.IsFalse(heli.Flying);
            Assert.AreEqual(0, heli.ActivePickupIndex);

            for (int step = 0; step < 1200 && heli.InboundToPickup; step++)
                heli.StepInboundAndHome(0.1f, hurry: false);

            Assert.IsTrue(heli.WaitingAtPickup, "Helicopter should reach WaitingPickup after inbound flight");
            Assert.Less(Vector3.Distance(craftGo.transform.position, expectedLand), 0.1f, "Helicopter should land on the pickup pad");
        }

        [Test]
        public void BoardPickup_ToBase_FliesHomeDisembarksOnSnowAndParksReady()
        {
            PlaceRiderAtPickup(0, new Vector2(2f, 0f), onSkis: true);
            var (basePad, _) = HeliSki.Ends();

            Assert.IsTrue(heli.CallPickup(0));
            Assert.IsTrue(heli.LandPickupNow());
            Assert.IsTrue(heli.BoardPickup(HeliSki.Destination.Base));
            Assert.IsTrue(heli.Flying);
            Assert.AreEqual(HeliSki.Destination.Base, heli.FlightDestination);
            Assert.IsTrue(rider.Carried);

            bool sawBoarding = false, sawSpool = false, sawOut = false, sawDisembark = false;
            for (int step = 0; step < 5000 && heli.Flying; step++)
            {
                if (heli.Stage == 1) sawBoarding = true;
                else if (heli.Stage == 2) sawSpool = true;
                else if (heli.Stage == 3) sawOut = true;
                else if (heli.Stage == 4) sawDisembark = true;
                heli.StepFixed(0.05f);
                heli.StepInboundAndHome(0.05f);
            }

            Assert.IsTrue(sawBoarding && sawSpool && sawOut && sawDisembark, "Should run through Boarding, Spooling, Out, and Disembark");
            Assert.IsFalse(heli.Flying);
            Assert.IsTrue(heli.IsParked, "After flying back to heli base, craft should park immediately on the base pad");
            Assert.IsFalse(rider.Carried);
            Assert.IsTrue(rider.Body.useGravity);

            float distToBase = Vector2.Distance(new Vector2(rider.transform.position.x, rider.transform.position.z), MountainShape.Map.Helipad);
            Assert.Less(distToBase, 8f, "Rider should disembark on the heli base apron");
            float snowY = MountainShape.Height(rider.transform.position.x, rider.transform.position.z);
            Assert.AreEqual(snowY, rider.transform.position.y, 0.35f, "Rider should be placed cleanly on the snow");
            Assert.IsTrue(InteractionSystem.HeliReady(heli, basePad), "Helicopter should be immediately boardable again at base");
        }

        [Test]
        public void BoardPickup_ToSummit_FliesToDropDisembarksOnSkisAndReturnsHome()
        {
            PlaceRiderAtPickup(1, new Vector2(2f, 0f), onSkis: false);
            var (basePad, _) = HeliSki.Ends();

            Assert.IsTrue(heli.CallPickup(1));
            Assert.IsTrue(heli.LandPickupNow());
            Assert.IsTrue(heli.BoardPickup(HeliSki.Destination.Summit));
            Assert.AreEqual(HeliSki.Destination.Summit, heli.FlightDestination);

            for (int step = 0; step < 5000 && heli.Flying; step++)
            {
                heli.StepFixed(0.05f);
                heli.StepInboundAndHome(0.05f);
            }

            Assert.IsFalse(heli.Flying);
            Assert.IsFalse(rider.Carried);
            Assert.AreEqual(MoveKind.Ski, rider.Kind, "Summit drop should put skis on the rider");
            float distToDrop = Vector2.Distance(new Vector2(rider.transform.position.x, rider.transform.position.z), MountainShape.Map.HeliDrop);
            Assert.Less(distToDrop, 10f, "Rider should be dropped at the summit landing spot");
            float snowY = MountainShape.Height(rider.transform.position.x, rider.transform.position.z);
            Assert.AreEqual(snowY, rider.transform.position.y, 0.35f, "Rider should be placed on the snow");

            Assert.IsFalse(heli.IsParked, "After summit drop, helicopter should fly back home to base");
            for (int step = 0; step < 2000 && !heli.IsParked; step++)
                heli.StepInboundAndHome(0.1f);

            Assert.IsTrue(heli.IsParked, "Helicopter should finish returning home to base pad");
            Assert.Less(Vector3.Distance(craftGo.transform.position, basePad), 0.2f);
        }

        [Test]
        public void LeavingPickupBasin_AbortsInboundAndWaitingAndReturnsHome()
        {
            var (basePad, _) = HeliSki.Ends();
            PlaceRiderAtPickup(0, Vector2.zero, onSkis: true);
            Assert.IsTrue(heli.CallPickup(0));

            // Advance part way inbound, then move rider far away from the basin.
            for (int i = 0; i < 40; i++) heli.StepInboundAndHome(0.1f);
            Assert.IsTrue(heli.InboundToPickup);

            rider.PlaceAt(MountainShape.OnSnow(MountainShape.Map.Village) + Vector3.up * 0.1f, 0f);
            heli.StepInboundAndHome(0.1f);
            Assert.IsFalse(heli.InboundToPickup, "Leaving basin should abort inbound pickup");

            for (int i = 0; i < 2000 && !heli.IsParked; i++) heli.StepInboundAndHome(0.1f);
            Assert.IsTrue(heli.IsParked);
            Assert.Less(Vector3.Distance(craftGo.transform.position, basePad), 0.2f);

            // Repeat while already landed and waiting on the pad.
            PlaceRiderAtPickup(1, Vector2.zero, onSkis: true);
            Assert.IsTrue(heli.CallPickup(1));
            Assert.IsTrue(heli.LandPickupNow());
            Assert.IsTrue(heli.WaitingAtPickup);

            rider.PlaceAt(MountainShape.OnSnow(MountainShape.Map.Village) + Vector3.up * 0.1f, 0f);
            heli.StepInboundAndHome(0.1f);
            Assert.IsFalse(heli.WaitingAtPickup, "Leaving basin should release waiting helicopter");

            for (int i = 0; i < 2000 && !heli.IsParked; i++) heli.StepInboundAndHome(0.1f);
            Assert.IsTrue(heli.IsParked);
            Assert.Less(Vector3.Distance(craftGo.transform.position, basePad), 0.2f);
        }

        [Test]
        public void CallingPickupWhileReturningHome_DivertsDirectlyToPad()
        {
            // Fly to summit drop and finish so the craft is in State.Home heading back to base.
            PlaceRiderAtPickup(0, Vector2.zero, onSkis: true);
            Assert.IsTrue(heli.CallPickup(0));
            Assert.IsTrue(heli.LandPickupNow());
            Assert.IsTrue(heli.BoardPickup(HeliSki.Destination.Summit));
            heli.SkipToDrop();
            for (int i = 0; i < 400 && heli.Flying; i++) heli.StepFixed(0.05f);
            Assert.IsFalse(heli.Flying);
            Assert.IsFalse(heli.IsParked);

            // Advance a little way home, then stand on pickup pad 1 and call the heli mid-return.
            for (int i = 0; i < 15; i++) heli.StepInboundAndHome(0.1f);
            PlaceRiderAtPickup(1, Vector2.zero, onSkis: true);
            Assert.AreEqual(1, heli.NearestCallablePickup());
            Assert.IsTrue(heli.CallPickup(1), "Should divert a returning helicopter directly to the pickup pad");
            Assert.IsTrue(heli.InboundToPickup);

            var expectedLand = HeliSki.PickupLandingPose(MountainShape.Map.Heli.Pickups[1]).position;
            for (int i = 0; i < 1500 && heli.InboundToPickup; i++) heli.StepInboundAndHome(0.1f);
            Assert.IsTrue(heli.WaitingAtPickup);
            Assert.Less(Vector3.Distance(craftGo.transform.position, expectedLand), 0.1f);
        }

        [Test]
        public void CancellingPickupFlightMidWay_ReturnsCraftToBasePadNotPickupPad()
        {
            var (basePad, _) = HeliSki.Ends();
            PlaceRiderAtPickup(0, Vector2.zero, onSkis: true);
            Assert.IsTrue(heli.CallPickup(0));
            Assert.IsTrue(heli.LandPickupNow());
            Assert.IsTrue(heli.BoardPickup(HeliSki.Destination.Summit));

            // Advance into cruise, then simulate pressing R / station key (EndCarry).
            for (int i = 0; i < 200 && heli.Stage < 3; i++)
            {
                heli.StepFixed(0.05f);
                heli.StepInboundAndHome(0.05f);
            }
            Assert.AreEqual(3, heli.Stage);
            rider.EndCarry();
            heli.StepFixed(0.05f);
            Assert.IsFalse(heli.Flying);

            for (int i = 0; i < 2000 && !heli.IsParked; i++) heli.StepInboundAndHome(0.1f);
            Assert.IsTrue(heli.IsParked);
            Assert.Less(Vector3.Distance(craftGo.transform.position, basePad), 0.2f, "Aborted pickup flight must return to base pad, not pickup pad");
        }

        static List<string> KeysOf(string prompt)
        {
            var keys = new List<string>();
            foreach (var line in PrototypeHud.Parse(prompt))
                if (line.Keys != null) keys.AddRange(line.Keys);
            return keys;
        }
    }
}
