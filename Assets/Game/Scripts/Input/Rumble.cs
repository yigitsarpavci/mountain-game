using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// Short shakes of the gamepad: a crash, a hard landing, catching a rail. Each one stops
    /// by itself; a paused game, a lost window or the setting being off stops it at once.
    /// </summary>
    public class Rumble : MonoBehaviour
    {
        static Rumble runner;
        float until, low, high;

        /// <summary>Shakes the pad: low is the heavy motor, high the light buzz (0..1), for seconds.</summary>
        public static void Shake(float lowMotor, float highMotor, float seconds)
        {
            if (!GameSettings.Rumble || Gamepad.current == null) return;
            if (!runner)
            {
                runner = new GameObject("Rumble").AddComponent<Rumble>();
                DontDestroyOnLoad(runner.gameObject);
            }
            // A stronger shake takes over; a weaker one does not cut a strong one short.
            if (Time.unscaledTime < runner.until && lowMotor + highMotor < runner.low + runner.high) return;
            runner.low = Mathf.Clamp01(lowMotor);
            runner.high = Mathf.Clamp01(highMotor);
            runner.until = Time.unscaledTime + seconds;
            Gamepad.current.SetMotorSpeeds(runner.low, runner.high);
        }

        void Update()
        {
            bool stop = Time.unscaledTime >= until || Time.timeScale == 0f || !GameSettings.Rumble || !Application.isFocused;
            if (!stop || (low == 0f && high == 0f)) return;
            low = high = 0f;
            Gamepad.current?.SetMotorSpeeds(0f, 0f);
        }

        void OnDisable() => Gamepad.current?.SetMotorSpeeds(0f, 0f);
    }
}
