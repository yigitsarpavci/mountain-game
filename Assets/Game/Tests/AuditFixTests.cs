using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class AuditFixTests
    {
        static void InvokeNonPublic(object target, string methodName, params object[] args)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Expected private method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, args);
        }

        [Test]
        public void Score_PersistsAcrossRiderMotorInstances_AndResetsOnlyOnResetScore()
        {
            var goA = new GameObject("RiderA");
            var goB = new GameObject("RiderB");
            RiderMotor riderA = null, riderB = null;
            try
            {
                riderA = goA.AddComponent<RiderMotor>();
                riderA.ResetScore();
                Assert.AreEqual(0, riderA.Score);

                InvokeNonPublic(riderA, "Award", new TrickResult("360", 350));
                Assert.AreEqual(350, riderA.Score);

                // Simulate map switch: old RiderMotor destroyed, new one created.
                Object.DestroyImmediate(goA);
                goA = null;
                riderA = null;

                riderB = goB.AddComponent<RiderMotor>();
                Assert.AreEqual(350, riderB.Score, "Score should persist when switching maps.");

                // Explicit new game resets score.
                riderB.ResetScore();
                Assert.AreEqual(0, riderB.Score);
            }
            finally
            {
                if (riderB) riderB.ResetScore();
                else if (riderA) riderA.ResetScore();
                if (goA) Object.DestroyImmediate(goA);
                if (goB) Object.DestroyImmediate(goB);
            }
        }

        [Test]
        public void KeyboardInputReader_BlocksLatchedInputs_WhenHelpOverlayIsOpen()
        {
            var hudGo = new GameObject("Hud");
            var readerGo = new GameObject("Reader");
            try
            {
                var hud = hudGo.AddComponent<PrototypeHud>();
                var reader = readerGo.AddComponent<KeyboardInputReader>();

                var jumpField = typeof(KeyboardInputReader).GetField("jump", BindingFlags.Instance | BindingFlags.NonPublic);
                var stationField = typeof(KeyboardInputReader).GetField("station", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(jumpField);
                Assert.IsNotNull(stationField);

                InvokeNonPublic(hud, "SetHelp", true);
                Assert.IsTrue(PrototypeHud.HelpOpen);

                jumpField.SetValue(reader, true);
                stationField.SetValue(reader, 3);
                var input = reader.Consume();

                Assert.IsFalse(input.JumpPressed);
                Assert.AreEqual(0, input.StationPressed);
                Assert.IsFalse((bool)jumpField.GetValue(reader), "Latched jump should be cleared while help is open.");
                Assert.AreEqual(0, (int)stationField.GetValue(reader), "Latched station should be cleared while help is open.");
            }
            finally
            {
                if (hudGo)
                {
                    InvokeNonPublic(hudGo.GetComponent<PrototypeHud>(), "SetHelp", false);
                    Object.DestroyImmediate(hudGo);
                }
                if (readerGo) Object.DestroyImmediate(readerGo);
            }
        }

        [Test]
        public void StandUp_StepsForwardFromBench_SidewaysFromCafe_BackwardFromCasino()
        {
            var go = new GameObject("Rider");
            try
            {
                var rider = go.AddComponent<RiderMotor>();
                InvokeNonPublic(rider, "Awake");
                var seatPos = new Vector3(10f, 0f, 20f);

                // Bench / fire-pit chair: step forward (+z when heading = 0).
                rider.SitDown(seatPos, 0f, RiderMotor.StandUpOffsetFor(PlaceKind.Seat));
                rider.StandUp();
                Assert.Greater(rider.transform.position.z, seatPos.z + 0.3f);

                // Cafe chair: step sideways (+x when heading = 0), clear of both backrest and table.
                rider.SitDown(seatPos, 0f, RiderMotor.StandUpOffsetFor(PlaceKind.CafeSeat));
                rider.StandUp();
                Assert.Greater(rider.transform.position.x, seatPos.x + 0.3f);
                Assert.AreEqual(seatPos.z, rider.transform.position.z, 0.01f);

                // Casino stool: step backward (-z when heading = 0).
                rider.SitDown(seatPos, 0f, RiderMotor.StandUpOffsetFor(PlaceKind.CasinoSeat));
                rider.StandUp();
                Assert.Less(rider.transform.position.z, seatPos.z - 0.3f);
            }
            finally
            {
                if (go) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TryStartGrind_RejectsCatch_WhenWingIsOpen()
        {
            var go = new GameObject("Rider");
            try
            {
                var rider = go.AddComponent<RiderMotor>();
                InvokeNonPublic(rider, "Awake");
                rider.PutOnSkis();
                var wingProp = typeof(RiderMotor).GetProperty("WingOpen", BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(wingProp);
                wingProp.SetValue(rider, true);

                var method = typeof(RiderMotor).GetMethod("TryStartGrind", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(method);
                bool started = (bool)method.Invoke(rider, null);
                Assert.IsFalse(started, "Rail grind must not start while speed-riding wing is open.");
                Assert.IsFalse(rider.Grinding);
            }
            finally
            {
                if (go) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BlocksRideSpawn_DetectsBothObstacleAndBarrier()
        {
            var obstacleGo = new GameObject("Tree");
            var barrierGo = new GameObject("Wall");
            var snowGo = new GameObject("Snow");
            try
            {
                obstacleGo.AddComponent<Obstacle>();
                var obstacleCol = obstacleGo.AddComponent<BoxCollider>();

                barrierGo.AddComponent<Barrier>();
                var barrierCol = barrierGo.AddComponent<BoxCollider>();

                var snowCol = snowGo.AddComponent<BoxCollider>();

                Assert.IsTrue(RiderMotor.BlocksRideSpawn(obstacleCol));
                Assert.IsTrue(RiderMotor.BlocksRideSpawn(barrierCol));
                Assert.IsFalse(RiderMotor.BlocksRideSpawn(snowCol));
            }
            finally
            {
                if (obstacleGo) Object.DestroyImmediate(obstacleGo);
                if (barrierGo) Object.DestroyImmediate(barrierGo);
                if (snowGo) Object.DestroyImmediate(snowGo);
            }
        }

        [Test]
        public void HeliReady_IsFalseWhenCraftIsAwayFromPad_AndTrueWhenParked()
        {
            var heliGo = new GameObject("Heli");
            var craftGo = new GameObject("Craft");
            try
            {
                var heli = heliGo.AddComponent<HeliSki>();
                heli.craft = craftGo.transform;
                var pad = new Vector3(12f, 5f, -8f);

                craftGo.transform.position = pad;
                Assert.IsTrue(InteractionSystem.HeliReady(heli, pad), "Parked craft on pad should be ready.");

                // Simulate helicopter flying home (Flying == false, craft still in the air away from pad).
                craftGo.transform.position = pad + new Vector3(40f, 35f, 20f);
                Assert.IsFalse(InteractionSystem.HeliReady(heli, pad), "Returning craft away from pad must not be boardable.");

                Assert.IsFalse(InteractionSystem.HeliReady(null, pad));
            }
            finally
            {
                if (heliGo) Object.DestroyImmediate(heliGo);
                if (craftGo) Object.DestroyImmediate(craftGo);
            }
        }

        [Test]
        public void ConvertTrickCoins_CarriesRemainderAcrossComboTricks_AndResetsOnScoreReset()
        {
            int paid = 0;

            // Two 315-point combo tricks = 630 points -> 31 + 32 = 63 coins (not 31 + 31 = 62).
            int first = InteractionSystem.ConvertTrickCoins(315, ref paid);
            Assert.AreEqual(31, first);
            Assert.AreEqual(310, paid);

            int second = InteractionSystem.ConvertTrickCoins(630, ref paid);
            Assert.AreEqual(32, second);
            Assert.AreEqual(630, paid);

            // Resetting score (new game) realigns paidScore so future tricks still earn coins.
            Assert.AreEqual(0, InteractionSystem.ConvertTrickCoins(0, ref paid));
            Assert.AreEqual(0, paid);
            Assert.AreEqual(15, InteractionSystem.ConvertTrickCoins(155, ref paid));
            Assert.AreEqual(150, paid);
        }
    }
}
