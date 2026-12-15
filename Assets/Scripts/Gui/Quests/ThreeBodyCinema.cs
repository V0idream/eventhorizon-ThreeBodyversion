using System;
using Gui.Windows;
using Services.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Gui.Quests
{
    // No URL, streaming service, microphone or file cache. The only film source is an imported,
    // local VideoClip. On any failed prepare/decode the underlying stills remain actionable.
    public sealed class ThreeBodyCinema : MonoBehaviour
    {
        private const string Departure = "Story/Departure201_v2";
        private const string Dock = "Story/Harbor206_v1";
        private const string Delivery = "Story/Delivery206_75";
        private const string Watch = "Story/Watch206_76";
        private const string Notices = "Story/Notices205_10";
        private const string Independent = "Story/Independent205_690";
        private static ThreeBodyCinema _current;
        // SettingsScene owns this preference. A single viewing can opt out without writing it.
        private static bool Reduced => PlayerPrefs.GetInt("ReUI.HoloReduceMotion",
            PlayerPrefs.GetInt("graphicQuality", 1) < 0 ? 1 : 0) != 0;
        private bool _quiet;
        private AnimatedWindow _owner;
        private GameObject _mainlineOwner;
        // Panel owns this lease and may carry it across a cut into its next dialogue.
        private int _mainlineScoreLease;
        private Func<int> _beginMainlineScore;
        private Action<CutResult> _release;
        private CutTimeline _clock;
        private VideoPlayer _video;
        private RawImage _screen;
        private HarborPass _harbor;
        private Text _words, _pauseTitle, _waiting;
        private string[] _phrases;
        private RectTransform _safe;
        private Rect _lastArea;
        private int _width, _height, _cue = -1;
        private GameObject _previousFocus;
        private Button _skip;
        private bool _prepared, _suspended;
        private bool _scorePrologue, _scoreAttempted;
        private int _scoreLease;
        private Font _font;

        internal static void ShowPrologue(AnimatedWindow owner, Action<CutResult> done)
        {
            if (Reduced) { done?.Invoke(CutResult.Fallback); return; }
            Present(owner, Departure, null, true, false, done);
        }

        // BorderWar shares artwork across different conversations. Never select a film by image alone.
        internal static string BorderFilm(string key, string picture, string button)
        {
            if (button != "$BorderWar_Continue") return null;
            if (key == "$BorderWar_Image01" && picture == "Story/BorderWar/story_01") return Notices;
            if (key == "$BorderWar_Image04" && picture == "Story/BorderWar/story_04") return Independent;
            return null;
        }

        internal static void ShowBorder(AnimatedWindow owner, string movie, bool chinese, Action<CutResult> done)
        {
            if (!chinese || Reduced || (movie != Notices && movie != Independent))
            { done?.Invoke(CutResult.Fallback); return; }
            Present(owner, movie, null, true, false, done);
        }

        // The closing shots are deliberately separate and do not own progression.
        // If the text or action graph changes, keep the existing interactive dialogue.
        internal static string DialogFilm(string message, string button, bool chinese)
        {
            if (message == "$AC_Radio" && button == "$AC_Acknowledge") return Dock;
            if (!chinese || Reduced) return null;
            if (message == "$AC_Order" && button == "$AC_AskTime") return Delivery;
            if (message == "$AC_Seven" && button == "$AC_Sign") return Watch;
            return null;
        }

        internal static void ShowDialogFilm(AnimatedWindow owner, string movie, string words,
            bool chinese, Action<CutResult> done)
        {
            if (movie == Dock) ShowDock(owner, words, chinese, done);
            else if (chinese && !Reduced && (movie == Delivery || movie == Watch))
                Present(owner, movie, null, true, false, done);
            else done?.Invoke(CutResult.Fallback);
        }

        internal static void ShowDock(AnimatedWindow owner, string words, bool chinese, Action<CutResult> done)
        {
            bool still = Reduced;
            if (still || !chinese)
            {
                Present(owner, null, words, chinese, still, done);
                return;
            }

            Present(owner, Dock, null, chinese, false, result =>
            {
                if ((result == CutResult.Fallback || result == CutResult.ReadStill) && owner != null)
                    Present(owner, null, words, chinese, result == CutResult.ReadStill, done);
                else done?.Invoke(result);
            });
        }

        // Mainline reuses the existing local-only player, decoder watchdog and controls.
        internal static void ShowMainline(GameObject owner, string path, Func<int> beginScore, Action<CutResult> done)
        {
            if (!owner || !owner.activeInHierarchy || Reduced || path == null ||
                !path.StartsWith("Story/Mainline/", StringComparison.Ordinal))
            { done?.Invoke(CutResult.Fallback); return; }
            Present(null, path, null, true, false, done, owner, beginScore);
        }

        // Archive playback borrows the decoder, never an encounter or its completion delegate.
        internal static bool ReviewAvailable => !Reduced;
        internal static bool Occupied => _current != null;

        internal static void ShowReview(GameObject owner, string path, Func<int> score, Action<CutResult> done)
        {
            if (Occupied || !owner || !owner.activeInHierarchy || Reduced || string.IsNullOrEmpty(path))
            { done?.Invoke(CutResult.Fallback); return; }
            if (path == Departure || path == Dock || path == Delivery || path == Watch ||
                path == Notices || path == Independent)
                Present(null, path, null, true, false, done, owner, score);
            else ShowMainline(owner, path, score, done);
        }

        internal static void CancelMainline(GameObject owner)
        {
            if (_current != null && owner != null && _current._mainlineOwner == owner) _current.Cancel();
        }

        internal static void CancelCurrent()
        {
            if (_current != null) _current.Cancel();
        }

        internal static void CancelOwner(AnimatedWindow owner)
        {
            if (_current != null && _current._owner == owner) _current.Cancel();
        }

        private static void Present(AnimatedWindow owner, string movie, string words, bool chinese, bool quiet,
            Action<CutResult> callback, GameObject mainlineOwner = null, Func<int> beginMainlineScore = null)
        {
            CancelCurrent();
            if (owner == null && mainlineOwner == null) { callback?.Invoke(CutResult.Fallback); return; }
            ThreeBodyCinema show = null;
            GameObject host = null;
            try
            {
                host = new GameObject("ThreeBodyCinema", typeof(RectTransform));
                show = host.AddComponent<ThreeBodyCinema>();
                _current = show;
                show._owner = owner;
                show._mainlineOwner = mainlineOwner;
                show._beginMainlineScore = beginMainlineScore;
                show._quiet = quiet;
                show._release = callback;
                show.Begin(movie, words, chinese);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Story] Cinematic unavailable: " + e.GetType().Name);
                if (show != null) show.Fail();
                else
                {
                    if (host != null) Destroy(host);
                    callback?.Invoke(CutResult.Fallback);
                }
            }
        }

        private void Begin(string movie, string words, bool chinese)
        {
            bool film = movie != null;
            _scorePrologue = movie == Departure;
            VideoClip clip = null;
            if (film)
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                { Fail(); return; }
                clip = Resources.Load<VideoClip>(movie);
                if (!clip || !(clip.length > 1 && clip.length < 180) || clip.width == 0 || clip.height == 0)
                { Fail(); return; }
            }
            else
            {
                _phrases = words.Replace("\\n", "\n").Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (_phrases.Length != 3) { Fail(); return; }
            }

            _clock = new CutTimeline(film, film ? clip.length : CutTimeline.DockSeconds, Release);
            _clock.LostFocus(!Application.isFocused);
            _suspended = _clock.Paused;
            if (_owner != null) _owner.OnWindowClosingEvent.AddListener(Cancel);
            SceneManager.activeSceneChanged += SceneChanged;
            var layer = gameObject.AddComponent<Canvas>();
            layer.renderMode = RenderMode.ScreenSpaceOverlay;
            layer.sortingOrder = short.MaxValue;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            _font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ??
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var shade = Fill("Matte", transform, new Color(.012f,.019f,.032f,1f));
            shade.raycastTarget = true;
            _safe = Node("SafeArea", transform);
            Fit();
            if (film)
            {
                var screen = Node("Picture", _safe);
                _screen = screen.gameObject.AddComponent<RawImage>();
                _screen.raycastTarget = false;
                _screen.enabled = false;
                var fit = screen.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio = clip.width / (float)clip.height;
                _waiting = Label("接收影像…", _safe, 33);
            }
            else
            {
                _harbor = Node("Harbor",transform).gameObject.AddComponent<HarborPass>();
                _harbor.raycastTarget = false;
                _safe.SetAsLastSibling();
                var caption = Fill("Transmission",_safe,new Color(.008f,.025f,.045f,.93f));
                var r = caption.rectTransform;
                r.anchorMin = new Vector2(.09f, .058f);
                r.anchorMax = new Vector2(.91f, .236f);
                _words = Label(string.Empty,r,42);
                _words.rectTransform.offsetMin = new Vector2(32,12);
                _words.rectTransform.offsetMax = new Vector2(-32,-12);
                _words.resizeTextForBestFit = true;
                _words.resizeTextMinSize = 31;
                _words.resizeTextMaxSize = 42;
                var stamp = Label(chinese ? "边境空间站   /   港务台" : "BORDER STATION   /   HARBOR CONTROL", _safe, 31);
                stamp.rectTransform.anchorMin = new Vector2(.048f,.86f);
                stamp.rectTransform.anchorMax = new Vector2(.46f,.96f);
                stamp.alignment = TextAnchor.MiddleLeft;
                stamp.color = new Color(.65f,.86f,.93f);
            }

            _skip = Control("Skip", chinese ? "跳过" : "Skip", 36, out _);
            _skip.onClick.AddListener(() => _clock.Finish(CutResult.Skipped));
            var pause = Control("Pause", chinese ? "暂停" : "Pause", 236, out _pauseTitle);
            pause.onClick.AddListener(() =>
            {
                _clock.UserPause(!_clock.UserPaused);
                _pauseTitle.text = chinese ? (_clock.UserPaused ? "继续" : "暂停") : (_clock.UserPaused ? "Resume" : "Pause");
                SyncPause();
            });
            if (film)
            {
                var alternative = Control("Alternative", movie == Departure ? "切换插画" : "静态阅读", 436, out _);
                alternative.onClick.AddListener(() =>
                {
                    if (_clock.Ended) return;
                    bool reviewing = _mainlineOwner && _mainlineOwner.TryGetComponent<global::Gui.StarMap.StoryReviewPanel>(out _);
                    _clock.Finish(movie == Dock || reviewing ? CutResult.ReadStill : CutResult.Fallback);
                });
            }
            else
            {
                if (!_quiet)
                {
                    var still = Control("Alternative", chinese ? "静态阅读" : "Still", 436, out _);
                    still.onClick.AddListener(() =>
                    {
                        _quiet = true;
                        still.gameObject.SetActive(false);
                        Draw();
                    });
                }
                Draw();
            }
            if (_mainlineOwner != null)
            {
                var cancel = Control("Cancel", "返回", 636, out _);
                cancel.onClick.AddListener(Cancel);
            }
            if (EventSystem.current != null)
            {
                _previousFocus = EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(pause.gameObject);
            }

            if (!film) return;
            _video = gameObject.AddComponent<VideoPlayer>();
            _video.playOnAwake = false;
            _video.isLooping = false;
            _video.waitForFirstFrame = true;
            _video.source = VideoSource.VideoClip;
            _video.renderMode = VideoRenderMode.APIOnly;
            _video.audioOutputMode = VideoAudioOutputMode.None;
            _video.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            // A short silent shot should not chase the clock. Some decoders keep
            // dropping every frame after the first when the simulation is paused.
            _video.skipOnDrop = false;
            _video.prepareCompleted += Ready;
            _video.errorReceived += Error;
            _video.loopPointReached += End;
            _video.clip = clip;
            _video.Prepare();
        }

        private void Fit()
        {
            var area = Screen.safeArea;
            int width = Mathf.Max(1,Screen.width), height = Mathf.Max(1,Screen.height);
            if (_lastArea == area && _width == width && _height == height) return;
            _lastArea = area; _width = width; _height = height;
            _safe.anchorMin = Vector2.zero;
            _safe.anchorMax = Vector2.one;
            if (area.width < 1 || area.height < 1) return;
            _safe.anchorMin = new Vector2(Mathf.Clamp01(area.xMin/width), Mathf.Clamp01(area.yMin/height));
            _safe.anchorMax = new Vector2(Mathf.Clamp01(area.xMax/width), Mathf.Clamp01(area.yMax/height));
        }

        private void Ready(VideoPlayer player)
        {
            if (player != _video || _clock.Ended || _prepared) return;
            _prepared = true;
            if (!_clock.Paused) Play();
        }

        private void Play()
        {
            try { _video.Play(); }
            catch (Exception) { Fail(); }
        }
        private void Error(VideoPlayer source, string _) { if (source == _video) Fail(); }
        private void End(VideoPlayer source)
        {
            if (source != _video || _clock.Ended) return;
            _clock.MediaEnded();
        }
        private void SceneChanged(Scene _, Scene __) => Cancel();
        private void Cancel()
        {
            if (_clock != null) _clock.Finish(CutResult.Cancelled);
            else Release(CutResult.Cancelled);
        }
        private void Fail()
        {
            if (_clock != null) _clock.Finish(CutResult.Fallback);
            else Release(CutResult.Fallback);
        }
        private void OnDisable() { if (this == _current) Cancel(); }
        private void OnDestroy() { if (this == _current) Cancel(); }

        private void OnApplicationFocus(bool focus)
        {
            if (_clock == null || _clock.Ended) return;
            _clock.LostFocus(!focus);
            SyncPause();
        }
        private void OnApplicationPause(bool pause)
        {
            if (_clock == null || _clock.Ended) return;
            _clock.Background(pause);
            SyncPause();
        }
        private void SyncPause()
        {
            if (_suspended == _clock.Paused || _clock.Ended) return;
            _suspended = _clock.Paused;
            StoryScore.Hold(_scoreLease, _suspended);
            if (_mainlineScoreLease != 0) StoryScore.Hold(_mainlineScoreLease, _suspended);
            if (_video == null || !_prepared) return;
            try
            {
                if (_suspended) _video.Pause();
                else _video.Play();
            }
            catch (Exception) { Fail(); }
        }

        private void Update()
        {
            if (_clock == null || _clock.Ended) return;
            if (_owner == null && (_mainlineOwner == null || !_mainlineOwner.activeInHierarchy)) { Cancel(); return; }
            Fit();
            if (_clock.Paused) return;
            if (_harbor != null)
            {
                _clock.Step(Time.unscaledDeltaTime);
                if (!_clock.Ended) Draw();
                return;
            }
            if (_video == null) { Fail(); return; }
            try
            {
                var image = _prepared ? _video.texture : null;
                if (image != null && _screen.texture != image)
                {
                    _screen.texture = image; _screen.enabled = true;
                    _waiting.gameObject.SetActive(false);
                }
                if (_beginMainlineScore != null && image != null && _video.frame >= 0)
                {
                    var beginScore = _beginMainlineScore;
                    _beginMainlineScore = null;
                    _mainlineScoreLease = beginScore();
                }
                if (_scorePrologue && image != null && _video.frame >= 0)
                {
                    if (!_scoreAttempted)
                    {
                        _scoreAttempted = true;
                        _scoreLease = StoryScore.BeginSilentPrologue(this, _video.clip.length,
                            _video.audioOutputMode == VideoAudioOutputMode.None && _video.clip.audioTrackCount == 0);
                    }
                    StoryScore.SyncVideo(_scoreLease, _video.time);
                }
                _clock.Step(Time.unscaledDeltaTime, image != null, _prepared ? _video.time : 0);
            }
            catch (Exception) { Fail(); }
        }

        private void Draw()
        {
            var shot = new HarborShot(_clock.Time, _quiet);
            _harbor.Seek(shot);
            if (_cue == shot.Cue) return;
            _words.text = _phrases[shot.Cue];
            _cue = shot.Cue;
        }

        private void Release(CutResult result)
        {
            if (_current != this) return;
            _current = null;
            StoryScore.Stop(_scoreLease); _scoreLease = 0;
            // Don't stop a borrowed lease. The panel returns/crossfades it exactly once.
            if (_mainlineScoreLease != 0) StoryScore.Hold(_mainlineScoreLease, false);
            _mainlineScoreLease = 0;
            _beginMainlineScore = null;
            var notify = _release; _release = null;
            SceneManager.activeSceneChanged -= SceneChanged;
            if (_owner != null) _owner.OnWindowClosingEvent.RemoveListener(Cancel);
            if (_video != null)
            {
                _video.prepareCompleted -= Ready;
                _video.errorReceived -= Error;
                _video.loopPointReached -= End;
                if (_screen != null) _screen.texture = null;
                try { _video.Stop(); _video.clip = null; }
                catch (Exception) { /* The host below owns and destroys the native player. */ }
            }
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy &&
                EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            gameObject.SetActive(false);
            Destroy(gameObject);
            notify?.Invoke(result);
        }

        private static RectTransform Node(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.layer = parent.gameObject.layer;
            var r = (RectTransform)obj.transform;
            r.SetParent(parent,false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }
        private static Image Fill(string name, Transform parent, Color color)
        {
            var image = Node(name,parent).gameObject.AddComponent<Image>();
            image.color = color; image.raycastTarget = false;
            return image;
        }
        private Text Label(string value, Transform parent, int size)
        {
            var label = Node("Label",parent).gameObject.AddComponent<Text>();
            label.font = _font;
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = size;
            label.color = new Color(.94f,.97f,1f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }
        private Button Control(string name, string title, int right, out Text label)
        {
            var bg = Fill(name,_safe,new Color(.045f,.095f,.14f,.91f));
            bg.raycastTarget = true;
            var rect = bg.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-right,-32);
            rect.sizeDelta = new Vector2(182,88);
            label = Label(title,rect,33);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            if (_mainlineOwner != null)
            {
                var navigation = button.navigation;
                navigation.mode = Navigation.Mode.None;
                button.navigation = navigation;
            }
            return button;
        }
    }
}
