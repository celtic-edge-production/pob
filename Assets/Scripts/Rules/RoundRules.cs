using System;

namespace PanicOnBoard
{
    /// <summary>Points at the end of an Infection round.</summary>
    public static class InfectionRules
    {
        /// <summary>What each bomb loses when the fuse is out: the more survivors left, the more (at least one survivor's worth).</summary>
        public static int BomberPenalty(int perSurvivor, int survivors) => perSurvivor * Math.Max(1, survivors);

        /// <summary>Bonus of the lone survivor (none if several survived, or nobody).</summary>
        public static int LoneSurvivorBonus(int survivors, int reward) => survivors == 1 && reward > 0 ? reward : 0;
    }

    /// <summary>Gold coins carried during a round.</summary>
    public static class CoinRules
    {
        /// <summary>A carried coin pays at the end of the round if its carrier is alive (and not a bomb in Infection mode).</summary>
        public static bool CashesIn(bool carrierAlive, bool infectionMode, bool carrierInfected)
            => carrierAlive && !(infectionMode && carrierInfected);

        public static int Payout(int coins, int reward) => coins * reward;
    }

    /// <summary>The explosion's blast around a bomb.</summary>
    public static class BlastRules
    {
        /// <summary>A bystander pays the blast penalty if he stands within the explosion radius (and the penalty is on).</summary>
        public static bool Splashed(float distance, float radius, int penalty) => penalty > 0 && distance <= radius;
    }
}
