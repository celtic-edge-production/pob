using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>
    /// Menus with a gamepad. Knows which device the player uses last (gamepad, or keyboard and mouse), keeps a
    /// stack of open menus, makes sure a button of the top one is selected while a gamepad is in use (Unity
    /// only navigates from a selected button), and closes the top one on B / Escape when it allows it.
    /// Lives on the EventSystem (<see cref="UI.EnsureEventSystem"/>).
    /// </summary>
    public class MenuFocus : MonoBehaviour
    {
        /// <summary>The player's last input came from a gamepad.</summary>
        public static bool UsingGamepad { get; private set; }

        /// <summary>Raised when the player switches between gamepad and keyboard / mouse, or to a gamepad with other buttons.</summary>
        public static event Action DeviceChanged;

        class Entry
        {
            public RectTransform root;
            public Action onCancel;
            public bool escapeCloses;
            public Selectable preferred;
            public GameObject last;
        }

        static readonly List<Entry> _stack = new List<Entry>();

        /// <summary>
        /// A menu opens: its buttons get the focus. <paramref name="onCancel"/>: what B (and Escape, if
        /// <paramref name="escapeCloses"/>) does; null: nothing. The menu leaves the stack by itself when it is destroyed.
        /// </summary>
        public static void Push(RectTransform root, Action onCancel = null, Selectable preferred = null, bool escapeCloses = true)
        {
            Pop(root);
            _stack.Add(new Entry { root = root, onCancel = onCancel, preferred = preferred, escapeCloses = escapeCloses });
            if (UsingGamepad) Select(_stack[_stack.Count - 1]);
        }

        public static void Pop(RectTransform root)
        {
            if (_stack.RemoveAll(e => e.root == root) > 0) MarkHandled();
        }

        /// <summary>Is this menu the one on top (the one the player is using)?</summary>
        public static bool IsTop(RectTransform root)
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                var e = _stack[i];
                if (e.root == null || !e.root.gameObject.activeInHierarchy) continue;
                return e.root == root;
            }
            return false;
        }

        // ---------------------------------------------------------------- Local game: whose menu is it?

        static InputDevice _only;

        static Gamepad Pad => _only == null ? Gamepad.current : _only as Gamepad;
        static Keyboard Keys => _only == null ? Keyboard.current : _only as Keyboard;

        /// <summary>
        /// Local game: the open menu only answers to this keyboard or gamepad (and to the mouse), so that the others do not press its buttons.
        /// Null: to everyone, as usual.
        /// </summary>
        public static void OnlyFor(InputDevice device)
        {
            _only = device;
            var module = EventSystem.current != null ? EventSystem.current.GetComponent<InputSystemUIInputModule>() : null;
            if (module != null && module.actionsAsset != null)
            {
                if (device == null) module.actionsAsset.devices = null;
                else
                {
                    var mouse = (InputDevice)Mouse.current;
                    module.actionsAsset.devices = new ReadOnlyArray<InputDevice>(mouse != null ? new[] { device, mouse } : new[] { device });
                }
            }
            if (device != null) SetGamepad(device is Gamepad);
        }

        static int _handledFrame = -1;

        /// <summary>A menu already used this frame's Escape / B / Select (closing, cancelling): the pause must not react too.</summary>
        public static bool HandledThisFrame => _handledFrame == Time.frameCount;
        public static void MarkHandled() => _handledFrame = Time.frameCount;

        void Update()
        {
            DetectDevice();
            if (PadStyle.Refresh(_only)) DeviceChanged?.Invoke();
            _stack.RemoveAll(e => e.root == null || !e.root.gameObject.activeInHierarchy);
            if (_stack.Count == 0) return;
            var top = _stack[_stack.Count - 1];
            var es = EventSystem.current;
            var current = es != null ? es.currentSelectedGameObject : null;
            bool inTop = current != null && current.activeInHierarchy && current.transform.IsChildOf(top.root);
            if (inTop) top.last = current;
            else if (UsingGamepad) Select(top);

            if (top.onCancel != null && !TextField.Editing && CancelPressed(top.escapeCloses)) { MarkHandled(); top.onCancel(); }
        }

        static bool CancelPressed(bool escape)
        {
            var g = Pad;
            if (g != null && PadStyle.Back(g).wasPressedThisFrame) return true;
            var k = Keys;
            return escape && k != null && k.escapeKey.wasPressedThisFrame;
        }

        /// <summary>Selects the menu's last selected button, else its preferred one, else its first usable one.</summary>
        static void Select(Entry e)
        {
            var es = EventSystem.current;
            if (es == null || e.root == null) return;
            GameObject target = null;
            if (e.last != null && e.last.activeInHierarchy && Usable(e.last.GetComponent<Selectable>())) target = e.last;
            else if (e.preferred != null && Usable(e.preferred)) target = e.preferred.gameObject;
            else
                foreach (var s in e.root.GetComponentsInChildren<Selectable>())
                    if (Usable(s)) { target = s.gameObject; break; }
            if (target != null) es.SetSelectedGameObject(target);
        }

        static bool Usable(Selectable s) => s != null && s.IsActive() && s.IsInteractable();

        static void DetectDevice()
        {
            // several players use several devices at the same time: only a menu has one user
            if (Couch.Active && _stack.Count == 0) return;
            bool gamepad = UsingGamepad;
            var g = Pad;
            if (g != null && (g.leftStick.ReadValue().sqrMagnitude > 0.25f || g.rightStick.ReadValue().sqrMagnitude > 0.25f
                              || g.dpad.ReadValue().sqrMagnitude > 0.25f || AnyButton(g)))
                gamepad = true;
            var m = Mouse.current;
            if (m != null && (m.delta.ReadValue().sqrMagnitude > 9f || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame))
                gamepad = false;
            var k = Keys;
            if (k != null && k.anyKey.wasPressedThisFrame) gamepad = false;
            SetGamepad(gamepad);
        }

        /// <summary>The right buttons are shown at once, before the player has touched any (Steam Deck).</summary>
        public static void StartOnGamepad() => SetGamepad(true);

        static void SetGamepad(bool gamepad)
        {
            if (gamepad == UsingGamepad) return;
            UsingGamepad = gamepad;
            // back to the mouse: no button stays highlighted as if it were selected
            if (!gamepad && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            DeviceChanged?.Invoke();
        }

        static bool AnyButton(Gamepad g) =>
            g.buttonSouth.wasPressedThisFrame || g.buttonEast.wasPressedThisFrame || g.buttonWest.wasPressedThisFrame || g.buttonNorth.wasPressedThisFrame
            || g.startButton.wasPressedThisFrame || g.selectButton.wasPressedThisFrame
            || g.leftShoulder.wasPressedThisFrame || g.rightShoulder.wasPressedThisFrame;
    }
}
