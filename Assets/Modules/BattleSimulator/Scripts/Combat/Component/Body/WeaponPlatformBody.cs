using Combat.Component.Body;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;

namespace Combat.Component.Platform
{
    public class WeaponPlatformBody : MonoBehaviour, IWeaponPlatformBody
    {
        public static WeaponPlatformBody Create(IScene scene, IUnit parent, Vector2 position, float rotation, float offset, float maxAngle, float rotationSpeed, bool hasTurret)
        {
            var gameobject = new GameObject("Body");
            parent.Body.AddChild(gameobject.transform);
            var body = gameobject.AddComponent<WeaponPlatformBody>();
            body.Initialize(scene, parent, position, rotation, offset, maxAngle, rotationSpeed, hasTurret);
            return body;
        }

        public IBody Parent => _parent.Body;
        public Vector2 Position => _position;
        public float Rotation => _rotation;
        public float Offset => _offset;
        public Vector2 Velocity => Vector2.zero;
        public float AngularVelocity => _angularVelocity;
        public float Weight => 0.0f;
        public float Scale => _scale;
        public Vector2 VisualPosition => _position;

        public Vector2 WorldPosition()
        {
            if (_worldPositionUpdateTime != _fixedTime)
            {
                var position = _offset == 0 ? _position : _position + RotationHelpers.Direction(_rotation) * _offset;
                _cachedWorldPosition = Parent.WorldPosition() + RotationHelpers.Transform(position, Parent.WorldRotation()) * Parent.WorldScale();
                _worldPositionUpdateTime = _fixedTime;
            }

            return _cachedWorldPosition;
        }

        public float VisualRotation 
        {
            get 
            {
                if (Mathf.Approximately(_angularVelocity, 0)) return _rotation;
                var deltaTime = (float)(Time.timeAsDouble - Time.fixedTimeAsDouble);
                return _rotation + _angularVelocity*deltaTime;
            }
        }

        public void Move(Vector2 position) {}
        public void Turn(float rotation) {}
        public void ApplyAcceleration(Vector2 acceleration) {}
        public void ApplyAngularAcceleration(float acceleration) {}
        public void SetSize(float size) {}

        public void ApplyForce(Vector2 position, Vector2 force)
        {
            Parent.ApplyForce(position, force);
        }

        public void SetVelocityLimit(float value) {}

        public void Dispose()
        {
            Destroy(gameObject);
        }

        public float FixedRotation => _initialRotation;
        public float AutoAimingAngle => _maxAngle;

        public void UpdatePhysics(float elapsedTime)
        {
            _fixedTime = Time.fixedTime;
            _timeFromTargetUpdate += elapsedTime;
            _idleTime += elapsedTime;
            var optical = AimBySight();
            if (!optical || _target != null) UpdateRotation(elapsedTime);

            if (!optical && _hasTurret && _weaponRange > 0)
                Aim(_bulletVelocity, _weaponRange, _relativeEffect);
        }

        public void UpdateView(float elapsedTime)
        {
            transform.localEulerAngles = new Vector3(0, 0, VisualRotation);
        }

        public void AddChild(Transform child)
        {
            child.parent = transform;
        }

        public Transform FindChild(string childName)
        {
            return transform.Find(childName);
        }

        public IShip ActiveTarget
        {
            get => _target as IShip; 
			set => ActiveUnitTarget = value;
		}

        public IUnit ActiveUnitTarget
        {
            get => _target; 
			set
			{
                _timeFromTargetUpdate = 0f;
                if (_target == value) return;
                _target = value;
                UpdateRotataionOnTargetChange();
			} 
		}

