using UnityEngine;

namespace Mountain
{
    /// <summary>What another player's ride sounds like from where you are.</summary>
    public class RemoteSounds
    {
        readonly Voice3D slide, engine, flight, strokes;
        MapId railsFor;
        bool railsLoaded;
        LiftPath[] rails;
        int stepWas;
        bool wasCrashed, wasGrounded = true;
        float fallSpeed;

        public RemoteSounds(Transform body, HorseVisual horse)
        {
            slide = Voice3D.Make("Their Snow", body, Vector3.zero, SoundBank.Get("ski-glide"), 80f);
            engine = Voice3D.Make("Their Engine", body, new Vector3(0f, 0.8f, 0f), SoundBank.Get("engine-quad"), 93f);
            flight = Voice3D.Make("Their Wind", body, new Vector3(0f, 1.2f, 0f), SoundBank.Get("wind-strong"), 105f);
            strokes = Voice3D.Make("Their Knocks", body, new Vector3(0f, 0.3f, 0f), null, 74f, false);
            if (!horse) return;
            horse.HoofLanded += (leg, speed) => strokes.Once(SoundBank.Any("hoof"), 0.5f + 0.05f * speed, leg < 2 ? 1.05f : 0.95f);
            horse.Snorted += () => strokes.Once(SoundBank.Get("horse-snort"), 0.9f);
        }

        public void Tick(in RiderState state)
        {
            var kind = state.Kind;
            float speed = state.Velocity.magnitude;
            bool sliding = kind is MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled;
            bool skidding = state.Pose.Brake > 0.4f || Mathf.Abs(state.Pose.BrakeTurn) > 0.5f;
            bool canGrind = kind is MoveKind.Ski or MoveKind.Snowboard && state.Grounded && !state.Carried && !state.Crashed;
            bool grinding = canGrind && (Mathf.Abs(state.Pose.RailAcross) > 0.25f || (speed > 0.6f && OnRail(state.Position)));
            if (grinding)
            {
                // Steel on a rail: the same high, thin scrape as RiderAudio.
                slide.Clip = SoundBank.Get("board-slide");
                slide.level = Mathf.InverseLerp(0.5f, 12f, speed) * 0.9f;
                slide.Pitch = 1.5f + 0.25f * Mathf.InverseLerp(2f, 18f, speed);
            }
            else
            {
                slide.Clip = SoundBank.Get(kind == MoveKind.Snowboard ? skidding ? "board-slide" : "ski-glide2" : skidding ? "ski-skid" : "ski-glide");
                slide.level = sliding && state.Grounded && !state.Carried && !state.Crashed
                    ? Mathf.InverseLerp(0.5f, 14f, speed) * (0.7f + 0.3f * Mathf.Abs(state.Edge) + (skidding ? 0.3f : 0f)) : 0f;
                slide.Pitch = 0.88f + 0.3f * Mathf.InverseLerp(3f, 28f, speed);
            }

            bool wingsuit = state.Wingsuit && !state.Grounded && !state.Crashed && !state.Carried;
            bool wing = state.WingOpen && !state.Grounded && !state.Crashed && !state.Carried;
            bool flying = wingsuit || wing;
            if (flying) flight.Clip = SoundBank.Get(wingsuit ? "wind-strong" : "wind");
            flight.level = flying ? Mathf.InverseLerp(4f, wingsuit ? 45f : 28f, speed) * (wingsuit ? 0.95f : 0.7f) : 0f;
            flight.Pitch = wingsuit
                ? 0.95f + 0.55f * Mathf.InverseLerp(12f, 65f, speed)
                : 0.85f + 0.35f * Mathf.InverseLerp(6f, 30f, speed);

            bool driving = kind is MoveKind.Atv or MoveKind.Snowmobile or MoveKind.Car && !state.Crashed;
            if (driving) engine.Clip = SoundBank.Get(RiderAudio.EngineOf(kind));
            float revs = driving ? RiderAudio.Revs(kind, speed / Mathf.Max(1f, VehicleTuning.For(kind).MaxSpeed), Mathf.Abs(state.Throttle)) : 0f;
            engine.level = driving ? 0.5f + 0.4f * revs : 0f;
            engine.Pitch = 0.82f + 0.85f * revs;

            // A step each time the walking cycle passes a footfall.
            int step = Mathf.FloorToInt(state.Pose.WalkPhase / Mathf.PI);
            if (step != stepWas && kind == MoveKind.Walk && state.Pose.Walk > 0.2f && !state.Pose.Skiing && state.Grounded && !state.Carried)
                strokes.Once(SoundBank.Any(IndoorArea.At(state.Position) ? "step-wood" : "step-snow"), 0.3f, Random.Range(0.92f, 1.08f));
            stepWas = step;

            if (state.Crashed && !wasCrashed) strokes.Once(SoundBank.Any("step-snow"), 1f, 0.55f);
            if (state.Grounded && !wasGrounded && fallSpeed > 3f && !state.Carried)
                strokes.Once(SoundBank.Any("step-snow"), Mathf.InverseLerp(2f, 11f, fallSpeed), 0.65f);
            if (!state.Grounded) fallSpeed = -state.Velocity.y;
            wasGrounded = state.Grounded;
            wasCrashed = state.Crashed;
        }

        bool OnRail(Vector3 position)
        {
            var map = MountainShape.Map;
            if (map == null) return false;
            if (!railsLoaded || railsFor != map.Id)
            {
                railsLoaded = true;
                railsFor = map.Id;
                rails = new LiftPath[RailLayout.Count];
                for (int i = 0; i < rails.Length; i++) rails[i] = RailLayout.Path(i);
            }
            for (int i = 0; i < rails.Length; i++)
            {
                var path = rails[i];
                if ((path.PointAt(path.Length * 0.5f) - position).sqrMagnitude > path.Length * path.Length) continue;
                RailLayout.Nearest(path, position, out float sideways, out float above);
                if (sideways <= RailLayout.HalfWidth(RailLayout.Kind(i)) + 0.2f && Mathf.Abs(above) < 0.25f) return true;
            }
            return false;
        }
    }
}
