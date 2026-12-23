using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace PanicOnBoard
{
    /// <summary>
    /// Input actions created in code (no asset to set up).
    /// Keyboard keys are physical: ZQSD on AZERTY = WASD on QWERTY.
    /// The keys the player can change come from <see cref="InputBindings"/>, with his choices applied on top.
    /// Online, the player uses every device he has. In a local game, each player only has his own (<see cref="Use"/>).
    /// </summary>
    public sealed class GameInput : IDisposable
    {
        public readonly InputAction Move, Jump, Dash, Throw, Punch, Aim, Taunt, Confirm, Rotate, NextSkin, NextVariant, StartGame, Pause, AddBot, RemoveBot, Spotlight, Dance;
        readonly InputAction[] _all;
        /// <summary>The actions are in a map: it can be limited to some devices, an action alone cannot.</summary>
        readonly InputActionMap _map = new InputActionMap("Player");
        /// <summary>Local game: this player's keyboard or gamepad (null: he has none yet). Otherwise, always null.</summary>
        InputDevice _own;
        readonly bool _shared;

        public bool MouseActive { get; private set; }
        Vector2 _lastMouse;

        /// <param name="shared">Several players on this machine: nothing works until <see cref="Use"/> gives a device.</param>
        public GameInput(bool shared = false)
        {
            _shared = shared;
            Move = _map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            // first composite: the changeable keys (ZQSD by default); the arrows stay as they are
            Move.AddCompositeBinding("2DVector")
                .With("Up", Def("up")).With("Down", Def("down"))
                .With("Left", Def("left")).With("Right", Def("right"));
            Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Move.AddBinding("<Gamepad>/leftStick");
            Move.AddBinding("<Gamepad>/dpad");

            Jump = Changeable("Jump", "jump");
            Dash = Changeable("Dash", "dash");
            // throw: hold to charge, release to throw
            Throw = Changeable("Throw", "throw");
            Punch = Changeable("Punch", "punch");
            Taunt = Changeable("Taunt", "taunt");
            Confirm = Button("Confirm", "<Mouse>/leftButton", "<Keyboard>/space", "<Keyboard>/enter", "<Gamepad>/buttonSouth");
            Rotate = Changeable("Rotate", "rotate");
            NextSkin = Button("NextSkin", "<Keyboard>/c", "<Gamepad>/leftShoulder");
            NextVariant = Button("NextVariant", "<Keyboard>/v", "<Gamepad>/leftTrigger");
            StartGame = Button("StartGame", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/start");
            // bots: + / - (numeric keypad) or Page Up / Page Down; B is for dances
            AddBot = Button("AddBot", "<Keyboard>/numpadPlus", "<Keyboard>/pageUp");
            RemoveBot = Button("RemoveBot", "<Keyboard>/numpadMinus", "<Keyboard>/pageDown");
            Spotlight = Changeable("Spotlight", "spotlight");
            Dance = Changeable("Dance", "dance");
            Pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/select");

            Aim = _map.AddAction("Aim", InputActionType.Value, expectedControlLayout: "Vector2");
            Aim.AddBinding("<Gamepad>/rightStick");

            _all = new[] { Move, Jump, Dash, Throw, Punch, Aim, Taunt, Confirm, Rotate, NextSkin, NextVariant, StartGame, Pause, AddBot, RemoveBot, Spotlight, Dance };
            ApplyCustomKeys();
            if (!_shared) _map.Enable();
            InputBindings.Changed += ApplyCustomKeys;
        }

        /// <summary>Local game: this player only answers to this keyboard (with the mouse) or this gamepad; null: to nothing.</summary>
        public void Use(InputDevice device)
        {
            if (!_shared || device == _own) return;
            _own = device;
            _map.Disable();
            MouseActive = false;
            if (device == null) return;
            var mouse = device is Keyboard ? (InputDevice)Mouse.current : null;
            _map.devices = new ReadOnlyArray<InputDevice>(mouse != null ? new[] { device, mouse } : new[] { device });
            _map.Enable();
        }

        /// <summary>The mouse, if it is this player's.</summary>
        Mouse OwnMouse => !_shared || _own is Keyboard ? Mouse.current : null;
        Gamepad OwnGamepad => _shared ? _own as Gamepad : Gamepad.current;

        static string Def(string id) => InputBindings.Find(id).keyboard;

        /// <summary>Action built from a changeable entry: its keyboard / mouse key, then its gamepad button.</summary>
        InputAction Changeable(string name, string id)
        {
            var e = InputBindings.Find(id);
            var paths = new List<string>();
            if (e.keyboard != null) paths.Add(e.keyboard);
            if (e.gamepad != null) paths.Add(e.gamepad);
            return Button(name, paths.ToArray());
        }

        InputAction ActionNamed(string name)
        {
            foreach (var a in _all) if (a.name == name) return a;
            return null;
        }

        /// <summary>Applies the player's keys: the action's binding for that device takes his key.</summary>
        void ApplyCustomKeys()
        {
            foreach (var a in _all) a.RemoveAllBindingOverrides();
            foreach (var e in InputBindings.Entries)
            {
                var action = ActionNamed(e.action);
                if (action == null) continue;
                foreach (InputBindings.Device d in Enum.GetValues(typeof(InputBindings.Device)))
                {
                    string custom = InputBindings.Custom(e, d);
                    if (custom == null) continue;
                    var bindings = action.bindings;
                    if (e.part != null)
                    {
                        // the part in the first composite (the arrows are the second one)
                        for (int i = 0; i < bindings.Count; i++)
                            if (bindings[i].isPartOfComposite && string.Equals(bindings[i].name, e.part, StringComparison.OrdinalIgnoreCase))
                            {
                                action.ApplyBindingOverride(i, custom);
                                break;
                            }
                        continue;
                    }
                    for (int i = 0; i < bindings.Count; i++)
                    {
                        var b = bindings[i];
                        if (b.isComposite || b.isPartOfComposite || InputBindings.DeviceOf(b.path) != d) continue;
                        action.ApplyBindingOverride(i, custom);
                        break;
                    }
                }
            }
        }

        InputAction Button(string name, params string[] bindings)
        {
            var a = _map.AddAction(name, InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        /// <summary>Call once per frame: detects whether the mouse is the active aiming device.</summary>
        public void Tick()
        {
            var m = OwnMouse;
            if (m != null)
            {
                Vector2 p = m.position.ReadValue();
                if ((p - _lastMouse).sqrMagnitude > 4f || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame) MouseActive = true;
                _lastMouse = p;
            }
            var g = OwnGamepad;
            if (g != null && (g.leftStick.ReadValue().sqrMagnitude > 0.2f || g.rightStick.ReadValue().sqrMagnitude > 0.2f || g.buttonSouth.wasPressedThisFrame))
                MouseActive = false;
        }

        public Vector2 MouseWorld(Camera cam)
        {
            var m = OwnMouse;
            if (m == null || cam == null) return Vector2.zero;
            Vector3 p = m.position.ReadValue();
            p.z = -cam.transform.position.z;
            return cam.ScreenToWorldPoint(p);
        }

        public void Dispose()
        {
            InputBindings.Changed -= ApplyCustomKeys;
            _map.Disable();
            _map.Dispose();
        }
    }
}
