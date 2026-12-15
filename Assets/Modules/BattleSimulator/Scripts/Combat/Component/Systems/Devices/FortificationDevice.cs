using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Stats;
using Combat.Component.Triggers;
using GameDatabase.DataModel;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    public class FortificationDevice : SystemBase, IDevice, IFeaturesModification, IStatsModification
    {
        public FortificationDevice(IShip ship, DeviceStats deviceSpec, int keyBinding)
            : base(keyBinding, deviceSpec.ControlButtonIcon)
        {
			DeviceClass = deviceSpec.DeviceClass;
            MaxCooldown = deviceSpec.Cooldown;

            _ship = ship;
            _activeColor = deviceSpec.Color;
            _energyCost = deviceSpec.EnergyConsumption;

            _power = deviceSpec.Power / 100;
            if (_power == 0)
            {
                _power = 0.5f;
            }
        }

		public GameDatabase.Enums.DeviceClass DeviceClass { get; }
		public override bool CanBeActivated { get { return base.CanBeActivated && (_isEnabled || _ship.Stats.Energy.Value >= _energyCost); } }

        public override IStatsModification StatsModification { get { return this; } }
        public bool TryApplyModification(ref Resistance data)
        {
            if (_isEnabled)
            {
                // We don't want to get into weird territory with the original
                // resistances, so in case if the fortification device has
                // power over 1, the original ship resistances are just
                // ignored, since the multiplier is clamped to 0
                var resMult = Mathf.Clamp01(1 - _power);
                
                data.Energy = _power + data.Energy * resMult;
                data.Heat = _power + data.Heat * resMult;
                data.Kinetic = _power + data.Kinetic * resMult;
            }

            return true;
        }

        public override IFeaturesModification FeaturesModification { get { return this; } }
        public bool TryApplyModification(ref FeaturesData data)
        {
            data.Color *= _color;
            return true;
        }

        public void Deactivate()
        {
            if (!_isEnabled)
                return;

            _isEnabled = false;
            TimeFromLastUse = 0;
            InvokeTriggers(ConditionType.OnDeactivate);            
        }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            if (Active && CanBeActivated && _ship.Stats.Energy.TryGet(_energyCost*elapsedTime))
            {
                if (!_isEnabled)
                {
                    InvokeTriggers(ConditionType.OnActivate);
                    _isEnabled = true;
                }
            }
            else if (_isEnabled)
            {
                Deactivate();
            }
        }

        protected override void OnUpdateView(float elapsedTime)
        {
            var color = _isEnabled ? _activeColor : Color.white;
            _color = Color.Lerp(_color, color, 5 * elapsedTime);
        }

        protected override void OnDispose() { }

        private bool _isEnabled;
        private Color _color = Color.white;
        private readonly Color _activeColor;
        private readonly float _energyCost;
        private readonly float _power;
        private readonly IShip _ship;
    }

    public sealed class DimensionalAscensionDevice : SystemBase, IDevice, IFeaturesModification
    {
        public DimensionalAscensionDevice(IShip ship, DeviceStats deviceSpec, int keyBinding)
            : base(keyBinding, deviceSpec.ControlButtonIcon)
        {
            DeviceClass = deviceSpec.DeviceClass;
            MaxCooldown = deviceSpec.Cooldown;

            _ship = ship;
            _activeColor = deviceSpec.Color;
            _energyCost = deviceSpec.EnergyConsumption;
        }

        public GameDatabase.Enums.DeviceClass DeviceClass { get; }
        public bool IsDimensionShifted => _isEnabled;
        private float _elapsed;
        private Combat.Component.Ship.Effects.OrbitLight.Ticket _rise;
        private bool _closeCue;
        private float Rate => Mathf.Max(_energyCost, .18f * _ship.Stats.Energy.MaxValue);
        public override bool CanBeActivated => base.CanBeActivated && _ship.Stats.Energy.Value > .01f;
        public override IFeaturesModification FeaturesModification => this;

        public bool TryApplyModification(ref FeaturesData data)
        {
            if (_isEnabled)
            {
                data.Color *= _color;
                data.Opacity = Mathf.Min(data.Opacity <= 0f ? 1f : data.Opacity, 0.82f);
            }

            return true;
        }

        public void Deactivate()
        {
            if (!_isEnabled)
                return;

            _isEnabled = false;
            _closeCue = true;
            _elapsed = 0;
            TimeFromLastUse = 0f;
            InvokeTriggers(ConditionType.OnDeactivate);
        }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            float step = Mathf.Min(elapsedTime, Mathf.Max(0, 3f - _elapsed));
            if (Active && CanBeActivated && step > 0 && _ship.Stats.Energy.TryGet(Rate * step))
            {
                if (!_isEnabled)
                {
                    InvokeTriggers(ConditionType.OnActivate);
                    _isEnabled = true;
                    Combat.Collision.Behaviour.Action.TidalStretchEffect.CancelForShift(_ship);
                }
                _elapsed += step;
                InvokeTriggers(ConditionType.OnRemainActive);
                if (_elapsed >= 3f) Deactivate();
            }
            else if (_isEnabled)
            {
                Deactivate();
            }
        }

        protected override void OnUpdateView(float elapsedTime)
        {
            if (_isEnabled)
            {
                var p = _ship.Body.WorldPosition();
                _rise = Combat.Component.Ship.Effects.OrbitLight.Track(_rise, 311, p, p, _elapsed / 3f);
            }
            else if (_closeCue)
            {
                _rise.Stop();
                var p = _ship.Body.WorldPosition();
                Combat.Component.Ship.Effects.OrbitLight.Show(311, p, p);
            }
            _closeCue = false;
            var target = _isEnabled ? _activeColor : Color.white;
            _color = Color.Lerp(_color, target, 5f * elapsedTime);
        }

        protected override void OnDispose() { _rise.Stop(); }

        private bool _isEnabled;
        private Color _color = Color.white;
        private readonly IShip _ship;
        private readonly Color _activeColor;
        private readonly float _energyCost;
    }
}
