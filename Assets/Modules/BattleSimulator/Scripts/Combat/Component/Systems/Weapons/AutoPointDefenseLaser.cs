using Combat.Component.Bullet;
using Combat.Component.Controller;
using Combat.Component.Platform;
using Combat.Component.Ship;
using Combat.Component.Triggers;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using GameDatabase.DataModel;
using UnityEngine;

namespace Combat.Component.Systems.Weapons
{
    public sealed class AutoPointDefenseLaser : WeaponBase
    {
        public AutoPointDefenseLaser(IWeaponPlatform platform, WeaponStats weaponStats, Factory.IBulletFactory bulletFactory,
            int keyBinding, IScene scene, IShip owner, bool interceptAllProjectiles = false,
            bool preferProjectilesEvenIfReserved = false, bool partition = false)
            : base(platform, weaponStats, bulletFactory, keyBinding)
        {
            _scene = scene;
            _owner = owner;
            _protectedShip = interceptAllProjectiles && owner.Type.Owner is IShip mothership
                ? mothership
                : owner;
            _energyConsumption = bulletFactory.Stats.EnergyCost;
            _interceptAllProjectiles = interceptAllProjectiles;
            _preferProjectilesEvenIfReserved = preferProjectilesEvenIfReserved;
            _acceptBolts = partition || preferProjectilesEvenIfReserved;
            _pulseDuration = partition ? .17f : preferProjectilesEvenIfReserved ? .25f : .36f;
            if (!interceptAllProjectiles) MaxCooldown = weaponStats.FireRate > 0 ? 1f / weaponStats.FireRate : 1f;
            if (!interceptAllProjectiles && owner.Specification?.ThreeBodyModifications.HasOrbit(1080) == true) MaxCooldown *= .70f;
        }

        public override bool CanBeActivated => false;
        public override float Cooldown => _interceptAllProjectiles ? 0f : base.Cooldown;
        private readonly bool _acceptBolts;
        private readonly float _pulseDuration;
        private float _pulseLeft;
        private bool _pulsing;
        public override IBullet ActiveBullet => HasActiveBullet ? _activeBullet : null;

        protected override void OnUpdateView(float elapsedTime) {}

        private void StopPulse()
        {
            SetReservedTarget(null);
            SetTarget(null);
            _currentTarget = null;
            if (!_pulsing) return;
            if (HasActiveBullet) _activeBullet.Vanish();
            _activeBullet = null;
            _pulsing = false;
            TimeFromLastUse = 0f;
            InvokeTriggers(ConditionType.OnDeactivate);
        }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            // The existing defence drone retains its independent continuous beam.
            if (_interceptAllProjectiles) { UpdateDrone(elapsedTime); return; }
            if (!Enabled || !_owner.IsActive() || Combat.Component.Ship.Effects.SmallUniverseTransitEffect.IsInTransit(_owner) ||
                (!_pulsing && (TimeFromLastUse < MaxCooldown || !Platform.IsReady)))
            {
                StopPulse();
                return;
            }
            if (_pulsing)
            {
                // No free retargeting across the cooldown, nor a stale reservation
                // while the beam is off. Only maintain the same approaching threat.
                if (!HasActiveBullet || _pulseLeft <= 0 || !IsTargetInsideWeaponRange(_currentTarget) ||
                    !InterceptionTargetCoordinator.Eligible(_protectedShip, _currentTarget, _acceptBolts) ||
                    !InterceptionTargetCoordinator.ThreatensProtectedShip(_protectedShip, _currentTarget, out _) ||
                    !TryConsumeEnergy(_energyConsumption * elapsedTime))
                {
                    StopPulse();
                    return;
                }
                SetReservedTarget(_currentTarget);
                Aim();
                _activeBullet.Lifetime.Restore();
                _pulseLeft -= elapsedTime;
                InvokeTriggers(ConditionType.OnRemainActive);
                return;
            }
            var target = FindTarget();
            if (!IsTargetInsideWeaponRange(target) || !TryConsumeEnergy(ActivationCost + _energyConsumption * elapsedTime))
            {
                StopPulse();
                return;
            }
            _currentTarget = target;
            SetTarget(target);
            SetReservedTarget(target);
            Aim();
            Platform.OnShot();
            _activeBullet = CreateBullet();
            _activeBullet.Lifetime.Restore();
            _pulsing = true;
            _pulseLeft = _pulseDuration - elapsedTime;
            InvokeTriggers(ConditionType.OnActivate);
        }

