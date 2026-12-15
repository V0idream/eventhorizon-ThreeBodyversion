using System.Collections.Generic;
using Constructor;
using UnityEngine;

namespace ShipEditor.Model
{
    public class InstallAreaCommand : ICommand
    {
        private readonly IShipEditorModel _shipEditor;
        private readonly ShipElementType _shipElement;
        private readonly Vector2Int _first;
        private readonly Vector2Int _second;
        private readonly ComponentInfo _component;
        private readonly ComponentSettings _settings;
        private readonly List<Vector2Int> _installed = new();
        private readonly List<DisassembledComponent> _disassembled = new();

        public InstallAreaCommand(IShipEditorModel shipEditor, ShipElementType shipElement,
            Vector2Int first, Vector2Int second, ComponentInfo component, ComponentSettings settings)
        {
            _shipEditor = shipEditor;
            _shipElement = shipElement;
            _first = first;
            _second = second;
            _component = component;
            _settings = settings;
        }

        public bool BelongsToElement(ShipElementType shipElement) => shipElement == _shipElement;

        public bool TryExecute()
        {
            _installed.Clear();
            _disassembled.Clear();
            var x0 = Mathf.Min(_first.x, _second.x);
            var x1 = Mathf.Max(_first.x, _second.x);
            var y0 = Mathf.Min(_first.y, _second.y);
            var y1 = Mathf.Max(_first.y, _second.y);

            for (var y = y0; y <= y1; ++y)
            for (var x = x0; x <= x1; ++x)
            {
                var position = new Vector2Int(x, y);
                if (_component.Data.IsDisassembler)
                {
                    if (_shipEditor.TryDisassembleCell(_shipElement, position, _component, out var removed))
                        _disassembled.AddRange(removed);
                    continue;
                }

                var installPosition = position - ComponentPlacement.GetAnchorOffset(_component.Data, _settings.Rotation);
                if (_shipEditor.TryInstallComponent(_shipElement, installPosition, _component, _settings))
                    _installed.Add(installPosition);
            }

            return _component.Data.IsDisassembler ? _disassembled.Count > 0 : _installed.Count > 0;
        }

        public bool TryRollback()
        {
            if (_component.Data.IsDisassembler)
                return _shipEditor.TryRestoreDisassembledComponents(_shipElement, _disassembled);

            for (var i = _installed.Count - 1; i >= 0; --i)
                if (_shipEditor.TryFindComponent(_shipElement, _installed[i], _component, out var component))
                    _shipEditor.RemoveComponent(component);

            return true;
        }
    }
}
