using System;
using System.Collections.Generic;
using System.Linq;

namespace PanicOnBoard
{
    /// <summary>
    /// What a player does and the achievements count. The server sees it and tells the player's own machine (<see cref="PlayerState.ServerFeat"/>).
    /// Saved by position in the profile: add at the end, never in the middle.
    /// </summary>
    public enum Feat : byte
    {
        Pass, ThrowHit, LastSecond, SentBack, Explosion, TrapKill, TrapKillsInGame, Placed, Demolished, OwnTrap, Drowned,
        WhaleFed, Coin, Potion, Untouched, LoneSurvivor, InfectedInGame,
    }

    /// <summary>
    /// The game's own achievements: who counts, when one is won, and where it is kept (the profile). Only what this player does himself counts,
    /// against bots as well as people. Stores (Steam, Epic) are to be plugged on <see cref="Unlocked"/>, and brought up to date with <see cref="Won"/>.
    /// The names and descriptions are the texts "achv.id" and "achv.id.desc", the icons Resources/Menu/Succes/id,
    /// the medals of the page Resources/Menu/Succes/Medailles/id (won, then not won, side by side).
    /// </summary>
    public static class Achievements
    {
        public class Achievement
        {
            public string id;
            public int goal;
            /// <summary>Neither its name nor what to do is shown before it is won.</summary>
            public bool secret;
            internal Func<ProfileData, int> count;

            public string Name => Loc.T("achv." + id);
            public string Description => Loc.T("achv." + id + ".desc", goal);
            public int Progress => Math.Min(goal, count(Profile.Data));
            public bool IsWon => Profile.Data.achievements.Exists(a => a.id == id);
            /// <summary>The day it was won, "2026-12-23" (null if it is not).</summary>
            public string Date => Profile.Data.achievements.Find(a => a.id == id)?.date;
        }

        public static readonly Achievement[] All =
        {
            // the first steps
            Make("deckhand", 1, p => p.gamesPlayed),
            Make("firstBoom", 1, Feat.Explosion),
            Make("deckKing", 1, p => p.wins),
            // the bomb
            Make("hotPotato", 100, Feat.Pass),
            Make("sharpshooter", 50, Feat.ThrowHit),
            Make("lastSecond", 1, Feat.LastSecond),
            Make("sentBack", 1, Feat.SentBack),
            Make("juggler", 10, Feat.SentBack),
            Make("hothead", 50, Feat.Explosion),
            // traps and building
            Make("trapper", 25, Feat.TrapKill),
            Make("chaos", 5, Feat.TrapKillsInGame),
            Make("builder", 100, Feat.Placed),
            Make("demolition", 8, Feat.Demolished),
            Make("ownTrap", 1, Feat.OwnTrap, true),
            // items
            Make("gulp", 1, Feat.WhaleFed),
            Make("treasure", 50, Feat.Coin),
            Make("bottomsUp", 30, Feat.Potion),
            Make("bath", 10, Feat.Drowned, true),
            // feats
            Make("seaDog", 20, p => p.wins),
            Make("untouchable", 1, Feat.Untouched),
            Make("worldTour", 3, p => Bits(p.mapsWon)),
            Make("wardrobe", 12, p => p.level),
            // Infection mode
            Make("lastStanding", 1, Feat.LoneSurvivor),
            Make("epidemic", 5, Feat.InfectedInGame),
            // together
            Make("allAboard", 1, p => p.fullGames),
            Make("couchNight", 1, p => p.couchGames),
        };

        /// <summary>One has just been won, on this machine.</summary>
        public static event Action<Achievement> Unlocked;

        public static IEnumerable<Achievement> Won => All.Where(a => a.IsWon);

        static Achievement Make(string id, int goal, Func<ProfileData, int> count, bool secret = false)
            => new Achievement { id = id, goal = goal, count = count, secret = secret };

        static Achievement Make(string id, int goal, Feat feat, bool secret = false) => Make(id, goal, p => p.feats[(int)feat], secret);

        /// <summary>These keep the best of a game; the others add up.</summary>
        static bool KeepsBest(Feat f) => f == Feat.TrapKillsInGame || f == Feat.Demolished || f == Feat.InfectedInGame;

        static int Bits(int mask)
        {
            int n = 0;
            for (; mask != 0; mask &= mask - 1) n++;
            return n;
        }

        /// <summary>Makes the profile ready (called when it is loaded).</summary>
        internal static void Prepare(ProfileData p)
        {
            int size = Enum.GetValues(typeof(Feat)).Length;
            if (p.achievements == null) p.achievements = new List<WonAchievement>();
            if (p.feats != null && p.feats.Length >= size) return;
            bool first = p.feats == null || p.feats.Length == 0;
            Array.Resize(ref p.feats, size);
            if (!first) return;
            // what was already counted before the achievements
            p.feats[(int)Feat.Pass] = p.totalPasses;
            p.feats[(int)Feat.TrapKill] = p.totalTrapKills;
            p.feats[(int)Feat.Explosion] = p.totalBombDeaths;
        }

        /// <summary>At start-up: what the profile already deserves is given without a word.</summary>
        public static void CatchUp() => Check(false);

        /// <summary>This player has just done this.</summary>
        public static void Count(Feat feat, int n)
        {
            var feats = Profile.Data.feats;
            int i = (int)feat;
            feats[i] = KeepsBest(feat) ? Math.Max(feats[i], n) : Math.Max(0, feats[i] + n);
            _unsaved = true;
            Check(true);
        }

        /// <summary>A game is over, the profile's games, wins and level are up to date.</summary>
        /// <param name="players">Everybody, bots included.</param>
        /// <param name="here">Real players in front of this screen.</param>
        public static void GameEnded(bool won, int map, int players, int here)
        {
            var p = Profile.Data;
            if (won) p.mapsWon |= 1 << map;
            if (players >= GameDatabase.Config.maxPlayers) p.fullGames++;
            if (here > 1) p.couchGames++;
            _unsaved = true;
            Check(true);
            Save();
        }

        static void Check(bool tell)
        {
            var p = Profile.Data;
            bool won = false;
            foreach (var a in All)
            {
                if (a.count(p) < a.goal || a.IsWon) continue;
                p.achievements.Add(new WonAchievement { id = a.id, date = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });
                _unsaved = true;
                won = true;
                if (tell) Unlocked?.Invoke(a);
            }
            if (won) Save();
        }

        static bool _unsaved;

        /// <summary>Writes the profile if something was counted: when one is won and at the end of a game, not at each pass.</summary>
        public static void Save()
        {
            if (!_unsaved) return;
            _unsaved = false;
            Profile.Save();
        }
    }
}
