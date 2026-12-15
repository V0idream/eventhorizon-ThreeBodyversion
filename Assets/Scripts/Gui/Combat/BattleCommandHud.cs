using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Combat.Ai;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit.Classification;
using Combat.Helpers;
using Combat.Manager;
using Combat.Scene;
using Combat.Unit;
using GameDatabase;
using GameDatabase.Model;
using Services.Localization;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace Gui.Combat
{
    public sealed class BattleCommandHud : MonoBehaviour, IInitializable
    {
        [Inject] private readonly BattleTelemetry _ledger;
        [Inject] private readonly IScene _scene;
        [Inject] private readonly CombatManager _manager;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly ILocalization _localization;
        [Inject] private readonly Services.Settings.IGameSettings _gameSettings;
        private Font _font;
        private AdjutantVoice _voice;
        private bool _voiceGreeted;
        private int _voiceVariant;
        private RectTransform _safe, _fleet, _adjutant, _feed, _modal;
        private Text _speech, _recent;
        private readonly Dictionary<IShip, Text> _cards = new();
        private float _refresh, _nextSpeech, _nextOverview, _lastScale;
        private int _priority;
        private bool _report;
        private Action _continue;
        private Canvas _canvas;
        public bool ReportVisible => _report;
        private const string PostBattleDebriefPreference = "ThreeBody.ShowPostBattleDebrief";
        internal static bool ShowPostBattleDebrief
        {
            get => PlayerPrefs.GetInt(PostBattleDebriefPreference,1)!=0;
            set
            {
                PlayerPrefs.SetInt(PostBattleDebriefPreference,value?1:0);
                PlayerPrefs.Save();
            }
        }

        public void Initialize()
        {
            _voice = new AdjutantVoice(gameObject);
            _font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("Fleet intelligence", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false); _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 125;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 900); scaler.matchWidthOrHeight = 1;
            _safe = Rect("Safe area", root.transform); Stretch(_safe);

            var fleetBox = Rect("Fleet roster", _safe); Place(fleetBox, .5f, 1, -360, -104, 720, 77);
            var scroll = fleetBox.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = true; scroll.vertical = false;
            fleetBox.gameObject.AddComponent<RectMask2D>(); scroll.viewport = fleetBox; scroll.movementType = ScrollRect.MovementType.Clamped;
            _fleet = Rect("Fleet cards", fleetBox); Place(_fleet, 0, 1, 0, 0, 0, 74); scroll.content = _fleet;
            var layout = _fleet.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = false;
            _fleet.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _adjutant = Rect("Adjutant", _safe); Place(_adjutant, 1, 1, -490, -12, 270, 174);
            var portraitFrame = Rect("Portrait frame", _adjutant); Place(portraitFrame, .5f, 1, -57, 0, 114, 101);
            var portrait = Rect("Officer portrait", portraitFrame).gameObject.AddComponent<RawImage>();
            var aspect = portrait.gameObject.AddComponent<AspectRatioFitter>(); aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspect.aspectRatio = 2f / 2.1f;
            portrait.texture = Resources.Load<Texture2D>("UI/Adjutant/Officer"); portrait.raycastTarget = false; portrait.uvRect = new Rect(0, .3f, 1, .7f);
            _speech = Label("Adjutant message", _adjutant, 20); Place(_speech.rectTransform, 0, 1, 0, -107, 270, 64);
            var speechBack = Rect("Message glass", _adjutant); Place(speechBack, 0, 1, 0, -107, 270, 64); Back(speechBack, new Color(.025f, .055f, .10f, .93f)); speechBack.GetComponent<Image>().raycastTarget = false; speechBack.SetSiblingIndex(_speech.transform.GetSiblingIndex()); _speech.text = "副官在线\n方位以上方为 12 点。";
            _feed = Rect("Battle feed", _safe); Place(_feed, .5f, 1, -310, -187, 620, 63);
            _recent = Label("Recent losses", _feed, 19); Stretch(_recent.rectTransform);
            var log = Button("战况 / 记录", _safe, () => OpenReport(null, "实时战况")); Place(log, .5f, 1, -68, -20, 136, 42);
            _manager.ReportRequested += OpenReport;
        }
        private void Update()
        {
            if (_safe == null) return;
            var safe = Screen.safeArea;
            _safe.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            _safe.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            bool live = !_report && !_manager.IsGamePaused && Time.timeScale > 0;
            _fleet.parent.gameObject.SetActive(live); _feed.gameObject.SetActive(live);
            _adjutant.gameObject.SetActive(live && AdjutantPreferences.Enabled(_scene.Settings.RtsMode));
            _voice.SetEnabled(live && AdjutantPreferences.Enabled(_scene.Settings.RtsMode) && AdjutantPreferences.VoiceEnabled);
            _voice.Tick(_gameSettings.SoundVolume);
            if (!live) return;
            if (!_voiceGreeted && AdjutantPreferences.Enabled(_scene.Settings.RtsMode) && AdjutantPreferences.VoiceEnabled)
            {
                _voiceGreeted = true; Say("副官已就位，战术通讯在线。\n方位以上方为 12 点。", 0, "online");
            }
            _refresh -= Time.unscaledDeltaTime;
            if (_refresh <= 0) { _refresh = .3f; RefreshFleet(); RefreshFeed(); }
            BattleTelemetry.Notice n;
            while ((n = _ledger.Pop()) != null)
                if (_ledger.Elapsed - n.Time < 5) Announce(n);
            if (_scene.Settings.RtsMode && _ledger.Elapsed >= _nextOverview)
            {
                _nextOverview = _ledger.Elapsed + 14;
                var friends = _cards.Keys.Where(s => s.IsActive()).ToArray();
                int enemies;
                lock (_scene.Ships.LockObject) enemies = _scene.Ships.Items.Count(s => s.IsActive() && s.Type.Side == UnitSide.Enemy && friends.Any(f => RadarStatus.CanDetect(f, s)));
                int critical = friends.Count(s => s.Stats.Armor.Percentage < .3f);
                Say($"全局态势：友军 {friends.Length} 艘，探测到敌舰 {enemies} 艘。" + (critical > 0 ? $"\n{critical} 艘友舰急需掩护。" : "\n舰队状态稳定。"), critical > 0 ? 2 : 0, enemies > 0 ? "rts_contact" : "rts_clear", friends.Length == 0 ? "rts_no_friends" : critical > 1 ? "rts_critical_many" : critical == 1 ? "rts_critical_one" : "rts_stable");
            }
        }
        private void RefreshFleet()
        {
            IShip[] ships;
            lock (_scene.Ships.LockObject) ships = _scene.Ships.Items.Where(s => s.IsActive() && BattleTelemetry.Friendly(s) && s.Type.Class == UnitClass.Ship && s.Type.Owner == null).ToArray();
            foreach (var old in _cards.Keys.Where(s => !ships.Contains(s)).ToArray()) { Destroy(_cards[old].transform.parent.gameObject); _cards.Remove(old); }
            foreach (var ship in ships)
            {
                if (!_cards.TryGetValue(ship, out var text))
                {
                    var card = Button("", _fleet, () =>
                    {
                        var rts = FindFirstObjectByType<RtsCombatPanel>();
                        if (rts != null) rts.RosterSelect(ship);
                        else Say(Name(ship) + $"\n装甲 {ship.Stats.Armor.Percentage:P0} · 护盾 {ship.Stats.Shield.Percentage:P0}", 3);
                    });
                    card.gameObject.AddComponent<LayoutElement>().preferredWidth = 208;
                    text = card.GetComponentInChildren<Text>(); text.fontSize = 18; _cards.Add(ship, text);
                }
                var order = (ship as Ship)?.RtsCommand?.Read();
                string status = order.HasValue ? OrderName(order.Value.Order) : ship == _scene.PlayerShip ? "驾驶中" : "友军";
                var rtsPanel = FindFirstObjectByType<RtsCombatPanel>();
                text.text = (rtsPanel != null && rtsPanel.IsSelected(ship) ? "◆ " : "") + Name(ship) + $"\n甲 {ship.Stats.Armor.Percentage:P0}  盾 {ship.Stats.Shield.Percentage:P0} · {status}";
                text.color = ship.Stats.Armor.Percentage < .3f ? new Color(1, .62f, .35f) : new Color(.64f, .94f, 1);
            }
        }
        public static string OrderName(RtsOrder order) => order switch { RtsOrder.Move => "移动", RtsOrder.Hold => "驻守", RtsOrder.Attack => "攻击", RtsOrder.AttackMove => "进攻移动", RtsOrder.Escort => "护航", _ => "自动" };
        private void RefreshFeed()
        {
            var rows = _ledger.Rows().ToDictionary(r => r.Id);
            _recent.text = string.Join("\n", _ledger.Kills().TakeLast(2).Select(k => KillLine(k, rows)));
        }
        private void Announce(BattleTelemetry.Notice n)
        {
            if (!AdjutantPreferences.Enabled(_scene.Settings.RtsMode)) return;
            bool friendly = BattleTelemetry.Friendly(n.Subject);
            var player = _scene.PlayerShip;
            // Reports do not reveal an undetected enemy's state or position.
            if (!friendly && !Detected(n.Subject)) return;
            if (n.Kind == "destroyed")
                Say((friendly ? "友舰损失：" : "敌舰已被击毁：") + Name(n.Subject) + (_scene.Settings.RtsMode && friendly ? "。请调整阵线。" : "。"), 3, Variant(friendly ? "friendly_lost" : "enemy_lost"));
            else if (n.Kind == "critical")
                Say((friendly ? "友舰告急：" : "敌舰重创：") + Name(n.Subject) + (_scene.Settings.RtsMode ? "。可调整火力部署。" : "，位于" + Bearing(n.Subject) + "。"), 2, Variant(friendly ? "friendly_critical" : "enemy_critical"), _scene.Settings.RtsMode ? null : VoiceBearing(n.Subject));
            else if (!_scene.Settings.RtsMode && n.Kind == "hit" && !friendly)
                Say(Name(n.Subject) + $"装甲剩余 {n.Subject.Stats.Armor.Percentage:P0}，位于" + Bearing(n.Subject) + "。", 1, VoiceBearing(n.Subject), "armor_" + Mathf.Clamp(Mathf.RoundToInt(n.Subject.Stats.Armor.Percentage * 100), 0, 100));
            else if (!_scene.Settings.RtsMode && n.Kind == "fire" && !friendly && player.IsActive() &&
                BattlefieldGeometry.Distance(player.Body.WorldPosition(), n.Subject.Body.WorldPosition()) < 160)
                Say(Bearing(n.Subject) + "：" + Name(n.Subject) + (n.Source == player ? "正向本舰使用" : "正在使用") + n.Detail + "。", n.Source == player ? 1 : 0, VoiceBearing(n.Subject), (n.Source == player ? "incoming_" : "firing_") + WeaponVoice(n.Detail));
        }
        private bool Detected(IShip enemy)
        {
            if (enemy == null) return false;
            if (!_scene.Settings.RtsMode) return _scene.PlayerShip.IsActive() && RadarStatus.CanDetect(_scene.PlayerShip, enemy);
            lock (_scene.Ships.LockObject) return _scene.Ships.Items.Any(s => s.IsActive() && BattleTelemetry.Friendly(s) && RadarStatus.CanDetect(s, enemy));
        }
        private string Bearing(IShip ship)
        {
            if (!_scene.PlayerShip.IsActive() || ship == null) return "未知方位";
            var d = BattlefieldGeometry.Delta(_scene.PlayerShip.Body.WorldPosition(), ship.Body.WorldPosition());
            var angle = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            int clock = Mathf.RoundToInt(Mathf.Repeat(angle, 360) / 30); if (clock == 0 || clock == 12) clock = 12;
            return clock + " 点方向";
        }
        private string Variant(string category) => category + (++_voiceVariant % 2 == 0 ? "_a" : "_b");
        private string VoiceBearing(IShip ship) => int.TryParse(Bearing(ship).Split(' ')[0], out int clock) ? "bearing_" + clock : "bearing_unknown";
        private static string WeaponVoice(string detail) => detail switch { "导弹" => "missile", "能量武器" => "energy", "范围武器" => "area", _ => "weapon" };
        private void Say(string text, int priority, params string[] voiceKeys)
        {
            if (_ledger.Elapsed < _nextSpeech && priority <= _priority) return;
            _speech.text = text;
            float duration = 0;
            if (AdjutantPreferences.Enabled(_scene.Settings.RtsMode) && AdjutantPreferences.VoiceEnabled)
                duration = _voice.Speak(voiceKeys.Length > 0 ? voiceKeys : new[] { "status" });
            _priority = priority; _nextSpeech = _ledger.Elapsed + Mathf.Max(5, duration + .25f);
        }
        public void OpenReport(Action continuation, string title)
        {
            if (_report)
            {
                if (continuation == null || _continue != null) return;
                CloseReport(); // Close only a manual, non-terminal viewer.
            }
            string persisted = null;
            if (continuation != null)
            {
                persisted = ReportText();
                SaveBattleReport(persisted);
                if (!ShowPostBattleDebrief)
                {
                    // CombatManager has already finalized telemetry and owns this one-shot continuation.
                    continuation();
                    return;
                }
            }
            _voice?.SetEnabled(false);
            _canvas.sortingOrder = 32700;
            _report = true; _manager.OverlayPaused = true; _continue = continuation; _lastScale = Time.timeScale; Time.timeScale = 0;
            _modal = Rect("Combat debrief", _safe); Stretch(_modal); Back(_modal, new Color(.008f, .015f, .03f, .98f));
            var heading = Label("Report heading", _modal, 30); Place(heading.rectTransform, .5f, 1, -700, -35, 1400, 55);
            heading.text = title + "  ·  " + Clock(_ledger.Elapsed) + (_scene.Settings.RtsMode ? "  /  RTS" : "  /  直接驾驶");
            var viewport = Rect("Report scroll", _modal); viewport.anchorMin = new Vector2(.09f, .13f); viewport.anchorMax = new Vector2(.91f, .82f); viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            Back(viewport, new Color(.035f, .055f, .09f, .8f)); viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true; scroll.viewport = viewport; scroll.movementType = ScrollRect.MovementType.Clamped;
            var content = Label("Report content", viewport, 23); content.alignment = TextAnchor.UpperLeft; content.supportRichText = true;
            content.rectTransform.anchorMin = new Vector2(0, 1); content.rectTransform.anchorMax = Vector2.one; content.rectTransform.pivot = new Vector2(.5f, 1);
            content.rectTransform.sizeDelta = new Vector2(-32, 0); content.rectTransform.anchoredPosition = new Vector2(0, -12);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize; scroll.content = content.rectTransform;
            content.text = persisted ?? ReportText();
            var statsTab = Button("舰船复盘", _modal, () => { content.text = ReportText(); Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1; }); Place(statsTab, .5f, 1, -245, -91, 230, 44);
            var logTab = Button("击毁记录", _modal, () => { content.text = KillLogText(); Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1; }); Place(logTab, .5f, 1, 15, -91, 230, 44);
            var close = Button(continuation != null ? "完成复盘 · 继续" : "返回战斗", _modal, CloseReport); Place(close, .5f, 0, -140, 85, 280, 54);
            Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1;
        }
        private static void SaveBattleReport(string report)
        {
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath,"LastBattleReport.txt"),report); }
            catch (Exception e) { Debug.LogWarning("Could not save battle report: "+e.Message); }
        }
        public void CloseReport()
        {
            if (!_report) return;
            var action = _continue; _continue = null; _report = false; _manager.OverlayPaused = false;
            Destroy(_modal.gameObject); _canvas.sortingOrder = 125; Time.timeScale = _lastScale; action?.Invoke();
        }
        public string KillLogText()
        {
            var rows = _ledger.Rows().ToDictionary(r => r.Id); var kills = _ledger.Kills();
            return "<color=#D6C6FF>击毁记录 · 按时间排序</color>\n\n" + (kills.Length == 0 ? "暂无舰船被击毁。" : string.Join("\n\n", kills.Select(k => KillLine(k, rows))));
        }
        public string ReportText()
        {
            var rows = _ledger.Rows(); var lookup = rows.ToDictionary(r => r.Id); var text = new StringBuilder();
            foreach (bool friendly in new[] { true, false })
            {
                var team = rows.Where(r => (r.Side == UnitSide.Player || r.Side == UnitSide.Ally) == friendly).ToArray();
                text.AppendLine(friendly ? "<color=#70E7FF>我方 / 友军</color>" : "<color=#FF9970>敌方</color>");
                text.AppendLine($"参战 {team.Length}  ·  损失 {team.Count(r => r.Lost)}  ·  造成伤害 {Number(team.Sum(r => r.Damage))}\n");
                foreach (var row in team.OrderByDescending(r => r.Damage))
                    text.AppendLine($"{RowName(row)}  ·  {(row.Lost ? "已击毁" : "未击毁")}\n输出 {Number(row.Damage)}   承伤 {Number(row.Taken)}   击毁 {row.Kills}   拦截 {row.Interceptions}\n装置启动 {row.Skills}   自身装甲恢复 {Number(row.Repair)}\n");
            }
            text.AppendLine("<color=#D6C6FF>击毁记录 · 按时间排序</color>\n");
            var kills = _ledger.Kills();
            if (kills.Length == 0) text.AppendLine("暂无舰船被击毁。");
            foreach (var kill in kills) text.AppendLine(KillLine(kill, lookup));
            text.AppendLine("\n伤害为实际装甲与护盾损失；无人机伤害归母舰。未能确认来源时记作环境 / 来源不明。撤离与换船不计为击毁。");
            return text.ToString();
        }
        private string KillLine(BattleTelemetry.Kill kill, Dictionary<int, BattleTelemetry.Row> rows)
        {
            rows.TryGetValue(kill.Killer, out var attacker); rows.TryGetValue(kill.Victim, out var victim);
            string color = attacker != null && (attacker.Side == UnitSide.Player || attacker.Side == UnitSide.Ally) ? "70E7FF" : "FF9970";
            return $"{Clock(kill.Time)}  <color=#{color}>{(attacker != null ? RowName(attacker) : "环境 / 来源不明")}</color>  →  {RowName(victim)}";
        }
        private static string Clock(float time) => $"{(int)time / 60:00}:{(int)time % 60:00}";
        private static string Number(float n) => n >= 1000000 ? (n / 1000000).ToString("0.##") + "M" : n >= 1000 ? (n / 1000).ToString("0.#") + "K" : n.ToString("0");
        private string Name(IShip ship) => ship == null ? "未知舰船" : ModelName(ship.Specification.Info.Id.Value);
        private string RowName(BattleTelemetry.Row row) => row == null ? "未知舰船" : ModelName(row.Model) + " #" + row.Id;
        private string ModelName(int id) { var model = _database.GetShip(new ItemId<GameDatabase.DataModel.Ship>(id)); return model == null ? "舰船" : _localization.GetString(model.Name).Replace("<", "〈").Replace(">", "〉"); }
        private void OnApplicationPause(bool paused) { if (paused) _voice?.SetEnabled(false); }
        private void OnDisable() { _voice?.SetEnabled(false); }
        private void OnDestroy() { _voice?.Dispose(); _manager.ReportRequested -= OpenReport; if (_report) Time.timeScale = _lastScale; }
        private static RectTransform Rect(string name, Transform parent) { var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent, false); return r; }
        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        private static void Place(RectTransform r, float ax, float ay, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = new Vector2(ax, ay); r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); }
        private static void Back(RectTransform r, Color color) { var image = r.gameObject.AddComponent<Image>(); image.color = color; }
        private Text Label(string name, Transform parent, int size) { var t = Rect(name, parent).gameObject.AddComponent<Text>(); t.font = _font; t.fontSize = size; t.color = Color.white; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false; return t; }
        private RectTransform Button(string caption, Transform parent, Action action)
        {
            var r = Rect(caption, parent); Back(r, new Color(.045f, .10f, .17f, .94f));
            var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = r.GetComponent<Image>(); b.onClick.AddListener(() => action());
            var text = Label("Label", r, 21); Stretch(text.rectTransform); text.text = caption; return r;
        }
    }
}
