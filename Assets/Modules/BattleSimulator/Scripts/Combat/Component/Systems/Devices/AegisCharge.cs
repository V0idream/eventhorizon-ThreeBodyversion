using System;

namespace Combat.Component.Systems.Devices
{
    // Pure lifecycle. The engine adapter owns input serialization and rendering.
    internal sealed class AegisCharge
    {
        private readonly float _duration;
        private float _remaining;
        private double _stored;
        internal AegisCharge(float duration) { _duration = duration; }
        internal bool Open { get; private set; }
        internal float Cooldown => _remaining / _duration;
        internal double Stored => _stored;
        internal void Tick(float seconds)
        {
            if (seconds > 0 && !float.IsInfinity(seconds))
                _remaining = Math.Max(0, _remaining - seconds);
        }
        internal bool Toggle(out double release)
        {
            release = 0;
            if (_remaining > 0) return false;
            if (!Open) { Open = true; return true; }
            Open = false;
            _remaining = _duration;          // Empty release still enters cooldown.
            release = _stored;
            _stored = 0;                     // Clear before any recipient is called.
            return true;
        }
        internal bool Absorb(double amount, bool mayCharge)
        {
            if (!Open || !(amount > 0) || double.IsInfinity(amount)) return false;
            if (mayCharge) _stored += amount;
            return true;
        }
        internal void Cancel()
        {
            Open = false;
            _stored = 0;
        }
        internal static float Share(double amount, int count) =>
            count > 0 && amount > 0 ? (float)Math.Min(float.MaxValue, amount / count) : 0;
    }
}

