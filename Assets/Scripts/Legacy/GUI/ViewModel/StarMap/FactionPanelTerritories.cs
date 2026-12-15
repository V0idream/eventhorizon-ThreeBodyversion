using System.Collections.Generic;
using GameModel;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ViewModel
{
    public partial class FactionPanelViewModel
    {
        [Inject] private readonly Galaxy.StarContent.StarBase _territoryStarbase;
        private GameObject _garrisonButton, _garrisonNext, _territoryChoice;
        private Text _garrisonLabel, _territorySummary;
        private Color _territoryUiColor;
        private int _targetIndex, _territoryUiRevision = -1, _territoryUiStar = -1;
        private List<Region> _garrisonTargets = new List<Region>();

        private void LateUpdate()
        {
            if (_motherShip == null || _regionMap == null) return;
            if (_territoryUiRevision != _regionMap.Territories.Revision || _territoryUiStar != _motherShip.Position || _territoryUiColor != ReUI.ReUIPalette.ThemeColor)
                RefreshTerritoryControls();
            RefreshStationDescriptionLayout();
        }

        private void RefreshTerritoryControls()
        {
            var territory = _regionMap.Territories;
            var region = _motherShip.CurrentStar.Region;
            if (_garrisonButton == null)
            {
                _garrisonButton = MakeTerritoryButton("GarrisonJointAssault", CaptureButton.transform.parent,
                    "", () =>
                    {
                        if (_garrisonTargets.Count == 0) return;
                        var target = _garrisonTargets[_targetIndex % _garrisonTargets.Count];
                        _territoryStarbase.GarrisonAttack(_motherShip.CurrentStar.Region.Id, target.Id);
                    }, out _garrisonLabel, 90);
                _garrisonNext = MakeTerritoryButton("GarrisonNextTarget", CaptureButton.transform.parent,
                    "切换接壤目标  ›", () => { _targetIndex++; RefreshTerritoryControls(); }, out _, 40);
                var summary = new GameObject("TerritorySummary", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
                summary.transform.SetParent(CaptureButton.transform.parent, false);
                _territorySummary = summary.GetComponent<Text>();
                StyleTerritoryText(_territorySummary, 20);
                summary.GetComponent<LayoutElement>().preferredHeight = 56;
                EnsureStationActionScroll();
            }
            _garrisonTargets = territory.AttackTargets(region.Id);
            _garrisonButton.SetActive(_garrisonTargets.Count > 0);
            _garrisonNext.SetActive(_garrisonTargets.Count > 1);
            _territorySummary.gameObject.SetActive(region.IsCaptured && region.Id > 1);
            _territorySummary.text = $"天外来客 · 本站 {territory.StationCellCount(region.Id)} 个恒星系\n星区产出 +{territory.ExtraSystems(region.Id) * 10}%";
            if (_garrisonTargets.Count > 0)
            {
                _targetIndex %= _garrisonTargets.Count;
                var target = _garrisonTargets[_targetIndex];
                _garrisonLabel.text = $"》守军联合进攻——{_localization.GetString(target.Faction.Name)}空间站\n{Model.Generators.NameGenerator.GetStarName(target.HomeStar)} · ■{region.BaseDefensePower}%兵力《";
            }
            if (region.IsCaptured)
            {
                // This political label does not change station inventory or its
                // native fleet designs, which remain usable after occupation.
                FactionName.text = Galaxy.StarContent.StationTerritories.PlayerFactionName;
                FactionName.color = Galaxy.StarContent.StationTerritories.PlayerColor;
            }
            if (territory.PendingTarget > 1) ShowTerritoryChoice();
            _territoryUiRevision = territory.Revision;
            _territoryUiStar = _motherShip.Position;
            _territoryUiColor = ReUI.ReUIPalette.ThemeColor;
            RefreshStationDescriptionLayout();
        }

        private void EnsureStationActionScroll()
        {
            var content = CaptureButton.transform.parent as RectTransform;
            if (content == null || content.parent.name == "StationActionViewport") return;
            var parent = content.parent;
            int index = content.GetSiblingIndex();
            var viewport = new GameObject("StationActionViewport", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            var rect = viewport.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.SetSiblingIndex(index);
            rect.anchorMin = content.anchorMin; rect.anchorMax = content.anchorMax;
            rect.pivot = content.pivot; rect.anchoredPosition = content.anchoredPosition;
            rect.sizeDelta = new Vector2(430, 490);
            var element = viewport.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = 490;
            element.preferredWidth = 430;
            viewport.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            content.SetParent(rect, false);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1); content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var fitter = content.GetComponent<ContentSizeFitter>() ?? content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            var column = content.GetComponent<VerticalLayoutGroup>();
            if (column != null)
            {
                column.spacing = 10;
                column.padding.top = 24;
                column.childControlHeight = true;
                column.childForceExpandHeight = false;
            }
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = rect; scroll.content = content;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28;
            _garrisonButton.transform.SetAsFirstSibling();
            _garrisonNext.transform.SetSiblingIndex(1);
            _territorySummary.transform.SetSiblingIndex(2);
            if (_defenseButton != null) _defenseButton.transform.SetSiblingIndex(3);
        }

        private void RefreshStationDescriptionLayout()
        {
            if (CaptureDescription == null || !CaptureDescription.activeSelf) return;
            var text = CaptureDescription.GetComponentInChildren<Text>(true);
            if (text == null) return;
            text.font = ReUI.ReUITextReadability.BodyFont ?? text.font;
            text.fontSize = 26;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            var layout = CaptureDescription.GetComponent<LayoutElement>() ?? CaptureDescription.AddComponent<LayoutElement>();
            layout.ignoreLayout = false;
            float height = Mathf.Max(120, text.preferredHeight + 32);
            if (Mathf.Abs(layout.preferredHeight - height) > 0.1f)
                layout.minHeight = layout.preferredHeight = height;
        }

        private void ShowTerritoryChoice()
        {
            if (_territoryChoice != null) return;
            // Parent to this panel so it is not left over on the combat scene.
            // The pending choice is in the save and reopens after a reload.
            _territoryChoice = new GameObject("TerritoryVictoryChoice", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            _territoryChoice.GetComponent<LayoutElement>().ignoreLayout = true;
            var overlay = _territoryChoice.GetComponent<RectTransform>();
            overlay.SetParent(transform, false);
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
            overlay.offsetMin = new Vector2(-20, -20); overlay.offsetMax = new Vector2(20, 20);
            _territoryChoice.GetComponent<Image>().color = new Color(0.015f, 0.025f, 0.045f, 0.98f);
            overlay.SetAsLastSibling();
            var card = new GameObject("ChoiceCard", typeof(RectTransform), typeof(VerticalLayoutGroup));
            var rect = card.GetComponent<RectTransform>();
            rect.SetParent(overlay, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(460, 390);
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 16; layout.childControlHeight = true; layout.childControlWidth = true;
            layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
            var title = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
            title.transform.SetParent(rect, false);
            StyleTerritoryText(title.GetComponent<Text>(), 26);
            title.GetComponent<Text>().text = "空间站占领成功\n选择新领土的发展方式";
            title.GetComponent<LayoutElement>().preferredHeight = 80;
            MakeTerritoryButton("MergeTerritories", rect, "合并星域\n保留空间站，连接双方完整星区", () => ResolveTerritoryChoice(true), out _, 108);
            MakeTerritoryButton("IndependentTerritory", rect, "独自发展\n保留新站完整星区，独立管理发展", () => ResolveTerritoryChoice(false), out _, 108);
        }

        private void ResolveTerritoryChoice(bool merge)
        {
            _regionMap.Territories.ResolveVictory(merge);
            if (Application.isPlaying) Destroy(_territoryChoice);
            else DestroyImmediate(_territoryChoice);
            _territoryChoice = null;
            _starContentChangedTrigger.Fire(_motherShip.Position);
            RefreshTerritoryControls();
        }

        private GameObject MakeTerritoryButton(string name, Transform parent, string caption,
            UnityEngine.Events.UnityAction action, out Text label, float height)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(Outline));
            obj.transform.SetParent(parent, false);
            var layout = obj.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;
            layout.preferredWidth = 410;
            var image = obj.GetComponent<Image>();
            var template = CaptureButton.GetComponent<Image>();
            if (template != null) { image.sprite = template.sprite; image.type = template.type; }
            image.color = new Color(0.15f, 0.2f, 0.29f, 0.94f);
            obj.GetComponent<Outline>().effectColor = new Color(0.8f, 0.9f, 1, 0.6f);
            obj.GetComponent<Button>().onClick.AddListener(action);
            label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(obj.transform, false);
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(12, 6); label.rectTransform.offsetMax = new Vector2(-12, -6);
            StyleTerritoryText(label, 22);
            label.text = caption;
            return obj;
        }

        private void StyleTerritoryText(Text text, int size)
        {
            text.font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ?? CaptureButton.GetComponentInChildren<Text>(true)?.font;
            text.fontSize = size; text.resizeTextForBestFit = false;
            text.alignment = TextAnchor.MiddleCenter; text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
        }
    }
}
