using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PanicOnBoard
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
            var root = UI.Stretch(parent, "controls"); // the Options veil is already behind
            const float width = 980f, keyX = 446f, keyWidth = 260f, padX = 736f, padWidth = 200f, rowTop = 122f, rowStep = 54f;
            float under = rowTop + rowStep * InputBindings.Entries.Length, height = under + 150f;
            var page = MenuStage.Create(root, "page", true);
            var panel = MenuKit.Frame(page, "panel", (MenuStage.Width - width) * 0.5f, Mathf.Max(20f, (MenuStage.Height - 60f - height) * 0.5f), width, height);
            MenuKit.Label(panel, Loc.T("keys.title"), 52, MenuKit.Ink, TextAnchor.MiddleCenter, 0, 18, width, 64);
            MenuKit.Label(panel, Loc.T("keys.keyboard.short"), 24, MenuKit.Brown, TextAnchor.MiddleCenter, keyX, 84, keyWidth, 34, false);
            MenuKit.Label(panel, Loc.T("keys.gamepad"), 24, MenuKit.Brown, TextAnchor.MiddleCenter, padX, 84, padWidth, 34, false);
            // feedback line under the last row, above the buttons
            var message = MenuKit.Label(panel, "", 24, MenuKit.Alert, TextAnchor.MiddleCenter, 40, under + 4, width - 80, 34, false);

            var (first, RefreshAll) = Rows(panel, root, message, 44, keyX, keyWidth, padX, padWidth, rowTop, rowStep);

            void Close()
            {
                if (root == null) return;
                MenuFocus.Pop(root);
                UnityEngine.Object.Destroy(root.gameObject);
                onClose?.Invoke();
            }
            MenuKit.Plank(panel, Loc.T("ui.defaults"), () => { InputBindings.ResetAll(); message.text = Loc.T("keys.reset"); RefreshAll(); }, 160, under + 50, 300, 64, 30);
            MenuKit.Plank(panel, Loc.T("ui.back"), Close, 520, under + 50, 300, 64, 30, true);
            OptionsPanel.Prompts(root);
            MenuFocus.Push(root, Close, first);
            return root;
        }

        /// <summary>Colours of the rows, and the size of their names.</summary>
        internal struct Look
        {
            public Color text, line, fill, locked;
            public int size;
        }

        static readonly Look OnPaper = new Look { text = MenuKit.Ink, line = MenuKit.SandLine, fill = MenuKit.Field, locked = MenuKit.Brown, size = 26 };

        /// <summary>
        /// One row per action in <paramref name="panel"/>. <paramref name="screen"/>: what the "press a key" window covers.
        /// Returns the first key's button, and what shows every key again.
        /// </summary>
        internal static (Button first, Action refresh) Rows(Transform panel, RectTransform screen, Text message, float labelX, float keyX, float keyW, float padX, float padW, float top, float step, Look? style = null)
        {
            var look = style ?? OnPaper;
            var refreshers = new List<Action>();
            void RefreshAll() { foreach (var r in refreshers) r(); }
            Button first = null;
            float y = top;
            foreach (var entry in InputBindings.Entries)
            {
                var e = entry;
                MenuKit.Label(panel, e.label, look.size, look.text, TextAnchor.MiddleLeft, labelX, y, keyX - labelX - 16, 48);
                var kb = KeyButton(panel, keyX, y, keyW, look);
                kb.button.onClick.AddListener(() => Listen(screen, e, InputBindings.Device.Keyboard, message, RefreshAll));
                refreshers.Add(() => Show(kb, InputBindings.Current(e, InputBindings.Device.Keyboard)));
                if (first == null) first = kb.button;
                if (e.part == null)
                {
                    var pad = KeyButton(panel, padX, y, padW, look);
                    pad.button.onClick.AddListener(() => Listen(screen, e, InputBindings.Device.Gamepad, message, RefreshAll));
                    refreshers.Add(() => Show(pad, InputBindings.Current(e, InputBindings.Device.Gamepad)));
                }
                else
                {
                    // always the stick and the d-pad: shown locked, not as a button
                    var cell = MenuKit.Block(panel, "locked", style != null ? look.fill : MenuKit.Sand, padX, y, padW, 48);
                    MenuKit.Picture(cell.transform, "lock", Db.lockIcon, 14, 10, 24, 27).color = look.locked;
                    MenuKit.Label(cell.transform, Loc.T("keys.stick"), 22, look.locked, TextAnchor.MiddleCenter, 38, 0, padW - 44, 48, false);
                }
                y += step;
            }
            RefreshAll();
            // another gamepad: other buttons
            screen.gameObject.AddComponent<FollowsDevice>().refresh = RefreshAll;
            return (first, RefreshAll);
        }

        /// <summary>Shows the keys again when the gamepad changes, while the page is on screen and when it comes back.</summary>
        class FollowsDevice : MonoBehaviour
        {
            public Action refresh;
            void OnEnable() { MenuFocus.DeviceChanged += Refresh; Refresh(); }
            void OnDisable() => MenuFocus.DeviceChanged -= Refresh;
            void Refresh() => refresh?.Invoke();
        }

        struct KeyCell
        {
            public Button button;
            public Image icon;
            public Text text;
        }

        static KeyCell KeyButton(Transform panel, float x, float y, float width, Look look)
        {
            var card = MenuKit.MakeCard(panel, "key", null, x, y, width, 48);
            card.line.color = look.line;
            card.fill.color = look.fill;
            var cell = new KeyCell { button = card.button, text = MenuKit.Label(card.Root, "", 24, look.text, TextAnchor.MiddleCenter, 0, 0, width, 48) };
            cell.icon = UI.Image(card.Root, "icon", null, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36));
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
            OptionsPanel.Veil(overlay, 0.6f);
            bool pad = d == InputBindings.Device.Gamepad;
            const float width = 1040f, height = 330f;
            var box = MenuKit.Frame(MenuStage.Create(overlay, "page", true), "box", (MenuStage.Width - width) * 0.5f, (MenuStage.Height - height) * 0.5f, width, height);
            MenuKit.Label(box, e.label, 44, MenuKit.Ink, TextAnchor.MiddleCenter, 20, 34, width - 40, 60);
            MenuKit.Label(box, pad ? Loc.T("keys.press.pad") : Loc.T("keys.press"), 34, MenuKit.Ink, TextAnchor.MiddleCenter, 20, 110, width - 40, 50, false);
            MenuKit.Label(box, Loc.T("keys.cancel", pad ? PadStyle.Button("Select") : Loc.T("key.escape")), 26, MenuKit.Brown, TextAnchor.MiddleCenter, 20, 170, width - 40, 40, false);
            var refusal = MenuKit.Label(box, "", 28, MenuKit.Alert, TextAnchor.MiddleCenter, 20, 236, width - 40, 50, false);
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
                    // (clicking a stick often tilts it: wait until it is released, or the selection would jump to another row)
                    if (Time.unscaledTime >= _closeAt && (!StickTilted() || Time.unscaledTime >= _closeAt + 1.5f)) Destroy(gameObject);
                    return;
                }
                if (Time.frameCount <= _startFrame) return;
                var k = Keyboard.current;
                var g = Gamepad.current;
                bool cancel = device == InputBindings.Device.Keyboard
                    ? k != null && k.escapeKey.wasPressedThisFrame
                    : (g != null && g.selectButton.wasPressedThisFrame) || (k != null && k.escapeKey.wasPressedThisFrame);
                if (cancel) { MenuFocus.MarkHandled(); message.text = Loc.T("keys.cancelled"); Close(); return; }
                string path = InputBindings.PressedThisFrame(device);
                if (path == null) return;
                string refused = InputBindings.Assign(entry, device, path);
                message.text = "";
                if (refused != null)
                {
                    // shown on the listening screen itself (the panel's own line is hidden behind it)
                    refusal.text = Loc.T("keys.refused", refused);
                    AudioFx.Play(GameDatabase.I.sfx.denied, 0.6f);
                    return; // keep listening
                }
                AudioFx.Play(GameDatabase.I.sfx.uiClick, 0.8f);
                refresh?.Invoke();
                Close();
            }

            static bool StickTilted()
            {
                var g = Gamepad.current;
                return g != null && (g.leftStick.ReadValue().sqrMagnitude > 0.06f || g.dpad.ReadValue().sqrMagnitude > 0.06f);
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
