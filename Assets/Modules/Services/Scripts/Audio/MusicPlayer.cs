using UnityEngine;
using Services.Settings;
using Services.Assets;
using Services.GameApplication;
using Zenject;

namespace Services.Audio
{	
	public class MusicPlayer : MonoBehaviour, IMusicPlayer
    {
        // Optional story-score bridge. Battle overlay also runs with no story assets.
        public static System.Func<float> BackgroundGain { get; set; }
        public static System.Action<System.Func<float>, System.Func<bool>> SettingsObserver { get; set; }

		[Inject]
	    private void Initialize(
			IGameSettings gameSettings, 
			IAssetLoader assetLoader,
			AppActivatedSignal appActivatedSignal)
	    {
            _appActivatedSignal = appActivatedSignal;
			_appActivatedSignal.Event += OnAppActivated;

            _assetLoader = assetLoader;
	        _gameSettings = gameSettings;
            _audioSource = GetComponent<AudioSource>();
            _legacyLoop = _audioSource && _audioSource.loop;
            Volume = _gameSettings.MusicVolume;
            SettingsObserver?.Invoke(() => this ? Volume : 0f,
                () => this && _audioSource && !_audioSource.mute);

			if (Volume > 0) LoadMusicBundle();
        }

        public IMusicPlaylist Playlist 
        {
            get => _defaultPlaylist ?? _customPlaylist;
            set 
            { 
                _customPlaylist = value;
                var track = _activeTrack;
                Stop();
                Play(track);
            }  
        }

        public void Stop()
        {
            _activeTrack = AudioTrackType.None;
            if (_audioSource) _audioSource.Stop();
            ResetBattleScore();
        }

        public void Play(AudioTrackType track)
        {
            if (_activeTrack == track) return;
            if (_audioSource) _audioSource.Stop();
            ResetBattleScore();
            _activeTrack = track;
            ApplyOutputVolume();
		}

        public float Volume
		{
			get => _volume;
			set
			{
				_volume = value;
				ApplyOutputVolume();
				_gameSettings.MusicVolume = _volume;

                if (Volume > 0 && _defaultPlaylist == null)
                    LoadMusicBundle();
            }
        }

        private AudioClip NextAudioClip => _customPlaylist?.GetAudioClip(_activeTrack) ?? _defaultPlaylist?.GetAudioClip(_activeTrack);

        public void OnAppActivated(bool active)
		{
            if (_audioSource) _audioSource.mute = !active;
		}

        private void Update()
        {
            if (!_audioSource) return;
            if (_activeTrack == AudioTrackType.Combat)
            {
                if (_audioSource.mute || Volume <= 0f)
                {
                    if (Volume <= 0f && _audioSource.isPlaying) _audioSource.Stop();
                    return;
                }

                UpdateBattleScore();
                return;
            }

            ApplyOutputVolume();
            if (_audioSource.mute) return;

            if (!_audioSource.isPlaying && _activeTrack != AudioTrackType.None && Volume > 0f)
            {
                var clip = NextAudioClip;
                if (clip != null)
                {
                    _audioSource.clip = clip;
                    _audioSource.Play();
                }
            }
            else if (_audioSource.isPlaying && Volume <= 0f)
                _audioSource.Stop();
        }

        private void ApplyOutputVolume()
        {
            if (!_audioSource) return;
            var backgroundGain = Mathf.Clamp01(BackgroundGain?.Invoke() ?? 1f);
            _audioSource.volume = _volume * backgroundGain *
                (_activeTrack == AudioTrackType.Combat ? _battleGain : 1f);
        }

        private void UpdateBattleScore()
        {
            var dt = Time.unscaledDeltaTime;
            var desired = _battleRoute.Select(BattleScoreInput.FactionId, dt);

            // Don't discard a same-faction loop during a brief hull transition.
            // Keep time moving underneath the quiet gap and restore gain in place.
            if (desired == null)
            {
                MoveBattleGain(0f, dt);
                return;
            }

            AudioClip clip = null;
            if (desired.Length > 0)
            {
                if (!_battleLoads.TryGetValue(desired, out var request))
                {
                    request = UnityEngine.Resources.LoadAsync<AudioClip>("ThreeBodyBattleScore/" + desired);
                    _battleLoads.Add(desired, request);
                }
                if (!request.isDone)
                {
                    MoveBattleGain(0f, dt);
                    return;
                }
                clip = request.asset as AudioClip;
                if (!clip) desired = BattleScoreRoute.Legacy;
            }

            if (_actualBattleTrack != desired)
            {
                MoveBattleGain(0f, dt);
                if (_battleGain > 0f) return;
                _audioSource.Stop();
                _actualBattleTrack = desired;
            }
            if (!_audioSource.isPlaying)
            {
                var next = clip ? clip : NextAudioClip;
                if (!next) return;
                _audioSource.clip = next;
                _audioSource.loop = desired.Length > 0 || _legacyLoop;
                _audioSource.Play();
            }
            MoveBattleGain(1f, dt);
        }

        private void MoveBattleGain(float target, float dt)
        {
            // Linear unscaled ramp, approximately a quarter second each way,
            // independent of game pause/slow motion. Same source and mixer.
            _battleGain = Mathf.MoveTowards(_battleGain, target, dt * 4f);
            ApplyOutputVolume();
        }

        private void ResetBattleScore()
        {
            _battleRoute.Reset();
            _actualBattleTrack = null;
            _battleGain = 0f;
            if (_audioSource) _audioSource.loop = _legacyLoop;
        }

        private void OnDestroy()
        {
            if (_appActivatedSignal != null) _appActivatedSignal.Event -= OnAppActivated;
        }

        private readonly BattleScoreRoute _battleRoute = new BattleScoreRoute();
        private readonly System.Collections.Generic.Dictionary<string, ResourceRequest> _battleLoads =
            new System.Collections.Generic.Dictionary<string, ResourceRequest>(6);
        private string _actualBattleTrack;
        private float _battleGain;
        private bool _legacyLoop;

		private void LoadMusicBundle()
		{
			if (_bundleLoadStarted) return;
            _bundleLoadStarted = true;
            _assetLoader.LoadMusicBundle(SetPlaylist);
        }

        private void SetPlaylist(IMusicPlaylist playlist)
        {
            _defaultPlaylist = playlist;

            if (_audioSource && !_audioSource.isPlaying)
                Play(_activeTrack);
        }

        private IMusicPlaylist _customPlaylist;
        private IMusicPlaylist _defaultPlaylist;
        private bool _bundleLoadStarted = false;
        private IAssetLoader _assetLoader;
		private AudioTrackType _activeTrack;
		private float _volume;
		private AudioSource _audioSource;
        private IGameSettings _gameSettings;
        private AppActivatedSignal _appActivatedSignal;
	}
}
