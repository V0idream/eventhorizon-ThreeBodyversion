using System;
using System.Collections.Generic;
using Gui.Common;
using Gui.Quests;
using ReUI;
using Services.Audio;
using Services.Localization;
using Session;
using Session.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Chapter = Gui.StarMap.StoryReviewCatalog.Chapter;

namespace Gui.StarMap
{
    // A separate reader. It never installs a quest event handler or owns the live mainline.
    internal sealed class StoryReviewPanel : MonoBehaviour
    {
        private const int Rows = 6;
        private const string ReadOnly = "仅供回顾，不改变航程或重复发放奖励";
        private static StoryReviewPanel _active;
        private static int _released = -1;

        private ISessionData _session;
        private IQuestData _quests;
        private ICommonObjectData _memory;
        private GameObject _owner, _priorFocus;
        private CanvasGroup _group;
        private bool _groupWasEnabled;
        private Action _resume;
        private List<Chapter> _chapters;
        private Chapter _reading;
        private int _first, _page, _score, _playId;
        private bool _playing, _closed;

        private Font _font;
        private RectTransform _safe, _list, _reader, _picture;
        private RawImage _art;
        private AspectRatioFitter _fit;
        private Button _back, _previous, _next, _movie;
        private Text _heading, _subheading, _position, _notice, _words;
        private readonly Button[] _rows = new Button[Rows];
        private readonly Text[] _numbers = new Text[Rows], _tags = new Text[Rows],
            _titles = new Text[Rows], _details = new Text[Rows];
        private Text _empty;
        private Rect _lastArea;
        private int _width, _height;

        internal static bool OwnsMap => _active || Time.frameCount == _released;

        internal static GameObject Hit(RectTransform parent, int id, Action<int> review)
        {
            var rect = Box(parent, "ReviewQuest" + id, 0, 0, 1, 1);
            var surface = rect.gameObject.AddComponent<Image>();
            surface.color = new Color(1, 1, 1, .004f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => review(id));
            rect.gameObject.SetActive(false);
            return rect.gameObject;
        }

        internal static void Open(GameObject owner, ISessionData session, ILocalization localization,
            int id, Func<Action> suspend)
        {
            if (!owner || !owner.activeInHierarchy || OwnsMap || ThreeBodyCinema.Occupied ||
                session?.Quests == null || session.CommonObjects == null) return;
            GameObject host = null;
            Action resume = null;
            try
            {
                var chapters = StoryReviewCatalog.Read(session, key => localization?.GetString(key));
                int index = id == 0 ? -1 : chapters.FindIndex(c => c.Id == id);
                if (id != 0 && index < 0) return; // a stale tile cannot open an incomplete quest
                resume = suspend();
                if (resume == null) return;
                host = new GameObject("StoryReview", typeof(RectTransform));
                host.layer = owner.layer;
                var view = host.AddComponent<StoryReviewPanel>();
                _active = view;
                view._owner = owner;
                view._session = session;
                view._quests = session.Quests;
                view._memory = session.CommonObjects;
                view._chapters = chapters;
                view._resume = resume;
                resume = null;
                view.Build();
                if (index < 0) view.ShowList();
                else view.Read(index);
            }
            catch (Exception e)
            {
                if (_active) _active.Close();
                else if (host) Destroy(host);
                resume?.Invoke();
                Debug.LogException(e);
            }
        }

        internal static bool TryBack()
        {
            if (!_active) return _released == Time.frameCount;
            _active.Back();
            return true;
        }

        internal static void CloseFor(GameObject owner)
        {
            if (_active && _active._owner == owner) _active.Close();
        }

        private bool Available => !_closed && _owner && _owner.activeInHierarchy &&
            ReferenceEquals(_quests, _session.Quests) && ReferenceEquals(_memory, _session.CommonObjects);

