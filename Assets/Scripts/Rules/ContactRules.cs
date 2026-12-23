using System.Collections.Generic;

namespace PanicOnBoard
{
    /// <summary>
    /// Who gets the bomb on a contact, a throw or a pick-up, and who may start a round with it.
    /// Distances are computed by the caller (the server, with its position history). Pure rules,
    /// tested in EditMode.
    /// </summary>
    public static class ContactRules
    {
        /// <summary>
        /// A pass on contact counts when both screens roughly agree: the target was within range on the
        /// passer's screen, and is not beyond range + flee margin now (advantage to whoever flees).
        /// </summary>
        public static bool PassCounts(float distanceSeenByPasser, float distanceNow, float range, float fleeMargin)
        {
            return distanceSeenByPasser <= range && distanceNow <= range + fleeMargin;
        }

        /// <summary>A thrown bomb misses a client who is clearly out of its reach on his own screen.</summary>
        public static bool ThrowHitCounts(float distanceOnOwnScreen, float hitRadius, float bodyRadius, float fleeMargin)
        {
            return distanceOnOwnScreen <= hitRadius + bodyRadius + fleeMargin;
        }

        /// <summary>
        /// A loose bomb is picked up by the first player on it, except one still immune after passing it
        /// (unless he was its last holder) and its thrower just after the throw. Anyone in practice.
        /// </summary>
        public static bool CanPickUp(bool practice, bool isLastHolder, bool isImmune, bool isThrowerTooSoon)
        {
            if (isThrowerTooSoon) return false;
            return practice || isLastHolder || !isImmune;
        }

        /// <summary>Who may start a round with the bomb: everyone but the last victim, if anyone else is left.</summary>
        public static List<ulong> HolderCandidates(IReadOnlyList<ulong> players, ulong lastVictim, bool excludeLastVictim)
        {
            var pool = new List<ulong>();
            foreach (ulong id in players)
                if (!(excludeLastVictim && id == lastVictim)) pool.Add(id);
            return pool.Count > 0 ? pool : new List<ulong>(players);
        }
    }
}
