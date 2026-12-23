using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class FuseRulesTests
    {
        const float Threshold = 10f, Step = 2f, MinDelay = 0.45f;

        [Test]
        public void PassBeforeTheFinalPhase_DoesNotTouchTheFuse()
        {
            var r = FuseRules.ApplyOnPass(25.0, -1f, Threshold, Step, MinDelay);
            Assert.IsFalse(r.Applied);
        }

        [Test]
        public void FirstPassInTheFinalPhase_ResetsToTheThreshold()
        {
            var r = FuseRules.ApplyOnPass(4.0, -1f, Threshold, Step, MinDelay);
            Assert.IsTrue(r.Applied);
            Assert.AreEqual(10.0, r.Fuse, 1e-6);
            Assert.AreEqual(8f, r.NextOvertime, 1e-6);
            Assert.AreEqual(10f, r.Announced, 1e-6);
        }

        [Test]
        public void PassExactlyAtTheThreshold_StartsTheFinalPhase()
        {
            Assert.IsTrue(FuseRules.ApplyOnPass(10.0, -1f, Threshold, Step, MinDelay).Applied);
        }

        [Test]
        public void LaterPasses_GiveAStepLessEachTime_EvenWithTimeLeft()
        {
            var r = FuseRules.ApplyOnPass(7.5, 8f, Threshold, Step, MinDelay);
            Assert.AreEqual(8.0, r.Fuse, 1e-6);
            Assert.AreEqual(6f, r.NextOvertime, 1e-6);
        }

        [Test]
        public void TheFuseNeverGoesBelowTheMinimumDelay()
        {
            var r = FuseRules.ApplyOnPass(1.0, 0f, Threshold, Step, MinDelay);
            Assert.AreEqual(0.45, r.Fuse, 1e-6);
            Assert.AreEqual(0f, r.NextOvertime, 1e-6);
            Assert.AreEqual(0f, r.Announced, 1e-6);
        }

        [Test]
        public void TheSequenceGoesTenEightSixFourTwoThenMinimum()
        {
            float next = -1f;
            double[] expected = { 10, 8, 6, 4, 2, 0.45, 0.45 };
            foreach (double fuse in expected)
            {
                var r = FuseRules.ApplyOnPass(1.0, next, Threshold, Step, MinDelay);
                Assert.AreEqual(fuse, r.Fuse, 1e-6);
                next = r.NextOvertime;
            }
        }

        [Test]
        public void InOvertime_OnlyWhenArmedAndShort()
        {
            Assert.IsFalse(FuseRules.InOvertime(false, -1f, 3.0, Threshold));
            Assert.IsFalse(FuseRules.InOvertime(true, -1f, 25.0, Threshold));
            Assert.IsTrue(FuseRules.InOvertime(true, -1f, 9.0, Threshold));
            Assert.IsTrue(FuseRules.InOvertime(true, 6f, 25.0, Threshold));
        }
    }
}
