using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Spins and steers a vehicle's wheels and its handlebar or steering wheel, and lets each
    /// wheel ride up and down on its own spring over bumps, landings and rough snow.
    /// </summary>
    public class AtvVisual : MonoBehaviour
    {
        const float MaxSteer = 28f;
        const float Travel = 0.11f, Droop = 0.09f;      // how far a wheel can give, and hang, m

        public float wheelRadius = 0.27f;

        public RiderMotor motor;
        public Transform[] wheelSpin;       // all four
        public Transform[] frontPivots;     // the two that steer
        public Transform handlebar;
        public Transform rearLeft, rearRight;

        float spin, turning, fallSpeed;
        bool wasAirborne;
        Transform[] pivots;                 // what each wheel hangs from
        Vector3[] homes;
        float[] give, giving;               // each spring: where it is (positive = pushed up) and how fast it moves

        public Vector3 RearContactLeft => rearLeft.position - transform.up * wheelRadius;
        public Vector3 RearContactRight => rearRight.position - transform.up * wheelRadius;

        void Awake()
        {
            // A wheeled one has each wheel on its own pivot. A snowmobile's rollers sit fixed
            // in their belt, so there it is the two front skis that ride up and down.
            bool wheeled = wheelSpin.Length > 0 && wheelSpin[0].parent != transform;
            int count = wheeled ? wheelSpin.Length : frontPivots.Length;
            pivots = new Transform[count];
            homes = new Vector3[count];
            give = new float[count];
            giving = new float[count];
            for (int i = 0; i < count; i++)
            {
                pivots[i] = wheeled ? wheelSpin[i].parent : frontPivots[i];
                homes[i] = pivots[i].localPosition;
            }
        }

        /// <summary>One step of a wheel's spring toward where the ground wants it.</summary>
        public static void Spring(ref float at, ref float rate, float wanted, float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                rate += ((wanted - at) * 260f - rate * 17f) * h;
                at += rate * h;
            }
        }

        /// <summary>Used when there is no motor: another player's vehicle.</summary>
        [System.NonSerialized] public RideFeed feed;

        void LateUpdate()
        {
            if (motor)
                feed = new RideFeed
                {
                    Position = motor.transform.position, Velocity = motor.Body.linearVelocity, Forward = motor.visual.forward,
                    Grounded = motor.Grounded, Throttle = motor.Throttle, Edge = motor.Edge
                };
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var velocity = feed.Velocity;
            float speed = Vector3.Dot(velocity, feed.Forward);
            bool airborne = !feed.Grounded;
            // In the air the engine spins the wheels up by itself.
            float wanted = speed / wheelRadius * Mathf.Rad2Deg;
            turning = airborne ? Mathf.MoveTowards(turning, wanted + feed.Throttle * 900f, 1800f * dt) : wanted;
            spin = Mathf.Repeat(spin + turning * dt, 360f);
            foreach (var wheel in wheelSpin) wheel.localRotation = Quaternion.Euler(spin, 0f, 0f);

            var steer = Quaternion.Euler(0f, feed.Edge * MaxSteer, 0f);
            foreach (var pivot in frontPivots) pivot.localRotation = steer;
            handlebar.localRotation = steer;

            float thump = 0f;
            if (airborne) fallSpeed = Mathf.Max(0f, -velocity.y);
            else if (wasAirborne) thump = Mathf.Min(1.6f, fallSpeed * 0.22f);
            wasAirborne = airborne;

            float rough = Mathf.InverseLerp(1f, 14f, Mathf.Abs(speed)) * 0.022f;
            var middle = feed.Position;
            float level = airborne ? 0f : MountainShape.Height(middle.x, middle.z);
            for (int i = 0; i < pivots.Length; i++)
            {
                float target = -Droop;
                if (!airborne)
                {
                    var spot = transform.TransformPoint(new Vector3(homes[i].x, 0f, homes[i].z));
                    float off = MountainShape.Height(spot.x, spot.z) - level - (spot.y - middle.y);
                    if (Mathf.Abs(off) > 0.35f) off = 0f;       // a floor or deck: nothing to be told
                    // Ruts and lumps too small for the ground to show, each wheel meeting its own.
                    off += (Mathf.PerlinNoise(spot.x * 1.7f, spot.z * 1.7f) - 0.5f) * 2f * rough;
                    target = Mathf.Clamp(off, -Droop, Travel);
                }
                giving[i] += thump;
                Spring(ref give[i], ref giving[i], target, dt);
                give[i] = Mathf.Clamp(give[i], -Droop * 1.2f, Travel * 1.2f);
                pivots[i].localPosition = homes[i] + new Vector3(0f, give[i], 0f);
            }
        }
    }
}
