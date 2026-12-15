using System.Collections;
using System.Collections.Generic;
using Gui.Common;
using Gui.Theme;
using Gui.Theme.Wrappers;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace ReUI
{
    [DefaultExecutionOrder(-9000)]
    public sealed class ReUIBootstrap : MonoBehaviour
    {
        public const string EnabledPreference = "ReUI.Enabled";
        private const string ShipEditorSceneName = "ShipEditorScene";
        private const string CombatSceneName = "CombatScene";
        private const string SettingsSceneName = "SettingsScene";

        private static ReUIBootstrap _instance;
        private readonly Dictionary<int, Coroutine> _latePasses = new();

        private static readonly ThemeColor[] ImageThemeColors =
        {
            ThemeColor.Window,
            ThemeColor.ScrollBar,
            ThemeColor.Icon,
            ThemeColor.Selection,
            ThemeColor.Button,
            ThemeColor.ButtonFocus,
            ThemeColor.ButtonIcon,
            ThemeColor.BackgroundDark,
            ThemeColor.Credits,
            ThemeColor.Tokens,
        };

        private static readonly ThemeColor[] TextThemeColors =
        {
            ThemeColor.Text,
            ThemeColor.HeaderText,
            ThemeColor.PaleText,
            ThemeColor.BrightText,
            ThemeColor.ButtonText,
            ThemeColor.Credits,
            ThemeColor.Tokens,
        };

        private static readonly ThemeColorMode[] ThemeModes =
        {
            ThemeColorMode.Default,
            ThemeColorMode.SemiTransparent25,
            ThemeColorMode.SemiTransparent50,
            ThemeColorMode.SemiTransparent75,
            ThemeColorMode.Brightness25,
            ThemeColorMode.Brightness50,
            ThemeColorMode.Brightbess75,
        };

        public static bool IsEnabled => PlayerPrefs.GetInt(EnabledPreference, 1) != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!IsEnabled || _instance != null) return;

            GameObject host = new("ReUI Runtime", typeof(ReUIBootstrap))
            {
                hideFlags = HideFlags.DontSave,
            };
            DontDestroyOnLoad(host);
            _instance = host.GetComponent<ReUIBootstrap>();
        }

        public static void SetEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(EnabledPreference, enabled ? 1 : 0);
            PlayerPrefs.Save();

            if (enabled)
            {
                Install();
                _instance?.ApplyNow();
            }
            else if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        /// <summary>
        /// Refreshes loaded theme controls and glass surfaces after a local colour change.
        /// Layout, localization and font assignment remain owned by the original UI.
        /// </summary>
        public static void RefreshTheme()
        {
            if (!IsEnabled) return;
            ThemeSnapshot previousTheme = ThemeSnapshot.Capture();
            SynchronizeRuntimeTheme();
            RefreshLoadedThemeControls(previousTheme);
            if (!Application.isPlaying)
            {
                // Editor validation constructs temporary UI controls. Do not
                // create a DontDestroyOnLoad runtime host from that context.
                _instance?.ApplyNow(true);
                return;
            }
            Install();
            _instance?.ApplyNow(true);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            Gui.ComponentList.GroupListItem.PresentationChanged += ModernIconMap.ApplyGroup;
            Gui.Windows.AnimatedWindowBase.PresentationOpening += StyleOpeningWindow;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnDisable()
        {
            Gui.ComponentList.GroupListItem.PresentationChanged -= ModernIconMap.ApplyGroup;
            Gui.Windows.AnimatedWindowBase.PresentationOpening -= StyleOpeningWindow;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            foreach (var pass in _latePasses.Values)
                StopCoroutine(pass);
            _latePasses.Clear();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                ReUIHdrRuntime.RemoveAll();
                _instance = null;
            }
        }
        private static void StyleOpeningWindow(Transform root)
        {
            // Modal UI is requested even while simulation time is stopped. Keep the same
            // animations, events and focus; use the UI clock, never change Time.timeScale.
            if (root && root.gameObject.scene.name == "StarMapScene" &&
                root.TryGetComponent<Animator>(out var animator) && animator.updateMode == AnimatorUpdateMode.Normal)
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            var canvas = root.GetComponentInParent<Canvas>();
            if (canvas != null) StyleLoadedCanvas(canvas);
        }

        // Skin the shared chrome first. Specialized views own their typography and geometry.
        internal static void StyleLoadedCanvas(Canvas canvas)
        {
            if (!canvas || canvas.renderMode == RenderMode.WorldSpace) return;
            var scene = canvas.gameObject.scene;
            ModernGlass.ApplyCanvas(canvas);
            if (scene.name == "MainMenuScene") ReUIMainMenuStyler.Apply(canvas);
            else if (scene.name == ShipEditorSceneName) ReUIShipEditorStyler.Apply(canvas);
            else if (scene.name == CombatSceneName) ReUIHudStyler.Apply(canvas);
            else if (scene.name == SettingsSceneName) ModernSettingsLayout.Apply(canvas);
            else if (scene.name == "StarMapScene") ReUIWorldDeck.Apply(canvas);
        }

        private void Start()
        {
            ApplyNow();
            ReUIHdrRuntime.RefreshAllScenes();
            QueueLatePasses(SceneManager.GetActiveScene());
        }

        private void Update()
        {
            ReUIHdrRuntime.Tick();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ThemeSnapshot previousTheme = ThemeSnapshot.Capture();
            SynchronizeRuntimeTheme();
            RefreshSceneTheme(scene, previousTheme);

            if (IsSupportedScene(scene.name))
                ApplyScene(scene);
            ReUIHdrRuntime.Apply(scene);
            QueueLatePasses(scene);
        }

        private void QueueLatePasses(Scene scene)
        {
            // At cold launch both sceneLoaded and Start may see the same scene.
            // Keep all three late passes for dynamic controls, but queue one set.
            if (!scene.IsValid() || !scene.isLoaded || _latePasses.ContainsKey(scene.handle)) return;
            var pass = StartCoroutine(ApplyAfterSceneInitialization(scene));
            if (pass != null) _latePasses.Add(scene.handle, pass);
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (_latePasses.TryGetValue(scene.handle, out var pass))
            {
                _latePasses.Remove(scene.handle);
                StopCoroutine(pass);
            }
            if (IsEnabled) ReUIMainMenuStyler.DockOverlays();
            ReUIHdrRuntime.RefreshAllScenes();
        }

        public void ApplyNow()
        {
            ApplyNow(false);
        }

        private void ApplyNow(bool resetStyleFlags)
        {
            ThemeSnapshot previousTheme = ThemeSnapshot.Capture();
            SynchronizeRuntimeTheme();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                RefreshSceneTheme(scene, previousTheme);
                ApplyScene(scene, resetStyleFlags);
                ReUIHdrRuntime.Apply(scene);
            }
        }

        private static void SynchronizeRuntimeTheme()
        {
            if (ReUIPalette.HasCustomThemeColor)
                UiTheme.Current.SetRuntimeAccent(ReUIPalette.ThemeColor);
            else
                UiTheme.Current.ClearRuntimeAccent();

            ThreeBodyUiPalette.RefreshLocalTheme();
        }

        private static void RefreshLoadedThemeControls(ThemeSnapshot previousTheme)
        {
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
                RefreshSceneTheme(SceneManager.GetSceneAt(sceneIndex), previousTheme);
        }

        private static void RefreshSceneTheme(Scene scene, ThemeSnapshot previousTheme)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;

            // A pass may process many inactive controls. Reuse buffers, never
            // a list of scene objects across calls. GetComponentsInChildren
            // overwrites each List. Both theme wrapper types derive from Graphic.
            using var pooledRoots = ListPool<GameObject>.Get(out var roots);
            using var pooledGraphics = ListPool<Graphic>.Get(out var graphics);
            using var pooledSelectables = ListPool<Selectable>.Get(out var selectables);
            using var pooledShadows = ListPool<Shadow>.Get(out var shadows);
            using var pooledImages = DictionaryPool<Color, Color?>.Get(out var images);
            using var pooledText = DictionaryPool<Color, Color?>.Get(out var texts);
            var colorsByValue = new ColorLookup(previousTheme, images, texts);
            if (roots.Capacity <= scene.rootCount) roots.Capacity = scene.rootCount + 1;
            scene.GetRootGameObjects(roots);
            for (int rootIndex = 0; rootIndex < roots.Count; rootIndex++)
            {
                GameObject root = roots[rootIndex];
                root.GetComponentsInChildren(true, graphics);
                // Preserve the original image -> text -> plain graphic order.
                for (int i = 0; i < graphics.Count; i++)
                    if (graphics[i] is ThemedImage image) image.RefreshThemeColor();
                for (int i = 0; i < graphics.Count; i++)
                    if (graphics[i] is ThemedText text) text.RefreshThemeColor();

                for (int graphicIndex = 0; graphicIndex < graphics.Count; graphicIndex++)
                {
                    Graphic graphic = graphics[graphicIndex];
                    if (graphic is ThemedImage || graphic is ThemedText) continue;

                    ThemeColor[] candidates = graphic is Text ? TextThemeColors : ImageThemeColors;
                    if (colorsByValue.TryMap(graphic.color, candidates, out Color mapped))
                        graphic.color = mapped;
                }

                root.GetComponentsInChildren(true, selectables);
                for (int selectableIndex = 0; selectableIndex < selectables.Count; selectableIndex++)
                {
                    Selectable selectable = selectables[selectableIndex];
                    ColorBlock colors = selectable.colors;
                    bool changed = false;
                    if (colorsByValue.TryMap(colors.normalColor, ImageThemeColors, out Color normal))
                    {
                        colors.normalColor = normal;
                        changed = true;
                    }
                    if (colorsByValue.TryMap(colors.highlightedColor, ImageThemeColors, out Color highlighted))
                    {
                        colors.highlightedColor = highlighted;
                        changed = true;
                    }
                    if (colorsByValue.TryMap(colors.pressedColor, ImageThemeColors, out Color pressed))
                    {
                        colors.pressedColor = pressed;
                        changed = true;
                    }
                    if (colorsByValue.TryMap(colors.selectedColor, ImageThemeColors, out Color selected))
                    {
                        colors.selectedColor = selected;
                        changed = true;
                    }
                    if (colorsByValue.TryMap(colors.disabledColor, ImageThemeColors, out Color disabled))
                    {
                        colors.disabledColor = disabled;
                        changed = true;
                    }
                    if (changed) selectable.colors = colors;
                }

                root.GetComponentsInChildren(true, shadows);
                for (int shadowIndex = 0; shadowIndex < shadows.Count; shadowIndex++)
                {
                    Shadow shadow = shadows[shadowIndex];
                    if (colorsByValue.TryMap(shadow.effectColor, ImageThemeColors, out Color mapped))
                        shadow.effectColor = mapped;
                }
            }
        }

        // Exact inputs only: keep the tolerance test and first-match priority
        // inside TryMapThemeColor. Misses are cached too. A new lookup for every
        // RefreshSceneTheme means a changed palette cannot reuse stale results.
        private readonly struct ColorLookup
        {
            private readonly ThemeSnapshot _previous;
            private readonly Dictionary<Color, Color?> _images, _texts;

            internal ColorLookup(ThemeSnapshot previous, Dictionary<Color, Color?> images,
                Dictionary<Color, Color?> texts)
            {
                _previous = previous;
                _images = images;
                _texts = texts;
            }

            internal bool TryMap(Color current, ThemeColor[] candidates, out Color mapped)
            {
                var memo = candidates == TextThemeColors ? _texts : _images;
                if (memo.TryGetValue(current, out Color? cached))
                {
                    mapped = cached ?? current;
                    return cached.HasValue;
                }

                bool found = TryMapThemeColor(current, candidates, _previous, out mapped);
                memo[current] = found ? mapped : (Color?)null;
                return found;
            }
        }

        private static bool TryMapThemeColor(Color current, ThemeColor[] candidates, ThemeSnapshot previousTheme,
            out Color mapped)
        {
            UiTheme theme = UiTheme.Current;
            for (int colorIndex = 0; colorIndex < candidates.Length; colorIndex++)
            {
                ThemeColor themeColor = candidates[colorIndex];
                Color authored = theme.GetAuthoredColor(themeColor);
                Color previous = previousTheme != null ? previousTheme.Get(themeColor) : authored;
                Color target = theme.GetColor(themeColor);

                for (int modeIndex = 0; modeIndex < ThemeModes.Length; modeIndex++)
                {
                    ThemeColorMode mode = ThemeModes[modeIndex];
                    if (!Approximately(current, authored.ApplyColorMode(mode)) &&
                        !Approximately(current, previous.ApplyColorMode(mode)))
                        continue;

                    mapped = target.ApplyColorMode(mode);
                    return true;
                }
            }

            mapped = current;
            return false;
        }

        private static bool Approximately(Color left, Color right)
        {
            const float tolerance = 0.035f;
            return Mathf.Abs(left.r - right.r) <= tolerance &&
                   Mathf.Abs(left.g - right.g) <= tolerance &&
                   Mathf.Abs(left.b - right.b) <= tolerance &&
                   Mathf.Abs(left.a - right.a) <= tolerance;
        }

        private static void ApplyScene(Scene scene, bool resetStyleFlags = false)
        {
            if (!scene.IsValid() || !scene.isLoaded || !IsSupportedScene(scene.name))
                return;

            using var pooledRoots = ListPool<GameObject>.Get(out var roots);
            using var pooledCanvases = ListPool<Canvas>.Get(out var canvases);
            if (roots.Capacity <= scene.rootCount) roots.Capacity = scene.rootCount + 1;
            scene.GetRootGameObjects(roots);
            for (int rootIndex = 0; rootIndex < roots.Count; rootIndex++)
            {
                roots[rootIndex].GetComponentsInChildren(true, canvases);
                for (int canvasIndex = 0; canvasIndex < canvases.Count; canvasIndex++)
                {
                    Canvas canvas = canvases[canvasIndex];
                    if (canvas == null || !canvas.gameObject.scene.IsValid()) continue;
                    if ((canvas.hideFlags & HideFlags.HideAndDontSave) != 0) continue;

                    if (scene.name == SettingsSceneName)
                    {
                        ReUIThemePalettePanel.EnsureForSettings(canvas);
                        ReUIExtendedDisplayMenu.EnsureForSettings(canvas);
                    }
                    StyleLoadedCanvas(canvas);
                }
            }
            if (IsEnabled) ReUIMainMenuStyler.DockOverlays();
        }

        private IEnumerator ApplyAfterSceneInitialization(Scene scene)
        {
            yield return null;
            if (!ApplyLatePass(scene)) yield break;
            yield return new WaitForEndOfFrame();
            if (!ApplyLatePass(scene)) yield break;
            yield return new WaitForSecondsRealtime(0.20f);
            _latePasses.Remove(scene.handle);
            ApplyLatePass(scene);
        }

        private bool ApplyLatePass(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                _latePasses.Remove(scene.handle);
                return false;
            }

            RefreshSceneTheme(scene, ThemeSnapshot.Capture());
            ApplyScene(scene);
            ReUIHdrRuntime.Apply(scene);
            return true;
        }

        private sealed class ThemeSnapshot
        {
            private readonly Dictionary<ThemeColor, Color> _colors = new();

            internal static ThemeSnapshot Capture()
            {
                ThemeSnapshot snapshot = new();
                snapshot.Add(ImageThemeColors);
                snapshot.Add(TextThemeColors);
                return snapshot;
            }

            internal Color Get(ThemeColor themeColor)
            {
                return _colors.TryGetValue(themeColor, out Color color)
                    ? color
                    : UiTheme.Current.GetColor(themeColor);
            }

            private void Add(ThemeColor[] colors)
            {
                for (int index = 0; index < colors.Length; index++)
                {
                    ThemeColor color = colors[index];
                    if (!_colors.ContainsKey(color))
                        _colors.Add(color, UiTheme.Current.GetColor(color));
                }
            }
        }

        private static bool IsSupportedScene(string sceneName)
        {
            // Scene-specific layouts opt in by name. Other screens share only the base surface.
            return !string.IsNullOrEmpty(sceneName);
        }
    }
}
