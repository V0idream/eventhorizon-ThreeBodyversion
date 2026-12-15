using System;
using DataModel.Technology;
using GameServices.Research;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using Services.Localization;
using Services.Resources;
using Zenject;
using Gui.Theme;

namespace ViewModel
{
	public class TechItemViewModel : MonoBehaviour
	{
	    [Inject] private readonly Research _research;
	    [Inject] private readonly ILocalization _localization;
	    [Inject] private readonly IResourceLocator _resourceLocator;

        [SerializeField] private Toggle Toggle;
        [SerializeField] private Image Icon;
        [SerializeField] private Text Name;
        [SerializeField] private Text Description;
        [SerializeField] private Text PriceText;
        [SerializeField] private Graphic[] UiElements;
	    [SerializeField] private Sprite HiddenIcon;

        public TechEvent OnTechSelectedEvent = new TechEvent();
		public TechEvent OnTechDeselectedEvent = new TechEvent();

        private Color ResearchedColor => UiTheme.Current.GetTechColor(TechColor.Obtained);
        private Color AvailableColor => UiTheme.Current.GetTechColor(TechColor.Available);
        private Color NotAvailableColor => UiTheme.Current.GetTechColor(TechColor.NotAvailable);
        private Color HiddenColor => UiTheme.Current.GetTechColor(TechColor.Hidden);
		
		[Serializable]
		public class TechEvent : UnityEvent<ITechnology>
		{
		}

		public void Initialize(ITechnology technology)
		{
			_technology = technology;
			var researched = _research.IsTechResearched(technology);
			var blueprintLocked = !researched && IsThreeBodyBlueprintTechnology(technology);
			var available = _research.IsTechAvailable(technology) && !technology.Hidden;
		    var hidden = technology.Hidden && !researched;

		    var color = researched ? ResearchedColor : hidden ? HiddenColor : available ? AvailableColor : NotAvailableColor;
		    foreach (var element in UiElements)
		        element.color = color;

			Icon.sprite = hidden ? HiddenIcon : technology.GetImage(_resourceLocator);
			
			if (ThreeBodyBlueprintBook.Match(technology, out var route))
            {
                Name.text = technology.GetName(_localization);
                Description.text = route.Branch + "  ·  " + (researched ? "已学" : available ? "可研究" : "含前置");
                if (route.Faction == 27 && route.Depth == 0 && route.Kind == 1)
                    Description.text = _research.SurveyHint();
                if (route.Faction == 23 && route.Kind == 0 && route.Product == 1091)
                    Description.text = "3×3 橙格主动 · " + (researched ? "工坊制造" : available ? "可研究" : "含前置");
                if (route.Faction == 27)
                {
                    var state = researched ? "已学" : available ? "可研究" : "含前置";
                    if (route.Kind == 2 && route.Product == 983)
                        Description.text = "4×4 橙格载台 · " + (researched ? "不含装置" : state);
                    else if (route.Kind == 0 && route.Product == 1090)
                        Description.text = "4×4 橙格主动 · " + (researched ? "工坊制造" : state);
                    else if (route.Kind == 0 && route.Product == 1060)
                        Description.text = "4×4 蓝格被动 · " + (researched ? "装甲拼合" : state);
                    else if (route.Kind == 0 && route.Product == 1061)
                        Description.text = "4×4 绿格被动 · " + (researched ? "越环修复" : state);
                    else if (route.Kind == 0 && route.Product == 1063)
                        Description.text = "4×4 绿格被动 · " + (researched ? "受创驻守" : state);
                }
                Icon.color = !researched && !available ? technology.Color * new Color(.71f,.77f,.82f,1f) : technology.Color;
                Toggle.interactable = true;
            }
            else if (blueprintLocked)
			{
				Name.text = _localization.GetString(technology.GetName(_localization));
				Description.text = "需要通过任务获得蓝图后解锁。";
				Icon.color = technology.Color;
				Toggle.interactable = false;
			}
			else if (!available && !researched)
			{
				Name.text = "?????";
				Description.text = string.Empty;
				Icon.color = Color.black;
				Toggle.interactable = false;
			}
			else
			{
				Name.text = _localization.GetString(technology.GetName(_localization));
				Description.text = _localization.GetString(technology.GetDescription(_localization));
				Icon.color = technology.Color;
				Toggle.interactable = true;
			}
			
			// Blueprint-locked technologies remain visible in their faction tree.
			// Show the deliberately prohibitive price as well, while keeping the
			// toggle disabled until the corresponding storyline grants the blueprint.
			PriceText.text = researched || hidden ? string.Empty : technology.Price.ToString();
		}

		private static bool IsThreeBodyBlueprintTechnology(ITechnology technology)
		{
			if (technology == null || !technology.Special)
				return false;

			var id = technology.Data.Id.Value;
			return id == 390 || id == 417;
		}

		public void OnToggleValueChanged(bool value)
		{
            if (_technology == null) return;

			if (value)
				OnTechSelectedEvent.Invoke(_technology);
			else
				OnTechDeselectedEvent.Invoke(_technology);
		}

		private ITechnology _technology;
	}
}
