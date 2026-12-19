using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Other people go round things rather than through them.</summary>
    public class NpcTests
    {
        static ObstacleMap With(params Footprint[] things)
        {
            var map = new ObstacleMap();
            foreach (var thing in things) map.Add(thing);
            return map;
        }

        static Piste Straight() => new("Test", Grade.Blue, 20f, 0f, new Vector2(0f, 0f), new Vector2(0f, 200f));

        [Test]
        public void PosesAreBlendedBetweenTheirNeighbours()
        {
            NpcCrowd.Between(2.25f, 7, false, out int a, out int b, out float mix);
            Assert.AreEqual((2, 3), (a, b)); Assert.AreEqual(0.25f, mix, 1e-4f);
            NpcCrowd.Between(6f, 7, false, out a, out b, out mix);
            Assert.AreEqual((6, 6), (a, b)); Assert.AreEqual(0f, mix, 1e-4f);
            NpcCrowd.Between(15.5f, 16, true, out a, out b, out mix);
            Assert.AreEqual((15, 0), (a, b), "a stride runs on into the next"); Assert.AreEqual(0.5f, mix, 1e-4f);
        }

        [Test]
        public void FootprintsMeasureDistanceAndTheWayOut()
        {
            var circle = Footprint.Circle(new Vector2(1f, 1f), 0.5f);
            Assert.AreEqual(1.5f, circle.Distance(new Vector2(3f, 1f)), 1e-4f);
            Assert.Less(circle.Distance(new Vector2(1.1f, 1f)), 0f);
            var box = Footprint.Box(Vector2.zero, Vector2.up, 3f, 0.5f);       // long along y
            Assert.AreEqual(0.5f, box.Distance(new Vector2(1f, 2f)), 1e-4f);
            Assert.AreEqual(1f, box.Distance(new Vector2(0f, 4f)), 1e-4f);
            Assert.AreEqual(1f, box.Outward(new Vector2(0.2f, 1f)).x, 1e-4f);
        }

        [Test]
        public void AnUprightRodTakesOnlyItsOwnThicknessOfGround()
        {
            // As the lift masts are made: the box's own z axis points up.
            var foot = Footprint.FromBox(new Vector3(0f, 5f, 0f), new Vector3(0.25f, 0f, 0f),
                                         new Vector3(0f, 0f, -0.25f), new Vector3(0f, 5f, 0f), out float halfHeight);
            Assert.AreEqual(5f, halfHeight, 1e-4f);
            Assert.AreEqual(0.75f, foot.Distance(new Vector2(1f, 0f)), 1e-4f);
            Assert.AreEqual(0.75f, foot.Distance(new Vector2(0f, 1f)), 1e-4f);
        }

        [Test]
        public void FlatAndOverheadThingsAreNotInTheWay()
        {
            Assert.IsFalse(Footprint.InTheWay(0f, 0.07f, 0f), "a deck");
            Assert.IsFalse(Footprint.InTheWay(3.6f, 5f, 0f), "a banner");
            Assert.IsTrue(Footprint.InTheWay(0.7f, 0.78f, 0f), "a table top");
            Assert.IsTrue(Footprint.InTheWay(0f, 4f, 0f), "a post");
        }

        [Test]
        public void ThingsAreFoundAcrossSquaresAndCanBeSteppedOutOf()
        {
            var map = With(Footprint.Box(new Vector2(0f, 0f), Vector2.right, 20f, 0.1f));
            Assert.IsFalse(map.Free(new Vector2(17f, 0.3f), 0.4f));
            Assert.IsTrue(map.Free(new Vector2(17f, 1f), 0.4f));
            Assert.IsTrue(map.Free(map.PushOut(new Vector2(-13f, 0.05f), 0.4f), 0.399f));
        }

        [Test]
        public void WalkersGetRoundThingsWithoutTouchingThem()
        {
            var map = With(Footprint.Circle(new Vector2(0f, 5f), 1.6f), Footprint.Box(new Vector2(1.5f, 9f), Vector2.right, 2f, 0.15f));
            Vector2 at = Vector2.zero, target = new(0f, 14f);
            int hand = 0;
            for (int i = 0; i < 1500 && Vector2.Distance(at, target) > 0.5f; i++)
            {
                var way = NpcSteering.Around(map, at, target - at, Mathf.Min(1.7f, Vector2.Distance(at, target)), 0.35f, ref hand);
                at += way * 0.03f;
                Assert.Greater(map.Clearance(at, 1f), 0.25f, $"at {at}");
            }
            Assert.Less(Vector2.Distance(at, target), 0.5f);
        }

        [TestCase(3f)]
        [TestCase(11f)]
        public void SkiersPassAPostAndARail(float speed)
        {
            var map = With(Footprint.Circle(new Vector2(0f, 40f), 0.2f), Footprint.Box(new Vector2(0.5f, 75f), Vector2.up, 8f, 0.25f));
            var piste = Straight();
            float distance = 5f, side = 0f, dodge = 0f, furthest = 0f;
            const float dt = 0.02f;
            while (distance < 120f)
            {
                float look = Mathf.Clamp(speed * 1.8f, 5f, 18f);
                dodge = NpcSteering.PassSide(map, piste, distance, side, 0f, dodge, speed, look, 0.45f, out _);
                side = Mathf.MoveTowards(side, dodge, NpcSteering.SideSpeed(speed) * dt);
                distance += speed * dt;
                furthest = Mathf.Max(furthest, Mathf.Abs(side));
                var d = piste.DirectionAt(distance);
                var at = piste.PointAt(distance) + new Vector2(d.y, -d.x) * side;
                Assert.Greater(map.Clearance(at, 1f), 0.3f, $"at {at}");
            }
            Assert.Less(furthest, 4f, "no wider than need be");
            Assert.AreEqual(0f, side, 0.1f, "back on their own line afterwards");
        }

        [Test]
        public void AClearRunIsSkiedAsWanted()
        {
            float target = NpcSteering.PassSide(new ObstacleMap(), Straight(), 20f, 1f, 6f, -3f, 8f, 14f, 0.45f, out float free);
            Assert.AreEqual(6f, target);
            Assert.AreEqual(14f, free);
        }

        [Test]
        public void SomeoneAgainstAThingMayStillLeaveIt()
        {
            var map = With(Footprint.Circle(Vector2.zero, 0.5f));
            var from = new Vector2(0.6f, 0f);
            float start = map.Clearance(from, 0.45f);
            Assert.AreEqual(2f, map.FreeLength(from, from + Vector2.right * 2f, 0.45f, start), 1e-4f);
            Assert.Less(map.FreeLength(from, from + Vector2.left * 2f, 0.45f, start), 0.3f);
        }

        [TestCase(30f)]
        [TestCase(60f)]
        [TestCase(144f)]
        public void ToGoBackAWalkerTurnsRoundAndNeverWalksBackwards(float fps)
        {
            Vector2 facing = Vector2.up;
            float speed = 1.2f, dt = 1f / fps;
            var at = Vector2.zero;
            for (int i = 0; i < Mathf.RoundToInt(3f * fps); i++)
            {
                var before = facing;
                NpcSteering.Gait(ref facing, ref speed, Vector2.down, 1.2f, 180f, 1.6f, dt);
                var move = facing * (speed * dt);
                at += move;
                Assert.GreaterOrEqual(Vector2.Dot(move, facing), 0f, "they go the way they face");
                Assert.LessOrEqual(Vector2.Angle(before, facing), 180f * dt + 0.05f, "no snapping round");
            }
            Assert.Less(Vector2.Angle(facing, Vector2.down), 1f);
            Assert.AreEqual(1.2f, speed, 0.01f);
            Assert.Less(at.y, -1f, "well on their way back");
            Assert.Less(Mathf.Abs(at.x), 0.5f, "having turned about on a small patch");
        }

        [Test]
        public void SmallChangesOfMindBarelyTurnAWalker()
        {
            // The way round a thing is picked in steps of 25 degrees, and may flip between two.
            const float dt = 1f / 60f;
            Vector2 facing = Vector2.up, aside = new(Mathf.Sin(25f * Mathf.Deg2Rad), Mathf.Cos(25f * Mathf.Deg2Rad));
            float speed = 1f, low = 0f, high = 0f;
            for (int i = 0; i < 240; i++)
            {
                NpcSteering.Gait(ref facing, ref speed, i / 6 % 2 == 0 ? Vector2.up : aside, 1f, 240f, 3.5f, dt);
                if (i < 120) continue;
                float heading = Vector2.SignedAngle(Vector2.up, facing);
                low = i == 120 ? heading : Mathf.Min(low, heading);
                high = i == 120 ? heading : Mathf.Max(high, heading);
            }
            Assert.Less(high - low, 12f);
        }

        [Test]
        public void NobodyWhoHasPulledUpSlidesSideways()
        {
            Assert.AreEqual(0f, NpcSteering.CrabSpeed(0f, true));
            Assert.LessOrEqual(NpcSteering.CrabSpeed(0.2f, true), 0.25f);
            Assert.Greater(NpcSteering.CrabSpeed(0f, false), 0.3f, "one held up may still step round");
            Assert.AreEqual(NpcSteering.SideSpeed(8f), NpcSteering.CrabSpeed(8f, false), 1e-4f, "under way, as the line was checked");
        }

        [Test]
        public void SkisSwingAcrossTheSlopeOnlyOneWayAsASkierStops()
        {
            int across = 0;
            var downhill = Vector2.up;
            var last = NpcSteering.SkiHeading(downhill, 6f, 3f, ref across);       // heading off to the right
            for (float speed = 6f; speed >= 0f; speed -= 0.05f)
            {
                // The sideways going dies away, and turns the other way just before the stop.
                float drift = speed > 1.2f ? speed * 0.5f : speed * (0.5f - (1.2f - speed) * 0.8f);
                var heading = NpcSteering.SkiHeading(downhill, speed, drift, ref across);
                Assert.Less(Vector2.Angle(last, heading), 12f, $"at {speed} m/s");
                last = heading;
            }
            last = NpcSteering.SkiHeading(downhill, 0f, 0f, ref across);
            Assert.Less(Vector2.Angle(last, Vector2.right), 1f, "stood across, the way they were going");
            for (int i = 0; i < 100; i++)
                Assert.Less(Vector2.Angle(last, NpcSteering.SkiHeading(downhill, 0f, i % 2 == 0 ? 0.8f : -0.8f, ref across)), 1f);
        }

        [Test]
        public void ChairPassengersSitClearOfTheFootrestStrutsAndTheEnds()
        {
            for (int count = 1; count <= 3; count++)
                for (int k = 0; k < count; k++)
                    foreach (float jitter in new[] { -1f, 0f, 1f })
                    {
                        float x = NpcSteering.SeatPlace(LiftKind.Chair, count, k, jitter);
                        Assert.Less(Mathf.Abs(x), 0.7f);
                        foreach (float leg in new[] { x - 0.18f, x + 0.18f })
                            Assert.Greater(Mathf.Abs(Mathf.Abs(leg) - 0.62f), 0.1f, $"{count} aboard, number {k}");
                    }
        }
    }
}
