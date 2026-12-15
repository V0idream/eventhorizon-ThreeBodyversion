using Galaxy;
using Session;
using UnityEngine;
using Zenject;
using Services.Messenger;

namespace GameServices.Player
{
    public sealed class MotherShip : GameServiceBase
    {
		[Inject] private readonly StarData _starData;
        [Inject] private readonly StarMap _starMap;
        [Inject] private readonly ISessionData _session;
        [Inject] private readonly PlayerSkills _playerSkills;
        [Inject] private readonly IMessengerContext _messenger;

		private const float _flightRangeWithoutFuel = 1.5f;
		private const float _speedWithoutFuel = 0.1f;
		private ViewMode _viewMode = ViewMode.StarMap;

		[Inject]
        public MotherShip(SessionDataLoadedSignal dataLoadedSignal, SessionCreatedSignal sessionCreatedSignal)
            : base(dataLoadedSignal, sessionCreatedSignal)
        {
        }

        public int Position
        {
            get { return _session.StarMap.PlayerPosition; }
            set { _session.StarMap.PlayerPosition = value; }
        }

		public Galaxy.Star CurrentStar { get { return new Galaxy.Star(Position, _starData); } }

		public ViewMode ViewMode 
		{
			get
			{
				return _viewMode;
			}
			set
			{
				if (_viewMode == value)
					return;

				_viewMode = value;
				_messenger.Broadcast<ViewMode>(EventType.ViewModeChanged, value);
			}		
		}

		public bool IsOutOfFuel => _session.Resources.Fuel == 0;
		public float FlightRange => ThreeBodySkillState.HyperspaceEngineUnlocked
			? 100000f
			: (IsOutOfFuel ? _flightRangeWithoutFuel : _playerSkills.MainFilghtRange) * 5f;
		public float FlightSpeed => (IsOutOfFuel ? _speedWithoutFuel : _playerSkills.MainEnginePower) * 10f;

        private static int BaseFuel(float distance)
        {
            return Mathf.Max(1, Mathf.FloorToInt(distance * ThreeBodySkillState.TravelFuelMultiplier));
        }

        public int CalculateRequiredFuel(int star1, int star2)
        {
            var needed = BaseFuel(_starMap.Distance(star1, star2));
            var mode = ThreeBodyResearch.Active(_session, Trial.Charts);
            if (mode != Trial.Reserve || needed < 2) return needed;
            return ThreeBodyResearch.Fuel(mode, _starData.IsVisited(star2), needed, _session.Resources.Fuel);
        }

        public float CalculateFlightTime(int star1, int star2)
        {
            var distance = _starMap.Distance(star1, star2);
            var seconds = distance / FlightSpeed;
            var mode = ThreeBodyResearch.Active(_session, Trial.Charts);
            if (mode == Trial.None) return seconds;
            return seconds * ThreeBodyResearch.TimeFactor(mode, _starData.IsVisited(star2),
                BaseFuel(distance), _session.Resources.Fuel);
        }

        public bool IsStarReachable(int starId)
        {
            if (ThreeBodySkillState.HyperspaceEngineUnlocked)
                return true;

            if (_starData.IsVisited(starId))
                return true;
            var nearestStar = _starMap.GetNearestVisited(starId, true);
            if (nearestStar < 0)
                return false;

            return _starMap.Distance(starId, nearestStar) <= FlightRange;
        }

        protected override void OnSessionDataLoaded() {}
        protected override void OnSessionCreated() {}
    }
}