        public void Aim(float bulletVelocity, float weaponRange, float relativeEffect)
        {
            _bulletVelocity = bulletVelocity;
            _weaponRange = weaponRange;
            _relativeEffect = relativeEffect;
            if (AimBySight()) return;

            if (!IsValidTarget(_target))
                _target = null;

            // Autonomous interception has priority over the player's manual
            // ship lock. Previously Aim() replaced a freshly selected missile
            // with the locked ship on the very same physics tick, so stasis
            // beams appeared to ignore incoming missiles.
            var hasAutonomousProjectileTarget = _target is Combat.Component.Bullet.IBullet && _target.IsActive();
            if (!hasAutonomousProjectileTarget && _parent is Combat.Component.Ship.Ship rtsShip && rtsShip.RtsCommand != null)
            {
                var command = rtsShip.RtsCommand.Read();
                ActiveTarget = IsValidTarget(command.Target) ? command.Target : null;
                return;
            }
            if (!hasAutonomousProjectileTarget && _parent.Type.Side == UnitSide.Player &&
                IsValidLockedTarget(_scene.LockedTarget) &&
                BattlefieldGeometry.Distance(WorldPosition(), _scene.LockedTarget.Body.WorldPosition()) <= _weaponRange)
            {
                ActiveUnitTarget = _scene.LockedTarget;
                return;
            }

            if (_timeFromTargetUpdate < _targetFindCooldown) return;
            if (_timeFromTargetUpdate < _targetUpdateCooldown && _target.IsActive()) return;

			ActiveTarget = _scene.Ships.GetEnemyForTurret(_parent, WorldPosition(),
                _parent.Body.WorldRotation() + _initialRotation, _maxAngle, _weaponRange);
        }

        private bool AimBySight()
        {
            var shortScan = RadarStatus.ShortScan(_operator);
            if (!shortScan && !RadarStatus.OpticalOnly(_operator)) return false;
            // Do not replace a dedicated interceptor's incoming projectile
            // with the optical ship lock.
            if (_target is Combat.Component.Bullet.IBullet && _target.IsActive() &&
                !IsSpecialProjectile(_target)) return true;
            var command = Combat.Ai.RtsTargeting.Command(_operator);
            IUnit target = shortScan ? RadarStatus.Contact(_operator) :
                command != null ? command.Read().Target : _scene.LockedTarget;
            if (IsValidLockedTarget(target) && RadarStatus.AllowsGuidance(_operator, target) &&
                BattlefieldGeometry.Distance(WorldPosition(), target.Body.WorldPosition()) <= _weaponRange)
            {
                ActiveUnitTarget = target;
            }
            else
            {
                // A contact may leave between two shots of a burst.
                // Reset both bearing and cached muzzle before the next shot.
                _target = null;
                _rotation = _initialRotation;
                _angularVelocity = 0;
                _worldPositionUpdateTime = -2f;
            }
            return true;
        }

		private bool IsValidTarget(IUnit target)
		{
			if (target == null) return false;
			if (Combat.Collision.Behaviour.Action.VirusCodeTargeting.IsBlocked(this, target)) return false;
			if (IsSpecialProjectile(target)) return true;
			if (target is not IShip ship) return !CombatRelations.AreAllies(target.Type, _parent.Type);
			if (_parent is IShip owner)
			{
				var convertedFallback = TemporaryConversionEffect.CanPlayerAttack(owner, ship);
				if (!convertedFallback && CombatRelations.AreAllies(target.Type, _parent.Type)) return false;
				if (!RadarStatus.CanBeWeaponTarget(owner, ship)) return false;
			}
			else if (CombatRelations.AreAllies(target.Type, _parent.Type)) return false;
			if (_parent is not IShip && ship.Features.TargetPriority == TargetPriority.None) return false;
			return true;
		}

        private bool IsValidLockedTarget(IUnit target)
        {
            if (!IsValidTarget(target) || !target.IsActive())
                return false;

            // Scene.LockUnit enforces ownership/alliance rules.  Ordinary
            // weapons may additionally follow a player's locked macro-
            // electron, which is not an IShip.
            return target is IShip || IsSpecialProjectile(target);
        }

