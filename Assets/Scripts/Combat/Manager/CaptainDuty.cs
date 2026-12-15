using System.Collections.Generic;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit.Classification;
using Combat.Domain;
using Combat.Unit;
using Combat.Unit.Ship.Effects.Special;
using GameDatabase.Enums;
using GameServices.Captains;
using Services.Localization;
using UnityEngine;

namespace Combat.Manager
{
    /// <summary>
    /// Per-combat duty, with no mutable static state. The scene's active
    /// PlayerFleet hull is authoritative; escorts, converted enemies and
    /// player-owned drones can also have UnitSide.Player.
    /// </summary>
    internal sealed class CaptainDuty
    {
        private const float WarningCooldown = 20f;
        private const float EchoCooldown = 12f;
        private const float RepairCooldown = 20f;
        private const float TrackSeconds = 2f;
        private const float PulseSeconds = 4f;
        private const float SafeSeconds = 5f;
        private const int MaximumCharges = 2;
        private const float Epsilon = 0.00002f;

        internal CaptainId Selected { get; private set; }
        internal bool Enabled { get; private set; }

        private ILocalization _locale;
        private IShip _hull;
        private IShipInfo _record;
        private IList<IShipEffect> _effects;
        private IShip _tracked;
        private int _uses;
        private float _cooldown;
        private float _progress;
        private float _pulse;
        private float _lastArmor;
        private bool _armed;

        internal void Begin(CaptainId captain, bool rts, bool multiplayer, ILocalization locale)
        {
            Detach();
            // Also reject a stale ID passed directly by a replay or old caller.
            Selected = CaptainService.IsListed(captain) ? captain : CaptainId.ZhangBeihai;
            Enabled = !rts && !multiplayer && (Selected == CaptainId.LateSignal ||
                Selected == CaptainId.Afterbeat || Selected == CaptainId.LinHui);
            _locale = locale;
            _uses = 0;
            _cooldown = 0f;
        }

        // Dropping a lock, changing ships or entering a replacement screen
        // must never transfer a pulse or refund a charge to the next hull.
        internal void Detach()
        {
            _hull = null;
            _record = null;
            _effects = null;
            _tracked = null;
            _progress = _pulse = _lastArmor = 0f;
            _armed = false;
        }

        internal void Tick(IShip hull, IShip locked, IFleetModel fleet, float dt)
        {
            if (!Enabled || !(dt > 0f) || float.IsInfinity(dt)) return;
            if (!Eligible(hull, fleet))
            {
                Detach();
                return;
            }

            // Cooldowns only advance during controlled, unpaused combat.
            var available = Mathf.Max(0f, dt - _cooldown);
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            if (_cooldown < Epsilon) _cooldown = 0f;

            switch (Selected)
            {
                case CaptainId.LateSignal:
                    Listen(hull);
                    break;
                case CaptainId.Afterbeat:
                    Echo(hull, locked, dt, available);
                    break;
                case CaptainId.LinHui:
                    Return(hull, available);
                    break;
            }
        }

        private bool Eligible(IShip ship, IFleetModel fleet)
        {
            if (!ship.IsActive() || ship.Type == null || ship.Type.Class != UnitClass.Ship ||
                ship.Type.Owner != null || ship.Type.SideOverride.HasValue || ship.Type.Side != UnitSide.Player ||
                ship.Stats == null || !ship.Stats.IsAlive || ship.Effects == null || fleet == null ||
                ship.Specification == null || ship.Specification.Info.ShipType == ShipType.Starbase ||
                ship.Specification.Info.ShipType == ShipType.Drone ||
                ship.Specification.Stats?.Autopilot != false || ship is Ship { IsArriving: true })
                return false;

            // GetInfo is an allocation-free scan. The same instance can remain
            // live for a tick after the fleet has lost or replaced its record.
            var record = fleet.GetInfo(ship);
            if (record == null || !ReferenceEquals(record.ShipUnit, ship) ||
                record.Side != UnitSide.Player || record.IsCollaborativeAlly || record.Status != ShipStatus.Active)
                return false;
            if (!ReferenceEquals(_hull, ship) || !ReferenceEquals(_record, record))
            {
                Detach();
                _record = record;
                _hull = ship;
                // ShipEffects.All returns a live AsReadOnly wrapper. Keep one per hull.
                _effects = ship.Effects.All;
                _lastArmor = ship.Stats.Armor.Percentage;
            }

            for (var i = 0; i < _effects.Count; ++i)
            {
                var effect = _effects[i];
                if ((effect is ShipRetreatEffect || effect is SmallUniverseTransitEffect) && effect.IsAlive)
                    return false;
            }
            return true;
        }

