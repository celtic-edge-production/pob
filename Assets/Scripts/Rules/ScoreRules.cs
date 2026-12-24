using System;
using System.Collections.Generic;

namespace PanicOnBoard
{
    /// <summary>
    /// Scores, end of the game, ranking, titles and XP. Pure rules, tested in EditMode; GameManager and the
    /// results screen apply them.
    /// </summary>
    public static class ScoreRules
    {
        /// <summary>The game ends as soon as one player has no points left.</summary>
        public static bool IsGameOver(IEnumerable<int> scores)
        {
            foreach (int score in scores)
                if (score <= 0) return true;
            return false;
        }

        /// <summary>Can one lost bomb leave this player without any points? The round about to start may then be the last one.</summary>
        public static bool OneBombFromTheEnd(int score, int bombPenalty) => score > 0 && score <= bombPenalty;

        /// <summary>
        /// Ranks of scores sorted from best to worst, ties sharing a rank and the next rank skipping
        /// (competition ranking): 50, 30, 30, 10 → 1, 2, 2, 4.
        /// </summary>
        public static int[] CompetitionRanks(IReadOnlyList<int> scoresBestFirst)
        {
            var ranks = new int[scoresBestFirst.Count];
            for (int i = 0; i < ranks.Length; i++)
                ranks[i] = i > 0 && scoresBestFirst[i] == scoresBestFirst[i - 1] ? ranks[i - 1] : i + 1;
            return ranks;
        }

        /// <summary>
        /// Who gets a title for a metric (passes, trap kills...): every player with the best value. Nobody
        /// when everyone ties, or when the best is 0 or less and <paramref name="allowZero"/> is false.
        /// </summary>
        public static bool[] TitleWinners(IReadOnlyList<int> metric, bool allowZero)
        {
            var winners = new bool[metric.Count];
            if (metric.Count == 0) return winners;

            int best = int.MinValue;
            foreach (int value in metric) best = Math.Max(best, value);
            if (!allowZero && best <= 0) return winners;

            int count = 0;
            for (int i = 0; i < metric.Count; i++)
                if (metric[i] == best) { winners[i] = true; count++; }

            if (count == metric.Count) Array.Clear(winners, 0, winners.Length);
            return winners;
        }

        public readonly struct XpRewards
        {
            public readonly int Participation, Win, PerPass, PerTrapKill, PerTitle;

            public XpRewards(int participation, int win, int perPass, int perTrapKill, int perTitle)
            {
                Participation = participation;
                Win = win;
                PerPass = perPass;
                PerTrapKill = perTrapKill;
                PerTitle = perTitle;
            }
        }

        /// <summary>XP a player earns for a game.</summary>
        public static int XpForGame(int rank, int passes, int trapKills, int titles, XpRewards xp)
        {
            return xp.Participation + (rank == 1 ? xp.Win : 0) + passes * xp.PerPass + trapKills * xp.PerTrapKill + titles * xp.PerTitle;
        }

        /// <summary>Number of titles in a results bit mask.</summary>
        public static int TitleCount(int titlesMask)
        {
            int count = 0;
            for (int bits = titlesMask; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }
}
