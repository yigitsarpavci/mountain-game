using UnityEngine;

namespace Mountain
{
    /// <summary>The small things people do with their arms while they are about.</summary>
    public enum Gesture : byte { None, Wave, Goggles, Stretch, Warm, Point, Watch, Cheer, Hips }

    public static partial class RiderPoser
    {
        /// <summary>
        /// Lays a gesture over whatever the body is already doing, as far as i.Act says. A
        /// pole in a moving hand goes with it.
        /// </summary>
        static void Gesturing(ref RiderPose p, in PoseInput i)
        {
            float act = Mathf.Clamp01(i.Act);
            var flat = Vector3.ProjectOnPlane(p.Gaze, Vector3.up);
            var across = flat.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, flat.normalized) : Vector3.right;
            var chest = p.Chest;
            var head = p.Head;

            void Right(ref RiderPose pose, Vector3 to, Vector3 bend)
            {
                var was = pose.HandR;
                var hint = Vector3.Lerp(BendOf(pose.ElbowR - pose.ShoulderR, was - pose.ShoulderR, 1f), bend.normalized, act);
                pose.HandR = Reach(pose.ShoulderR, Vector3.Lerp(was, to, act));
                pose.ElbowR = SolveJoint(pose.ShoulderR, pose.HandR, UpperArm, ForeArm, hint);
                pose.PoleTipR += pose.HandR - was;
            }

            void Left(ref RiderPose pose, Vector3 to, Vector3 bend)
            {
                var was = pose.HandL;
                var hint = Vector3.Lerp(BendOf(pose.ElbowL - pose.ShoulderL, was - pose.ShoulderL, -1f), bend.normalized, act);
                pose.HandL = Reach(pose.ShoulderL, Vector3.Lerp(was, to, act));
                pose.ElbowL = SolveJoint(pose.ShoulderL, pose.HandL, UpperArm, ForeArm, hint);
                pose.PoleTipL += pose.HandL - was;
            }

            switch (i.Gesture)
            {
                case Gesture.Wave:
                {
                    float to = Mathf.Sin(i.Idle * 9.2f);
                    Right(ref p, p.ShoulderR + new Vector3(0.24f + 0.12f * to, 0.36f - 0.03f * to * to, 0.14f), new Vector3(1f, -0.7f, 0f));
                    break;
                }
                case Gesture.Goggles:
                    // The right hand up to settle the goggles, the head bowing a touch to it.
                    p.Gaze = Quaternion.AngleAxis(11f * act, across) * p.Gaze;
                    Right(ref p, head + new Vector3(0.12f, 0.06f + 0.012f * Mathf.Sin(i.Idle * 7f), 0.09f), new Vector3(1f, -0.4f, 0.1f));
                    break;
                case Gesture.Stretch:
                {
                    p.Gaze = Quaternion.AngleAxis(-16f * act, across) * p.Gaze;
                    var back = new Vector3(0f, 0f, -0.04f * act);
                    p.Chest += back; p.Head += back * 1.5f; p.ShoulderL += back; p.ShoulderR += back;
                    Right(ref p, p.ShoulderR + new Vector3(0.14f, 0.57f, -0.04f), new Vector3(1f, 0f, -0.2f));
                    Left(ref p, p.ShoulderL + new Vector3(-0.14f, 0.57f, -0.04f), new Vector3(-1f, 0f, -0.2f));
                    break;
                }
                case Gesture.Warm:
                {
                    // Hands rubbed together in front against the cold.
                    float rub = Mathf.Sin(i.Idle * 11f) * 0.028f;
                    Right(ref p, chest + new Vector3(0.025f, -0.12f + rub, 0.28f), new Vector3(0.7f, -1f, 0f));
                    Left(ref p, chest + new Vector3(-0.025f, -0.12f - rub, 0.28f), new Vector3(-0.7f, -1f, 0f));
                    break;
                }
                case Gesture.Point:
                    Right(ref p, p.ShoulderR + new Vector3(0.16f, 0.07f + 0.015f * Mathf.Sin(i.Idle * 3f), 0.56f), new Vector3(0.5f, -1f, 0f));
                    break;
                case Gesture.Watch:
                    // The left wrist brought up, and a look down at it.
                    p.Gaze = Quaternion.AngleAxis(24f * act, across) * (Quaternion.AngleAxis(-12f * act, Vector3.up) * p.Gaze);
                    Left(ref p, chest + new Vector3(0.04f, -0.07f, 0.3f), new Vector3(-1f, -0.5f, 0f));
                    break;
                case Gesture.Cheer:
                {
                    // A laugh: both arms thrown out, shoulders shaking.
                    var shake = Vector3.up * (0.016f * Mathf.Sin(i.Idle * 14f) * act);
                    p.Chest += shake; p.Head += shake; p.ShoulderL += shake; p.ShoulderR += shake;
                    p.Gaze = Quaternion.AngleAxis(-9f * act, across) * p.Gaze;
                    Right(ref p, p.ShoulderR + new Vector3(0.3f, 0.08f, 0.27f), new Vector3(0.6f, -1f, -0.2f));
                    Left(ref p, p.ShoulderL + new Vector3(-0.3f, 0.08f, 0.27f), new Vector3(-0.6f, -1f, -0.2f));
                    break;
                }
                case Gesture.Hips:
                    Right(ref p, p.Hip + new Vector3(0.18f, 0.08f, 0.04f), new Vector3(1f, 0f, -0.45f));
                    Left(ref p, p.Hip + new Vector3(-0.18f, 0.08f, 0.04f), new Vector3(-1f, 0f, -0.45f));
                    break;
            }
        }
    }
}
