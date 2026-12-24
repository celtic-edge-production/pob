using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class ScoreRulesTests
    {
        [Test]
        public void GameOver_AsSoonAsOnePlayerHasNoPointsLeft()
        {
            Assert.IsFalse(ScoreRules.IsGameOver(new[] { 100, 40, 10 }));
            Assert.IsTrue(ScoreRules.IsGameOver(new[] { 100, 0, 10 }));
            Assert.IsTrue(ScoreRules.IsGameOver(new[] { 100, -10 }));
            Assert.IsFalse(ScoreRules.IsGameOver(new int[0]));
        }

        [Test]
        public void OneBombFromTheEnd_WhenALostBombWouldEndTheGame()
        {
            Assert.IsTrue(ScoreRules.OneBombFromTheEnd(20, 20));
            Assert.IsTrue(ScoreRules.OneBombFromTheEnd(10, 20));
            Assert.IsFalse(ScoreRules.OneBombFromTheEnd(30, 20));
            Assert.IsFalse(ScoreRules.OneBombFromTheEnd(0, 20));
        }

        [Test]
        public void Ranks_TiesShareARankAndTheNextOneSkips()
        {
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 4 }, ScoreRules.CompetitionRanks(new[] { 50, 30, 30, 10 }));
            CollectionAssert.AreEqual(new[] { 1, 1, 3 }, ScoreRules.CompetitionRanks(new[] { 20, 20, 5 }));
            CollectionAssert.AreEqual(new[] { 1 }, ScoreRules.CompetitionRanks(new[] { 0 }));
        }

        [Test]
        public void Title_GoesToEveryPlayerWithTheBestValue()
        {
            CollectionAssert.AreEqual(new[] { false, true, true }, ScoreRules.TitleWinners(new[] { 2, 5, 5 }, false));
        }

        [Test]
        public void Title_NobodyWhenEveryoneTies()
        {
            CollectionAssert.AreEqual(new[] { false, false }, ScoreRules.TitleWinners(new[] { 3, 3 }, false));
        }

        [Test]
        public void Title_NobodyWhenTheBestIsZero_UnlessZeroIsAllowed()
        {
            CollectionAssert.AreEqual(new[] { false, false }, ScoreRules.TitleWinners(new[] { 0, -2 }, false));
            // "Untouchable": the fewest hearts lost, measured as -heartsLost
            CollectionAssert.AreEqual(new[] { true, false }, ScoreRules.TitleWinners(new[] { 0, -2 }, true));
        }

        [Test]
        public void Xp_AddsEveryReward()
        {
            var xp = new ScoreRules.XpRewards(50, 100, 4, 15, 25);
            Assert.AreEqual(50 + 100 + 3 * 4 + 2 * 15 + 1 * 25, ScoreRules.XpForGame(1, 3, 2, 1, xp));
            Assert.AreEqual(50, ScoreRules.XpForGame(2, 0, 0, 0, xp));
        }

        [Test]
        public void TitleCount_CountsTheBits()
        {
            Assert.AreEqual(0, ScoreRules.TitleCount(0));
            Assert.AreEqual(3, ScoreRules.TitleCount(0b101001));
        }
    }
}
