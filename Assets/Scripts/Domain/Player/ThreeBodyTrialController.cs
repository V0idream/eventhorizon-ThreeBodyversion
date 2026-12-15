using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Domain;
using Combat.Manager;
using Combat.Scene;
using Combat.Unit;
using GameServices.Multiplayer;
using GameStateMachine;
using Gui.Combat;
using Services.Localization;
using Session;
using UnityEngine;
using Zenject;

namespace GameServices.Player
{
    // One scene-scoped listener; no changes to NPCs, saved hulls or blueprints.
    internal sealed class ThreeBodyTrialController : ITickable
    {
        private readonly IScene _scene;
        private readonly ICombatModel _model;
        private readonly CombatManager _manager;
        private readonly IStateMachine _states;
        private readonly ILocalization _words;
        private readonly Trial _survey;
        private readonly Trial _material;
        private readonly ThreeBodyTrialPulse _pulse = new ThreeBodyTrialPulse();
        private static readonly Color Signal = new Color(0.42f, 0.94f, 1f);
        private IShip _ship;
        private bool _eligible;
        private bool _sim;
        private float _range;

        [Inject]
        public ThreeBodyTrialController(IScene scene, ICombatModel model, CombatManager manager,
            IStateMachine states, ISessionData session, ILocalization words)
        {
            _scene = scene;
            _model = model;
            _manager = manager;
            _states = states;
            _words = words;
            _survey = ThreeBodyResearch.Active(session, Trial.Survey);
            _material = ThreeBodyResearch.Active(session, Trial.Lattice);
        }

        public void Tick()
        {
            if ((_survey == Trial.None && _material == Trial.None) ||
                _states.ActiveState != StateType.Combat || _manager.IsGamePaused ||
                _scene.Settings.RtsMode || _model.Rules.DisableSkillBonuses ||
                MultiplayerSession.Instance?.IsActive == true) return;
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            var player = _scene.PlayerShip;
            if (!player.IsActive() || !player.Stats.IsAlive || player.Type.Side != UnitSide.Player ||
                SmallUniverseTransitEffect.IsInTransit(player))
            {
                if (_ship != null) ChangeShip(null);
                return;
            }
            if (!ReferenceEquals(player, _ship)) ChangeShip(player);
            if (!_eligible) return;
            if (_survey != Trial.None)
            {
                var target = _scene.LockedEnemyShip;
                if (_pulse.Scan(dt, InRange(target) ? target : null)) Survey(target);
            }
            if (_sim && _material != Trial.None) ObserveHull(dt);
        }

        private void ChangeShip(IShip ship)
        {
            _ship = ship;
            _eligible = _sim = false;
            _pulse.ChangeShip(ship?.Stats.Armor.Percentage ?? 0f);
            if (ship == null) return;
            var hull = _model.PlayerFleet.GetInfo(ship)?.ShipData;
            if (hull == null) { _ship = null; return; } // Wait for a newly spawned ship to register.
            if (hull.Model.Faction.Id.Value != 22) return;
            _eligible = true;
            _range = CombatMinimap.GetRadarRange(ship);
            foreach (var module in hull.Components)
            {
                var id = module.Info.Data.Id.Value;
                if (id == 313 || id == 931) { _sim = true; break; }
            }
        }

        private bool InRange(IShip target)
        {
            return target.IsActive() && target.Stats.IsAlive && target.Type.Side == UnitSide.Enemy &&
                   CombatRelations.AreEnemies(_ship.Type, target.Type) &&
                   RadarStatus.CanBeWeaponTarget(_ship, target) &&
                   BattlefieldGeometry.SqrDistance(_ship.Body.WorldPosition(),
                       target.Body.WorldPosition()) <= _range * _range;
        }

        private void Survey(IShip target)
        {
            var energy = _ship.Stats.Energy;
            var charge = target.Stats.Energy;
            var fraction = charge.Exists ? charge.Percentage : 0f;
            var message = _words.GetString("$TbTrialSignal") + Mathf.RoundToInt(fraction * 100f) + "%";
            if (energy.Exists)
            {
                var gain = ThreeBodyTrialPulse.ListenGain(_survey, fraction, energy.Percentage);
                if (gain > 0f)
                {
                    energy.Get(-energy.MaxValue * gain);
                    message += _words.GetString("$TbTrialListened");
                }
                // Only a successful ordinary EMP spends charge. Use the same
                // immunity and enemy checks as a normal disruption device.
                if (ThreeBodyTrialPulse.CanInterrupt(_survey, energy.Percentage, RadarStatus.IsJammed(target)) &&
                    RadarStatus.TryApplyEmpJammed(target, 0.65f, 0f, _ship))
                {
                    energy.Get(energy.MaxValue * 0.10f);
                    message += _words.GetString("$TbTrialInterrupted");
                }
            }
            _ship.Broadcast(message, Signal);
        }

        private void ObserveHull(float dt)
        {
            var stats = _ship.Stats;
            var armor = stats.Armor;
            var energy = stats.Energy;
            var shield = stats.Shield;
            var action = _pulse.Observe(dt, _material, armor.Percentage,
                energy.Exists ? energy.Percentage : 0f, shield.Exists, out var gain);
            switch (action)
            {
                case ThreeBodyTrialPulse.Reaction.Recover:
                    if (!energy.Exists || energy.Percentage >= 1f) return;
                    energy.Get(-energy.MaxValue * gain);
                    _ship.Broadcast(_words.GetString("$TbTrialRegenerated"), Signal);
                    break;
                case ThreeBodyTrialPulse.Reaction.Shield:
                    if (shield.Percentage >= 1f) return;
                    shield.Get(-shield.MaxValue * gain);
                    _ship.Broadcast(_words.GetString("$TbTrialRefracted"), Signal);
                    break;
                case ThreeBodyTrialPulse.Reaction.Tempering:
                    _ship.Broadcast(_words.GetString("$TbTrialCooling"), Signal);
                    break;
                case ThreeBodyTrialPulse.Reaction.Cancelled:
                    _ship.Broadcast(_words.GetString("$TbTrialInterruptedAnneal"), Signal);
                    break;
                case ThreeBodyTrialPulse.Reaction.Repair:
                    if (!energy.Exists || !energy.TryGet(energy.MaxValue * 0.20f)) return;
                    armor.Get(-armor.MaxValue * gain);
                    _ship.Broadcast(_words.GetString("$TbTrialRepaired"), Signal);
                    break;
            }
        }
    }
}
