using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PirateBomb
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
    /// on the gamepad per action. The defaults live here, and <see cref="GameInput"/> builds its actions from them.
    /// Some actions also have extra default keys (J and F also throw): once the player changes that action's key,
    /// only the chosen key remains, so what the Options show is exactly what works.
    /// Custom keys are saved in the profile. Keyboard keys are physical (the W key is Z on AZERTY); the names and
    /// icons shown follow the player's keyboard layout.
    /// </summary>
    public static class InputBindings
    {
        public enum Device { Keyboard, Gamepad }

        public sealed class Entry
        {
            public string id, label, action;
            /// <summary>Part of the movement composite (Up, Down, Left, Right), keyboard only; null for a button.</summary>
            public string part;
            public string keyboard, gamepad;
            public string[] keyboardExtras = new string[0], gamepadExtras = new string[0];
            /// <summary>Actions of the same group are used at the same moment, so they cannot share a key.</summary>
            public int group;
        }

        const int Play = 0, Build = 1;

        public static readonly Entry[] Entries =
        {
            new Entry { id = "left", label = "Gauche", action = "Move", part = "Left", keyboard = "<Keyboard>/a" },
            new Entry { id = "right", label = "Droite", action = "Move", part = "Right", keyboard = "<Keyboard>/d" },
            new Entry { id = "up", label = "Haut (viser)", action = "Move", part = "Up", keyboard = "<Keyboard>/w" },
            new Entry { id = "down", label = "Bas (traverser)", action = "Move", part = "Down", keyboard = "<Keyboard>/s" },
            new Entry { id = "jump", label = "Sauter", action = "Jump", keyboard = "<Keyboard>/space", gamepad = "<Gamepad>/buttonSouth" },
            new Entry { id = "dash", label = "Dash", action = "Dash", keyboard = "<Keyboard>/leftShift", gamepad = "<Gamepad>/buttonEast", gamepadExtras = new[] { "<Gamepad>/rightShoulder" } },
            new Entry { id = "throw", label = "Lancer (maintenir)", action = "Throw", keyboard = "<Mouse>/leftButton", keyboardExtras = new[] { "<Keyboard>/j", "<Keyboard>/f" }, gamepad = "<Gamepad>/rightTrigger" },
            new Entry { id = "punch", label = "Frapper", action = "Punch", keyboard = "<Mouse>/rightButton", keyboardExtras = new[] { "<Keyboard>/k", "<Keyboard>/e" }, gamepad = "<Gamepad>/buttonWest" },
            new Entry { id = "taunt", label = "Provoquer", action = "Taunt", keyboard = "<Keyboard>/t", gamepad = "<Gamepad>/buttonNorth" },
            new Entry { id = "dance", label = "Danser", action = "Dance", keyboard = "<Keyboard>/b", gamepad = "<Gamepad>/rightStickPress" },
            new Entry { id = "spotlight", label = "Me repérer", action = "Spotlight", keyboard = "<Keyboard>/tab", gamepad = "<Gamepad>/leftStickPress" },
            new Entry { id = "rotate", label = "Tourner un objet", action = "Rotate", group = Build, keyboard = "<Keyboard>/r", keyboardExtras = new[] { "<Mouse>/rightButton" }, gamepad = "<Gamepad>/rightShoulder", gamepadExtras = new[] { "<Gamepad>/buttonNorth" } },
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
        public static string[] DefaultExtras(Entry e, Device d) => d == Device.Keyboard ? e.keyboardExtras : e.gamepadExtras;

        /// <summary>Main key in use (custom or default); null if the action has none on this device.</summary>
        public static string Current(Entry e, Device d) => Custom(e, d) ?? Default(e, d);

        /// <summary>Every key that triggers the action on this device: the main one, plus the extras while it is not changed.</summary>
        public static List<string> Active(Entry e, Device d)
        {
            var list = new List<string>();
            string main = Current(e, d);
            if (main != null) list.Add(main);
            if (Custom(e, d) == null) list.AddRange(DefaultExtras(e, d));
            return list;
        }

        /// <summary>
        /// Gives <paramref name="path"/> to the action. An action of the same group that used it gets this action's
        /// previous key (swap). Returns a message to show when refused, null when done.
        /// </summary>
        public static string Assign(Entry e, Device d, string path)
        {
            if (string.IsNullOrEmpty(path)) return "Touche inconnue";
            if (Reserved.Contains(path)) return "« " + Name(path) + " » est réservée (menus, salon ou déplacement)";
            if (e.part != null && DeviceOf(path) != Device.Keyboard) return "Clavier seulement";
            string previous = Current(e, d);
            if (previous == path) { Set(e, d, path); Done(); return null; }
            foreach (var other in Entries)
            {
                if (other == e || other.group != e.group) continue;
                if (Current(other, d) == path)
                {
                    if (previous == null) return "« " + Name(path) + " » sert déjà à « " + other.label + " »";
                    Set(other, d, previous); // swap
                }
                else if (Custom(other, d) == null && Array.IndexOf(DefaultExtras(other, d), path) >= 0)
                    Set(other, d, Current(other, d)); // keep its main key, drop its extra keys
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

        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "<Keyboard>/space", "Espace" }, { "<Keyboard>/enter", "Entrée" }, { "<Keyboard>/tab", "Tab" }, { "<Keyboard>/escape", "Échap" },
            { "<Keyboard>/leftShift", "Maj" }, { "<Keyboard>/rightShift", "Maj droite" }, { "<Keyboard>/leftCtrl", "Ctrl" }, { "<Keyboard>/rightCtrl", "Ctrl droit" },
            { "<Keyboard>/leftAlt", "Alt" }, { "<Keyboard>/rightAlt", "Alt Gr" }, { "<Keyboard>/backspace", "Retour arrière" }, { "<Keyboard>/capsLock", "Verr. maj" },
            { "<Keyboard>/upArrow", "Flèche haut" }, { "<Keyboard>/downArrow", "Flèche bas" }, { "<Keyboard>/leftArrow", "Flèche gauche" }, { "<Keyboard>/rightArrow", "Flèche droite" },
            { "<Mouse>/leftButton", "Clic gauche" }, { "<Mouse>/rightButton", "Clic droit" }, { "<Mouse>/middleButton", "Clic molette" },
            { "<Mouse>/forwardButton", "Souris avant" }, { "<Mouse>/backButton", "Souris arrière" },
            { "<Gamepad>/buttonSouth", "A" }, { "<Gamepad>/buttonEast", "B" }, { "<Gamepad>/buttonWest", "X" }, { "<Gamepad>/buttonNorth", "Y" },
            { "<Gamepad>/leftShoulder", "LB" }, { "<Gamepad>/rightShoulder", "RB" }, { "<Gamepad>/leftTrigger", "LT" }, { "<Gamepad>/rightTrigger", "RT" },
            { "<Gamepad>/leftStickPress", "Stick gauche (clic)" }, { "<Gamepad>/rightStickPress", "Stick droit (clic)" },
            { "<Gamepad>/start", "Start" }, { "<Gamepad>/select", "Select" },
        };

        /// <summary>Name of a key or button for the player, in French.</summary>
        public static string Name(string path)
        {
            if (string.IsNullOrEmpty(path)) return "-";
            if (Names.TryGetValue(path, out var n)) return n;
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

        /// <summary>The keys of an action as a prompt, for each device (all the keys that work).</summary>
        public static PromptBar.Prompt Prompt(string id, string label)
        {
            var e = Find(id);
            if (e == null) return new PromptBar.Prompt("", "", label);
            return new PromptBar.Prompt(Icons(e, Device.Keyboard), Icons(e, Device.Gamepad), label);
        }

        static string Icons(Entry e, Device d)
        {
            var names = new List<string>();
            foreach (var k in Active(e, d)) names.Add(Icon(k));
            return string.Join(" ", names);
        }

        /// <summary>Key names of an action for the device in use ("Espace", "A"), for the help texts.</summary>
        public static string Keys(string id)
        {
            var e = Find(id);
            if (e == null) return "?";
            var d = MenuFocus.UsingGamepad ? Device.Gamepad : Device.Keyboard;
            var keys = Active(e, d);
            if (keys.Count == 0) return "?";
            var names = new List<string>();
            foreach (var k in keys) names.Add(Name(k));
            return string.Join(" / ", names);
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
