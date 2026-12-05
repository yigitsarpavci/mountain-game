using UnityEngine;

namespace Mountain
{
    /// <summary>What another player's ride sounds like from where you are.</summary>
    public class RemoteSounds
    {
        readonly Voice3D slide, engine, strokes;
        int stepWas;
        bool wasCrashed, wasGrounded = true;
        float fallSpeed;

        public RemoteSounds(Transform body, HorseVisual horse)
        {
            slide = Voice3D.Make("Their Snow", body, Vector3.zero, SoundBank.Get("ski-glide"), 80f);
            engine = Voice3D.Make("Their Engine", body, new Vector3(0f, 0.8f, 0f), SoundBank.Get("engine-quad"), 93f);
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
            bool skidding = state.Pose.Brake > 0.4f || state.Pose.BrakeTurn > 0.5f;
            slide.Clip = SoundBank.Get(kind == MoveKind.Snowboard ? skidding ? "board-slide" : "ski-glide2" : skidding ? "ski-skid" : "ski-glide");
            slide.level = sliding && state.Grounded && !state.Carried && !state.Crashed
                ? Mathf.InverseLerp(0.5f, 14f, speed) * (0.7f + 0.3f * Mathf.Abs(state.Edge) + (skidding ? 0.3f : 0f)) : 0f;
            slide.Pitch = 0.88f + 0.3f * Mathf.InverseLerp(3f, 28f, speed);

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
    }
}
