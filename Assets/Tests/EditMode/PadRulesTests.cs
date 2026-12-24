using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class PadRulesTests
    {
        [TestCase("SwitchProControllerHID", "Nintendo Co., Ltd.", "Pro Controller", PadKind.Switch)]
        [TestCase("SwitchProControllerHID", "PowerA", "NSW wired controller", PadKind.Switch)]
        [TestCase("Gamepad", "", "Nintendo Switch Pro Controller", PadKind.Xbox)]
        [TestCase("DualShock4GamepadHID", "Sony Interactive Entertainment", "Wireless Controller", PadKind.PlayStation)]
        [TestCase("DualSenseGamepadHID", null, null, PadKind.PlayStation)]
        [TestCase("XInputControllerWindows", "", "", PadKind.Xbox)]
        [TestCase("Gamepad", null, null, PadKind.Xbox)]
        public void KindOf_FromWhatTheGamepadSays(string layout, string manufacturer, string product, PadKind expected)
        {
            Assert.AreEqual(expected, PadRules.KindOf(layout, manufacturer, product));
        }
    }
}
