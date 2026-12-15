using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Services.Audio
{
    public enum StoryCue
    {
        Prologue, Singer, Edge, NeutralStation, FirstContact4D, ZeroerDecision,
        EndingA, EndingB, EndingC, EndingD
    }

    // Single score channel, independent from normal battle/exploration playlists.
    // The panel or cutscene owns a generation-specific lease, never the music preference.
    public sealed class StoryScore : MonoBehaviour
    {
        private const float Duck = .20f;
        private const float VoiceBed = .5623413f; // -5 dB
        private static readonly string[] Keys = {
            "01_earth_prologue", "02_singer_decision_battle", "03_edge_decision_battle",
            "04_neutral_station", "05_first_contact_4d", "06_zeroer_decision",
            "07_ending_A_dream_gift", "08_ending_B_memory", "09_ending_C_awe",
            "10_ending_D_parallel"
        };
        private static StoryScore _instance;
        private static Func<float> _readMusicVolume;
        private static Func<bool> _readMusicAudible;
        private static int _nextLease;
        private static float _backgroundGain = 1f;
        public static float BackgroundGain => _backgroundGain;

        private AudioSource _source;
        private UnityEngine.Object _owner;
        private StoryCue _cue;
        private int _lease;
        private bool _videoClock, _held, _voice, _begun, _paused, _background, _lostFocus;
        private float _level, _resyncCooldown, _playGrace;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _instance = null;
            _backgroundGain = 1f;
            _nextLease = 0;
            _readMusicVolume = null;
            _readMusicAudible = null;
        }

        // Call from the live MusicPlayer after its settings and source are assigned.
        // Never assign MusicVolume here and never persist or restore a ducked value.
        public static void ReadSettings(Func<float> volume, Func<bool> audible)
        {
            _readMusicVolume = volume;
            _readMusicAudible = audible;
        }

        public static int Begin(StoryCue cue, UnityEngine.Object owner, bool dialogueUnderlay = false)
        {
            if (cue == StoryCue.Prologue) return 0; // the prologue requires the silent video clock
            return BeginCore(cue, owner, dialogueUnderlay, false);
        }

        public static int BeginSilentPrologue(UnityEngine.Object owner, double seconds,
            bool confirmedSilentAudioPath)
        {
            if (!confirmedSilentAudioPath || double.IsNaN(seconds) || double.IsInfinity(seconds)
                 || Math.Abs(22.75 - seconds) > .06) return 0;
            return BeginCore(StoryCue.Prologue, owner, false, true);
        }

        private static int BeginCore(StoryCue cue, UnityEngine.Object owner, bool dialogueUnderlay,
            bool videoClock)
        {
            int ix = (int)cue;
            if (!owner || ix < 0 || ix >= Keys.Length || _readMusicVolume == null || _readMusicAudible == null)
                return 0;
            if (_instance && _instance._lease != 0 && _instance._owner == owner && _instance._cue == cue)
                return _instance._lease;
            // Preflight first; missing cue leaves unrelated music/score untouched.
            var clip = UnityEngine.Resources.Load<AudioClip>("StoryScore/" + Keys[ix]);
            if (!clip || clip.samples < 1 || clip.frequency < 1) return 0;
            if (!_instance)
            {
                var host = new GameObject("ThreeBodyStoryScore");
                DontDestroyOnLoad(host);
                _instance = host.AddComponent<StoryScore>();
            }
            return _instance.StartCue(cue, owner, clip, dialogueUnderlay, videoClock);
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0;
            _source.dopplerLevel = 0;
            _source.priority = 104;
            _source.volume = 0;
            _lostFocus = !Application.isFocused;
            SceneManager.activeSceneChanged += SceneChanged;
        }

        private int StartCue(StoryCue cue, UnityEngine.Object owner, AudioClip clip, bool voice,
            bool videoClock)
        {
            ClearCue();
            unchecked { if (++_nextLease == 0) ++_nextLease; }
            _lease = _nextLease;
            _owner = owner;
            _cue = cue;
            _voice = voice;
            _videoClock = videoClock;
            _source.clip = clip;
            if (!videoClock) StartAudio(0);
            return _lease;
        }

        // First rendered frame starts the score. Later ticks chase only material drift,
        // not jitter on each decoded frame. Sync never plays anything for a stale lease.
        public static void SyncVideo(int lease, double pictureSeconds)
        {
            var self = _instance;
            if (!self || lease == 0 || self._lease != lease || !self._videoClock
                || self._held || self._background || self._lostFocus || self._paused) return;
            if (double.IsNaN(pictureSeconds) || double.IsInfinity(pictureSeconds) || pictureSeconds < 0)
                return;
            var clip = self._source.clip;
            if (!clip || pictureSeconds >= clip.length) return;
            var sample = (int)Math.Min(clip.samples - 1, pictureSeconds * clip.frequency);
            if (!self._begun) { self.StartAudio(sample); return; }
            if (!self._source.isPlaying || self._resyncCooldown > 0) return;
            try
            {
                if (Math.Abs(self._source.timeSamples - sample) > clip.frequency * .14f)
                {
                    self._source.timeSamples = sample;
                    self._resyncCooldown = .35f;
                }
            }
            catch (Exception)
            {
                // Unsupported seek should not spam logs or compromise the approved film.
                self._resyncCooldown = float.PositiveInfinity;
            }
        }

        public static void Hold(int lease, bool held)
        {
            if (!_instance || lease == 0 || _instance._lease != lease) return;
            _instance._held = held;
            _instance.SyncHold();
        }

        public static void SetDialogue(int lease, bool active)
        {
            if (_instance && lease != 0 && _instance._lease == lease) _instance._voice = active;
        }

        public static void Stop(int lease)
        {
            if (_instance && lease != 0 && _instance._lease == lease) _instance.ClearCue();
        }

        private void StartAudio(int sample)
        {
            try
            {
                _source.Play();
                if (sample > 0) _source.timeSamples = sample;
                _begun = true;
                _playGrace = .30f;
                SyncHold();
            }
            catch (Exception)
            {
                ClearCue();
            }
        }

        private void SyncHold()
        {
            bool wanted = _held || _background || _lostFocus;
            if (!_begun || wanted == _paused) return;
            _paused = wanted;
            if (_paused) _source.Pause();
            else { _source.UnPause(); _playGrace = .30f; }
        }

        private void Update()
        {
            if (_lease != 0 && (!_owner || (_owner is GameObject window && !window.activeInHierarchy)
                || (_begun && !_paused && _playGrace <= 0f && !_source.isPlaying))) ClearCue();
            if (!_paused && _playGrace > 0f) _playGrace -= Time.unscaledDeltaTime;
            if (_resyncCooldown > 0) _resyncCooldown -= Time.unscaledDeltaTime;
            var volume = _readMusicVolume?.Invoke() ?? 0f;
            var audible = (_readMusicAudible?.Invoke() ?? false) && !float.IsNaN(volume);
            var target = audible && _begun && !_paused ? Mathf.Clamp01(volume) * (_voice ? VoiceBed : 1f) : 0f;
            _level = Mathf.MoveTowards(_level, target, Time.unscaledDeltaTime * (target > _level ? 7f : 5f));
            _source.volume = _level;
            var duckTarget = target > .001f ? Duck : 1f;
            _backgroundGain = Mathf.MoveTowards(_backgroundGain, duckTarget,
                Time.unscaledDeltaTime * (duckTarget < _backgroundGain ? 5f : 1.55f));
        }

        private void ClearCue()
        {
            _source.Stop();
            _source.clip = null;
            _source.volume = 0;
            _level = _resyncCooldown = _playGrace = 0;
            _owner = null;
            _lease = 0;
            _videoClock = _held = _voice = _begun = _paused = false;
        }

        private void OnApplicationFocus(bool value) { _lostFocus = !value; SyncHold(); }
        private void OnApplicationPause(bool value) { _background = value; SyncHold(); }
        private void SceneChanged(Scene _, Scene __) { if (_lease != 0) ClearCue(); }
        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            if (_instance != this) return;
            _instance = null;
            _backgroundGain = 1f;
        }
    }
}
