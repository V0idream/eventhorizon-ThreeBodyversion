using System;
using Domain.Quests;
using Gui.Common;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Gui.Quests
{
    /// <summary>
    /// A scene-independent presentation layer for the illustrated ThreeBody
    /// prologue.  It deliberately follows the startup-splash pattern instead
    /// of living inside a quest window, because quest-window anchors differ
    /// between scenes and can crop a full-screen story image.
    /// </summary>
    public sealed class ThreeBodyPrologueOverlay : MonoBehaviour
    {
        public static void Show(string resourcePath, UserAction action, QuestEventSignal.Trigger trigger,
            Action afterAction = null, string caption = null, Gui.Windows.AnimatedWindow owner = null)
        {
            var overlay = EnsureOverlay();
            overlay.SetPage(resourcePath, action, trigger, afterAction, caption, owner);
        }

        public static void Hide()
        {
            var overlay = _instance;
            _instance = null;
            if (overlay == null)
                return;

            // Unity destroys objects at the end of the frame.  Deactivate it
            // immediately so the next quest node cannot be blocked by the
            // outgoing page's touch target.
            overlay.DetachReader();
            if (overlay._filmOwner != null) ThreeBodyCinema.CancelOwner(overlay._filmOwner);
            overlay.gameObject.SetActive(false);
            Destroy(overlay.gameObject);
        }

        public static void HideUnlessPageTransitionPending()
        {
            var overlay = _instance;
            if (overlay == null || !overlay._awaitingReplacement)
                Hide();
        }

        private static ThreeBodyPrologueOverlay EnsureOverlay()
        {
            if (_instance != null)
                return _instance;

            var host = new GameObject("ThreeBodyPrologueOverlay", typeof(ThreeBodyPrologueOverlay));
            DontDestroyOnLoad(host);
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            BuildUi();
        }

        private void OnDestroy()
        {
            DetachReader();
            if (_instance == this)
                _instance = null;
        }

        private void BuildUi()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 1;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();

            var frame = CreateImage("StoryFrame", transform);
            Stretch((RectTransform)frame.transform, Vector2.zero, Vector2.one);
            frame.sprite = LoadPurpleFrameSprite();
            frame.color = Color.white;
            frame.raycastTarget = false;
            ConfigureCover(frame);

            _storyImage = CreateImage("StoryImage", transform);
            Stretch((RectTransform)_storyImage.transform, new Vector2(0.10f, 0.16f), new Vector2(0.90f, 0.84f));
            _storyImage.color = Color.white;
            _storyImage.preserveAspect = true;
            _storyImage.raycastTarget = false;

            _captionBackdrop = CreateImage("StoryCaptionBackdrop", transform);
            Stretch((RectTransform)_captionBackdrop.transform, new Vector2(0.13f, 0.16f), new Vector2(0.87f, 0.35f));
            _captionBackdrop.color = new Color(0.025f, 0.018f, 0.08f, 0.82f);
            _captionBackdrop.raycastTarget = false;
            var captionHost = new GameObject("StoryCaption", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            captionHost.transform.SetParent(_captionBackdrop.transform, false);
            var captionRect = (RectTransform)captionHost.transform;
            Stretch(captionRect, Vector2.zero, Vector2.one);
            captionRect.offsetMin = new Vector2(40f, 18f);
            captionRect.offsetMax = new Vector2(-40f, -18f);
            _captionText = captionHost.GetComponent<Text>();
            _captionText.font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ??
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _captionText.fontSize = 37;
            _captionText.resizeTextForBestFit = true;
            _captionText.resizeTextMinSize = 26;
            _captionText.resizeTextMaxSize = 37;
            _captionText.color = new Color(0.95f, 0.93f, 1f);
            _captionText.alignment = TextAnchor.MiddleCenter;
            _captionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _captionText.verticalOverflow = VerticalWrapMode.Truncate;
            _captionText.raycastTarget = false;
            var shadow = captionHost.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.95f);
            shadow.effectDistance = new Vector2(2f, -2f);
            _captionBackdrop.gameObject.SetActive(false);

            var tapTarget = CreateImage("StoryTapTarget", transform);
            Stretch((RectTransform)tapTarget.transform, Vector2.zero, Vector2.one);
            tapTarget.color = new Color(1f, 1f, 1f, 0f);
            tapTarget.raycastTarget = true;
            _tapButton = tapTarget.gameObject.AddComponent<Button>();
            _tapButton.transition = Selectable.Transition.None;
        }

        private void SetPage(string resourcePath, UserAction action, QuestEventSignal.Trigger trigger,
            Action afterAction, string caption, Gui.Windows.AnimatedWindow owner)
        {
            // A single overlay is deliberately retained while a page action
            // closes and recreates the underlying quest window.  Reusing it
            // avoids exposing the now-empty dialog for one frame between two
            // story images.
            DetachReader();
            _awaitingReplacement = false;
            _pageVersion++;
            _storyImage.sprite = LoadSprite(resourcePath);
            _captionBackdrop.gameObject.SetActive(!string.IsNullOrEmpty(caption));
            _captionText.text = caption ?? string.Empty;
            _tapButton.onClick.RemoveAllListeners();
            _tapButton.interactable = action != null && trigger != null;
            if (action == null || trigger == null)
                return;

            int version = _pageVersion;
            bool sent = false;
            void Advance(UserAction next)
            {
                if (sent || this == null || _instance != this || version != _pageVersion) return;
                sent = true;
                DetachReader();
                // The original quest action button invokes the action and
                // then closes its dialog.  Keep this full-screen image alive
                // during that hand-off; the following page replaces it in
                // place, so no empty dialog can flash between pages.
                var pageVersion = _pageVersion;
                _tapButton.interactable = false;
                _awaitingReplacement = true;
                next.Invoke(trigger);
                afterAction?.Invoke();
                if (this != null && isActiveAndEnabled)
                    StartCoroutine(HideIfNoReplacement(pageVersion));
            }
            _tapButton.onClick.AddListener(() =>
            {
                if (_tapButton.interactable) Advance(action);
            });
            if (owner == null || action.PrologueComplete == null ||
                resourcePath != "Textures/ThreeBodyPrologue/story_01")
                return;

            _tapButton.interactable = false;
            _filmOwner = owner;
            ThreeBodyCinema.ShowPrologue(owner, result =>
            {
                if (this == null || _instance != this || version != _pageVersion || sent) return;
                _filmOwner = null;
                if (result == CutResult.Cancelled) { Hide(); return; }
                if (result == CutResult.Fallback) { _tapButton.interactable = true; return; }
                Advance(action.PrologueComplete);
            });
        }

        // 205 is not a linear prologue. Only the original tap invokes the quest action:
        // the player must decide the faction at 20 and choose an exchange at 700.
        internal static void PresentBorder(Gui.Windows.AnimatedWindow owner, string cut, bool chinese, string label)
        {
            var page = _instance;
            if (owner == null || page == null || !page._tapButton.interactable) return;
            int version = page._pageVersion;
            page._filmOwner = owner;
            page._tapButton.interactable = false;
            ThreeBodyCinema.ShowBorder(owner, cut, chinese, result =>
            {
                if (page == null || _instance != page || page._pageVersion != version ||
                    page._awaitingReplacement) return;
                page._filmOwner = null;
                if (result == CutResult.Cancelled || owner == null) { Hide(); return; }
                page._readOwner = owner;
                owner.OnWindowClosingEvent.AddListener(page.CloseReader);
                SceneManager.activeSceneChanged += page.LeaveReader;
                page._tapButton.interactable = true;
                page.ShowContinue(string.IsNullOrWhiteSpace(label) || label.StartsWith("$")
                    ? (chinese ? "继续" : "Continue") : label);
                if (EventSystem.current != null)
                {
                    page._priorSelection = EventSystem.current.currentSelectedGameObject;
                    EventSystem.current.SetSelectedGameObject(page._tapButton.gameObject);
                }
            });
        }

        internal static void CloseBorderReader(Gui.Windows.AnimatedWindow owner)
        {
            if (owner != null && _instance != null && _instance._readOwner == owner) Hide();
        }

        private void LeaveReader(Scene before, Scene after) => CloseReader();
        private void CloseReader()
        {
            if (this == _instance && !_awaitingReplacement) Hide();
        }

        private void DetachReader()
        {
            if (_readOwner != null) _readOwner.OnWindowClosingEvent.RemoveListener(CloseReader);
            _readOwner = null;
            SceneManager.activeSceneChanged -= LeaveReader;
            if (_continueBar != null && _continueBar.gameObject.activeSelf)
            {
                _continueBar.gameObject.SetActive(false);
                if (EventSystem.current != null && _tapButton != null &&
                    EventSystem.current.currentSelectedGameObject == _tapButton.gameObject)
                    EventSystem.current.SetSelectedGameObject(_priorSelection != null &&
                        _priorSelection.activeInHierarchy ? _priorSelection : null);
            }
            _priorSelection = null;
        }

        private void ShowContinue(string label)
        {
            if (_continueBar == null)
            {
                // A non-interactive caption on the existing full-screen target: one action, not two.
                _continueBar = CreateImage("BorderContinue", _tapButton.transform);
                Stretch(_continueBar.rectTransform, new Vector2(.414f,.058f), new Vector2(.586f,.135f));
                _continueBar.color = new Color(.036f,.12f,.19f,.97f);
                _continueBar.raycastTarget = false;
                var rule = CreateImage("Accent", _continueBar.transform);
                Stretch(rule.rectTransform, Vector2.zero, new Vector2(.017f,1f));
                rule.color = new Color(.39f,.88f,.99f,1f);
                rule.raycastTarget = false;
                var go = new GameObject("BorderContinueLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                go.transform.SetParent(_continueBar.transform,false);
                _continueText = go.GetComponent<Text>();
                Stretch(_continueText.rectTransform,new Vector2(.05f,.04f),new Vector2(.95f,.96f));
                _continueText.font = _captionText.font;
                _continueText.alignment = TextAnchor.MiddleCenter;
                _continueText.color = new Color(.93f,.98f,1f,1f);
                _continueText.fontSize = 36;
                _continueText.resizeTextForBestFit = true;
                _continueText.resizeTextMinSize = 22;
                _continueText.resizeTextMaxSize = 36;
                _continueText.raycastTarget = false;
            }
            _continueText.text = label;
            _continueBar.gameObject.SetActive(true);
        }

        private System.Collections.IEnumerator HideIfNoReplacement(int pageVersion)
        {
            // Keep the previous illustration on screen across the quest
            // window hand-off. This deliberately covers the transient empty
            // dialog that Unity creates before the next image page arrives.
            yield return new WaitForSecondsRealtime(0.35f);

            if (_instance == this && _pageVersion == pageVersion)
            {
                _awaitingReplacement = false;
                Hide();
            }
        }

        private static Image CreateImage(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            return gameObject.GetComponent<Image>();
        }

        private static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void ConfigureCover(Image image)
        {
            if (image.sprite == null || image.sprite.texture == null)
                return;

            image.preserveAspect = false;
            var fitter = image.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = image.sprite.texture.width / (float)image.sprite.texture.height;
        }

        private static Sprite LoadSprite(string resourcePath)
        {
            if (MothersTearsStoryImageCatalog.TryLoad(resourcePath, out var embeddedSprite))
                return embeddedSprite;

            var sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite != null)
                return sprite;

            var sprites = Resources.LoadAll<Sprite>(resourcePath);
            if (sprites != null && sprites.Length > 0)
                return sprites[0];

            var texture = Resources.Load<Texture2D>(resourcePath);
            return texture == null
                ? null
                : Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite LoadPurpleFrameSprite()
        {
            if (_purpleFrameSprite != null)
                return _purpleFrameSprite;

            var source = Resources.Load<Texture2D>("Textures/BoundaryStudio/prologue_frame");
            if (source == null)
                return null;

            RenderTexture previous = RenderTexture.active;
            RenderTexture renderTexture = null;
            try
            {
                renderTexture = RenderTexture.GetTemporary(source.width, source.height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;

                var converted = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
                {
                    name = "prologue_frame_purple",
                    filterMode = source.filterMode,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontUnloadUnusedAsset
                };
                converted.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);

                Color.RGBToHSV(ThreeBodyUiPalette.Accent, out var targetHue, out _, out _);
                var pixels = converted.GetPixels32();
                for (var i = 0; i < pixels.Length; i++)
                {
                    var color = (Color)pixels[i];
                    Color.RGBToHSV(color, out var hue, out var saturation, out var value);
                    if (saturation < 0.08f || hue < 0.43f || hue > 0.72f)
                        continue;

                    var alpha = color.a;
                    color = Color.HSVToRGB(targetHue, Mathf.Clamp01(Mathf.Max(0.30f, saturation)), value);
                    color.a = alpha;
                    pixels[i] = color;
                }

                converted.SetPixels32(pixels);
                converted.Apply(false, true);
                _purpleFrameSprite = Sprite.Create(converted,
                    new Rect(0, 0, converted.width, converted.height), new Vector2(0.5f, 0.5f), 100f);
                _purpleFrameSprite.name = "prologue_frame_purple";
                _purpleFrameSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                return _purpleFrameSprite;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Unable to create purple prologue frame: " + error.Message);
                return LoadSprite("Textures/BoundaryStudio/prologue_frame");
            }
            finally
            {
                RenderTexture.active = previous;
                if (renderTexture != null)
                    RenderTexture.ReleaseTemporary(renderTexture);
            }
        }

        private static ThreeBodyPrologueOverlay _instance;
        private static Sprite _purpleFrameSprite;

        private Image _storyImage;
        private Image _captionBackdrop;
        private Text _captionText;
        private Button _tapButton;
        private int _pageVersion;
        private bool _awaitingReplacement;
        private Gui.Windows.AnimatedWindow _filmOwner, _readOwner;
        private GameObject _priorSelection;
        private Image _continueBar;
        private Text _continueText;
    }
}
