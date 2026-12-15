using System;

namespace GameServices.Player
{
    // A scene owns this clock. Switching the piloted hull drops partial scans /
    // pending anneals but cannot refresh the cooldowns.
    internal sealed class ThreeBodyTrialPulse
    {
        private object _lock;
        private float _lockTime;
        private float _scanCooldown;
        private float _recoveryCooldown;
        private float _lastHull;
        private float _window;
        private float _loss;
        private float _anneal;
        private float _repair;
        private float _ceiling;

        internal void ChangeShip(float hull)
        {
            _lock = null;
            _lockTime = _window = _loss = _anneal = _repair = 0f;
            _lastHull = hull;
        }

        // The caller supplies a target only after testing allegiance, visibility,
        // range and transit. Changing the target starts a fresh dwell period.
        internal bool Scan(float dt, object target)
        {
            if (dt <= 0f) return false;
            _scanCooldown = Math.Max(0f, _scanCooldown - dt);
            if (target == null || !ReferenceEquals(_lock, target) || _scanCooldown > 0f)
            {
                _lock = target;
                _lockTime = 0f;
            }
            if (target == null || _scanCooldown > 0f) return false;
            _lockTime += dt;
            if (_lockTime < 1.5f) return false;
            _scanCooldown = 8f;
            _lockTime = 0f;
            return true;
        }

        internal static bool CanInterrupt(Trial mode, float fraction, bool alreadyJammed)
        {
            return mode == Trial.Interrupt && fraction >= 0.30f && !alreadyJammed;
        }

        internal static float ListenGain(Trial mode, float targetFraction, float fraction)
        {
            return mode == Trial.Listen && targetFraction >= 0.60f
                ? Math.Max(0f, Math.Min(0.05f, 1f - fraction)) : 0f;
        }

        internal enum Reaction { None, Recover, Shield, Tempering, Cancelled, Repair }

        // Ratios are relative to each ship's own maximum. Sampling takes place
        // after simulation, so a shield-only hit is not hull damage.
        internal Reaction Observe(float dt, Trial mode, float hull, float energy, bool shield, out float amount)
        {
            amount = 0f;
            if (dt <= 0f) return Reaction.None;
            var loss = _lastHull - hull;
            _lastHull = hull;
            _recoveryCooldown = Math.Max(0f, _recoveryCooldown - dt);
            if (hull <= 0f || ThreeBodyResearch.Root(mode) != Trial.Lattice)
            {
                ChangeShip(hull);
                return Reaction.None;
            }
            if (_anneal > 0f)
            {
                if (loss > 0f || mode != Trial.Anneal)
                {
                    _anneal = 0f;
                    return Reaction.Cancelled;
                }
                _anneal -= dt;
                if (_anneal > 0f) return Reaction.None;
                if (energy < 0.35f || hull >= _ceiling) return Reaction.Cancelled;
                amount = Math.Min(_repair, _ceiling - hull);
                return Reaction.Repair;
            }
            if (_recoveryCooldown > 0f) return Reaction.None;
            _window -= dt;
            if (_window <= 0f) _loss = 0f;
            if (loss <= 0f) return Reaction.None;
            if (_loss == 0f)
            {
                _window = 2f;
                _ceiling = hull + loss;
            }
            _loss += loss;
            if (_loss < 0.04f - 0.000001f) return Reaction.None;
            _recoveryCooldown = 12f;
            _repair = Math.Min(0.025f, 0.5f * _loss);
            _window = _loss = 0f;
            if (mode == Trial.Anneal)
            {
                _anneal = 2f;
                return Reaction.Tempering;
            }
            if (mode == Trial.Deflect && shield)
            {
                amount = 0.06f;
                return Reaction.Shield;
            }
            amount = 0.05f;
            return Reaction.Recover;
        }
    }
}
