using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PirateBomb
{
    /// <summary>
    /// Actions d'entrée créées en code (pas d'asset à configurer).
    /// Les touches clavier sont physiques : ZQSD sur AZERTY = WASD sur QWERTY.
    /// </summary>
    public sealed class GameInput : IDisposable
    {
        public readonly InputAction Move, Jump, Dash, Throw, Punch, Aim, Taunt, Confirm, Rotate, NextSkin, NextVariant, StartGame, Pause, AddBot, RemoveBot, Spotlight, Dance;
        readonly InputAction[] _all;

        public bool MouseActive { get; private set; }
        Vector2 _lastMouse;

        public GameInput()
        {
            Move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Move.AddBinding("<Gamepad>/leftStick");
            Move.AddBinding("<Gamepad>/dpad");

            Jump = Button("Jump", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            Dash = Button("Dash", "<Keyboard>/leftShift", "<Gamepad>/buttonEast", "<Gamepad>/rightShoulder");
            // lancer : maintenir pour charger, relâcher pour lancer
            Throw = Button("Throw", "<Mouse>/leftButton", "<Keyboard>/j", "<Keyboard>/f", "<Gamepad>/rightTrigger");
            Punch = Button("Punch", "<Mouse>/rightButton", "<Keyboard>/k", "<Keyboard>/e", "<Gamepad>/buttonWest");
            Taunt = Button("Taunt", "<Keyboard>/t", "<Gamepad>/buttonNorth");
            Confirm = Button("Confirm", "<Mouse>/leftButton", "<Keyboard>/space", "<Keyboard>/enter", "<Gamepad>/buttonSouth");
            Rotate = Button("Rotate", "<Keyboard>/r", "<Mouse>/rightButton", "<Gamepad>/rightShoulder", "<Gamepad>/buttonNorth");
            NextSkin = Button("NextSkin", "<Keyboard>/c", "<Gamepad>/leftShoulder");
            NextVariant = Button("NextVariant", "<Keyboard>/v", "<Gamepad>/leftTrigger");
            StartGame = Button("StartGame", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/start");
            // bots : + / - (pavé numérique) ou Page haut / Page bas — B sert aux danses
            AddBot = Button("AddBot", "<Keyboard>/numpadPlus", "<Keyboard>/pageUp");
            RemoveBot = Button("RemoveBot", "<Keyboard>/numpadMinus", "<Keyboard>/pageDown");
            Spotlight = Button("Spotlight", "<Keyboard>/tab", "<Gamepad>/leftStickPress");
            Dance = Button("Dance", "<Keyboard>/b", "<Gamepad>/rightStickPress");
            Pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/select");

            Aim = new InputAction("Aim", InputActionType.Value, expectedControlType: "Vector2");
            Aim.AddBinding("<Gamepad>/rightStick");

            _all = new[] { Move, Jump, Dash, Throw, Punch, Aim, Taunt, Confirm, Rotate, NextSkin, NextVariant, StartGame, Pause, AddBot, RemoveBot, Spotlight, Dance };
            foreach (var a in _all) a.Enable();
        }

        static InputAction Button(string name, params string[] bindings)
        {
            var a = new InputAction(name, InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        /// <summary>À appeler une fois par frame : détecte si la souris est l'appareil de visée actif.</summary>
        public void Tick()
        {
            var m = Mouse.current;
            if (m != null)
            {
                Vector2 p = m.position.ReadValue();
                if ((p - _lastMouse).sqrMagnitude > 4f || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame) MouseActive = true;
                _lastMouse = p;
            }
            var g = Gamepad.current;
            if (g != null && (g.leftStick.ReadValue().sqrMagnitude > 0.2f || g.rightStick.ReadValue().sqrMagnitude > 0.2f || g.buttonSouth.wasPressedThisFrame))
                MouseActive = false;
        }

        public Vector2 MouseWorld(Camera cam)
        {
            var m = Mouse.current;
            if (m == null || cam == null) return Vector2.zero;
            Vector3 p = m.position.ReadValue();
            p.z = -cam.transform.position.z;
            return cam.ScreenToWorldPoint(p);
        }

        public bool ThrowFromMouse => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        public void SetEnabled(bool enabled)
        {
            foreach (var a in _all)
            {
                if (enabled) a.Enable(); else a.Disable();
            }
        }

        public void Dispose()
        {
            foreach (var a in _all) a.Dispose();
        }
    }
}
