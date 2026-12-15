using Combat.Component.Bullet;
using Combat.Component.Platform;
using UnityEngine;

namespace Combat.Factory
{
    public interface IBulletFactory
    {
        IBullet Create(IWeaponPlatform parent, float spread, float rotation, Vector2 offset);
        IBullet CreatePrimary(IWeaponPlatform parent, float spread, Combat.Component.Systems.Devices.SingerSpatialRingDevice ring)
            => Create(parent, spread, 0, Vector2.zero);
        IBulletStats Stats { get; }
    }
}
