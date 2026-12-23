using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Persistent local profile: name, skin, XP, unlocks, career stats.</summary>
    [Serializable]
    public class ProfileData
    {
        public string playerName = "";
        public int skin;
        public int variant;
        public int xp;
        public int level = 1;
        public int gamesPlayed;
        public int wins;
        // counted before the achievements: read once, to start their counters (Achievements.Prepare)
        public int totalPasses;
        public int totalTrapKills;
        public int totalBombDeaths;
        /// <summary>What the achievements count, by <see cref="Feat"/>.</summary>
        public int[] feats = new int[0];
        public List<WonAchievement> achievements = new List<WonAchievement>();
        /// <summary>Maps where he won, one bit each.</summary>
        public int mapsWon;
        /// <summary>Games played with every place taken, and with several people on this screen.</summary>
        public int fullGames, couchGames;
        public float musicVolume = 0.6f;
        public float sfxVolume = 0.9f;
        /// <summary>Screen shake and zoom punches, as a fraction of the normal (options: 1, 0.5, 0.25, 0).</summary>
        public float screenShake = 1f;
        public string lastJoinCode = "";
        public string lastIp = "127.0.0.1";
        public int map;
        /// <summary>Online service of the menu: -1 automatic (Steam if running), 0 Steam, 1 Unity Relay.</summary>
        public int onlineService = -1;
        /// <summary>Language chosen in the options ("fr", "en"); empty: the one of Steam or of the computer.</summary>
        public string language = "";
        /// <summary>Keys changed by the player (Options > Touches); see <see cref="InputBindings"/>.</summary>
        public List<BindingOverride> bindings = new List<BindingOverride>();
    }

    [Serializable]
    public class WonAchievement
    {
        public string id, date;
    }

    public struct XpResult
    {
        public int gained;
        public int oldLevel, newLevel;
        public List<string> unlocks;
    }

    public static class Profile
    {
        static ProfileData _data;
        static string FileName => Application.isEditor ? $"profile_{EditorInstanceTag()}.json" : "profile.json";
        static string PathOnDisk => System.IO.Path.Combine(Application.persistentDataPath, FileName);

        public static ProfileData Data
        {
            get
            {
                if (_data == null) Load();
                return _data;
            }
        }

        /// <summary>Tells Multiplayer Play Mode's virtual players apart (otherwise same file).</summary>
        static string EditorInstanceTag()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-name" || args[i] == "--virtual-project-clone" || args[i].Contains("mppm"))
                    return Mathf.Abs(args[i + 1].GetHashCode()).ToString();
            string dp = Application.dataPath;
            return dp.Contains("VP") || dp.Contains("mppm") ? Mathf.Abs(dp.GetHashCode()).ToString() : "main";
        }

        /// <summary>
        /// The folder of the saves is named after the studio and the game, and both had other names during development.
        /// The first launch under the new ones copies the profile; the old one stays where it is.
        /// </summary>
        static void BringOldProfile()
        {
            if (File.Exists(PathOnDisk)) return;
            // .../<studio>/<game>
            string root = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(Application.persistentDataPath));
            if (string.IsNullOrEmpty(root)) return;
            foreach (string game in new[] { "Panic on Board!", "Pirate Bomb Party" })
            {
                string old = System.IO.Path.Combine(root, "DefaultCompany", game, FileName);
                if (!File.Exists(old)) continue;
                File.Copy(old, PathOnDisk);
                Debug.Log("[PanicOnBoard] Profil repris depuis " + old);
                return;
            }
        }

        public static void Load()
        {
            try { BringOldProfile(); }
            catch (Exception e) { Debug.LogWarning("[PanicOnBoard] Ancien profil non repris : " + e.Message); }
            try
            {
                if (File.Exists(PathOnDisk)) _data = JsonUtility.FromJson<ProfileData>(File.ReadAllText(PathOnDisk));
            }
            catch (Exception e) { Debug.LogWarning("[PanicOnBoard] Profil illisible, réinitialisé : " + e.Message); }
            if (_data == null) _data = new ProfileData();
            _data.playerName = NameRules.Clean(_data.playerName);
            if (_data.playerName.Length == 0) _data.playerName = RandomName();
            _data.level = LevelForXp(_data.xp);
            Achievements.Prepare(_data);
        }

        public static void Save()
        {
            try { File.WriteAllText(PathOnDisk, JsonUtility.ToJson(_data, true)); }
            catch (Exception e) { Debug.LogWarning("[PanicOnBoard] Sauvegarde du profil impossible : " + e.Message); }
        }

        public static string RandomName()
        {
            string[] starts = Loc.List("name.first"), nouns = Loc.List("name.second");
            string first = starts[UnityEngine.Random.Range(0, starts.Length)];
            // only the ends that fit: "Moussaillon Perroquet" is too long
            var ends = Array.FindAll(nouns, n => first.Length + 1 + n.Length <= NameRules.MaxLength);
            if (ends.Length == 0) return first;
            return first + " " + ends[UnityEngine.Random.Range(0, ends.Length)];
        }

        // The level curve lives in ProgressionRules (tested in EditMode).
        public static int XpForLevel(int level) => ProgressionRules.XpForLevel(level);
        public static int LevelForXp(int xp) => ProgressionRules.LevelForXp(xp);
        public static float LevelProgress(int xp) => ProgressionRules.LevelProgress(xp);

        public static bool IsSkinUnlocked(int skin) => GameDatabase.Config.unlockAllCosmetics || GameDatabase.I.Skin(skin).unlockLevel <= Data.level;
        public static bool IsVariantUnlocked(int v) => GameDatabase.Config.unlockAllCosmetics || GameDatabase.I.Variant(v).unlockLevel <= Data.level;

        public static XpResult AddXp(int amount)
        {
            var db = GameDatabase.I;
            var r = new XpResult { gained = amount, oldLevel = Data.level, unlocks = new List<string>() };
            Data.xp += amount;
            Data.level = LevelForXp(Data.xp);
            r.newLevel = Data.level;
            if (r.newLevel > r.oldLevel)
            {
                foreach (var s in db.skins)
                    if (s.unlockLevel > r.oldLevel && s.unlockLevel <= r.newLevel) r.unlocks.Add(Loc.T("unlock.character", s.Name));
                foreach (var v in db.variants)
                    if (v.unlockLevel > r.oldLevel && v.unlockLevel <= r.newLevel) r.unlocks.Add(Loc.T("unlock.outfit", v.Name));

            }
            Save();
            return r;
        }
    }
}