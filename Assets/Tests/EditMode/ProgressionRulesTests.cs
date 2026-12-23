using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class ProgressionRulesTests
    {
        [Test]
        public void XpForLevel_FollowsTheCurve()
        {
            Assert.AreEqual(0, ProgressionRules.XpForLevel(1));
            Assert.AreEqual(120, ProgressionRules.XpForLevel(2));
            Assert.AreEqual(120 + 180, ProgressionRules.XpForLevel(3));
            Assert.AreEqual(120 + 180 + 240, ProgressionRules.XpForLevel(4));
        }

        [Test]
        public void LevelForXp_ChangesExactlyAtEachThreshold()
        {
            Assert.AreEqual(1, ProgressionRules.LevelForXp(0));
            Assert.AreEqual(1, ProgressionRules.LevelForXp(119));
            Assert.AreEqual(2, ProgressionRules.LevelForXp(120));
            Assert.AreEqual(3, ProgressionRules.LevelForXp(300));
        }

        [Test]
        public void LevelForXp_StopsAtTheMaximum()
        {
            Assert.AreEqual(ProgressionRules.MaxLevel, ProgressionRules.LevelForXp(int.MaxValue / 2));
        }

        [Test]
        public void LevelProgress_GoesFromZeroToOneWithinALevel()
        {
            Assert.AreEqual(0f, ProgressionRules.LevelProgress(120), 1e-5);
            Assert.AreEqual(0.5f, ProgressionRules.LevelProgress(210), 1e-5);
        }
    }
}
