using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ReUI
{
    /// <summary>One studio ident shared by the two pre-existing splash entry points.</summary>
    [DefaultExecutionOrder(-18000)]
    public sealed class ReUIHangarBoot : MonoBehaviour
    {
        private enum State { Unresolved, Active, Finished, Legacy }
        private static State _state;
        private static ReUIHangarBoot _instance;
        private static readonly int Phase = Shader.PropertyToID("_Phase");
        private static readonly int Aspect = Shader.PropertyToID("_Aspect");
        private const string Logo = "Textures/BoundaryStudio/logo";
        private const string Card = "Textures/BoundaryStudio/loading_screen_preview17";
        private Material _pass;
        private bool _still;
        private float _elapsed;
        private int _startFrame;
        private int _readyFrame = -1;
        private float _shownSince;
        private const float HoldPhase = 1.87f;
        private const float HoldTimeout = 12f;
        internal static bool YieldForStartupIdent => Application.isMobilePlatform &&
            Playing && _instance && !_instance._still &&
            (_instance._readyFrame < 0 || Time.frameCount <= _instance._readyFrame);
        private Canvas _canvas;
        private ReUIHangarInputs _inputs;
        private bool _attempted;
        private int _smoothFrames;
        internal static bool Playing => _state == State.Active;
        // In a ReUI session a failed effect still has exactly one stock fallback:
        // StartupSplashOverlay. LoadingScreen must not start a second timer.
        internal static bool ReserveStockOverlay => _state == State.Legacy && ReUIBootstrap.IsEnabled;
        internal static float Entrance => Playing && _instance && !_instance._still
            ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(1.87f, 2.78f, _instance._elapsed)) : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            if (_instance) _instance.CancelInputs();
            _instance = null;
            _state = State.Unresolved;
        }

        // The loading signal and the runtime splash may arrive in either order.
        // The first one wins; a completed or skipped intro still owns both gates.
        internal static bool TryInstall()
        {
            if (_state != State.Unresolved) return _state != State.Legacy;
            _state = State.Legacy;
            if (!ReUIBootstrap.IsEnabled) return false;
            if (!EntryScene())
            {
                _state = State.Finished;
                return true;
            }
            GameObject host = null;
            try
            {
                var shader = Resources.Load<Shader>("Materials/ReUIBoundaryIntro");
                var mark = Resources.Load<Texture2D>(Logo);
                var card = Resources.Load<Texture2D>(Card);
                if (!shader || !shader.isSupported || !mark || !card) return false;
                host = new GameObject("BoundaryStudioStartupSplash", typeof(RectTransform));
                host.SetActive(false);
                DontDestroyOnLoad(host);
                var intro = host.AddComponent<ReUIHangarBoot>();
                intro.Build(shader, mark, card);
                _state = State.Active;
                _instance = intro;
                host.SetActive(true);
                return true;
            }
            catch (Exception error)
            {
                if (host)
                {
                    var intro = host.GetComponent<ReUIHangarBoot>();
                    if (intro && intro._pass) Destroy(intro._pass);
                    Destroy(host);
                }
                _instance = null;
                _state = State.Legacy;
                Debug.LogWarning("[Hangar] Using existing splash: " + error.Message);
                return false;
            }
        }

        private static bool EntryScene()
        {
            // A direct launch into an editor/settings/battle scene isn't a second boot.
            if (SceneManager.GetSceneByName("SettingsScene").isLoaded) return false;
            var scene = SceneManager.GetActiveScene().name;
            return string.IsNullOrEmpty(scene) || scene == "LoaderScene" ||
                   scene == "CommonGuiScene" || scene == "MainMenuScene";
        }

        private void Build(Shader shader, Texture2D mark, Texture2D card)
        {
            _still = ReUIHoloControls.ReduceMotion;
            _startFrame = Time.frameCount;
            _shownSince = Time.realtimeSinceStartup;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = short.MaxValue;
            gameObject.AddComponent<GraphicRaycaster>();
            _pass = new Material(shader) { name = "Boundary • cold start", hideFlags = HideFlags.DontSave };
            _pass.SetTexture("_LogoTex", mark);
            var sheet = new GameObject("FullScreenImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            sheet.transform.SetParent(transform, false);
            var image = sheet.GetComponent<RawImage>();
            var rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.texture = card;
            image.material = _pass;
            image.raycastTarget = true;
            // The graphic consumes the press; a release cannot also trigger a menu action.
            var skip = sheet.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.targetGraphic = image;
            skip.onClick.AddListener(Skip);
            SetFrame();
        }

        private void OnEnable() => Application.lowMemory += CancelInputs;

        private void OnDisable()
        {
            Application.lowMemory -= CancelInputs;
            CancelInputs();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) CancelInputs();
        }

        private void CancelInputs()
        {
            _attempted = true;
            _inputs?.Cancel();
            _inputs = null;
        }

        internal static ReUIHangarInputs TakeInputs(bool thrifty)
        {
            if (!_instance) return null;
            var work = _instance._inputs;
            _instance._inputs = null;
            _instance._attempted = true;
            if (thrifty) { work?.Cancel(); return null; }
            return work?.Take();
        }

        private void Update()
        {
            if (_instance != this) return;
            if (!EntryScene() || !ReUIBootstrap.IsEnabled || SkipReleased()) { Skip(); return; }
            // Give the first rendered frame a chance even if database import took time.
            if (Time.frameCount > _startFrame)
            {
                float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
                // Finish the reveal before the main-thread database scan. Leave the
                // fully revealed card in front of expensive loading and the first menu frame.
                if (!_still && Application.isMobilePlatform &&
                    !SceneManager.GetSceneByName("MainMenuScene").isLoaded &&
                    Time.realtimeSinceStartup - _shownSince < HoldTimeout)
                    _elapsed = Mathf.Min(HoldPhase, _elapsed + dt);
                else
                    _elapsed += dt;

                if (_readyFrame < 0 && _elapsed >= HoldPhase)
                    _readyFrame = Time.frameCount;
            }
            // Use only existing headroom in the animated reveal. Do not prime
            // at first paint, on reduced motion, or after a run of slow frames.
            if (!_attempted && !_still && Application.isMobilePlatform && _elapsed < .80f)
            {
                _smoothFrames = Time.unscaledDeltaTime <= .035f ? _smoothFrames + 1 : 0;
                if (_elapsed >= .20f && _smoothFrames >= 4)
                {
                    _attempted = true;
                    // Mirror the high-spec menu preset (system memory is MB).
                    if (SystemInfo.processorCount >= 6 && SystemInfo.systemMemorySize >= 5800 &&
                        SystemInfo.graphicsShaderLevel >= 35 && PlayerPrefs.GetInt("graphicQuality", 1) >= 0 &&
                        !SceneManager.GetSceneByName("MainMenuScene").isLoaded)
                        _inputs = ReUIHangarInputs.Begin();
                }
            }
            if (_elapsed >= (_still ? 1.15f : 2.78f)) { Skip(); return; }
            SetFrame();
        }

        private void SetFrame()
        {
            _pass.SetFloat(Phase, _still ? 1.66f : _elapsed);
            _pass.SetFloat(Aspect, Screen.width / (float)Mathf.Max(1, Screen.height));
        }

        private bool SkipReleased()
        {
            if (Time.frameCount <= _startFrame || (!_still && _elapsed < .35f)) return false;
#if ENABLE_INPUT_SYSTEM
            var key = Keyboard.current;
            var pad = Gamepad.current;
            return (Pointer.current != null && Pointer.current.press.wasReleasedThisFrame) ||
                   (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame) ||
                   (key != null && (key.escapeKey.wasReleasedThisFrame || key.spaceKey.wasReleasedThisFrame ||
                     key.enterKey.wasReleasedThisFrame)) ||
                   (pad != null && (pad.buttonSouth.wasReleasedThisFrame || pad.startButton.wasReleasedThisFrame));
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonUp(0) || Input.GetKeyUp(KeyCode.Space) ||
                   Input.GetKeyUp(KeyCode.Escape) || Input.GetKeyUp(KeyCode.Return);
#else
            return false;
#endif
        }

        private void Skip()
        {
            if (_instance != this) return;
            _instance = null;
            _state = State.Finished;
            if (_canvas) _canvas.enabled = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_instance == this) { _state = State.Finished; _instance = null; }
            if (_pass) Destroy(_pass);
        }
    }
}
