using System;

namespace PanicOnBoard
{
    /// <summary>The family of a gamepad: what is printed on its buttons.</summary>
    public enum PadKind { Xbox, Switch, PlayStation }

    /// <summary>Recognises a gamepad from what it says about itself. Pure rules, tested in EditMode.</summary>
    public static class PadRules
    {
        /// <param name="layout">Name of the Input System layout ("SwitchProControllerHID", "DualSenseGamepadHID", "XInputControllerWindows").</param>
        /// <param name="manufacturer">As the device gives it; can be empty.</param>
        /// <param name="product">As the device gives it; can be empty.</param>
        /// <returns>Xbox when nothing says otherwise: also what Steam shows to a game in place of the real gamepad.</returns>
        public static PadKind KindOf(string layout, string manufacturer, string product)
        {
            // only the layout: Unity's menus follow it to know that A, on the right, confirms
            if (Has(layout, "Switch")) return PadKind.Switch;
            if (Has(layout, "DualShock") || Has(layout, "DualSense") || Has(manufacturer, "Sony") || Has(product, "DualShock") || Has(product, "DualSense") || Has(product, "PLAYSTATION"))
                return PadKind.PlayStation;
            return PadKind.Xbox;
        }

        static bool Has(string text, string part) => text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
