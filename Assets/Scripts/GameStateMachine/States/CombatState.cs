using System;
using System.Collections.Generic;
using GameServices.SceneManager;
using Combat.Domain;
using GameModel.Quests;
using GameServices.Player;
using Services.Audio;
using CommonComponents.Signals;
using Zenject;
using GameServices.Audio;
using Session;

namespace GameStateMachine.States
{
    public class CombatState : BaseState
    {
        [Inject]
        public CombatState(
            IStateMachine stateMachine,
            GameStateFactory stateFactory,
            ICombatModel combatModel,
            Action<ICombatModel> onCompleteAction,
            PlayerSkills playerSkills,
            MotherShip motherShip,
            IMusicPlayer musicPlayer,
            DatabaseMusicPlaylist playlist,
            GameServices.Economy.LootGenerator lootGenerator,
            ISessionData session,
            
            ExitSignal exitSignal,
            CombatRetreatSignal combatRetreatSignal,
            CombatCompletedSignal.Trigger combatCompletedTrigger)
            : base(stateMachine, stateFactory)
        {
            _combatModel = combatModel;
            _motherShip = motherShip;
            _lootGenerator = lootGenerator;
            _combatCompletedTrigger = combatCompletedTrigger;
            _playerSkills = playerSkills;
            _musicPlayer = musicPlayer;
            _onCompleteAction = onCompleteAction;
            _playlist = playlist;
            _session = session;

            _exitSignal = exitSignal;
            _exitSignal.Event += OnCombatCompleted;
            _combatRetreatSignal = combatRetreatSignal;
            _combatRetreatSignal.Event += OnPlayerRetreated;
        }

        public override StateType Type => StateType.Combat;

		public override IEnumerable<GameScene> RequiredScenes { get { yield return GameScene.Combat; } }

		public override void InstallBindings(DiContainer container)
		{
			container.Bind<ICombatModel>().FromInstance(_combatModel);
		}

        protected override void OnLoad()
        {
            // Only a confirmed player attack tagged on this exact model incurs a cost.
            GameModel.FactionDiplomacy.OnBattleStarted(_session, _combatModel);

            _playlist.SetCustomCombatPlaylist(_combatModel.Rules.CustomSoundtrack);
            _musicPlayer.Play(AudioTrackType.Combat);
        }

        private void OnCombatCompleted()
        {
			if (Condition != GameStateCondition.Active)
				return;

            // Exact tagged encounter only: no regular loot, wear, retreat travel,
            // global defeat notification or ordinary game-over interception.
            if (Gui.StarMap.RouteBattle.Complete(_combatModel,_playerRetreated))
            {
                _onCompleteAction = null;
                LoadState(StateFactory.CreateStarMapState());
                return;
            }

            IReward reward = null;
            if (!_playerRetreated)
            {
                reward = _combatModel.GetReward(_lootGenerator, _playerSkills, _motherShip.CurrentStar);
                reward.Consume(_playerSkills);
            }

            var action = _onCompleteAction;
            _onCompleteAction = null;

            if (action != null)
                action.Invoke(_combatModel);

            _combatCompletedTrigger.Fire(_combatModel);

            if (reward != null && reward.Any())
                ShowRewardDialog(reward);

			LoadState(_playerRetreated ? StateFactory.CreateRetreatState() : StateFactory.CreateStarMapState());
        }

        private void OnPlayerRetreated()
        {
            if (Condition != GameStateCondition.Active)
                return;

            _playerRetreated = true;
            OnCombatCompleted();
        }

        private void ShowRewardDialog(IReward reward)
        {
            LoadState(StateFactory.CreateCombatRewardState(reward));
        }

        private Action<ICombatModel> _onCompleteAction;
        private readonly ICombatModel _combatModel;
        private readonly ExitSignal _exitSignal;
        private readonly CombatRetreatSignal _combatRetreatSignal;
        private bool _playerRetreated;
        private readonly MotherShip _motherShip;
        private readonly GameServices.Economy.LootGenerator _lootGenerator;
        private readonly IMusicPlayer _musicPlayer;
        private readonly CombatCompletedSignal.Trigger _combatCompletedTrigger;
        private readonly PlayerSkills _playerSkills;
        private readonly DatabaseMusicPlaylist _playlist;
        private readonly ISessionData _session;

        public class Factory : Factory<ICombatModel, Action<ICombatModel>, CombatState> { }
    }

    public class CombatCompletedSignal : SmartWeakSignal<CombatCompletedSignal, ICombatModel> {}
    public class CombatRetreatSignal : SmartWeakSignal<CombatRetreatSignal> {}
}
