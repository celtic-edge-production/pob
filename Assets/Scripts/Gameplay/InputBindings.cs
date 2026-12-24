using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PanicOnBoard
{
    /// <summary>Saved custom key of one action (empty: the default).</summary>
    [Serializable]
    public class BindingOverride
    {
        public string id;
        public string keyboard = "";
        public string gamepad = "";
    }

    /// <summary>
    /// The keys the player can change (Options > Touches): one main key on the keyboard or mouse and one main button
    /// on the gamepad per action, and nothing else: what the Options show is exactly what works. The defaults live
    /// here, and <see cref="GameInput"/> builds its actions from them. Custom keys are saved in the profile. Keyboard keys are physical (the W key is Z on AZERTY); the names and
    /// icons shown follow the player's keyboard layout.
    /// </summary>
    public static class InputBindings
    {
        public enum Device { Keyboard, Gamepad }

        public sealed class Entry
        {
            public string id, action;
            /// <summary>Name of the action, in the player's language.</summary>
            public string label => Loc.T("action." + id);
            /// <summary>Part of the movement composite (Up, Down, Left, Right), keyboard only; null for a button.</summary>
            public string part;
            public string keyboard, gamepad;
            /// <summary>Actions of the same group are used at the same moment, so they cannot share a key.</summary>
            public int group;
        }

        const int Play = 0, Build = 1;

        public static readonly Entry[] Entries =
        {
            new Entry { id = "left", action = "Move", part = "Left", keyboard = "<Keyboard>/a" },
            new Entry { id = "right", action = "Move", part = "Right", keyboard = "<Keyboard>/d" },
            new Entry { id = "up", action = "Move", part = "Up", keyboard = "<Keyboard>/w" },
            new Entry { id = "down", action = "Move", part = "Down", keyboard = "<Keyboard>/s" },
            new Entry { id = "jump", action = "Jump", keyboard = "<Keyboard>/space", gamepad = "<Gamepad>/buttonSouth" },
            new Entry { id = "dash", action = "Dash", keyboard = "<Keyboard>/leftShift", gamepad = "<Gamepad>/buttonEast" },
            new Entry { id = "throw", action = "Throw", keyboard = "<Mouse>/leftButton", gamepad = "<Gamepad>/rightTrigger" },
            new Entry { id = "punch", action = "Punch", keyboard = "<Mouse>/rightButton", gamepad = "<Gamepad>/buttonWest" },
            new Entry { id = "taunt", action = "Taunt", keyboard = "<Keyboard>/t", gamepad = "<Gamepad>/buttonNorth" },
            new Entry { id = "dance", action = "Dance", keyboard = "<Keyboard>/b", gamepad = "<Gamepad>/rightStickPress" },
            new Entry { id = "spotlight", action = "Spotlight", keyboard = "<Keyboard>/tab", gamepad = "<Gamepad>/leftStickPress" },
            new Entry { id = "rotate", action = "Rotate", group = Build, keyboard = "<Keyboard>/r", gamepad = "<Gamepad>/rightShoulder" },
        };

        /// <summary>
        /// Keys that keep a fixed role: menus and pause, starting the game, bots, characters in the lobby,
        /// arrow keys and stick / d-pad for moving.
        /// </summary>
        static readonly HashSet<string> Reserved = new HashSet<string>
        {
            "<Keyboard>/escape", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Keyboard>/pageUp", "<Keyboard>/pageDown",
            "<Keyboard>/numpadPlus", "<Keyboard>/numpadMinus", "<Keyboard>/c", "<Keyboard>/v",
            "<Keyboard>/upArrow", "<Keyboard>/downArrow", "<Keyboard>/leftArrow", "<Keyboard>/rightArrow",
            "<Gamepad>/start", "<Gamepad>/select", "<Gamepad>/leftShoulder", "<Gamepad>/leftTrigger",
        };

        /// <summary>The custom keys changed (GameInput re-applies them, the texts follow).</summary>
        public static event Action Changed;

        public static Entry Find(string id)
        {
            foreach (var e in Entries) if (e.id == id) return e;
            return null;
        }

        public static Device DeviceOf(string path) =>
            path != null && path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) ? Device.Gamepad : Device.Keyboard;

        static List<BindingOverride> Saved => Profile.Data.bindings ?? (Profile.Data.bindings = new List<BindingOverride>());

        static BindingOverride SavedOf(string id, bool create)
        {
            foreach (var o in Saved) if (o.id == id) return o;
            if (!create) return null;
            var n = new BindingOverride { id = id };
            Saved.Add(n);
            return n;
        }

        /// <summary>The player's key for this action, or null if he kept the default.</summary>
        public static string Custom(Entry e, Device d)
        {
            var o = SavedOf(e.id, false);
            if (o == null) return null;
            string p = d == Device.Keyboard ? o.keyboard : o.gamepad;
            return string.IsNullOrEmpty(p) ? null : p;
        }

        public static string Default(Entry e, Device d) => d == Device.Keyboard ? e.keyboard : e.gamepad;

        /// <summary>Main key in use (custom or default); null if the action has none on this device.</summary>
        public static string Current(Entry e, Device d) => Custom(e, d) ?? Default(e, d);


        /// <summary>
        /// Gives <paramref name="path"/> to the action. An action of the same group that used it gets this action's
        /// previous key (swap). Returns a message to show when refused, null when done.
        /// </summary>
        public static string Assign(Entry e, Device d, string path)
        {
            if (string.IsNullOrEmpty(path)) return Loc.T("keys.unknown");
            if (Reserved.Contains(path)) return Loc.T("keys.reserved", Name(path));
            if (e.part != null && DeviceOf(path) != Device.Keyboard) return Loc.T("keys.keyboardOnly");
            string previous = Current(e, d);
            if (previous == path) { Set(e, d, path); Done(); return null; }
            foreach (var other in Entries)
            {
                if (other == e || other.group != e.group) continue;
                if (Current(other, d) == path)
                {
                    if (previous == null) return Loc.T("keys.used", Name(path), other.label);
                    Set(other, d, previous); // swap
                }
            }
            Set(e, d, path);
            Done();
            return null;
        }

        public static void ResetAll()
        {
            Saved.Clear();
            Done();
        }

        static void Set(Entry e, Device d, string path)
        {
            var o = SavedOf(e.id, true);
            if (d == Device.Keyboard) o.keyboard = path;
            else o.gamepad = path;
        }

        static void Done()
        {
            Profile.Save();
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ names and icons

        /// <summary>The control of the player's current keyboard / mouse / gamepad behind a path (null if absent).</summary>
        static InputControl Control(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int slash = path.IndexOf('/');
            if (slash < 0) return null;
            string child = path.Substring(slash + 1);
            InputDevice dev = path.StartsWith("<Keyboard>") ? Keyboard.current : path.StartsWith("<Mouse>") ? Mouse.current : (InputDevice)Gamepad.current;
            return dev != null ? dev.TryGetChildControl(child) : null;
        }

        static string Child(string path)
        {
            int slash = path != null ? path.IndexOf('/') : -1;
            return slash >= 0 ? path.Substring(slash + 1) : path ?? "";
        }

        /// <summary>Letter or digit printed on the key, after the player's keyboard layout ("z" for the W key on AZERTY).</summary>
        static string Printed(string path)
        {
            var c = Control(path);
            string shown = c != null ? c.displayName : null;
            if (string.IsNullOrEmpty(shown)) shown = Child(path);
            if (Child(path).StartsWith("digit")) shown = Child(path).Substring(5);
            return shown.Length == 1 && char.IsLetterOrDigit(shown[0]) ? shown.ToLowerInvariant() : null;
        }

        // a key of the text tables, or the name itself when it is the same in every language
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "<Keyboard>/space", "key.space" }, { "<Keyboard>/enter", "key.enter" }, { "<Keyboard>/tab", "Tab" }, { "<Keyboard>/escape", "key.escape" },
            { "<Keyboard>/leftShift", "key.leftShift" }, { "<Keyboard>/rightShift", "key.rightShift" }, { "<Keyboard>/leftCtrl", "Ctrl" }, { "<Keyboard>/rightCtrl", "key.rightCtrl" },
            { "<Keyboard>/leftAlt", "Alt" }, { "<Keyboard>/rightAlt", "Alt Gr" }, { "<Keyboard>/backspace", "key.backspace" }, { "<Keyboard>/capsLock", "key.capsLock" },
            { "<Keyboard>/upArrow", "key.upArrow" }, { "<Keyboard>/downArrow", "key.downArrow" }, { "<Keyboard>/leftArrow", "key.leftArrow" }, { "<Keyboard>/rightArrow", "key.rightArrow" },
            { "<Mouse>/leftButton", "key.leftButton" }, { "<Mouse>/rightButton", "key.rightButton" }, { "<Mouse>/middleButton", "key.middleButton" },
            { "<Mouse>/forwardButton", "key.forwardButton" }, { "<Mouse>/backButton", "key.backButton" },
            { "<Gamepad>/buttonSouth", "A" }, { "<Gamepad>/buttonEast", "B" }, { "<Gamepad>/buttonWest", "X" }, { "<Gamepad>/buttonNorth", "Y" },
            { "<Gamepad>/leftShoulder", "LB" }, { "<Gamepad>/rightShoulder", "RB" }, { "<Gamepad>/leftTrigger", "LT" }, { "<Gamepad>/rightTrigger", "RT" },
            { "<Gamepad>/leftStickPress", "key.leftStickPress" }, { "<Gamepad>/rightStickPress", "key.rightStickPress" },
            { "<Gamepad>/start", "Start" }, { "<Gamepad>/select", "Select" },
        };

        /// <summary>Name of a key or button for the player, in his language.</summary>
        public static string Name(string path)
        {
            if (string.IsNullOrEmpty(path)) return "-";
            if (Names.TryGetValue(path, out var n)) return DeviceOf(path) == Device.Gamepad && !n.StartsWith("key.") ? PadStyle.Button(n) : Loc.Or(n, n);
            string printed = Printed(path);
            if (printed != null) return printed.ToUpperInvariant();
            var c = Control(path);
            return c != null && !string.IsNullOrEmpty(c.displayName) ? c.displayName : Child(path);
        }

        static readonly Dictionary<string, string> IconNames = new Dictionary<string, string>
        {
            { "<Keyboard>/space", "key_space" }, { "<Keyboard>/enter", "key_enter" }, { "<Keyboard>/tab", "key_tab" }, { "<Keyboard>/escape", "key_esc" },
            { "<Keyboard>/leftShift", "key_shift" }, { "<Keyboard>/rightShift", "key_shift" },
            { "<Keyboard>/upArrow", "key_up" }, { "<Keyboard>/downArrow", "key_down" }, { "<Keyboard>/leftArrow", "key_left" }, { "<Keyboard>/rightArrow", "key_right" },
            { "<Mouse>/leftButton", "mouse_left" }, { "<Mouse>/rightButton", "mouse_right" },
            { "<Gamepad>/buttonSouth", "pad_a" }, { "<Gamepad>/buttonEast", "pad_b" }, { "<Gamepad>/buttonWest", "pad_x" }, { "<Gamepad>/buttonNorth", "pad_y" },
            { "<Gamepad>/leftShoulder", "pad_lb" }, { "<Gamepad>/rightShoulder", "pad_rb" }, { "<Gamepad>/leftTrigger", "pad_lt" }, { "<Gamepad>/rightTrigger", "pad_rt" },
            { "<Gamepad>/leftStickPress", "pad_stick_l" }, { "<Gamepad>/rightStickPress", "pad_stick_r" },
            { "<Gamepad>/start", "pad_start" }, { "<Gamepad>/select", "pad_select" },
        };

        /// <summary>
        /// Icon name of a key for <see cref="PromptBar"/> ("key_z", "pad_a"); for a key without an icon, "#" and its
        /// name, which the bar shows as text.
        /// </summary>
        public static string Icon(string path)
        {
            if (string.IsNullOrEmpty(path)) return "#-";
            if (IconNames.TryGetValue(path, out var icon)) return icon;
            string printed = Printed(path);
            if (printed != null) return "key_" + printed;
            return "#" + Name(path).Replace(' ', '\u00A0'); // no plain space: prompts split their icon names on spaces
        }

        /// <summary>The key of an action as a prompt, for each device.</summary>
        public static PromptBar.Prompt Prompt(string id, string label)
        {
            var e = Find(id);
            if (e == null) return new PromptBar.Prompt("", "", label);
            string kb = Current(e, Device.Keyboard), pad = Current(e, Device.Gamepad);
            return new PromptBar.Prompt(kb != null ? Icon(kb) : "", pad != null ? Icon(pad) : "", label);
        }

        /// <summary>The player also gave this key to a move (allowed: placing objects and playing never happen at the same time).</summary>
        public static bool UsedInPlay(string id, Device d)
        {
            string key = Current(Find(id), d);
            if (key == null) return true;
            foreach (var e in Entries) if (e.group == Play && Current(e, d) == key) return true;
            return false;
        }

        /// <summary>Key name of an action for the device in use ("Espace", "A"), for the help texts.</summary>
        public static string Keys(string id)
        {
            var e = Find(id);
            if (e == null) return "?";
            string key = Current(e, MenuFocus.UsingGamepad ? Device.Gamepad : Device.Keyboard);
            return key != null ? Name(key) : "?";
        }

        // ------------------------------------------------------------------ capture

        /// <summary>The key or button pressed this frame on that kind of device, as a binding path; null if none.</summary>
        public static string PressedThisFrame(Device d)
        {
            if (d == Device.Keyboard)
            {
                var k = Keyboard.current;
                if (k != null)
                    foreach (var key in k.allKeys)
                        if (key != null && key.wasPressedThisFrame) return "<Keyboard>/" + key.name;
                var m = Mouse.current;
                if (m != null)
                    foreach (var b in new[] { m.leftButton, m.rightButton, m.middleButton, m.forwardButton, m.backButton })
                        if (b != null && b.wasPressedThisFrame) return "<Mouse>/" + b.name;
                return null;
            }
            var g = Gamepad.current;
            if (g == null) return null;
            foreach (ButtonControl b in new[] { g.buttonSouth, g.buttonEast, g.buttonWest, g.buttonNorth, g.leftShoulder, g.rightShoulder,
                         g.leftTrigger, g.rightTrigger, g.leftStickButton, g.rightStickButton, g.startButton, g.selectButton })
                if (b != null && b.wasPressedThisFrame) return "<Gamepad>/" + b.name;
            return null;
        }
    }
}