        private void Build()
        {
            _priorFocus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!_owner.TryGetComponent(out _group)) _group = _owner.AddComponent<CanvasGroup>();
            _groupWasEnabled = _group.interactable;
            _group.interactable = false;

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 1; // existing local film player stays on top
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            _font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ??
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = (RectTransform)transform;
            var scrim = Box(root, "Scrim", 0, 0, 1, 1).gameObject.AddComponent<Image>();
            scrim.color = new Color(.002f, .013f, .029f, .94f);
            scrim.raycastTarget = true;
            _safe = Box(root, "SafeArea", 0, 0, 1, 1);
            SafeArea();
            var panel = Box(_safe, "Archive", .058f, .042f, .942f, .958f);
            Skin(panel, DeckSurface.Window, HoloGlassKind.Pane, ThreeBodyUiPalette.PanelDeep);
            var accent = ThreeBodyUiPalette.AccentSoft;
            var muted = new Color(.67f, .81f, .89f);
            _heading = Label(panel, "Title", "", .044f, .862f, .715f, .958f, 47, Color.white);
            _subheading = Label(panel, "Subtitle", "", .046f, .806f, .748f, .865f, 24, accent);
            _back = Key(panel, "Back", "返回剧情", .797f, .838f, .955f, .947f, Back);
            var rule = Box(panel, "Rule", .042f, .792f, .958f, .794f).gameObject.AddComponent<Image>();
            rule.color = new Color(.41f, .88f, 1, .42f);
            rule.raycastTarget = false;
            _list = Box(panel, "List", .04f, .168f, .96f, .776f);
            _empty = Label(_list, "Empty", "还没有完成的剧情。\n航程结束后，对应片段会收录在这里。", .1f, .1f, .9f, .9f,
                33, muted, TextAnchor.MiddleCenter);
            for (int i = 0; i < Rows; i++)
            {
                float top = 1f - (float)i / Rows;
                var row = Box(_list, "Entry" + i, 0, top - .152f, 1, top);
                var skin = Skin(row, DeckSurface.Row, HoloGlassKind.Inlay, ThreeBodyUiPalette.PanelSoft);
                int slot = i;
                _rows[i] = Bind(row, skin, () => Read(_first + slot));
                _numbers[i] = Label(row, "Index", "", .025f, .1f, .083f, .9f, 25, muted);
                _tags[i] = Label(row, "Kind", "", .092f, .1f, .196f, .9f, 28, accent);
                _titles[i] = Label(row, "Chapter", "", .218f, .1f, .69f, .9f, 34, Color.white);
                _details[i] = Label(row, "Contents", "", .695f, .1f, .925f, .9f, 24, muted, TextAnchor.MiddleRight);
                Label(row, "Open", "›", .938f, .02f, .978f, .98f, 42, accent, TextAnchor.MiddleCenter);
            }

            _reader = Box(panel, "Reader", .045f, .18f, .955f, .77f);
            _picture = Box(_reader, "Plate", 0, .02f, .61f, .98f);
            var image = Box(_picture, "Still", 0, 0, 1, 1);
            _art = image.gameObject.AddComponent<RawImage>();
            _art.raycastTarget = false;
            _fit = image.gameObject.AddComponent<AspectRatioFitter>();
            _fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _words = Label(_reader, "Dialogue", "", .085f, .055f, .915f, .945f, 41, Color.white);
            _words.lineSpacing = 1.22f;
            _words.horizontalOverflow = HorizontalWrapMode.Wrap;
            _words.supportRichText = false;

            _movie = Key(panel, "Play", "播放影像", .043f, .041f, .205f, .148f, Play);
            _notice = Label(panel, "Note", "", .045f, .041f, .532f, .148f, 23, muted);
            _previous = Key(panel, "Previous", "上一页", .55f, .041f, .687f, .148f, () => Turn(-1));
            _position = Label(panel, "Position", "", .69f, .041f, .802f, .148f, 26, accent, TextAnchor.MiddleCenter);
            _next = Key(panel, "Next", "下一页", .807f, .041f, .957f, .148f, () => Turn(1), true);
        }

