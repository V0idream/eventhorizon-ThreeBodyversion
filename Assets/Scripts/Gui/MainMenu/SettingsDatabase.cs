using System;
using System.Linq;
using GameDatabase;
using GameServices.GameManager;
using GameServices.Gui;
using Services.Settings;
using Services.Localization;
using Services.Messenger;
using UnityEngine;
using UnityEngine.UI;
using Zenject;
using GameStateMachine.States;

namespace Gui.MainMenu
{
    public class SettingsDatabase : MonoBehaviour
    {
        [Inject] private readonly IGameDataManager _gameDataManager;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly ILocalization _localization;
        [Inject] private readonly IGameSettings _settings;
        [Inject] private readonly ReloadUiSignal.Trigger _reloadGuiTrigger;
        [InjectOptional] private readonly GuiHelper _guiHelper;

        [SerializeField] private LayoutGroup _modsGroup;

        [Inject]
        private void Initialize(IMessenger messenger)
        {
            messenger.AddListener(EventType.DatabaseLoaded, OnDatabaseLoaded);
            UpdateMods();
        }

        public void OnModSelected(ModInfoItem item)
        {
            if (_database.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase))
                return;

            _guiHelper.ShowConfirmation(_localization.GetString("$LoadModConfirmation"), () => _gameDataManager.LoadMod(item.Id));
        }

        public void FindModFile()
        {
            NativeFilePicker.PickFile(OnFileSelected, ".dbe", ".mod");
        }

        private void OnFileSelected(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            if (!_database.TryImportModFromFile(path, out var error))
            {
                var message = _localization.GetString("$InvalidModFile");
                if (!string.IsNullOrEmpty(error))
                    message += "\n" + error;
                _guiHelper.ShowMessageBox(message);
                return;
            }

            UpdateMods();
        }

        private void OnDatabaseLoaded()
        {
            UpdateMods();
            _localization.Initialize(_settings.Language, _database, true);
            _reloadGuiTrigger.Fire();
        }

        private void OnEnable()
        {
            UpdateMods();
        }

        private void UpdateMods()
        {
            _modsGroup.transform.InitializeElements<ModInfoItem, ModInfo>(ModInfo.Default.ToEnumerable().Concat(_database.AvailableMods), UpdateItem);
        }

        private void UpdateItem(ModInfoItem item, ModInfo mod)
        {
            var isDefault = string.IsNullOrEmpty(mod.Id);
            var name = isDefault ? _localization.GetString("$NoMods") : mod.Name;
            var active = _database.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase);
            item.Initialize(name, mod.Id, active);
            item.DeleteRequested -= OnDeleteRequested;
            item.DeleteRequested += OnDeleteRequested;
        }

        private void OnDeleteRequested(ModInfoItem item)
        {
            var mod = _database.AvailableMods.FirstOrDefault(value =>
                value.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(mod.Id))
                return;

            var activeWarning = _database.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase)
                ? "\n当前正在使用该模组，删除前会切回原版数据库。"
                : string.Empty;
            _guiHelper.ShowConfirmation(
                $"确定删除模组“{mod.Name}”及其已导入文件吗？\n此操作无法撤销。{activeWarning}",
                () => DeleteMod(mod));
        }

        private void DeleteMod(ModInfo mod)
        {
            if (_database.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase))
                _gameDataManager.LoadMod(string.Empty);

            if (!_database.TryDeleteMod(mod.Id, out var error))
            {
                _guiHelper.ShowMessageBox("删除模组失败\n" + error);
                return;
            }

            // Clean up entries created by older versions which referenced the
            // original external file directly.
            while (_settings.ExternalMods.Remove(mod.Path))
            {
            }

            UpdateMods();
        }
    }
}
