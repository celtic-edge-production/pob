using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if PB_STEAM
using Steamworks;
#endif

namespace PirateBomb
{
    /// <summary>
    /// Minimal text field driven by the Input System (the legacy InputField depends on the old
    /// input manager). Click to edit, Enter/Escape to confirm, Ctrl+V to paste.
    /// With a gamepad: reached like a button (<see cref="UI.Input"/> gives it a Selectable), A to edit; under
    /// Steam, A opens Steam's on-screen keyboard (Steam Deck) and its text fills the field.
    /// </summary>
    public class TextField : MonoBehaviour, IPointerClickHandler
    {
        public Text label;
        public Text placeholder;
        public Image background;
        public int characterLimit = 20;
        public bool upperCase;
        public Color idleColor = new Color(0.16f, 0.14f, 0.2f), focusColor = new Color(0.24f, 0.2f, 0.3f);
        public event Action<string> EndEdit;

        static TextField _focused;
        string _text = "";
        float _blink;
        Keyboard _kb;
        int _focusFrame;
        float _blurTime = -1f;
        bool _steamOpen;

        public string text
        {
            get => _text;
            set { _text = value ?? ""; Refresh(); }
        }

        public bool Focused => _focused == this;

        /// <summary>A field is being edited, or was until this very frame: Escape and B only leave the field, not the menu.</summary>
        public static bool Editing => _focused != null || _blurFrame == Time.frameCount;
        static int _blurFrame = -1;

        public void OnPointerClick(PointerEventData e)
        {
            Focus();
        }

        public void Focus()
        {
            if (_focused == this) return;
            if (_focused != null) _focused.Blur();
            _focused = this;
            _focusFrame = Time.frameCount;
            // typing must not move Unity's selection (W, A, S, D navigate too), nor Enter press the button it moved to
            if (!MenuFocus.UsingGamepad && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _kb = Keyboard.current;
            if (_kb != null) _kb.onTextInput += OnChar;
            AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.5f);
        }

        public void Blur()
        {
            if (_focused != this) return;
            _focused = null;
            _blurTime = Time.unscaledTime;
            _blurFrame = Time.frameCount;
            if (_kb != null) _kb.onTextInput -= OnChar;
            _kb = null;
            Refresh();
            EndEdit?.Invoke(_text);
        }

        void OnDisable() => Blur();

        /// <summary>A pressed on the field: edit it, with Steam's keyboard when there is one.</summary>
        public void FocusFromGamepad()
        {
            // the A that just closed the edit (or Steam's keyboard) must not reopen it
            if (Focused || Time.unscaledTime - _blurTime < 0.25f) return;
            Focus();
            _steamOpen = OpenSteamKeyboard();
        }

        /// <summary>Replaces the text with what an on-screen keyboard returned, within the field's rules.</summary>
        void SetTyped(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "")
                if (!char.IsControl(c) && sb.Length < characterLimit) sb.Append(upperCase ? char.ToUpperInvariant(c) : c);
            _text = sb.ToString().Trim();
        }

#if PB_STEAM
        static Callback<GamepadTextInputDismissed_t> _steamDismissed; // kept alive here, or Steam's callback is collected
        static TextField _steamTarget;

        bool OpenSteamKeyboard()
        {
            if (!SteamBootstrap.Initialized) return false;
            if (_steamDismissed == null) _steamDismissed = Callback<GamepadTextInputDismissed_t>.Create(OnSteamDismissed);
            string title = placeholder != null ? placeholder.text : "";
            _steamTarget = this;
            // false when Steam can't show it (e.g. not in Big Picture / on the Deck): the physical keyboard still works
            if (SteamUtils.ShowGamepadTextInput(EGamepadTextInputMode.k_EGamepadTextInputModeNormal,
                    EGamepadTextInputLineMode.k_EGamepadTextInputLineModeSingleLine, title, (uint)characterLimit, _text))
                return true;
            _steamTarget = null;
            return false;
        }

        static void OnSteamDismissed(GamepadTextInputDismissed_t e)
        {
            var field = _steamTarget;
            _steamTarget = null;
            if (field == null) return; // destroyed meanwhile
            field._steamOpen = false;
            if (e.m_bSubmitted)
            {
                uint length = SteamUtils.GetEnteredGamepadTextLength();
                if (SteamUtils.GetEnteredGamepadTextInput(out string typed, length + 1)) field.SetTyped(typed);
            }
            field.Blur();
        }
#else
        bool OpenSteamKeyboard() => false;
#endif

        void OnChar(char c)
        {
            if (char.IsControl(c)) return;
            if (_text.Length >= characterLimit) return;
            _text += upperCase ? char.ToUpperInvariant(c) : c;
            Refresh();
        }

        void Update()
        {
            if (_focused != this) return;
            if (_steamOpen) return; // Steam's keyboard has the player; its callback ends the edit
            var pad = Gamepad.current;
            if (pad != null && Time.frameCount != _focusFrame && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame)) { Blur(); return; }
            var kb = Keyboard.current;
            if (kb == null) { _blink += Time.unscaledDeltaTime; Refresh(); return; }
            if (kb.backspaceKey.wasPressedThisFrame && _text.Length > 0) _text = _text.Substring(0, _text.Length - 1);
            if ((kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) && kb.vKey.wasPressedThisFrame)
            {
                string paste = (GUIUtility.systemCopyBuffer ?? "").Replace("\n", "").Replace("\r", "").Trim();
                if (upperCase) paste = paste.ToUpperInvariant();
                _text = (_text + paste).Length > characterLimit ? (_text + paste).Substring(0, characterLimit) : _text + paste;
            }
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) { Blur(); return; }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !IsPointerOver(mouse.position.ReadValue())) { Blur(); return; }
            _blink += Time.unscaledDeltaTime;
            Refresh();
        }

        bool IsPointerOver(Vector2 screen)
        {
            var rt = (RectTransform)transform;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
        }

        void Refresh()
        {
            if (label == null) return;
            bool caret = Focused && Mathf.Repeat(_blink, 1f) < 0.55f;
            label.text = _text + (caret ? "_" : "");
            if (placeholder != null) placeholder.enabled = _text.Length == 0 && !Focused;
            if (background != null) background.color = Focused ? focusColor : idleColor;
        }
    }
}