        private static bool IsSpecialProjectile(IUnit target)
        {
            if (target is not Combat.Component.Bullet.Bullet bullet) return false;
            if (bullet.Controller is Combat.Component.Controller.BallLightningController) return true;
            return bullet.Controller is Combat.Component.Controller.StrategicWeaponController controller &&
                   controller.Kind == Combat.Component.Controller.StrategicWeaponController.WeaponKind.DualVectorFoil;
        }

        private void Initialize(IScene scene, IUnit parent, Vector2 position, float rotation, float offset, float maxAngle, float rotationSpeed, bool hasTurret)
        {
            _scene = scene;
            _parent = parent;
            _operator = parent as IShip ?? parent.Type.Owner;
            _position = parent.Body.ChildPosition(position);
            _initialRotation = rotation;
            _offset = offset;
            _maxAngle = maxAngle;
            _scale = 1f / parent.Body.Scale;
            _rotationSpeed = rotationSpeed > 0 ? rotationSpeed : 360;
            _hasTurret = hasTurret;

            transform.localPosition = _position;
            transform.localScale = Vector3.one*_scale;
        }

        private void UpdateRotataionOnTargetChange()
        {
            if (_hasTurret) return;
            if (_idleTime <= 0) return;
            if (!_target.IsActive()) return;
            UpdateRotation(_idleTime);
            _idleTime = 0;
        }

        private void UpdateRotation(float elapsedTime)
        {
            var targetRotation = _initialRotation;
            float rotation;

            if (!_target.IsActive())
            {
                rotation = Mathf.MoveTowardsAngle(_rotation, targetRotation, _rotationSpeed * elapsedTime);
                _angularVelocity = Mathf.DeltaAngle(_rotation, rotation) / elapsedTime;
                _rotation = rotation;
                return;
            }

            var platformPosition = this.WorldPosition();
            var targetPosition = BattlefieldGeometry.NearestEquivalent(platformPosition, _target.Body.WorldPosition());

            if (_bulletVelocity > 0)
            {
                var velocity = _target.Body.WorldVelocity() - Parent.WorldVelocity() * _relativeEffect;

                Vector2 target;
                float timeInterval;
                if (!Geometry.GetTargetPosition(
                    targetPosition,
                    velocity,
                    platformPosition,
                    _bulletVelocity,
                    _target.Body.Scale*0.5f,
                    out target,
                    out timeInterval))
                {
                    target = targetPosition;
                }

                rotation = RotationHelpers.Angle(target - platformPosition) - Parent.WorldRotation();
            }
            else
            {
                rotation = RotationHelpers.Angle(targetPosition - platformPosition) - Parent.WorldRotation();
            }

            var delta = Mathf.DeltaAngle(targetRotation, rotation);
            if (delta > _maxAngle)
                targetRotation += _maxAngle;
            else if (delta < -_maxAngle)
                targetRotation -= _maxAngle;
            else
                targetRotation = rotation;

            rotation = Mathf.MoveTowardsAngle(_rotation, targetRotation, _rotationSpeed * elapsedTime);
            _angularVelocity = Mathf.DeltaAngle(_rotation, rotation) / elapsedTime;
            _rotation = rotation;
            _idleTime = 0;

        }

        private float _worldPositionUpdateTime;
        private float _fixedTime = -1f;
        private Vector2 _cachedWorldPosition;

        private float _bulletVelocity;
        private float _weaponRange;
        private float _relativeEffect = 1;

        private float _timeFromTargetUpdate = _targetUpdateCooldown;
        private IUnit _target;

        private float _rotation;
        private float _angularVelocity;

        private bool _hasTurret;
        private Vector2 _position;
        private float _initialRotation;
        private float _maxAngle;
        private float _offset;
        private float _scale;
        private IUnit _parent;
        private IShip _operator;
        private IScene _scene;
        private float _idleTime;
        private float _rotationSpeed;

        private const float _targetUpdateCooldown = 1.0f;
        private const float _targetFindCooldown = 0.1f;
    }
}
