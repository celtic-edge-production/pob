using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;

namespace PanicOnBoard
{
    /// <summary>
    /// Wired gamepads made for the Switch by other brands. Unity knows some of them; the others are seen as a plain joystick, whose buttons
    /// are not those of a gamepad. They all speak the same way, so they are declared here like the ones Unity knows.
    /// A gamepad that is already plugged in changes at once.
    /// </summary>
    static class PadSupport
    {
        const string Layout = "SwitchProControllerHID";
        const int PowerA = 0x20d6, Pdp = 0x0e6f;

        // the models listed by SDL (controller_list.h, "SwitchInputOnlyController") that Unity does not have
        static readonly (int vendor, int product)[] Models =
        {
            (PowerA, 0xa711), // Wired Controller, Wired Controller Plus, GameCube style
            (PowerA, 0xa713), // Super Mario
            (PowerA, 0xa718), // Nano
            (Pdp, 0x018b),    // Afterglow Wave
        };

// Unity itself leaves several of these gamepads out on a Mac, where they cause trouble
#if !(UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX)
        // In the editor, as soon as the scripts are loaded and not only when playing: Unity makes the gamepads again each time it loads the scripts.
        // Without this it takes this one for a joystick but keeps the settings of a Switch gamepad, and every update of the input fails (InvalidCastException).
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Declare()
        {
            foreach (var (vendor, product) in Models)
                InputSystem.RegisterLayoutMatcher(Layout, Hid(vendor).WithCapability("productId", product));
            // any other PowerA gamepad that calls itself "NSW" (Nintendo Switch)
            InputSystem.RegisterLayoutMatcher(Layout, Hid(PowerA).WithProduct(".*NSW.*"));
        }
#endif

        static InputDeviceMatcher Hid(int vendor) => new InputDeviceMatcher().WithInterface("HID").WithCapability("vendorId", vendor);
    }
}
