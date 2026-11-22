using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// Champ de texte minimal piloté par l'Input System (l'InputField legacy dépend de l'ancien
    /// gestionnaire d'entrées). Clic pour éditer, Entrée/Échap pour valider, Ctrl+V pour coller.
    /// </summary>
    public class TextField : MonoBehaviour, IPointerClickHandler
    {
        public Text label;
        public Text placeholder;
        public Image background;
        public int characterLimit = 20;
        public bool upperCase;
        public event Action<string> EndEdit;

        static TextField _focused;
        string _text = "";
        float _blink;
        Keyboard _kb;

        public string text
        {
            get => _text;
            set { _text = value ?? ""; Refresh(); }
        }

        public bool Focused => _focused == this;

        public void OnPointerClick(PointerEventData e)
        {
            Focus();
        }

        public void Focus()
        {
            if (_focused == this) return;
            if (_focused != null) _focused.Blur();
            _focused = this;
            _kb = Keyboard.current;
            if (_kb != null) _kb.onTextInput += OnChar;
            AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.5f);
        }

        public void Blur()
        {
            if (_focused != this) return;
            _focused = null;
            if (_kb != null) _kb.onTextInput -= OnChar;
            _kb = null;
            Refresh();
            EndEdit?.Invoke(_text);
        }

        void OnDisable() => Blur();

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
            var kb = Keyboard.current;
            if (kb == null) return;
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
            if (background != null) background.color = Focused ? new Color(0.24f, 0.2f, 0.3f) : new Color(0.16f, 0.14f, 0.2f);
        }
    }
}
