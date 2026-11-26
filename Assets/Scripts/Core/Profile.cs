using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Profil local persistant : pseudo, skin, XP, déblocages, stats de carrière.</summary>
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
        public int totalPasses;
        public int totalTrapKills;
        public int totalBombDeaths;
        public float musicVolume = 0.6f;
        public float sfxVolume = 0.9f;
        public string lastJoinCode = "";
        public string lastIp = "127.0.0.1";
        public int map;
        /// <summary>Online service of the menu: -1 automatic (Steam if running), 0 Steam, 1 Unity Relay.</summary>
        public int onlineService = -1;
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

        /// <summary>Distingue les joueurs virtuels de Multiplayer Play Mode (sinon même fichier).</summary>
        static string EditorInstanceTag()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-name" || args[i] == "--virtual-project-clone" || args[i].Contains("mppm"))
                    return Mathf.Abs(args[i + 1].GetHashCode()).ToString();
            string dp = Application.dataPath;
            return dp.Contains("VP") || dp.Contains("mppm") ? Mathf.Abs(dp.GetHashCode()).ToString() : "main";
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(PathOnDisk)) _data = JsonUtility.FromJson<ProfileData>(File.ReadAllText(PathOnDisk));
            }
            catch (Exception e) { Debug.LogWarning("[PirateBomb] Profil illisible, réinitialisé : " + e.Message); }
            if (_data == null) _data = new ProfileData();
            if (string.IsNullOrWhiteSpace(_data.playerName)) _data.playerName = RandomName();
            _data.level = LevelForXp(_data.xp);
        }

        public static void Save()
        {
            try { File.WriteAllText(PathOnDisk, JsonUtility.ToJson(_data, true)); }
            catch (Exception e) { Debug.LogWarning("[PirateBomb] Sauvegarde du profil impossible : " + e.Message); }
        }

        static readonly string[] Adjectives = { "Capitaine", "Moussaillon", "Corsaire", "Flibustier", "Boucanier", "Matelot" };
        static readonly string[] Nouns = { "Mèche", "Poudre", "Boulet", "Tonneau", "Perroquet", "Sabre", "Rhum", "Ancre" };
        public static string RandomName() => Adjectives[UnityEngine.Random.Range(0, Adjectives.Length)] + " " + Nouns[UnityEngine.Random.Range(0, Nouns.Length)];

        // Courbe : niveau n -> n+1 coûte 120 + 60 * (n - 1) XP
        public static int XpForLevel(int level)
        {
            int total = 0;
            for (int l = 1; l < level; l++) total += 120 + 60 * (l - 1);
            return total;
        }

        public static int LevelForXp(int xp)
        {
            int l = 1;
            while (xp >= XpForLevel(l + 1) && l < 99) l++;
            return l;
        }

        public static float LevelProgress(int xp)
        {
            int l = LevelForXp(xp);
            int a = XpForLevel(l), b = XpForLevel(l + 1);
            return Mathf.Clamp01((xp - a) / (float)Mathf.Max(1, b - a));
        }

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
                    if (s.unlockLevel > r.oldLevel && s.unlockLevel <= r.newLevel) r.unlocks.Add("Personnage : " + s.displayName);
                foreach (var v in db.variants)
                    if (v.unlockLevel > r.oldLevel && v.unlockLevel <= r.newLevel) r.unlocks.Add("Chroma : " + v.name);

            }
            Save();
            return r;
        }
    }
}