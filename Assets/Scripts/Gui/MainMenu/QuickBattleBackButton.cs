using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gui.MainMenu
{
    // Only the native difficulty modal owns this control, not submenus or global input.
    [DisallowMultipleComponent]
    internal sealed class QuickBattleBackButton : Button
    {
        private Action _callback;
        private int _handledFrame=-1;

        internal void Bind(Action callback)
        {
            _callback=callback;
            onClick.RemoveListener(InvokeBack);
            onClick.AddListener(InvokeBack);
        }

        private InputAction _escape;
        protected override void OnEnable()
        {
            base.OnEnable();
            if (_escape==null)
            {
                _escape=new InputAction("Quick Battle Back", InputActionType.Button, "<Keyboard>/escape");
                _escape.performed+=OnEscape;
            }
            _escape.Enable();
        }

        protected override void OnDisable()
        {
            _escape?.Disable();
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            _escape?.Dispose();
            _escape=null;
            base.OnDestroy();
        }

        private void OnEscape(InputAction.CallbackContext key)
        {
            // The original GUI manager intentionally blocks Escape in this modal.
            // Take input only while this native Back row is active and route it through the same callback.
            if (IsActive() && IsInteractable()) InvokeBack();
        }

        private void InvokeBack()
        {
            if (_handledFrame==Time.frameCount) return;
            _handledFrame=Time.frameCount;
            _callback?.Invoke();
        }
    }
}
