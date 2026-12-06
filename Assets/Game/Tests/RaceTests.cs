using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class RaceTests
    {
        /// <summary>A straight course down +y: start at 0, gates every 20 m, finish at 100.</summary>
        static Gate[] Straight(float half = 2.5f)
        {
            var gates = new Gate[6];
            for (int i = 0; i < gates.Length; i++)
                gates[i] = new Gate(new Vector2(0f, i * 20f), Vector2.up, i == 0 || i == 5 ? 15f : half, i % 2 == 1);
            return gates;
        }

        static CourseRun.Outcome Ski(CourseRun run, float x, float fromY, float toY, float step = 1f)
        {
            var last = CourseRun.Outcome.None;
            for (float y = fromY; y < toY; y += step)
            {
                var o = run.Step(new Vector2(x, y), new Vector2(x, y + step), 0.1f);
                if (o != CourseRun.Outcome.None) last = o;
            }
            return last;
        }

        [Test]
        public void ThroughEveryGateFinishesWithNoPenalty()
        {
            var run = new CourseRun(Straight());
            Assert.AreEqual(CourseRun.Outcome.Finished, Ski(run, 0f, -5f, 105f));
            Assert.AreEqual(0, run.Missed);
            Assert.AreEqual(run.Elapsed, run.Total, 1e-4f);
            Assert.IsFalse(run.Running);
        }

        [Test]
        public void GoingRoundTheGatesCostsSeconds()
        {
            var run = new CourseRun(Straight());
            Ski(run, 0f, -5f, 1f);
            Assert.IsTrue(run.Running);
            Ski(run, 8f, 1f, 90f);               // beside every gate, not through it
            Assert.AreEqual(4, run.Missed);
            Ski(run, 0f, 90f, 105f);
            Assert.AreEqual(run.Elapsed + 4 * CourseRun.MissPenalty, run.Total, 1e-3f);
        }

        [Test]
        public void StartingOutsideTheStartDoesNotStartTheClock()
        {
            var run = new CourseRun(Straight());
            Ski(run, 40f, -5f, 5f);
            Assert.IsFalse(run.Running);
        }

        [Test]
        public void ClimbingBackUpThroughAGateDoesNotCount()
        {
            var run = new CourseRun(Straight());
            Ski(run, 0f, -5f, 25f);
            int next = run.Next;
            for (float y = 25f; y > 15f; y -= 1f) run.Step(new Vector2(0f, y), new Vector2(0f, y - 1f), 0.1f);
            Assert.AreEqual(next, run.Next);
        }

        [Test]
        public void LeavingTheCourseAbandonsTheRun()
        {
            var run = new CourseRun(Straight());
            Ski(run, 0f, -5f, 5f);
            var o = run.Step(new Vector2(0f, 5f), new Vector2(400f, 5f), 0.1f);
            Assert.AreEqual(CourseRun.Outcome.Abandoned, o);
            Assert.IsFalse(run.Running);
        }

        [TestCase(MapId.Zirve)]
        [TestCase(MapId.Bansko)]
        public void EveryCourseHasGatesOnItsRunAndAStartToTravelTo(MapId id)
        {
            MountainShape.Use(id);
            try
            {
                var map = MountainShape.Map;
                Assert.Greater(map.Courses.Length, 0);
                foreach (var course in map.Courses)
                {
                    var run = MountainShape.Pistes[course.Piste];
                    var gates = RaceGates.For(course, run);
                    Assert.GreaterOrEqual(gates.Length, 6, course.Name);
                    foreach (var gate in gates)
                        foreach (var pole in new[] { gate.LeftPole, gate.RightPole })
                        {
                            run.Project(pole, out _, out float side);
                            Assert.Less(Mathf.Abs(side), run.HalfWidth + 0.5f, $"{course.Name}: a pole off the run");
                        }
                    Assert.GreaterOrEqual(Stations.PlaceNamed(course.Name), 0, course.Name);
                }
                Assert.GreaterOrEqual(Stations.PlaceNamed(MapDefinition.HelipadPlace), 0);
                Assert.Greater(Stations.Count, Stations.FirstPlace);
            }
            finally { MountainShape.Use(MapId.Zirve); }
        }
    }
}
