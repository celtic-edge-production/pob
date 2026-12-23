using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;

namespace PanicOnBoard
{
    /// <summary>End of game: results, ranks (ties share a rank) and titles.</summary>
    public partial class GameManager
    {
        ResultEntry[] BuildResults()
        {
            var ps = Players.OrderByDescending(p => p.Score.Value).ToList();
            var entries = new ResultEntry[ps.Count];
            var ranks = ScoreRules.CompetitionRanks(ps.Select(p => p.Score.Value).ToList());
            for (int i = 0; i < ps.Count; i++)
            {
                int rank = ranks[i];
                var s = ps[i].Stats;
                entries[i] = new ResultEntry
                {
                    clientId = ps[i].PlayerId,
                    score = ps[i].Score.Value,
                    rank = rank,
                    passes = s.passes,
                    throwHits = s.throwHits,
                    trapKills = s.trapKills,
                    bombDeaths = s.bombDeaths
                };
            }
            if (ps.Count > 1)
            {
                GiveAward(entries, ps, Award.HotPotato, p => p.Stats.passes);
                GiveAward(entries, ps, Award.Sniper, p => p.Stats.throwHits);
                GiveAward(entries, ps, Award.Architect, p => p.Stats.trapKills);
                GiveAward(entries, ps, Award.Kamikaze, p => p.Stats.bombDeaths);
                GiveAward(entries, ps, Award.Collector, p => p.Stats.potions);
                GiveAward(entries, ps, Award.Untouchable, p => -p.Stats.heartsLost, allowZero: true);
            }
            return entries;
        }

        // entries and ps are in the same order (BuildResults).
        static void GiveAward(ResultEntry[] entries, List<PlayerState> ps, Award award, Func<PlayerState, int> metric, bool allowZero = false)
        {
            var winners = ScoreRules.TitleWinners(ps.Select(metric).ToList(), allowZero);
            for (int i = 0; i < entries.Length; i++)
                if (winners[i]) entries[i].awards |= 1 << (int)award;
        }

        public static string AwardName(Award a)
        {
            switch (a)
            {
                case Award.HotPotato: return Loc.T("award.hotPotato");
                case Award.Sniper: return Loc.T("award.sniper");
                case Award.Architect: return Loc.T("award.architect");
                case Award.Kamikaze: return Loc.T("award.kamikaze");
                case Award.Untouchable: return Loc.T("award.untouchable");
                case Award.Collector: return Loc.T("award.collector");
                default: return a.ToString();
            }
        }

        public static string AwardDescription(Award a)
        {
            switch (a)
            {
                case Award.HotPotato: return Loc.T("award.hotPotato.desc");
                case Award.Sniper: return Loc.T("award.sniper.desc");
                case Award.Architect: return Loc.T("award.architect.desc");
                case Award.Kamikaze: return Loc.T("award.kamikaze.desc");
                case Award.Untouchable: return Loc.T("award.untouchable.desc");
                case Award.Collector: return Loc.T("award.collector.desc");
                default: return "";
            }
        }


        [Rpc(SendTo.ClientsAndHost)]
        void ResultsRpc(ResultEntry[] results)
        {
            LastResults = results;
            ResultsReceived?.Invoke(results);
        }
    }
}
