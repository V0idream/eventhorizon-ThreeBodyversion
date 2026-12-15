using System.Collections.Generic;
using Combat.Component.Platform;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Systems.Weapons;

namespace Combat.Component.Systems
{
    public class ShipSystems : IShipSystems
    {
        public ShipSystems(IShip ship)
        {
            _ship = ship;
        }

        public IReadOnlyList<ISystem> All => _systems;

        internal CombatSight Sight { get; set; }
        internal volatile bool ComputerPilot;
        internal volatile IShip LocalContact;
        internal float Reach { get; private set; }
        internal uint LocalSequence;

        public SystemsModifications Modifications => _modifications;

        public void UpdatePhysics(float elapsedTime)
        {
            if (LocalContact != null && !RadarStatus.ShortScan(_ship)) LocalContact = null;
            SuppressJammedWeapons();

            foreach (var platform in _weaponPlatforms)
                platform.UpdatePhysics(elapsedTime);

            _modifications.Cleanup();

            var count = _systems.Count;
            for (var index = 0; index < count; ++index)
            {
                var system = _systems[index];

                var wasActive = system.Active;
                var cooldownBefore = system.Cooldown;
                if (ShouldActivateSystem(index, system))
                {
                    system.Active = true;
                    _modifications.OnSystemActivated(system);
                }
                else
                {
                    system.Active = false;
                }

                system.UpdatePhysics(elapsedTime);
                if (Combat.Ai.RtsShipController.IsSkill(system) &&
                    ((!wasActive && system.Active && system.Cooldown <= .001f) || system.Cooldown > cooldownBefore + .001f))
                    (_ship as Combat.Component.Ship.Ship)?.Telemetry?.Skill(_ship);
            }
        }

        public void UpdateView(float elapsedTime)
        {
            foreach (var platform in _weaponPlatforms)
                platform.UpdateView(elapsedTime);

            var count = _systems.Count;
            for (var index = 0; index < count; ++index)
            {
                var system = _systems[index];
                system.UpdateView(elapsedTime);
            }
        }

        public void OnEvent(SystemEventType eventType)
        {
            var count = _systems.Count;
            for (var index = 0; index < count; ++index)
            {
                var system = _systems[index];
                system.OnEvent(eventType);
            }
        }

        public void Add(ISystem system)
        {
            _systems.Add(system);
            if (Combat.Ai.RtsShipCommand.CanFireForward(system) && system is IWeapon gun && gun.Info != null)
                Reach = UnityEngine.Mathf.Max(Reach, gun.Info.Range);
        }

        public void Add(IWeaponPlatform platform)
        {
            _weaponPlatforms.Add(platform);
        }

        public void Dispose()
        {
            foreach (var system in _systems)
                system.Dispose();

            foreach (var platform in _weaponPlatforms)
                platform.Dispose();
        }

        private bool ShouldActivateSystem(int id, ISystem system)
        {
            if (system is IWeapon)
            {
                if (RadarStatus.IsJammed(_ship))
                {
                    if (RadarStatus.AiHull(_ship))
                    {
                        if (RadarStatus.Contact(_ship) == null || !Combat.Ai.RtsShipCommand.CanFireForward(system)) return false;
                    }
                    else if (!RadarStatus.HasHelm(_ship)) return false;
                }
                if (_ship is Combat.Component.Ship.Ship rts && rts.RtsCommand != null)
                {
                    var order = rts.RtsCommand.Read();
                    if (order.BlindFire)
                    {
                        if (!Combat.Ai.RtsShipCommand.CanFireForward(system) || !_ship.Controls.Systems[id]) return false;
                    }
                    else if (!Combat.Ai.RtsShipCommand.ValidTarget(_ship, order.Target)) return false;
                }
            }

            if (!system.CanBeActivated)
                return false;

            var keyBinding = system.KeyBinding;
            if (_ship is Combat.Component.Ship.Ship commanded && commanded.RtsCommand != null && Combat.Ai.RtsShipController.IsSkill(system))
            {
                // RTS manual controls also own devices configured as automatic
                // in the refit screen (negative key binding).
                if (!_ship.Controls.Systems[id]) return false;
            }
            else if (keyBinding < 0)
            {
                var energyLeft = _ship.Stats.Energy.Percentage + 0.1f * (keyBinding + 1);
                if (system.Active)
                    energyLeft += system.ActivationCost/_ship.Stats.Energy.MaxValue;
                if (energyLeft < 0)
                    return false;
            }
            else if (!_ship.Controls.Systems[id])
                return false;

            return _modifications.CanActivateSystem(system);
        }

        private void SuppressJammedWeapons()
        {
            if (RadarStatus.HasHelm(_ship) || RadarStatus.AiHull(_ship) || !RadarStatus.IsJammed(_ship))
                return;

            for (int i = 0; i < _systems.Count; i++)
            {
                if (_systems[i] is not IWeapon weapon)
                    continue;

                _systems[i].Active = false;
                weapon.Platform.ActiveTarget = null;
                _ship.Controls.Systems.SetState(i, false);
            }
        }

        private readonly IShip _ship;
        private readonly List<ISystem> _systems = new();
        private readonly List<IWeaponPlatform> _weaponPlatforms = new();
        private readonly SystemsModifications _modifications = new();
    }
}
