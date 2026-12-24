using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PanicOnBoard
{
    /// <summary>
    /// The buttons as they are printed on the gamepad in use. The game thinks in Xbox names ("pad_a": the button at the bottom); here they become
    /// B on a Switch gamepad and the cross on a PlayStation one. While playing, the same places do the same things on every gamepad.
    /// In the menus, each one keeps the habits of its console ("pad_ok", "pad_back"): on a Switch gamepad, A on the right confirms and B goes back.
    /// </summary>
    public static class PadStyle
    {
        /// <summary>What the game shows now.</summary>
        public static PadKind Shown { get; private set; }

        // by the place of the button; what is missing is the same on every gamepad (sticks, d-pad)
        static readonly Dictionary<string, string> Switch = new Dictionary<string, string>
        {
            { "pad_a", "switch_b" }, { "pad_b", "switch_a" }, { "pad_x", "switch_y" }, { "pad_y", "switch_x" },
            { "pad_lb", "switch_l" }, { "pad_rb", "switch_r" }, { "pad_lt", "switch_zl" }, { "pad_rt", "switch_zr" },
            { "pad_start", "switch_plus" }, { "pad_select", "switch_minus" }, { "pad_ok", "switch_a" }, { "pad_back", "switch_b" },
        };

        static readonly Dictionary<string, string> PlayStation = new Dictionary<string, string>
        {
            { "pad_a", "ps_cross" }, { "pad_b", "ps_circle" }, { "pad_x", "ps_square" }, { "pad_y", "ps_triangle" },
            { "pad_lb", "ps_l1" }, { "pad_rb", "ps_r1" }, { "pad_lt", "ps_l2" }, { "pad_rt", "ps_r2" }, { "pad_select", "ps_share" },
            { "pad_ok", "ps_cross" }, { "pad_back", "ps_circle" },
        };

        static readonly Dictionary<string, string> Xbox = new Dictionary<string, string> { { "pad_ok", "pad_a" }, { "pad_back", "pad_b" } };

        static readonly Dictionary<string, string> SwitchNames = new Dictionary<string, string>
        {
            { "A", "B" }, { "B", "A" }, { "X", "Y" }, { "Y", "X" }, { "LB", "L" }, { "RB", "R" }, { "LT", "ZL" }, { "RT", "ZR" }, { "Start", "+" }, { "Select", "-" },
        };

        static readonly Dictionary<string, string> PlayStationNames = new Dictionary<string, string>
        {
            { "A", "key.cross" }, { "B", "key.circle" }, { "X", "key.square" }, { "Y", "key.triangle" },
            { "LB", "L1" }, { "RB", "R1" }, { "LT", "L2" }, { "RT", "R2" }, { "Start", "Options" }, { "Select", "Share" },
        };

        /// <summary>Name of an icon on the gamepad in use; the icons of the keyboard and of the mouse stay as they are.</summary>
        public static string Icon(string name)
        {
            var names = Shown == PadKind.Switch ? Switch : Shown == PadKind.PlayStation ? PlayStation : Xbox;
            return name != null && names.TryGetValue(name, out var own) ? own : name;
        }

        /// <summary>Name of a button in a sentence, from its Xbox name ("A").</summary>
        public static string Button(string xbox)
        {
            var names = Shown == PadKind.Switch ? SwitchNames : Shown == PadKind.PlayStation ? PlayStationNames : null;
            return names != null && names.TryGetValue(xbox, out var own) ? Loc.Or(own, own) : xbox;
        }

        /// <summary>Name of the button that confirms in the menus.</summary>
        public static string ConfirmName => Shown == PadKind.Switch ? "A" : Button("A");
        /// <summary>Name of the button that goes back in the menus.</summary>
        public static string BackName => Shown == PadKind.Switch ? "B" : Button("B");

        /// <summary>The button of this gamepad that confirms in the menus: Unity's own menu actions use the same.</summary>
        public static ButtonControl Confirm(Gamepad pad) => KindOf(pad) == PadKind.Switch ? pad.buttonEast : pad.buttonSouth;
        /// <summary>The button of this gamepad that goes back in the menus.</summary>
        public static ButtonControl Back(Gamepad pad) => KindOf(pad) == PadKind.Switch ? pad.buttonSouth : pad.buttonEast;

        public static PadKind KindOf(InputDevice pad) => pad == null ? PadKind.Xbox : PadRules.KindOf(pad.layout, pad.description.manufacturer, pad.description.product);

        static InputDevice _seen;

        /// <summary>Looks at the gamepad in use; true when the buttons to show are no longer the same.</summary>
        /// <param name="only">Local game: the one the open menu belongs to.</param>
        internal static bool Refresh(InputDevice only)
        {
            var kind = Shown;
            if (only is Gamepad) kind = KindOf(only);
            else if (Couch.Active) kind = Common();
            else
            {
                var pad = Gamepad.current;
                if (pad == null || pad == _seen) return false; // unplugged: nothing better to show than its own buttons
                _seen = pad;
                kind = KindOf(pad);
            }
            if (Couch.Active || only != null) _seen = null;
            if (kind == Shown) return false;
            Shown = kind;
            return true;
        }

        /// <summary>Several players on this screen: their buttons when all the gamepads are of the same family, else those of Xbox.</summary>
        static PadKind Common()
        {
            var all = Gamepad.all;
            if (all.Count == 0) return Shown;
            var kind = KindOf(all[0]);
            for (int i = 1; i < all.Count; i++) if (KindOf(all[i]) != kind) return PadKind.Xbox;
            return kind;
        }
    }
}
