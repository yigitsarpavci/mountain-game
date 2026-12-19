using UnityEngine;

namespace Mountain
{
    public enum CourseKind { Slalom, GiantSlalom, SuperG }

    /// <summary>A timed race set on part of a run: which run, and from where to where on it.</summary>
    public readonly struct CourseDef
    {
        public readonly string Name;
        public readonly CourseKind Kind;
        public readonly int Piste;
        public readonly float From, To;     // m along the run

        public CourseDef(string name, CourseKind kind, int piste, float from, float to)
        {
            Name = name; Kind = kind; Piste = piste; From = from; To = to;
        }
    }

    /// <summary>One gate: a line across the course to be passed between its poles, going downhill.</summary>
    public readonly struct Gate
    {
        public readonly Vector2 Centre, Forward;
        public readonly float HalfWidth;
        public readonly bool Red;           // gates alternate red and blue, as on a real course

        public Gate(Vector2 centre, Vector2 forward, float halfWidth, bool red)
        {
            Centre = centre; Forward = forward; HalfWidth = halfWidth; Red = red;
        }

        public Vector2 Right => new(Forward.y, -Forward.x);
        public Vector2 LeftPole => Centre - Right * HalfWidth;
        public Vector2 RightPole => Centre + Right * HalfWidth;
    }

    /// <summary>Where a course's gates stand: worked out from the run, the same in the editor and in play.</summary>
    public static class RaceGates
    {
        public static string Title(CourseKind kind) => GameSettings.Lang == GameSettings.Language.English ? TitleEn(kind) : TitleTr(kind);

        public static string TitleTr(CourseKind kind) => kind switch
        {
            CourseKind.Slalom => "Slalom",
            CourseKind.GiantSlalom => "Dev Slalom",
            _ => "Süper-G"
        };

        public static string TitleEn(CourseKind kind) => kind switch
        {
            CourseKind.Slalom => "Slalom",
            CourseKind.GiantSlalom => "Giant Slalom",
            _ => "Super-G"
        };

        /// <summary>Gate spacing and width as the disciplines have them, a little widened for a game.</summary>
        static (float spacing, float halfWidth) Shape(CourseKind kind) => kind switch
        {
            CourseKind.Slalom => (14f, 2.6f),
            CourseKind.GiantSlalom => (30f, 3.4f),
            _ => (58f, 4.2f)
        };

        /// <summary>The start, the gates and the finish, in order down the hill.</summary>
        public static Gate[] For(CourseDef course, Piste run)
        {
            var (spacing, half) = Shape(course.Kind);
            float to = Mathf.Min(course.To, run.Length - 5f), from = Mathf.Clamp(course.From, 0f, to - spacing * 3f);
            int inner = Mathf.Max(2, Mathf.FloorToInt((to - from) / spacing) - 1);
            var gates = new Gate[inner + 2];
            // Start and finish span the whole run.
            gates[0] = Across(run, from, run.HalfWidth - 1f, true);
            gates[inner + 1] = Across(run, to, run.HalfWidth - 1f, true);
            float step = (to - from) / (inner + 1);
            float swing = Mathf.Max(0f, Mathf.Min(run.HalfWidth * 0.32f, run.HalfWidth - half - 4f));
            for (int i = 1; i <= inner; i++)
            {
                var gate = Across(run, from + step * i, half, i % 2 == 1);
                // Set off to alternate sides, so the course makes the skier turn.
                float side = (i % 2 == 1 ? 1f : -1f) * swing;
                gates[i] = new Gate(gate.Centre + gate.Right * side, gate.Forward, half, gate.Red);
            }
            return gates;
        }

        static Gate Across(Piste run, float along, float halfWidth, bool red) =>
            new(run.PointAt(along), run.DirectionAt(along), halfWidth, red);
    }

    /// <summary>
    /// The rules of one timed run, apart from the scene so they can be tested: crossing the start
    /// between its posts starts the clock; each gate must be passed between its poles, a missed
    /// one costs seconds; crossing the finish stops the clock.
    /// </summary>
    public sealed class CourseRun
    {
        public const float MissPenalty = 3f, GiveUpDistance = 140f, LongestRun = 600f;

        readonly Gate[] gates;
        public int Next { get; private set; }           // the gate to be passed next
        public bool Running { get; private set; }
        public float Elapsed { get; private set; }
        public int Missed { get; private set; }
        public int Gates => gates.Length - 2;
        public int Passed => Mathf.Max(0, Next - 1) - Missed;
        public float Total => Elapsed + Missed * MissPenalty;

        public CourseRun(Gate[] gates) { this.gates = gates; }

        public enum Outcome { None, Started, GatePassed, GateMissed, Finished, Abandoned }

        /// <summary>Moves the skier from one point to the next over dt; says what happened.</summary>
        public Outcome Step(Vector2 from, Vector2 to, float dt)
        {
            if (!Running)
            {
                if (Crossed(gates[0], from, to, out bool inside) && inside)
                {
                    Running = true;
                    Next = 1;
                    Elapsed = 0f;
                    Missed = 0;
                    return Outcome.Started;
                }
                return Outcome.None;
            }

            Elapsed += dt;
            if (Elapsed > LongestRun || (to - gates[Next].Centre).magnitude > GiveUpDistance) return Abandon();

            var result = Outcome.None;
            // Usually one gate at a time; a skier who goes round several is charged for each.
            while (Next < gates.Length && Crossed(gates[Next], from, to, out bool between))
            {
                bool finish = Next == gates.Length - 1;
                if (finish)
                {
                    if (!between) return result;        // round the finish posts: not finished yet
                    Running = false;
                    Next++;
                    return Outcome.Finished;
                }
                if (between) result = result == Outcome.None ? Outcome.GatePassed : result;
                else { Missed++; result = Outcome.GateMissed; }
                Next++;
            }
            return result;
        }

        Outcome Abandon()
        {
            Running = false;
            return Outcome.Abandoned;
        }

        public void Cancel() => Running = false;

        /// <summary>Whether the move crosses the gate's line going downhill, and if so whether between its poles.</summary>
        static bool Crossed(Gate gate, Vector2 from, Vector2 to, out bool between)
        {
            between = false;
            float a = Vector2.Dot(from - gate.Centre, gate.Forward), b = Vector2.Dot(to - gate.Centre, gate.Forward);
            if (!(a < 0f && b >= 0f)) return false;
            var at = Vector2.Lerp(from, to, a / (a - b));
            float lateral = Vector2.Dot(at - gate.Centre, gate.Right);
            // Far to the side is not this gate's line at all (the run may bend back on itself).
            if (Mathf.Abs(lateral) > gate.HalfWidth + 45f) return false;
            between = Mathf.Abs(lateral) <= gate.HalfWidth;
            return true;
        }
    }
}
