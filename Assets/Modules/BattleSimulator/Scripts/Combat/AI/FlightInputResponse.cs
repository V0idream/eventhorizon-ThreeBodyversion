using UnityEngine;

namespace Combat.Ai
{
    /// <summary>Radial dead zone followed by continuous, full-range thrust.</summary>
    public static class FlightInputResponse
    {
        public const float DeadZone = 0.15f;

        public static Vector2 Joystick(float x, float y)
        {
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y))
                return Vector2.zero;
            var input = new Vector2(x, y);
            var magnitude = input.magnitude;
            if (magnitude <= DeadZone) return Vector2.zero;
            return input / magnitude * Mathf.Clamp01((magnitude - DeadZone) / (1f - DeadZone));
        }
    }
}
