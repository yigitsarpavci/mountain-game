using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Looks after every bendable pole from one place. Hundreds of separate updates would
    /// cost far more than one loop that only wakes the poles near the rider.
    /// </summary>
    public class BendableField : MonoBehaviour
    {
        public RiderMotor rider;
        public BendablePole[] poles;

        Vector3[] places;
        Vector3 previous;

        void Start()
        {
            places = new Vector3[poles.Length];
            for (int i = 0; i < poles.Length; i++) places[i] = poles[i].transform.position;
            previous = rider.transform.position;
        }

        void Update()
        {
            var now = rider.transform.position;
            if ((now - previous).sqrMagnitude > 100f) previous = now;      // travelled to a station
            float dt = Time.deltaTime;
            var velocity = rider.Body.linearVelocity;
            for (int i = 0; i < poles.Length; i++)
            {
                float dx = now.x - places[i].x, dz = now.z - places[i].z;
                if (dx * dx + dz * dz > 100f && poles[i].Resting) continue;
                poles[i].Tick(now, previous, velocity, dt);
            }
            previous = now;
        }
    }
}
