using System;

namespace PanicOnBoard
{
    /// <summary>Player levels: level n to n+1 costs 120 + 60 × (n − 1) XP, up to level 99.</summary>
    public static class ProgressionRules
    {
        public const int MaxLevel = 99;

        /// <summary>Total XP needed to reach <paramref name="level"/> (0 for level 1).</summary>
        public static int XpForLevel(int level)
        {
            int total = 0;
            for (int l = 1; l < level; l++) total += 120 + 60 * (l - 1);
            return total;
        }

        public static int LevelForXp(int xp)
        {
            int level = 1;
            while (level < MaxLevel && xp >= XpForLevel(level + 1)) level++;
            return level;
        }

        /// <summary>Progress towards the next level, 0 to 1.</summary>
        public static float LevelProgress(int xp)
        {
            int level = LevelForXp(xp);
            int from = XpForLevel(level), to = XpForLevel(level + 1);
            float progress = (xp - from) / (float)Math.Max(1, to - from);
            return Math.Min(1f, Math.Max(0f, progress));
        }
    }
}
