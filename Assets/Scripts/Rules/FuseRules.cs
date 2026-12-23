using System;

namespace PanicOnBoard
{
    /// <summary>
    /// The bomb's fuse once it gets short. Under the final-phase threshold, every pass resets the fuse:
    /// first to the threshold, then a step shorter each pass, never below a minimum delay.
    /// Pure rules, tested in EditMode; the server's Bomb applies them.
    /// </summary>
    public static class FuseRules
    {
        /// <summary>Overtime after a pass: whether it applied, the new fuse, the next overtime value, and the
        /// duration announced to the players.</summary>
        public readonly struct OvertimeResult
        {
            public readonly bool Applied;
            public readonly double Fuse;
            public readonly float NextOvertime;
            public readonly float Announced;

            public OvertimeResult(bool applied, double fuse, float nextOvertime, float announced)
            {
                Applied = applied;
                Fuse = fuse;
                NextOvertime = nextOvertime;
                Announced = announced;
            }

            public static OvertimeResult NotApplied => new OvertimeResult(false, 0, -1f, -1f);
        }

        /// <param name="remaining">Seconds before the explosion when the pass happens.</param>
        /// <param name="overtimeNext">Fuse the next overtime gives, or a negative value before the final phase.</param>
        public static OvertimeResult ApplyOnPass(double remaining, float overtimeNext, float threshold, float step, float minDelay)
        {
            bool inFinalPhase = overtimeNext >= 0f || remaining <= threshold;
            if (!inFinalPhase) return OvertimeResult.NotApplied;

            float next = overtimeNext < 0f ? threshold : overtimeNext;
            return new OvertimeResult(true, Math.Max(next, minDelay), Math.Max(0f, next - step), next);
        }

        /// <summary>The armed bomb is in its final phase (tension music, overtime banner).</summary>
        public static bool InOvertime(bool armed, float overtimeNext, double remaining, float threshold)
        {
            return armed && (overtimeNext >= 0f || remaining <= threshold);
        }
    }
}
