using System.Linq;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Extensions;
using UnityEngine;
using UnityEngine.UI;
using Services.Messenger;
using Services.ObjectPool;
using Zenject;

namespace ViewModel
{
	public class ResearchPanelViewModel : MonoBehaviour
	{
	    [Inject] private readonly IMessenger _messenger;
	    [Inject] private readonly IGameObjectFactory _factory;
	    [Inject] private readonly IDatabase _database;

		public TechTreePanelViewModel TechTree;
		public LayoutGroup FactionsLayout;
		public ToggleGroup FactionsGroup;

		public void OnFactionSelected(Faction faction)
		{
			TechTree.Initialize(faction);
		}

		private void Start()
		{
            _messenger.AddListener(EventType.TechResearched, RefreshBalances);
            _messenger.AddListener(EventType.TechPointsChanged, RefreshBalances);
        }

        private void RefreshBalances()
        {
            // Do not switch tabs or clear the current toggle between steps of one purchase.
            if (!gameObject.activeInHierarchy) return;
            foreach (Transform child in FactionsLayout.transform)
            {
                var view = child.GetComponent<FactionViewModel>();
                if (view != null && child.gameObject.activeSelf) view.SetFaction(view.BoundFaction);
            }
		}

		private void OnEnable()
		{
			UpdateFactions();
		    var firstFaction = FactionsLayout.transform.Cast<Transform>()
                .Select(child => child.GetComponent<FactionViewModel>())
                .FirstOrDefault(item => item != null && item.Toggle.interactable);
            if (firstFaction != null)
                firstFaction.Toggle.isOn = true;
		}

		private void UpdateFactions()
		{
			if (gameObject.activeSelf)
				FactionsLayout.transform.InitializeElements<FactionViewModel, Faction>(_database.FactionsWithEmpty.WithTechTree(), UpdateFaction, _factory);
		}

		private void UpdateFaction(FactionViewModel item, Faction faction)
		{
			item.SetFaction(faction);
		    item.Toggle.isOn = false;
		}
	}
}