        private void UpdateDrone(float elapsedTime)
        {
            if (Combat.Component.Ship.Effects.SmallUniverseTransitEffect.IsInTransit(_owner))
            {
                SetReservedTarget(null);
                SetTarget(null);
                _currentTarget = null;
                if (HasActiveBullet)
                {
                    _activeBullet.Vanish();
                    TimeFromLastUse = 0f;
                    InvokeTriggers(ConditionType.OnDeactivate);
                }
                return;
            }

            var target = FindTarget();
            if (!IsTargetInsideWeaponRange(target))
                target = null;

            // Recreate the live beam immediately when a missile preempts a
            // ship target. Some bound beam controllers retain their original
            // target until destruction. Destroy the old beam before assigning
            // the new platform target; otherwise its cleanup clears the newly
            // assigned target and the weapon falls back to the ship.
            if (target != _currentTarget && HasActiveBullet)
            {
                _activeBullet.Vanish();
                TimeFromLastUse = 0f;
                InvokeTriggers(ConditionType.OnDeactivate);
            }
            _currentTarget = target;
            // Ship-mounted interceptors spread their fire. Defence drones are
            // intentionally allowed to focus the same missile, since a single
            // drone beam is not reliable enough against heavy ordnance.
            SetReservedTarget(!_interceptAllProjectiles && target != null && IsInterceptableProjectile(target)
                ? target
                : null);
            SetTarget(target);

            if (!target.IsActive())
            {
                if (HasActiveBullet)
                {
                    _activeBullet.Vanish();
                    TimeFromLastUse = 0;
                    InvokeTriggers(ConditionType.OnDeactivate);
                }

                return;
            }

            if (HasActiveBullet)
            {
                Aim();
                if (TryConsumeEnergy(_energyConsumption * elapsedTime))
                {
                    _activeBullet.Lifetime.Restore();
                    InvokeTriggers(ConditionType.OnRemainActive);
                    return;
                }
            }
            else if (TryConsumeEnergy(ActivationCost))
            {
                Aim();
                _activeBullet = CreateBullet();
                _activeBullet.Lifetime.Restore();
                InvokeTriggers(ConditionType.OnActivate);
                return;
            }

            if (HasActiveBullet)
            {
                _activeBullet.Vanish();
                TimeFromLastUse = 0;
                InvokeTriggers(ConditionType.OnDeactivate);
            }
        }

        protected override void OnDispose()
        {
            SetReservedTarget(null);
            if (BulletFactory.Stats.IsBoundToCannon)
                _activeBullet?.Vanish();
        }