        private void ShowList()
        {
            _reading = null;
            _art.texture = null;
            _reader.gameObject.SetActive(false);
            _list.gameObject.SetActive(true);
            _heading.text = "剧情回顾";
            _subheading.text = "本次航程  /  已收录 " + _chapters.Count + " 段";
            Caption(_back, "返回剧情");
            _empty.gameObject.SetActive(_chapters.Count == 0);
            for (int i = 0; i < Rows; i++)
            {
                int index = _first + i;
                _rows[i].gameObject.SetActive(index < _chapters.Count);
                if (index >= _chapters.Count) continue;
                var c = _chapters[index];
                _numbers[i].text = (index + 1).ToString("00");
                _titles[i].text = c.Title;
                _tags[i].text = c.Tag;
                _details[i].text = (c.Partial ? "共同片段  ·  " : "") +
                    (c.HasMovie && ThreeBodyCinema.ReviewAvailable ? "影像  ·  " : "") + c.Pages.Count + " 页";
            }
            Navigation(_first / Rows, (_chapters.Count + Rows - 1) / Rows, false);
            Note(false, ReadOnly);
            FocusBack();
        }

        private void Read(int index)
        {
            if (!Available || _playing || index < 0 || index >= _chapters.Count) return;
            _first = (index / Rows) * Rows;
            _reading = _chapters[index];
            _list.gameObject.SetActive(false);
            _reader.gameObject.SetActive(true);
            _heading.text = _reading.Title;
            _subheading.text = "剧情回顾  /  " + _reading.Tag;
            Caption(_back, "返回目录");
            _page = 0;
            Page(true);
        }

        private void Navigation(int n, int count, bool reader)
        {
            bool show = reader || count > 1;
            _previous.gameObject.SetActive(show);
            _next.gameObject.SetActive(show);
            _previous.interactable = n > 0;
            _next.interactable = reader || n + 1 < count;
            Caption(_next, reader && n + 1 >= count ? "回到目录" : "下一页");
            _position.text = show ? (n + 1) + " / " + count : "";
        }

        private void Note(bool movie, string text)
        {
            _movie.gameObject.SetActive(movie);
            _notice.rectTransform.anchorMin = new Vector2(movie ? .221f : .045f, .041f);
            _notice.text = text;
        }

        private void Page(bool autoplay)
        {
            var page = _reading.Pages[_page];
            _art.texture = null;
            Texture2D picture = null;
            if (!string.IsNullOrEmpty(page.Picture))
                try { picture = Resources.Load<Texture2D>(page.Picture); }
                catch (Exception e) { Debug.LogWarning("[Story] Archive still: " + e.GetType().Name); }
            _picture.gameObject.SetActive(picture != null);
            if (picture)
            {
                _art.texture = picture;
                _fit.aspectRatio = (float)picture.width / Mathf.Max(1, picture.height);
            }
            _words.rectTransform.anchorMin = new Vector2(picture ? .65f : .085f, .055f);
            _words.rectTransform.anchorMax = new Vector2(picture ? .985f : .915f, .945f);
            _words.resizeTextMaxSize = picture ? 32 : 41;
            _words.text = page.Text;
            Navigation(_page, _reading.Pages.Count, true);
            Caption(_movie, "播放影像");
            bool available = page.Movie != null && ThreeBodyCinema.ReviewAvailable;
            Note(available, available ? "随时可返回原文" :
                page.Movie != null ? "已启用减弱动态效果，显示原文" : ReadOnly);
            FocusBack();
            if (autoplay && available) Play();
        }

        private void Turn(int step)
        {
            if (_playing || !Available) return;
            if (_reading == null)
            {
                int first = _first + step * Rows;
                if (first < 0 || first >= _chapters.Count) return;
                _first = first;
                ShowList();
            }
            else
            {
                if (_page + step < 0) return;
                if (_page + step >= _reading.Pages.Count) { ShowList(); return; }
                _page += step;
                Page(step > 0);
            }
        }

        private void Play()
        {
            if (_reading == null || !Available || _playing || ThreeBodyCinema.Occupied) return;
            var page = _reading.Pages[_page];
            if (page.Movie == null) return;
            _playing = true;
            int ticket = ++_playId;
            ThreeBodyCinema.ShowReview(gameObject, page.Movie, () =>
            {
                if (_closed || ticket != _playId || !page.Score.HasValue) return 0;
                _score = StoryScore.Begin(page.Score.Value, gameObject, true);
                return _score;
            }, result =>
            {
                if (_closed || ticket != _playId) return;
                _playing = false;
                StopScore();
                if (!Available) { Close(); return; }
                Caption(_movie, result == CutResult.Fallback ? "重试影像" : "重播影像");
                Note(ThreeBodyCinema.ReviewAvailable, result == CutResult.Fallback
                     ? "影像未能播放，可继续阅读" : "正在阅读原文");
                FocusBack();
            });
        }

