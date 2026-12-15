using System;
using Combat.Component.Unit.Classification;
using Combat.Domain;
using Combat.Scene;
using Combat.Unit;
using Services.Audio;
using UnityEngine;
using Zenject;

namespace Combat.Manager
{
    // Uses the actual local, actively controlled hull. Never guesses from reserve,
    // enemy fleet, save affiliation, captain, or the encounter's location.
    public sealed class BattleScoreShipObserver : IInitializable, ITickable, IDisposable
    {
        private readonly IScene _scene;
        private readonly ICombatModel _combat;
        private float _nextCheck;

        [Inject]
        public BattleScoreShipObserver(IScene scene, ICombatModel combat)
        {
            _scene = scene;
            _combat = combat;
        }

        public void Initialize()
        {
            BattleScoreInput.Begin(this);
            Tick();
        }

        public void Tick()
        {
            var now = Time.unscaledTime;
            if (now < _nextCheck) return;
            _nextCheck = now + .1f;
            var actual = _scene.PlayerShip;
            int? faction = null;
            if (actual.IsActive() && actual.Type.Side == UnitSide.Player && actual.Type.Class == UnitClass.Ship)
            {
                var source = _combat.PlayerFleet?.GetInfo(actual);
                if (source != null && source.Status == ShipStatus.Active)
                    faction = source.ShipData?.Model?.Faction?.Id.Value ?? -1;
            }
            BattleScoreInput.Publish(this, faction);
        }

        public void Dispose() => BattleScoreInput.End(this);
    }
}
