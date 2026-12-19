using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>The runs the rivals ski, the way off a tree, and the skating.</summary>
    public class RivalTests
    {
        [Test]
        public void Rivals_Pass_Every_Gate_Of_Every_Course_In_The_Time_Asked()
        {
            var map = MountainShape.Map;
            for (int c = 0; c < map.Courses.Length; c++)
            {
                var course = map.Courses[c];
                var gates = RaceGates.For(course, map.Pistes[course.Piste]);
                foreach (float lane in new[] { -6.4f, -3.2f, 3.2f, 6.4f })
                {
                    var free = RivalLine.Make(gates, course.Kind, lane, 1f, 0f, 5, MountainShape.Height);
                    Assert.That(free.Time, Is.InRange(15f, 240f), course.Name);
                    var told = RivalLine.Make(gates, course.Kind, lane, 1f, free.Time * 1.1f, 5, MountainShape.Height);
                    Assert.AreEqual(free.Time * 1.1f, told.Time, 0.05f, course.Name);

                    var run = new CourseRun(gates);
                    var first = told.Run.SmoothAt(0f, out _);
                    var from = new Vector2(first.x, first.z);
                    var last = CourseRun.Outcome.None;
                    for (float t = 0.02f; t < told.Run.totalSeconds; t += 0.02f)
                    {
                        var p = told.Run.SmoothAt(t, out _).Position;
                        var to = new Vector2(p.x, p.z);
                        var now = run.Step(from, to, 0.02f);
                        if (now != CourseRun.Outcome.None) last = now;
                        from = to;
                    }
                    Assert.AreEqual(CourseRun.Outcome.Finished, last, course.Name + " lane " + lane);
                    Assert.AreEqual(0, run.Missed, course.Name + " lane " + lane);
                }
            }
        }

        [Test]
        public void Rivals_Move_Smoothly()
        {
            var map = MountainShape.Map;
            var course = map.Courses[0];
            var line = RivalLine.Make(RaceGates.For(course, map.Pistes[course.Piste]), course.Kind, 3.2f, 1f, 0f, 9, MountainShape.Height);
            var before = line.Run.SmoothAt(0f, out _);
            for (float t = 0.02f; t < line.FinishAt; t += 0.02f)
            {
                var now = line.Run.SmoothAt(t, out var v);
                Assert.Less((now.Position - before.Position).magnitude, 0.8f, "no jump at " + t);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(now.heading, before.heading)), 5f, "no snap turn at " + t);
                Assert.Less(v.magnitude, 22f);
                before = now;
            }
            Assert.Less(line.AlongAt(line.StartAt + 2f), line.AlongAt(line.StartAt + 6f));
        }

        [Test]
        public void Leaning_On_A_Tree_Gets_You_Round_It()
        {
            var e = new ObstacleEscape();
            e.Reset();
            var at = new Vector3(0f, 0f, -0.8f);        // the trunk is at the origin, faced
            bool went = false;
            for (int i = 0; i < 150; i++)
            {
                var off = at; off.y = 0f;
                if (off.magnitude < 0.85f) e.Touch(off.normalized);
                var v = e.Step(true, false, 0f, went ? 2f : 0f, Vector3.forward, 0.02f);
                went |= v != Vector3.zero;
                at += v * 0.02f;
            }
            Assert.IsTrue(went);
            Assert.Greater(at.magnitude, 1.6f, "clear of the trunk");
        }

        [Test]
        public void Nothing_Pushes_You_When_Standing_Still_Or_Moving()
        {
            var still = new ObstacleEscape(); still.Reset();
            var moving = new ObstacleEscape(); moving.Reset();
            for (int i = 0; i < 100; i++)
            {
                still.Touch(Vector3.back); moving.Touch(Vector3.back);
                Assert.AreEqual(Vector3.zero, still.Step(false, false, 0f, 0f, Vector3.forward, 0.02f));
                Assert.AreEqual(Vector3.zero, moving.Step(true, false, 0f, 3f, Vector3.forward, 0.02f));
            }
        }

        [Test]
        public void Skates_Glide_Stop_And_Turn_Within_The_Rink()
        {
            float v = 0f;
            for (int i = 0; i < 250; i++) v = SkatePhysics.StepSpeed(v, 1f, false, 0.02f);
            Assert.AreEqual(SkatePhysics.Easy, v, 0.2f);
            float gliding = v;
            for (int i = 0; i < 100; i++) gliding = SkatePhysics.StepSpeed(gliding, 0f, false, 0.02f);
            Assert.Greater(gliding, v * 0.7f, "glides on");
            for (int i = 0; i < 60; i++) v = SkatePhysics.StepSpeed(v, -1f, false, 0.02f);
            Assert.Less(v, 0.2f, "stops");
            float radius = SkatePhysics.Easy / (SkatePhysics.TurnRate(SkatePhysics.Easy) * Mathf.Deg2Rad);
            Assert.Less(radius, IceRink.HalfWide - 0.8f, "a circle fits on the ice");
        }

        [Test]
        public void Skaters_Laps_Stay_On_The_Ice_And_Join_Up()
        {
            foreach (float inset in new[] { 1.5f, 2.6f, 3.7f })
            {
                var last = IceRink.Lap(0f, inset, out _, out _);
                for (float m = 0.1f; m < 120f; m += 0.1f)
                {
                    var p = IceRink.Lap(m, inset, out var way, out _);
                    Assert.Less(Mathf.Abs(p.x), IceRink.HalfWide - 0.9f);
                    Assert.Less(Mathf.Abs(p.y), IceRink.HalfLong - 0.9f);
                    Assert.Less((p - last).magnitude, 0.15f, "no jump at " + m);
                    Assert.Greater(Vector2.Dot((p - last).normalized, way), 0.9f, "faces along the lap at " + m);
                    last = p;
                }
            }
        }
    }
}
