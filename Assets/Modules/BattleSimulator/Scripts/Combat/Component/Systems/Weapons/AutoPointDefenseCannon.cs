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
    public sealed class AutoPointDefenseCannon : WeaponBase
    {
        public AutoPointDefenseCannon(IWeaponPlatform platform, WeaponStats weaponStats,
            Factory.IBulletFactory bulletFactory, int keyBinding, IScene scene, IShip owner)
            : base(platform, weaponStats, bulletFactory, keyBinding)
        {
            _scene = scene;
            _owner = owner;
            _energyCost = bulletFactory.Stats.EnergyCost;
            MaxCooldown = weaponStats.FireRate > 0f ? 1f / weaponStats.FireRate : 0f;
            if (owner.Specification?.ThreeBodyModifications.HasOrbit(1080) == true) MaxCooldown *= .70f;
            _bullets = BulletCompositeDisposable.Create(BulletFactory.Stats);
        }

        public override bool CanBeActivated => false;
        public override float Cooldown => base.Cooldown;
        protected override void OnUpdateView(float elapsedTime) { }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            if (!Enabled || !_owner.IsActive() || TimeFromLastUse < MaxCooldown || !Platform.IsReady ||
                Combat.Component.Ship.Effects.SmallUniverseTransitEffect.IsInTransit(_owner))
            {
                SetReservedTarget(null);
                SetTarget(null);
                return;
            }

            var target = FindTarget();
            if (!target.IsActive() || !TryConsumeEnergy(_energyCost))
            {
                SetReservedTarget(null);
                SetTarget(null);
                return;
            }
            SetReservedTarget(target);
            SetTarget(target);
            Aim();
            Platform.OnShot();
            _bullets.Add(CreateBullet());
            TimeFromLastUse = 0f;
            InvokeTriggers(ConditionType.OnActivate);
        }

        protected override void OnDispose()
        {
            SetReservedTarget(null);
            _bullets.Dispose();
        }

        private IUnit FindTarget()
        {
            var position = Platform.Body.WorldPosition();
            var rangeSquared = Info.Range * Info.Range;
            IUnit nearestMissile = null;
            var nearestDistance = float.MaxValue;
            var candidates = InterceptionTargetCoordinator.GetProjectileCandidates(_scene);
            for (var candidateIndex = 0; candidateIndex < candidates.Count; ++candidateIndex)
            {
                var unit = candidates[candidateIndex];
                if (!InterceptionTargetCoordinator.Eligible(_owner, unit, false) ||
                    !InterceptionTargetCoordinator.ThreatensProtectedShip(_owner, unit, out _) ||
                    InterceptionTargetCoordinator.IsReservedByOther(unit, this, _owner))
                    continue;
                var distance = BattlefieldGeometry.SqrDistance(position, unit.Body.WorldPosition());
                if (distance > rangeSquared || distance >= nearestDistance)
                    continue;
                nearestMissile = unit;
                nearestDistance = distance;
            }

            return nearestMissile;
        }

        private void SetTarget(IUnit target)
        {
            if (Platform is IUnitTargetingPlatform unitTargetingPlatform)
                unitTargetingPlatform.ActiveUnitTarget = target;
            else
                Platform.ActiveTarget = target as IShip;
        }

        private readonly IScene _scene;
        private readonly IShip _owner;
        private readonly float _energyCost;
        private readonly IBulletCompositeDisposable _bullets;

        private void SetReservedTarget(IUnit target)
        {
            if (_reservedTarget == target)
            {
                if (target != null) InterceptionTargetCoordinator.Reserve(target, this, _owner);
                return;
            }

            InterceptionTargetCoordinator.Release(_reservedTarget, this);
            _reservedTarget = target;
            if (target != null) InterceptionTargetCoordinator.Reserve(target, this, _owner);
        }

        private IUnit _reservedTarget;
    }
}