        private void Listen(IShip hull)
        {
            if (_uses >= MaximumCharges) return;
            var shield = hull.Stats.Shield;
            var above = shield.Exists ? shield.Percentage > 0.25f : hull.Stats.Armor.Percentage > 0.50f;
            var crossing = _armed && !above;
            _armed = above;
            // A damaged reserve does not trigger just by entering. Existing
            // stealth is left untouched and cannot be extended by the captain.
            if (!crossing || _cooldown > 0f || RadarStatus.IsStealthed(hull)) return;

            RadarStatus.ApplyStealth(hull, 3f);
            ++_uses;
            _cooldown = WarningCooldown;
            hull.Broadcast(CaptainLabels.Text(_locale, "LateSignalTrigger", "静默交班：隐匿 3 秒"),
                new Color(0.39f, 0.93f, 0.95f));
        }

        private void Echo(IShip hull, IShip target, float dt, float available)
        {
            var energy = hull.Stats.Energy;
            if (!energy.Exists || !target.IsActive() || target.Type == null ||
                target.Type.Class != UnitClass.Ship || target.Type.Owner != null ||
                target.Type.Side != UnitSide.Enemy || target.Type.SideOverride.HasValue ||
                target.Stats == null || !target.Stats.IsAlive || target.Specification == null ||
                target.Specification.Info.ShipType == ShipType.Drone || target is Ship { IsArriving: true } ||
                !CombatRelations.AreEnemies(hull.Type, target.Type) ||
                !RadarStatus.CanDetect(hull, target))
                target = null;

            if (!ReferenceEquals(_tracked, target))
            {
                _tracked = target;
                _progress = _pulse = 0f;
            }
            if (target == null) return;

            if (_pulse <= 0f)
            {
                if (_cooldown > 0f) return;
                var previous = _progress;
                _progress = Mathf.Min(TrackSeconds, previous + available);
                if (_progress + Epsilon < TrackSeconds || !(energy.Percentage < 1f)) return;
                // Charge only for time *after* the lock threshold.
                dt = Mathf.Max(0f, available - (TrackSeconds - previous));
                _progress = 0f;
                _pulse = PulseSeconds;
                _cooldown = Mathf.Max(0f, EchoCooldown - dt);
                hull.Broadcast(CaptainLabels.Text(_locale, "AfterbeatTrigger", "同拍回声：保持锁定，持续回能"),
                    new Color(1f, 0.74f, 0.42f));
            }

            float grant = Mathf.Min(_pulse, dt);
            if (grant > 0f) energy.Get(-energy.MaxValue * 0.10f * grant);
            _pulse = Mathf.Max(0f, _pulse - grant);
        }

        private void Return(IShip hull, float available)
        {
            if (_uses >= MaximumCharges) return;
            var armor = hull.Stats.Armor;
            var now = armor.Percentage;
            var lost = now + Epsilon < _lastArmor;
            _lastArmor = now;
            if (!armor.Exists || now > 0.60f || now <= 0f || lost || _cooldown > 0f)
            {
                _progress = 0f;
                return;
            }
            // TimeFromLastHit catches a hit followed by simultaneous healing.
            // A shield-only hit does not break a safe hull segment.
            _progress = Mathf.Min(_progress + available, hull.Stats.TimeFromLastHit);
            if (_progress + Epsilon < SafeSeconds) return;

            armor.Get(-armor.MaxValue * 0.20f);
            _lastArmor = armor.Percentage;
            _progress = 0f;
            _cooldown = RepairCooldown;
            ++_uses;
            hull.Broadcast(CaptainLabels.Text(_locale, "LinHuiTrigger", "折面返航：已修复 20% 装甲"),
                new Color(0.58f, 1f, 0.73f));
        }
    }
}