        private void StopScore()
        {
            int lease = _score;
            _score = 0;
            if (lease != 0) StoryScore.Stop(lease);
        }

        private void Back()
        {
            if (!Available) { Close(); return; }
            if (_playing) { ThreeBodyCinema.CancelMainline(gameObject); return; }
            if (_reading != null) ShowList();
            else Close();
        }

        private void Close()
        {
            if (_closed) return;
            if (gameObject.activeSelf) gameObject.SetActive(false);
            Release();
            Destroy(gameObject);
        }

        private void OnDisable() => Release();
        private void OnDestroy() => Release();

        private void Release()
        {
            if (_closed) return;
            bool restore = Available;
            _closed = true;
            ++_playId;
            if (_active == this)
            {
                _active = null;
                _released = Time.frameCount;
            }
            if (_group) _group.interactable = _groupWasEnabled;
            if (_art) _art.texture = null;
            _chapters = null;
            _reading = null;
            var resume = _resume;
            _resume = null;
            try { ThreeBodyCinema.CancelMainline(gameObject); }
            finally
            {
                StopScore();
                if (restore)
                {
                    if (EventSystem.current && _priorFocus && _priorFocus.activeInHierarchy)
                        EventSystem.current.SetSelectedGameObject(_priorFocus);
                    resume?.Invoke();
                }
            }
        }

        private void LateUpdate()
        {
            if (!Available) { Close(); return; }
            SafeArea();
        }

        private void SafeArea()
        {
            var area = Screen.safeArea;
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            if (_lastArea == area && _width == width && _height == height) return;
            _lastArea = area; _width = width; _height = height;
            _safe.anchorMin = area.width > 0 && area.height > 0 ?
                new Vector2(Mathf.Clamp01(area.xMin/width), Mathf.Clamp01(area.yMin/height)) : Vector2.zero;
            _safe.anchorMax = area.width > 0 && area.height > 0 ?
                new Vector2(Mathf.Clamp01(area.xMax/width), Mathf.Clamp01(area.yMax/height)) : Vector2.one;
        }

        private void FocusBack()
        {
            if (EventSystem.current && !EventSystem.current.alreadySelecting)
                EventSystem.current.SetSelectedGameObject(_back.gameObject);
        }

        private static RectTransform Box(RectTransform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = new Vector2(x0, y0);
            r.anchorMax = new Vector2(x1, y1);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        private static Image Skin(RectTransform r, DeckSurface role, HoloGlassKind projection, Color color)
        {
            var image = r.gameObject.AddComponent<Image>();
            image.color = color;
            ModernGlass.Style(image, role);
            ModernGlass.Project(image, projection);
            return image;
        }

        private Text Label(RectTransform parent, string name, string value, float x0, float y0,
            float x1, float y1, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var text = Box(parent, name, x0, y0, x1, y1).gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 15;
            text.resizeTextMaxSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private static Button Bind(RectTransform r, Image skin, Action action)
        {
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = skin;
            button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            button.onClick.AddListener(() => action());
            return button;
        }

        private Button Key(RectTransform parent, string name, string value, float x0, float y0,
            float x1, float y1, Action action, bool primary = false)
        {
            var r = Box(parent, name, x0, y0, x1, y1);
            var image = Skin(r, primary ? DeckSurface.Action : DeckSurface.Utility,
                primary ? HoloGlassKind.Action : HoloGlassKind.Utility, ThreeBodyUiPalette.Button);
            Label(r, "Caption", value, .03f, .05f, .97f, .95f, 28, Color.white, TextAnchor.MiddleCenter);
            return Bind(r, image, action);
        }

        private static void Caption(Button button, string value) =>
            button.GetComponentInChildren<Text>(true).text = value;
    }
}