        private IUnit FindTarget()
        {
            var position = Platform.Body.WorldPosition();
            var range = Info.Range;
            IUnit nearestMissile = null;
            IUnit nearestReservedMissile = null;
            IUnit nearestOtherProjectile = null;
            var missileDistance = float.MaxValue;
            var reservedMissileDistance = float.MaxValue;
            var shortestMissileImpactTime = float.MaxValue;
            var shortestOtherImpactTime = float.MaxValue;

            var candidates = InterceptionTargetCoordinator.GetProjectileCandidates(_scene);
            for (var candidateIndex = 0; candidateIndex < candidates.Count; ++candidateIndex)
            {
                var unit = candidates[candidateIndex];
                if (!unit.IsActive() || !IsInterceptableProjectile(unit) ||
                    !CanTargetProjectile(unit) ||
                    unit is IBullet { IsInterceptionProjectile: true })
                    continue;

                var reservedByOther = !_interceptAllProjectiles &&
                    InterceptionTargetCoordinator.IsReservedByOther(unit, this, _owner,
                        _preferProjectilesEvenIfReserved);
                if (reservedByOther && !_preferProjectilesEvenIfReserved)
                    continue;

                var impactTime = 0f;
                if (!InterceptionTargetCoordinator.ThreatensProtectedShip(_protectedShip, unit, out impactTime))
                    continue;

                var distance = BattlefieldGeometry.SqrDistance(position, unit.Body.WorldPosition());
                if (distance > range * range)
                    continue;

                if (reservedByOther)
                {
                    if (distance < reservedMissileDistance)
                    {
                        reservedMissileDistance = distance;
                        nearestReservedMissile = unit;
                    }
                    continue;
                }

                if (_interceptAllProjectiles)
                {
                    if (unit.Type.Class == UnitClass.Missile)
                    {
                        if (impactTime >= shortestMissileImpactTime) continue;
                        shortestMissileImpactTime = impactTime;
                        nearestMissile = unit;
                    }
                    else
                    {
                        if (impactTime >= shortestOtherImpactTime) continue;
                        shortestOtherImpactTime = impactTime;
                        nearestOtherProjectile = unit;
                    }
                    continue;
                }
                if (distance >= missileDistance)
                    continue;

                nearestMissile = unit;
                missileDistance = distance;
            }

            if (nearestMissile != null)
                return nearestMissile;

            // The stasis beam is a control weapon rather than another damage
            // interceptor. If all missiles are already reserved by point-
            // defence, it must still stop one of them instead of falling back
            // to an enemy ship.
            if (_preferProjectilesEvenIfReserved && nearestReservedMissile != null)
                return nearestReservedMissile;

            return nearestOtherProjectile;
        }

        private void SetTarget(IUnit target)
        {
            if (Platform is IUnitTargetingPlatform unitTargetingPlatform)
                unitTargetingPlatform.ActiveUnitTarget = target;
            else
                Platform.ActiveTarget = target as IShip;
        }

        private bool IsTargetInsideWeaponRange(IUnit target)
        {
            if (!target.IsActive())
                return false;

            var position = Platform.Body.WorldPosition();
            var range = Info.Range;
            return BattlefieldGeometry.SqrDistance(position, target.Body.WorldPosition()) <= range * range;
        }

        private bool HasActiveBullet => _activeBullet.IsActive();

        private bool IsInterceptableProjectile(IUnit unit) => _interceptAllProjectiles
            ? unit is IBullet
            : InterceptionTargetCoordinator.Eligible(_protectedShip, unit, _acceptBolts);

        private bool CanTargetProjectile(IUnit unit)
        {
            // All non-drone paths have already passed the owner and class checks.
            if (_preferProjectilesEvenIfReserved && unit is IBullet candidate &&
                Combat.Collision.Behaviour.Action.ProjectileStasisStatus.IsRecovering(candidate)) return false;
            if (!_interceptAllProjectiles) return true;
            return unit is Combat.Component.Bullet.Bullet { Controller: BallLightningController } ||
                CombatRelations.AreEnemies(unit.Type, _owner.Type);
        }

        private void SetReservedTarget(IUnit target)
        {
            if (_reservedTarget == target)
            {
                if (target != null)
                    InterceptionTargetCoordinator.Reserve(target, this, _owner,
                        _preferProjectilesEvenIfReserved);
                return;
            }

            InterceptionTargetCoordinator.Release(_reservedTarget, this,
                _preferProjectilesEvenIfReserved);
            _reservedTarget = target;
            if (target != null)
                InterceptionTargetCoordinator.Reserve(target, this, _owner,
                    _preferProjectilesEvenIfReserved);
        }

        private readonly IScene _scene;
        private readonly IShip _owner;
        private readonly IShip _protectedShip;
        private readonly float _energyConsumption;
        private readonly bool _interceptAllProjectiles;
        private readonly bool _preferProjectilesEvenIfReserved;
        private IBullet _activeBullet;
        private IUnit _currentTarget;
        private IUnit _reservedTarget;
    }
}
