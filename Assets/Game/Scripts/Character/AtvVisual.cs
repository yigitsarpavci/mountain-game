using UnityEngine;

namespace Mountain
{
    /// <summary>Spins and steers a vehicle's wheels and its handlebar or steering wheel.</summary>
    public class AtvVisual : MonoBehaviour
    {
        const float MaxSteer = 28f;

        public float wheelRadius = 0.27f;

        public RiderMotor motor;
        public Transform[] wheelSpin;       // all four
        public Transform[] frontPivots;     // the two that steer
        public Transform handlebar;
        public Transform rearLeft, rearRight;

        float spin;

        public Vector3 RearContactLeft => rearLeft.position - transform.up * wheelRadius;
        public Vector3 RearContactRight => rearRight.position - transform.up * wheelRadius;

        void LateUpdate()
        {
            float speed = Vector3.Dot(motor.Body.linearVelocity, motor.visual.forward);
            spin = Mathf.Repeat(spin + speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime, 360f);
            foreach (var wheel in wheelSpin) wheel.localRotation = Quaternion.Euler(spin, 0f, 0f);

            var steer = Quaternion.Euler(0f, motor.Edge * MaxSteer, 0f);
            foreach (var pivot in frontPivots) pivot.localRotation = steer;
            handlebar.localRotation = steer;
        }
    }
}
