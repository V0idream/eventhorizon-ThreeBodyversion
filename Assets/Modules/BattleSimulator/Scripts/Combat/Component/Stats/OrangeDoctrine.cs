using System;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Unit;
using UnityEngine;

namespace Combat.Component.Stats
{
    // One instance per paid module on the live ship. Attack windows, costs
    // and defence responses are never attached to a blueprint or to a save.
    internal sealed class OrangeDoctrine
    {
        private readonly int _id;
        private float _duration, _cooldown, _bank, _dimensional, _window, _left, _amount, _trueShare;
        private double _settledLoss;
        private int _hits;
        private IShip _owner, _attacker;
        private Vector2 _origin;
        private bool _spent;
        private int _cue;
        private OrbitLight.Ticket _marker;
        private Vector2 _to;

        private OrangeDoctrine(int id) { _id = id; }

        internal static OrangeDoctrine Create(int id)
        {
            switch (id)
            {
                case 1056: case 1057: case 1058: case 1060:
                case 1061: case 1063: case 1081: return new OrangeDoctrine(id);
                default: return null;
            }
        }

        private void Clear()
        {
            _hits = 0;
            _bank = _dimensional = _window = 0;
            _settledLoss = 0d;
        }

        internal void Hit(IShip self, IUnit source, float loss, float trueDamage)
            => HitSettled(self, source, loss, trueDamage, loss);

        internal void HitSettled(IShip self, IUnit source, float loss, float trueDamage, float settled)
        {
            if (_spent || _cooldown > 0 || _left > 0 || loss <= 0 || source == null || self == null ||
                !self.Stats.IsAlive || self.State != UnitState.Active || SmallUniverseTransitEffect.IsInTransit(self)) return;
            var enemy = source.GetOwnerShip();
            if (enemy == null || enemy == self || !CombatRelations.AreEnemies(self.Type, enemy.Type)) return;

            var armor = self.Stats.Armor;
            var energy = self.Stats.Energy;
            var max = armor.MaxValue;
            if (max <= 0) return;

            if (_id == 1057 || _id == 1081)
            {
                if (armor.Percentage >= (_id == 1057 ? .40f : .45f)) return;
                if (_id == 1057)
                {
                    _spent = true;
                    armor.Get(-.24f * max);
                    energy.Get(-.40f * energy.MaxValue);
                }
                else
                {
                    if (!energy.Exists || !energy.TryGet(.08f * energy.MaxValue)) return;
                    _cooldown = 16f;
                    armor.Get(-.14f * max);
                }
                _origin = _to = self.Body.WorldPosition();
                _cue = 2;
                return;
            }

            if (_id == 1060 && _window <= 0) { Clear(); _window = 3f; }
            ++_hits;
            _bank += loss;
            _dimensional += Math.Min(loss, Math.Max(0, trueDamage));
            bool motion = _id == 1061 || _id == 1063;
            if (_id == 1060 || motion)
            {
                // The HP store quantizes its normalized value and returns a
                // rounded delta. Test the settled debits as an exact ratio
                // instead, with no tolerance that could admit a near miss.
                _settledLoss += settled;
                if (_id == 1060 && _hits < 2) return;
                if (_settledLoss * 100d < (double)max * (motion ? 6 : 10)) return;
            }
            else if (_bank < max * .10f) return;
            float charge = _id == 1061 || _id == 1058 ? .10f : .12f;
            if (!energy.Exists || !energy.TryGet(charge * energy.MaxValue))
            {
                Clear();
                return;
            }

            _cooldown = 8f;
            _origin = _to = self.Body.WorldPosition();
            _amount = Math.Min(max * .10f, _bank * (_id == 1060 ? .80f : .85f));
            _trueShare = _amount * Math.Min(1f, _dimensional / _bank);
            Clear();
            if (_id == 1060)
            {
                armor.Get(-_amount);
                _cue = 2;
                return;
            }

            _owner = self;
            _attacker = _id == 1058 ? enemy : null;
            _left = _duration = _id == 1056 ? 1.5f : _id == 1058 ? 1.3f : _id == 1061 ? 2.6f : 2.1f;
            _cue = 1;
        }

        internal void Advance(float seconds)
        {
            if (seconds <= 0) return;
            _cooldown = Math.Max(0, _cooldown - seconds);
            if (_window > 0 && (_window -= seconds) <= 0) Clear();
            if (_left <= 0 || _owner == null) return;
            if (!_owner.Stats.IsAlive || _owner.State != UnitState.Active ||
                SmallUniverseTransitEffect.IsInTransit(_owner)) { End(false); return; }

            _left -= seconds;
            var pos = _owner.Body.WorldPosition();
            float distance = Combat.Scene.BattlefieldGeometry.SqrDistance(_origin, pos);
            if (_id == 1063 && distance > 49f) { End(false); return; }
            bool moved = _id == 1061 && distance >= 64f;
            if (_left > 0 && !moved) return;
            _to = pos;
            if (_id == 1058)
            {
                if (_attacker == null || !_attacker.Stats.IsAlive || _attacker.State != UnitState.Active ||
                    !CombatRelations.AreEnemies(_owner.Type, _attacker.Type) ||
                    SmallUniverseTransitEffect.IsInTransit(_attacker) ||
                    Combat.Scene.BattlefieldGeometry.SqrDistance(pos, _attacker.Body.WorldPosition()) > 180f * 180f)
                {
                    End(false);
                    return;
                }
                _to = _attacker.Body.WorldPosition();
                _attacker.Affect(new Impact { EnergyDamage = _amount - _trueShare, TrueDamage = _trueShare }, _owner);
            }
            else
            {
                if (_id == 1061 && !moved) { End(false); return; }
                float amount = _id == 1056 ? _amount : _owner.Stats.Armor.MaxValue * (moved ? .09f : .095f);
                _owner.Stats.Armor.Get(-amount);
            }
            End(true);
        }

        private void End(bool success)
        {
            if (_owner != null && _owner.Body != null)
            {
                var position = _owner.Body.WorldPosition();
                _origin = _id == 1061 || _id == 1063
                    ? Combat.Scene.BattlefieldGeometry.NearestEquivalent(position, _origin) : position;
                if (!success) _to = _origin;
            }
            _left = 0;
            _attacker = _owner = null;
            _cue = success ? 2 : 3;
        }

        internal void View()
        {
            if (_cue == 0) return;
            if (_cue == 1 && _owner != null && _left > 0)
            {
                var position = _owner.Body.WorldPosition();
                var anchor = _id == 1061 || _id == 1063
                    ? Combat.Scene.BattlefieldGeometry.NearestEquivalent(position, _origin) : position;
                _marker = OrbitLight.Track(_marker, _id, anchor, anchor, 1f - _left / _duration);
                return;
            }
            _marker.Stop();
            _marker = OrbitLight.Show(_id, _origin, _to, _cue, _left);
            _cue = 0;
        }
    }
}
