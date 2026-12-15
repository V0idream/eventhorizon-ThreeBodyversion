using Domain.Quests;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Services.Gui;
using ViewModel.Quests;
using Zenject;

namespace Gui.Quests
{
    public class QuestEventDialog : MonoBehaviour
    {
        [Inject] private readonly QuestCombatModelFacctory _questCombatModelFacctory;

        [SerializeField] private DescriptionPanel _description;
        [SerializeField] private FleetPanel _fleet;
        [SerializeField] private ItemsPanel _items;
        [SerializeField] private ActionsPanel _actions;

        private int _generation;

        private void OnDisable()
        {
            var owner = GetComponentInParent<Gui.Windows.AnimatedWindow>(true);
            ThreeBodyCinema.CancelOwner(owner);
            ThreeBodyPrologueOverlay.CloseBorderReader(owner);
        }

        public void Initialize(WindowArgs args)
        {
            int generation = ++_generation;
            ThreeBodyCinema.CancelCurrent();
            var data = args.Get<IUserInteraction>();
            if (!string.IsNullOrEmpty(data.StoryImageResource))
            {
                var buttons = data.Actions?.Take(2).ToArray();
                var first = buttons?.FirstOrDefault();
                _description.InitializeStoryImage(data.StoryImageResource, data.Message, first);
                _actions.gameObject.SetActive(false);
                if (buttons?.Length == 1 && first != null && first.PrologueComplete == null)
                {
                    var cut = ThreeBodyCinema.BorderFilm(data.Message, data.StoryImageResource, first.Text);
                    if (cut != null)
                        ThreeBodyPrologueOverlay.PresentBorder(GetComponentInParent<Gui.Windows.AnimatedWindow>(true),
                            cut, _description.ChineseFilm,
                            _description.ReadCaption(_description.ChineseFilm ? first.Text : "$ACTION_Continue"));
                }
            }
            else
            {
                _description.Initialize(data.Message, data.CharacterName, data.CharacterAvatar);
                _actions.gameObject.SetActive(true);
                _actions.Initialize(data.Actions);
                // Films sit above the original dialogue. Neither playback nor skip is a quest action.
                if (data.Message != null && data.Message.StartsWith("$AC_", System.StringComparison.Ordinal))
                {
                    var buttons = data.Actions?.Take(2).ToArray();
                    var movie = buttons?.Length == 1
                        ? ThreeBodyCinema.DialogFilm(data.Message, buttons[0]?.Text, _description.ChineseFilm)
                        : null;
                    if (movie != null)
                    {
                        var owner = GetComponentInParent<Gui.Windows.AnimatedWindow>(true);
                        var words = _description.ReadCaption(data.Message);
                        if (owner != null && !string.IsNullOrWhiteSpace(words) && !words.StartsWith("$"))
                        {
                            // A selected gamepad button can lose focus as soon as its panel is hidden.
                            var focus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                            bool restore = focus != null && focus.transform.IsChildOf(_actions.transform);
                            _actions.gameObject.SetActive(false);
                            ThreeBodyCinema.ShowDialogFilm(owner, movie, words, _description.ChineseFilm, result =>
                            {
                                if (this == null || generation != _generation || _actions == null) return;
                                _actions.gameObject.SetActive(true);
                                if (restore && result != CutResult.Cancelled && focus != null &&
                                    focus.activeInHierarchy && EventSystem.current != null)
                                    EventSystem.current.SetSelectedGameObject(focus);
                            });
                        }
                    }
                }
            }
            if (_fleet)
            {
                var hasEnemyPreview = data.EnemyData.EnemyFleet != null &&
                    data.EnemyData.EnemyFleet.Any(item =>
                        item != null && item != GameDatabase.DataModel.ShipBuild.DefaultValue);
                if (hasEnemyPreview)
                    _fleet.Initialize(_questCombatModelFacctory.CreateEnemyFleet(data.EnemyData));
                else
                    _fleet.gameObject.SetActive(false);
            }
            if (_items) _items.Initialize(data.Loot);

            var scrollRect = GetComponent<ScrollRect>();
            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 1;
            }
        }
    }
}
