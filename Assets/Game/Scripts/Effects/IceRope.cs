using UnityEngine;

namespace Mountain
{
    /// <summary>The rope, the screws, and the chips and sound of the axes while someone is on the ice.</summary>
    [DefaultExecutionOrder(60)]
    public class IceRope : MonoBehaviour
    {
        RiderMotor motor;
        RiderAnimator animator;
        LineRenderer rope;
        Transform[] screws;
        ParticleSystem chips;
        AudioSource sound;
        AudioClip[] blows;
        int heard;
        IceClimb on;

        public static void Ensure(RiderMotor motor)
        {
            if (!motor.GetComponent<IceRope>()) motor.gameObject.AddComponent<IceRope>();
        }

        void Awake()
        {
            motor = GetComponent<RiderMotor>();
            animator = GetComponent<RiderAnimator>();
            var holder = new GameObject("Climbing Rope").transform;
            rope = holder.gameObject.AddComponent<LineRenderer>();
            rope.useWorldSpace = true;
            rope.widthMultiplier = 0.013f;
            rope.numCapVertices = 2;
            rope.numCornerVertices = 3;
            rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            rope.sharedMaterial = ResortProps.Surface("ClimbRope", new Color(0.95f, 0.32f, 0.06f), 0.12f);
            var steel = ResortProps.Surface("IceScrew", new Color(0.62f, 0.65f, 0.68f), 0.6f);
            var sling = ResortProps.Surface("ScrewSling", new Color(0.08f, 0.42f, 0.75f), 0.1f);
            screws = new Transform[12];
            for (int i = 0; i < screws.Length; i++)
            {
                // A hanger standing out of the ice, and the sling the rope runs through.
                var s = screws[i] = new GameObject("Ice Screw").transform;
                s.SetParent(holder, false);
                ResortProps.Part(s, PrimitiveType.Cylinder, steel, new Vector3(0f, 0f, 0.015f), new Vector3(0.022f, 0.035f, 0.022f), Quaternion.Euler(90f, 0f, 0f));
                ResortProps.Part(s, PrimitiveType.Cylinder, steel, new Vector3(0f, 0f, 0.05f), new Vector3(0.05f, 0.004f, 0.05f), Quaternion.Euler(90f, 0f, 0f));
                ResortProps.Part(s, PrimitiveType.Cube, sling, new Vector3(0f, -0.075f, 0.06f), new Vector3(0.014f, 0.13f, 0.004f));
                s.gameObject.SetActive(false);
            }
            rope.enabled = false;
            var smoke = GetComponent<SmokeEffects>();
            if (smoke && smoke.material)
                chips = ParticleFactory.Create("Ice Chips", transform, smoke.material, 160, 1.1f, ParticleSystemSimulationSpace.World);
            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0.6f;
            blows = new[] { SoundKit.PoleHit("ice-axe-1", 71), SoundKit.PoleHit("ice-axe-2", 72), SoundKit.PoleHit("ice-axe-3", 73) };
        }

        void OnDestroy() { if (rope) Destroy(rope.gameObject); }

        void LateUpdate()
        {
            var climb = motor.Ice;
            if (climb == null)
            {
                if (on == null) return;
                on = null;
                rope.enabled = false;
                foreach (var s in screws) if (s) s.gameObject.SetActive(false);
                return;
            }
            if (on != climb) { on = climb; heard = climb.Blows; }
            rope.enabled = true;
            var wall = climb.Wall;
            var turn = Quaternion.LookRotation(wall.outward);
            var harness = animator && animator.body ? animator.body.TransformPoint(new Vector3(0f, 0.98f, 0.17f)) : transform.position + Vector3.up;

            int placed = Mathf.Min(climb.Screws.Count, screws.Length);
            for (int i = 0; i < screws.Length; i++)
            {
                bool show = i < placed;
                if (screws[i].gameObject.activeSelf != show) screws[i].gameObject.SetActive(show);
                if (!show) continue;
                var s = climb.Screws[climb.Screws.Count - placed + i];
                screws[i].SetPositionAndRotation(wall.At(s.x, wall.FootY(s.x) + s.y), turn);
            }

            const int bow = 8;      // points of the hanging length between the last hold and the climber
            int holds = climb.FromTop ? 1 : placed + 1;
            rope.positionCount = holds + bow;
            Vector3 last;
            if (climb.FromTop)
            {
                last = wall.At(climb.U, wall.TopY(climb.U)) + wall.outward * 0.06f;
                rope.SetPosition(0, last);
            }
            else
            {
                last = wall.At(climb.U, wall.FootY(climb.U)) + wall.outward * 0.35f + Vector3.up * 0.03f;
                rope.SetPosition(0, last);
                for (int i = 0; i < placed; i++)
                {
                    last = screws[i].TransformPoint(new Vector3(0f, -0.14f, 0.065f));
                    rope.SetPosition(i + 1, last);
                }
            }
            bool taut = climb.FromTop || climb.State == IceClimb.Phase.Slipping;
            float sag = taut ? 0.02f : 0.06f + 0.05f * Vector3.Distance(last, harness);
            for (int i = 1; i <= bow; i++)
            {
                float t = i / (float)bow;
                rope.SetPosition(holds + i - 1, Vector3.Lerp(last, harness, t) + (Vector3.down + wall.outward * 0.4f) * (sag * 4f * t * (1f - t)));
            }

            if (climb.Blows == heard) return;
            heard = climb.Blows;
            bool right = heard % 2 == 0;
            var hit = animator && animator.axes != null && animator.axes.Length == 2 && animator.axes[right ? 1 : 0]
                ? animator.axes[right ? 1 : 0].TransformPoint(new Vector3(0f, 0.44f, 0.16f)) : harness + Vector3.up;
            sound.pitch = Random.Range(0.72f, 0.95f);
            sound.PlayOneShot(blows[heard % blows.Length], 0.55f * GameSettings.Effects);
            if (!chips) return;
            for (int i = 0; i < 9; i++)
                chips.Emit(new ParticleSystem.EmitParams
                {
                    position = hit,
                    velocity = wall.outward * Random.Range(0.4f, 1.6f) + Random.insideUnitSphere * 0.8f + Vector3.up * 0.4f,
                    startSize = Random.Range(0.008f, 0.03f),
                    startLifetime = Random.Range(0.5f, 1.2f),
                    startColor = new Color(0.86f, 0.94f, 1f, 0.9f)
                }, 1);
        }
    }
}
