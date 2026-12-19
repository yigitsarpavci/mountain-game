using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The run a rival skis down a race course, worked out before the start: a smooth line from a place
    /// above the start, between the poles of every gate and over the finish, and how fast it can be
    /// taken. No scene needed, so it is tested directly.
    /// </summary>
    public sealed class RivalLine
    {
        /// <summary>How far above the start line they wait, and how far past the finish they pull up, m.</summary>
        public const float WaitBehind = 7f, RunOut = 34f;
        const float Every = 1f;         // m between the points the line is worked out at

        public readonly GhostRunData Run;
        /// <summary>Seconds from pushing off to crossing the start, and to crossing the finish.</summary>
        public readonly float StartAt, FinishAt;
        /// <summary>From start to finish, s.</summary>
        public float Time => FinishAt - StartAt;

        readonly float[] along;         // m down the line at each sample, for saying who leads

        RivalLine(GhostRunData run, float[] along, float startAt, float finishAt)
        {
            Run = run;
            this.along = along;
            StartAt = startAt;
            FinishAt = finishAt;
        }

        static float TopSpeed(CourseKind kind) => kind switch
        {
            CourseKind.Slalom => 12.5f, CourseKind.GiantSlalom => 18f, _ => 25f
        };

        /// <param name="lane">Where across the start they line up, m right of its middle.</param>
        /// <param name="skill">1 = a good racer; less is slower in the turns and on the straights.</param>
        /// <param name="wanted">Seconds they should need from start to finish; 0 leaves it to their skill.</param>
        public static RivalLine Make(Gate[] gates, CourseKind kind, float lane, float skill, float wanted, int seed,
                                     System.Func<float, float, float> height)
        {
            var random = new System.Random(seed);
            float Wobble(float most) => ((float)random.NextDouble() * 2f - 1f) * most;
            int last = gates.Length - 1;
            var points = new List<Vector2>();
            var ways = new List<Vector2>();
            void Through(Vector2 at, Vector2 way) { points.Add(at); ways.Add(way); }

            var start = gates[0];
            float open = Mathf.Max(1f, start.HalfWidth - 1.5f);
            lane = Mathf.Clamp(lane, -open, open);
            Through(start.Centre - start.Forward * WaitBehind + start.Right * lane, start.Forward);
            Through(start.Centre + start.Right * lane * 0.85f, start.Forward);
            for (int i = 1; i < last; i++)
            {
                var gate = gates[i];
                // The short way round: close to the pole on the side the course bends back to.
                var middle = (gates[i - 1].Centre + gates[i + 1].Centre) * 0.5f;
                float inside = Mathf.Sign(Vector2.Dot(middle - gate.Centre, gate.Right));
                float room = Mathf.Max(0f, gate.HalfWidth - 0.75f);
                float across = Mathf.Clamp(inside * room * 0.62f + Wobble(room * 0.3f), -room, room);
                Through(gate.Centre + gate.Right * across, gate.Forward);
            }
            var finish = gates[last];
            float side = Mathf.Clamp(lane * 0.6f, -finish.HalfWidth + 1.5f, finish.HalfWidth - 1.5f);
            Through(finish.Centre + finish.Right * side, finish.Forward);
            Through(finish.Centre + finish.Right * side * 1.5f + finish.Forward * RunOut, finish.Forward);

            // A smooth curve through those places, at even steps.
            var line = new List<Vector2>();
            int startIndex = 0, finishIndex = 0;
            for (int i = 0; i + 1 < points.Count; i++)
            {
                if (i == 1) startIndex = line.Count;
                if (i == points.Count - 2) finishIndex = line.Count;
                float gap = (points[i + 1] - points[i]).magnitude;
                int steps = Mathf.Max(1, Mathf.RoundToInt(gap / Every));
                for (int k = 0; k < steps; k++)
                {
                    float u = k / (float)steps, u2 = u * u, u3 = u2 * u;
                    line.Add((2f * u3 - 3f * u2 + 1f) * points[i] + (u3 - 2f * u2 + u) * gap * ways[i]
                             + (3f * u2 - 2f * u3) * points[i + 1] + (u3 - u2) * gap * ways[i + 1]);
                }
            }
            line.Add(points[^1]);

            int n = line.Count;
            var s = new float[n];
            var yaw = new float[n];
            var y = new float[n];
            for (int i = 0; i < n; i++)
            {
                y[i] = height != null ? height(line[i].x, line[i].y) : 0f;
                if (i > 0) s[i] = s[i - 1] + (line[i] - line[i - 1]).magnitude;
            }
            for (int i = 0; i < n; i++)
            {
                var way = line[Mathf.Min(n - 1, i + 1)] - line[Mathf.Max(0, i - 1)];
                yaw[i] = Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg;
                if (i > 0) yaw[i] = yaw[i - 1] + Mathf.DeltaAngle(yaw[i - 1], yaw[i]);
            }
            // Degrees of turn for each metre, over a few metres so that it swells and fades as a turn does.
            var bend = new float[n];
            const int Around = 3;
            for (int i = 0; i < n; i++)
            {
                int a = Mathf.Max(0, i - Around), b = Mathf.Min(n - 1, i + Around);
                bend[i] = (yaw[b] - yaw[a]) / Mathf.Max(0.01f, s[b] - s[a]);
            }

            // As fast as the turn, the slope and the skier allow.
            float top = TopSpeed(kind) * skill, hold = 8.5f * skill * skill;
            var v = new float[n];
            float Limit(int i)
            {
                float turn = Mathf.Abs(bend[i]) * Mathf.Deg2Rad;
                return Mathf.Min(top, turn < 1e-4f ? top : Mathf.Sqrt(hold / turn));
            }
            v[0] = 0f;
            for (int i = 1; i < n; i++)
            {
                float step = s[i] - s[i - 1];
                float fall = height != null ? (y[i - 1] - y[i]) / Mathf.Max(0.01f, step) : 0.3f;
                float gain = 9.81f * (fall / Mathf.Sqrt(1f + fall * fall) - 0.04f) - 0.0045f * v[i - 1] * v[i - 1];
                // Pushing and skating out of the start, and over a flat.
                gain += 3.2f * Mathf.InverseLerp(8f, 2f, v[i - 1]);
                v[i] = Mathf.Min(Limit(i), Mathf.Sqrt(Mathf.Max(0.8f, v[i - 1] * v[i - 1] + 2f * gain * step)));
            }
            v[n - 1] = 0f;
            for (int i = n - 2; i > 0; i--) v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[i + 1] * v[i + 1] + 2f * 5.5f * (s[i + 1] - s[i])));

            var t = new float[n];
            for (int i = 1; i < n; i++) t[i] = t[i - 1] + (s[i] - s[i - 1]) / Mathf.Max(0.4f, (v[i] + v[i - 1]) * 0.5f);
            // Told a time, they ski the same line a little quicker or slower all the way down.
            float natural = t[finishIndex] - t[startIndex];
            float pace = wanted > 0f && natural > 0f ? Mathf.Clamp(wanted / natural, 0.78f, 1.7f) : 1f;
            for (int i = 0; i < n; i++) t[i] *= pace;

            int count = Mathf.CeilToInt(t[n - 1] / GhostRecorder.SampleInterval) + 1;
            var samples = new GhostSample[count];
            var along = new float[count];
            int at = 0;
            for (int i = 0; i < count; i++)
            {
                float time = Mathf.Min(t[n - 1], i * GhostRecorder.SampleInterval);
                while (at < n - 2 && t[at + 1] < time) at++;
                float u = Mathf.InverseLerp(t[at], t[at + 1], time);
                var place = Vector2.Lerp(line[at], line[at + 1], u);
                float speed = Mathf.Lerp(v[at], v[at + 1], u) / pace, turn = Mathf.Lerp(bend[at], bend[at + 1], u);
                float pull = turn * Mathf.Deg2Rad * speed * speed;            // m/s² to the side, + = right
                samples[i] = new GhostSample
                {
                    t = i * GhostRecorder.SampleInterval,
                    x = place.x, y = Mathf.Lerp(y[at], y[at + 1], u), z = place.y,
                    heading = Mathf.Lerp(yaw[at], yaw[at + 1], u),
                    edge = Mathf.Clamp(pull / 7f, -1f, 1f),
                    tuck = Mathf.InverseLerp(0.35f, 0.1f, Mathf.Abs(pull) / 7f) * Mathf.InverseLerp(0.6f, 0.85f, speed / top) * 0.8f
                };
                along[i] = Mathf.Lerp(s[at], s[at + 1], u) - s[startIndex];
            }
            var run = new GhostRunData { courseName = "rival", totalSeconds = (count - 1) * GhostRecorder.SampleInterval, samples = samples };
            return new RivalLine(run, along, t[startIndex], t[finishIndex]);
        }

        /// <summary>Metres down the course from the start line after this long.</summary>
        public float AlongAt(float time)
        {
            float f = Mathf.Clamp(time / GhostRecorder.SampleInterval, 0f, along.Length - 1);
            int i = Mathf.Min((int)f, along.Length - 2);
            return Mathf.Lerp(along[i], along[i + 1], f - i);
        }

        /// <summary>How far down this line somebody beside it is, looking on from where they were last found.</summary>
        public float AlongOf(Vector3 place, ref int hint)
        {
            Run.EstimateTimeAtPosition(place, hint, out hint);
            return along[Mathf.Clamp(hint, 0, along.Length - 1)];
        }
    }
}
