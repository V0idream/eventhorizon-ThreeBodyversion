using Combat.Component.Ship;
using Combat.Component.Triggers;
using GameDatabase.DataModel;

namespace Combat.Component.Systems.Devices
{
    public class TeleporterDevice : SystemBase, IDevice
    {
        public TeleporterDevice(IShip ship, DeviceStats deviceSpec, int keyBinding, bool sectionShift = false)
            : base(keyBinding, deviceSpec.ControlButtonIcon)
        {
			DeviceClass = deviceSpec.DeviceClass;
            MaxCooldown = deviceSpec.Cooldown;

            _ship = ship;
            _range = deviceSpec.Range;
            _energyCost = deviceSpec.EnergyConsumption;
            _sectionShift = sectionShift;
        }

		public GameDatabase.Enums.DeviceClass DeviceClass { get; }
		public override float ActivationCost { get { return _energyCost; } }
        public override bool CanBeActivated { get { return base.CanBeActivated && _ship.Stats.Energy.Value >= _energyCost; } }

        public void Deactivate() { }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            if (Active && CanBeActivated && _ship.Stats.Energy.TryGet(_energyCost))
            {
                InvokeTriggers(ConditionType.OnActivate);

                var start = _ship.Body.Position;
                _ship.Body.Move(start + RotationHelpers.Direction(_ship.Body.Rotation) * _range);
                if (_sectionShift && _ship.Stats.IsAlive)
                {
                    _ship.Stats.Armor.Get(-.09f * _ship.Stats.Armor.MaxValue);
                    _start = start;
                    _flash = true;
                }
				_ship.Body.ApplyAcceleration(-_ship.Body.Velocity);
				_ship.Body.ApplyAngularAcceleration(-_ship.Body.AngularVelocity);
				TimeFromLastUse = 0;

                InvokeTriggers(ConditionType.OnDeactivate);
            }
        }

        protected override void OnUpdateView(float elapsedTime)
        {
            if (!_flash) return;
            Combat.Component.Ship.Effects.OrbitLight.Show(1029, _start, _ship.Body.Position);
            _flash = false;
        }

        private readonly bool _sectionShift;
        private UnityEngine.Vector2 _start;
        private bool _flash;

        protected override void OnDispose() {}

        private readonly float _energyCost;
        private readonly float _range;
        private readonly IShip _ship;
    }
}
