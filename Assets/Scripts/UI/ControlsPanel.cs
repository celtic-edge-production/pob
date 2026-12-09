using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>
    /// Options > Touches: one row per changeable action, its keyboard / mouse key and its gamepad button.
    /// Click (or A) on a key, then press the new one; Escape (or Select) cancels, so neither can be chosen. A key already used by another
    /// action is swapped with it. "Par défaut" puts every key back.
    /// </summary>
    public static class ControlsPanel
    {
        static GameDatabase Db => GameDatabase.I;

        public static RectTransform Open(Transform parent, Action onClose = null)
        {
            var root = UI.Stretch(parent, "controls");
            var dim = UI.Image(root, "dim", Db.white, new Color(0, 0, 0, 0.3f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000)); // light: the Options dim is already behind
            dim.raycastTarget = true;
            var top = new Vector2(0.5f, 1);
            var panelImage = UI.Panel(root, "panel", UI.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(980, 900));
            var panel = panelImage.transform;
            UI.Text(panel, "TOUCHES", 52, UI.Accent, TextAnchor.MiddleCenter, top, top, new Vector2(0, -28), new Vector2(900, 64), true);
            UI.Text(panel, "Clavier / souris", 24, UI.Muted, TextAnchor.MiddleCenter, top, top, new Vector2(90, -90), new Vector2(280, 34));
            UI.Text(panel, "Manette", 24, UI.Muted, TextAnchor.MiddleCenter, top, top, new Vector2(350, -90), new Vector2(220, 34));
            Text message = null; // created below the rows, in its own line

            var refreshers = new List<Action>();
            void RefreshAll() { foreach (var r in refreshers) r(); }
            Button first = null;
            float y = -140f;
            foreach (var entry in InputBindings.Entries)
            {
                var e = entry;
                UI.Text(panel, e.label, 26, UI.Paper, TextAnchor.MiddleLeft, top, top, new Vector2(-300, y), new Vector2(320, 46));
                var kb = KeyButton(panel, new Vector2(90, y), new Vector2(260, 46));
                kb.button.onClick.AddListener(() => Listen(root, e, InputBindings.Device.Keyboard, message, RefreshAll));
                refreshers.Add(() => Show(kb, InputBindings.Current(e, InputBindings.Device.Keyboard)));
                if (first == null) first = kb.button;
                if (e.part == null)
                {
                    var pad = KeyButton(panel, new Vector2(350, y), new Vector2(200, 46));
                    pad.button.onClick.AddListener(() => Listen(root, e, InputBindings.Device.Gamepad, message, RefreshAll));
                    refreshers.Add(() => Show(pad, InputBindings.Current(e, InputBindings.Device.Gamepad)));
                }
                else UI.Text(panel, "stick / croix", 22, UI.Muted, TextAnchor.MiddleCenter, top, top, new Vector2(350, y), new Vector2(200, 46));
                y -= 50f;
            }
            // feedback line under the last row, then the buttons; the window takes the height it needs
            message = UI.Text(panel, "", 24, new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleCenter, top, top, new Vector2(0, y - 4f), new Vector2(900, 34));
            panelImage.rectTransform.sizeDelta = new Vector2(980, -y + 26f + 120f);
            RefreshAll();

            void Close()
            {
                if (root == null) return;
                MenuFocus.Pop(root);
                UnityEngine.Object.Destroy(root.gameObject);
                onClose?.Invoke();
            }
            var bottom = new Vector2(0.5f, 0);
            UI.Button(panel, "Par défaut", () => { InputBindings.ResetAll(); message.text = "Touches d'origine remises"; RefreshAll(); }, bottom, bottom, new Vector2(-180, 30), new Vector2(300, 64), UI.Muted);
            UI.Button(panel, "Retour", Close, bottom, bottom, new Vector2(180, 30), new Vector2(300, 64));
            PromptBar.Create(root, new Vector2(0.5f, 0), new Vector2(0, 22), 22).Show(
                new PromptBar.Prompt("mouse_left", "pad_a", "Changer"), new PromptBar.Prompt("key_esc", "pad_b", "Retour"));
            MenuFocus.Push(root, Close, first);
            return root;
        }

        struct KeyCell
        {
            public Button button;
            public Image icon;
            public Text text;
        }

        static KeyCell KeyButton(Transform panel, Vector2 pos, Vector2 size)
        {
            var top = new Vector2(0.5f, 1);
            var b = UI.Button(panel, "", null, top, top, pos, size, new Color(0.75f, 0.72f, 0.8f), 24);
            var cell = new KeyCell { button = b, text = b.GetComponentInChildren<Text>() };
            cell.icon = UI.Image(b.transform, "icon", null, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36));
            cell.icon.preserveAspect = true;
            cell.icon.raycastTarget = false;
            return cell;
        }

        static void Show(KeyCell cell, string path)
        {
            string icon = InputBindings.Icon(path);
            var sprite = icon.StartsWith("#") ? null : Db.Prompt(icon);
            cell.icon.sprite = sprite;
            cell.icon.enabled = sprite != null;
            if (sprite != null)
            {
                float w = 36f * sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
                cell.icon.rectTransform.sizeDelta = new Vector2(w, 36f);
            }
            // the icon alone when there is one; the name only for keys without an icon (Ctrl, Alt...)
            if (cell.text != null)
            {
                cell.text.text = sprite != null ? "" : InputBindings.Name(path);
                cell.text.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
        }

        /// <summary>Waits for the new key over the panel, then gives it to the action.</summary>
        static void Listen(RectTransform panelRoot, InputBindings.Entry e, InputBindings.Device d, Text message, Action refresh)
        {
            var overlay = UI.Stretch(panelRoot, "listen");
            var dim = UI.Image(overlay, "dim", Db.white, new Color(0, 0, 0, 0.6f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 3000));
            dim.raycastTarget = true;
            bool pad = d == InputBindings.Device.Gamepad;
            var refusal = UI.Text(overlay, "", 28, new Color(1f, 0.55f, 0.4f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -150), new Vector2(1100, 40));
            UI.Text(overlay, $"« {e.label} »\n{(pad ? "Appuie sur un bouton de la manette" : "Appuie sur une touche ou un bouton de la souris")}\n<size=24>{(pad ? "Select" : "Échap")} : annuler</size>",
                36, UI.Paper, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000, 220), true);
            var listener = overlay.gameObject.AddComponent<KeyListener>();
            listener.entry = e;
            listener.device = d;
            listener.message = message;
            listener.refusal = refusal;
            listener.refresh = refresh;
            // nothing selected while listening: the A or Space pressed must not also click a button of the panel
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            MenuFocus.Push(overlay); // no cancel: B is a button like the others here
        }

        class KeyListener : MonoBehaviour
        {
            public InputBindings.Entry entry;
            public InputBindings.Device device;
            public Text message;
            public Text refusal;
            public Action refresh;
            int _startFrame;
            float _closeAt = -1f;

            void Start() => _startFrame = Time.frameCount;

            void Update()
            {
                if (_closeAt >= 0f)
                {
                    // short pause before giving the panel back, so the key just pressed does not act on it
                    if (Time.unscaledTime >= _closeAt) Destroy(gameObject);
                    return;
                }
                if (Time.frameCount <= _startFrame) return;
                var k = Keyboard.current;
                var g = Gamepad.current;
                bool cancel = device == InputBindings.Device.Keyboard
                    ? k != null && k.escapeKey.wasPressedThisFrame
                    : (g != null && g.selectButton.wasPressedThisFrame) || (k != null && k.escapeKey.wasPressedThisFrame);
                if (cancel) { MenuFocus.MarkHandled(); message.text = "Changement annulé"; Close(); return; }
                string path = InputBindings.PressedThisFrame(device);
                if (path == null) return;
                string refused = InputBindings.Assign(entry, device, path);
                message.text = "";
                if (refused != null)
                {
                    // shown on the listening screen itself (the panel's own line is hidden behind it)
                    refusal.text = refused + " : choisis-en une autre";
                    AudioFx.Play(GameDatabase.I.sfx.denied, 0.6f);
                    return; // keep listening
                }
                AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.8f);
                refresh?.Invoke();
                Close();
            }

            void Close()
            {
                MenuFocus.MarkHandled();
                _closeAt = Time.unscaledTime + 0.2f;
                foreach (Transform child in transform) child.gameObject.SetActive(false);
            }
        }
    }
}
