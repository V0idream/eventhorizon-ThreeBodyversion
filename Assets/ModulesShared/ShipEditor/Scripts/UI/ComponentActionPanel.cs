using UnityEngine;
using UnityEngine.UI;

namespace ShipEditor.UI
{
	public class ComponentActionPanel : MonoBehaviour
	{
		public enum Status
		{
			None,
			Locked,
			CanRemove,
			CanInstall,
			NotCompatible,
			AlreadyInstalled,
		}

		[SerializeField] private GameObject _alreadyInstalledLabel;
		[SerializeField] private GameObject _notSuitableLabel;
		[SerializeField] private GameObject _installLabel;
		[SerializeField] private Button _deleteButton;
		[SerializeField] private Button _unlockButton;
		[SerializeField] private Button _unlockAllButton;

		private Button _areaFillButton;
		private Text _areaFillLabel;
		private UnityEngine.Events.UnityAction _areaFillAction;

		public void Show(Status status)
		{
			gameObject.SetActive(status != Status.None);
			_alreadyInstalledLabel.SetActive(status == Status.AlreadyInstalled);
			_notSuitableLabel.SetActive(status == Status.NotCompatible);
			_installLabel.SetActive(status == Status.CanInstall);
			_deleteButton.gameObject.SetActive(status == Status.CanRemove);
			_unlockButton.gameObject.SetActive(status == Status.Locked);
			_unlockAllButton.gameObject.SetActive(status == Status.Locked);
		}

		public void SetAreaFillHandler(UnityEngine.Events.UnityAction action)
		{
			_areaFillAction = action;
			EnsureAreaFillButton();
		}

		public void SetAreaFillAvailable(bool available)
		{
			EnsureAreaFillButton();
			if (_areaFillButton != null)
				_areaFillButton.gameObject.SetActive(available);
		}

		public void SetAreaFillState(bool active)
		{
			EnsureAreaFillButton();
			if (_areaFillLabel != null)
				_areaFillLabel.text = active ? "批量放置中" : "批量放置";
		}

		private void EnsureAreaFillButton()
		{
			if (_areaFillButton != null || _deleteButton == null)
				return;

			var buttonObject = Instantiate(_deleteButton.gameObject, _deleteButton.transform.parent, false);
			buttonObject.name = "AreaFill";
			buttonObject.SetActive(true);
			buttonObject.transform.SetSiblingIndex(_deleteButton.transform.GetSiblingIndex());

			_areaFillButton = buttonObject.GetComponent<Button>();
			_areaFillButton.onClick = new Button.ButtonClickedEvent();
			_areaFillButton.onClick.AddListener(() => _areaFillAction?.Invoke());

			_areaFillLabel = buttonObject.GetComponentInChildren<Text>(true);
			if (_areaFillLabel != null)
				_areaFillLabel.text = "批量放置";
		}
	}
}
