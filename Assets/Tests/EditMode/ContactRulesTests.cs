using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class ContactRulesTests
    {
        const float Range = 1.9f, Margin = 0.6f;

        [Test]
        public void Pass_CountsWhenBothScreensAgree()
        {
            Assert.IsTrue(ContactRules.PassCounts(1.0f, 1.2f, Range, Margin));
        }

        [Test]
        public void Pass_RefusedWhenThePasserSawATargetOutOfRange()
        {
            Assert.IsFalse(ContactRules.PassCounts(2.5f, 1.0f, Range, Margin));
        }

        [Test]
        public void Pass_RefusedWhenTheTargetHasAlreadyFled()
        {
            Assert.IsFalse(ContactRules.PassCounts(1.0f, 2.6f, Range, Margin));
            Assert.IsTrue(ContactRules.PassCounts(1.0f, 2.5f, Range, Margin));
        }

        [Test]
        public void Throw_MissesAClientClearlyOutOfReachOnHisScreen()
        {
            Assert.IsTrue(ContactRules.ThrowHitCounts(1.5f, 0.55f, 0.5f, Margin));
            Assert.IsFalse(ContactRules.ThrowHitCounts(1.8f, 0.55f, 0.5f, Margin));
        }

        [Test]
        public void PickUp_ImmunePlayerCannotTakeItBack_ExceptItsLastHolder()
        {
            Assert.IsTrue(ContactRules.CanPickUp(false, false, false, false));
            Assert.IsFalse(ContactRules.CanPickUp(false, false, true, false));
            Assert.IsTrue(ContactRules.CanPickUp(false, true, true, false));
            Assert.IsTrue(ContactRules.CanPickUp(true, false, true, false));
        }

        [Test]
        public void PickUp_NeverTheThrowerRightAfterTheThrow()
        {
            Assert.IsFalse(ContactRules.CanPickUp(true, true, false, true));
        }

        [Test]
        public void Holder_NeverTheLastVictimWhenSomeoneElseIsLeft()
        {
            CollectionAssert.AreEqual(new ulong[] { 1, 3 }, ContactRules.HolderCandidates(new ulong[] { 1, 2, 3 }, 2, true));
            CollectionAssert.AreEqual(new ulong[] { 1, 2, 3 }, ContactRules.HolderCandidates(new ulong[] { 1, 2, 3 }, 2, false));
            CollectionAssert.AreEqual(new ulong[] { 2 }, ContactRules.HolderCandidates(new ulong[] { 2 }, 2, true));
        }
    }
}
