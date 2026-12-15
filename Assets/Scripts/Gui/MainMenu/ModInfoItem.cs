using System;
using UnityEngine;
using UnityEngine.UI;

namespace Gui.MainMenu
{
    public class ModInfoItem : MonoBehaviour
    {
        [SerializeField] private Text _name;
        [SerializeField] private Text _description;
        [SerializeField] private GameObject _activeModMark;

        public string Id { get; private set; }
        public event Action<ModInfoItem> DeleteRequested;

        public void Initialize(string name, string id, bool active)
        {
            _name.text = name;
            Id = id;
            _activeModMark.gameObject.SetActive(active);

            EnsureDeleteButton();
            var canDelete = !string.IsNullOrEmpty(id);
            _description.gameObject.SetActive(canDelete);
            _description.text = canDelete ? "删除" : string.Empty;
        }

        private void EnsureDeleteButton()
        {
            if (_deleteButton != null)
                return;

            // The original row has a full-row selection Button.  Make the
            // delete text a real child button, give it an explicit hit rect,
            // and render it last so its raycast wins over the row button.
            var rectTransform = _description.rectTransform;
            rectTransform.anchorMin = new Vector2(1f, 0.5f);
            rectTransform.anchorMax = new Vector2(1f, 0.5f);
            rectTransform.pivot = new Vector2(1f, 0.5f);
            rectTransform.anchoredPosition = new Vector2(-72f, 0f);
            rectTransform.sizeDelta = new Vector2(144f, 64f);
            _description.alignment = TextAnchor.MiddleCenter;
            _description.raycastTarget = true;
            _description.transform.SetAsLastSibling();

            _deleteButton = _description.GetComponent<Button>();
            if (_deleteButton == null)
                _deleteButton = _description.gameObject.AddComponent<Button>();

            _deleteButton.targetGraphic = _description;
            _deleteButton.onClick = new Button.ButtonClickedEvent();
            _deleteButton.onClick.AddListener(() => DeleteRequested?.Invoke(this));
        }

        private Button _deleteButton;
    }
}
