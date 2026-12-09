using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;

namespace PirateBomb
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
                case Award.HotPotato: return "Patate chaude";
                case Award.Sniper: return "Tireur d'élite";
                case Award.Architect: return "Architecte du chaos";
                case Award.Kamikaze: return "Kamikaze";
                case Award.Untouchable: return "Intouchable";
                case Award.Collector: return "Alchimiste";
                default: return a.ToString();
            }
        }

        public static string AwardDescription(Award a)
        {
            switch (a)
            {
                case Award.HotPotato: return "le plus de passes";
                case Award.Sniper: return "le plus de lancers réussis";
                case Award.Architect: return "le plus d'éliminations par piège";
                case Award.Kamikaze: return "a explosé le plus souvent";
                case Award.Untouchable: return "le moins de cœurs perdus";
                case Award.Collector: return "le plus de potions bues";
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
