using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class RoundRulesTests
    {
        [Test]
        public void BomberPenaltyGrowsWithSurvivors()
        {
            Assert.AreEqual(10, InfectionRules.BomberPenalty(10, 1));
            Assert.AreEqual(30, InfectionRules.BomberPenalty(10, 3));
        }

        [Test]
        public void BombersLoseAtLeastOneSurvivorsWorth()
        {
            Assert.AreEqual(10, InfectionRules.BomberPenalty(10, 0));
        }

        [Test]
        public void OnlyALoneSurvivorGetsTheBonus()
        {
            Assert.AreEqual(25, InfectionRules.LoneSurvivorBonus(1, 25));
            Assert.AreEqual(0, InfectionRules.LoneSurvivorBonus(2, 25));
            Assert.AreEqual(0, InfectionRules.LoneSurvivorBonus(0, 25));
            Assert.AreEqual(0, InfectionRules.LoneSurvivorBonus(1, 0));
        }

        [Test]
        public void CoinsPayOnlyToLivingNonBombCarriers()
        {
            Assert.IsTrue(CoinRules.CashesIn(true, false, false));
            Assert.IsFalse(CoinRules.CashesIn(false, false, false));
            Assert.IsTrue(CoinRules.CashesIn(true, false, true)); // "infected" means nothing in classic mode
            Assert.IsFalse(CoinRules.CashesIn(true, true, true));
            Assert.AreEqual(15, CoinRules.Payout(3, 5));
        }

        [Test]
        public void BlastReachesOnlyWithinTheRadius()
        {
            Assert.IsTrue(BlastRules.Splashed(2f, 2.5f, 10));
            Assert.IsTrue(BlastRules.Splashed(2.5f, 2.5f, 10));
            Assert.IsFalse(BlastRules.Splashed(2.6f, 2.5f, 10));
            Assert.IsFalse(BlastRules.Splashed(1f, 2.5f, 0));
        }
    }
}
