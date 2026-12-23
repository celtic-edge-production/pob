using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace PanicOnBoard
{
    /// <summary>
    /// The texts of the game, from the "Game" table of Unity's Localization package (Window > Asset Management > Localization Tables).
    /// The whole table of the language is read once into a dictionary: a text can be asked for at each image at no cost.
    /// A new text: add its key to Assets/Localization/Textes.csv, and it goes to the table by itself (else: Panic on Board > Textes > Ajouter ce qui manque).
    /// </summary>
    public static class Loc
    {
        public const string Table = "Game";

        /// <summary>The languages offered in the options: code, and name in the language itself.</summary>
        public static readonly (string code, string name)[] Languages = { ("fr", "Français"), ("en", "English") };

        /// <summary>The texts are written in this one first: it fills the holes of the others.</summary>
        const string Source = "fr";

        static readonly Dictionary<string, string> Texts = new Dictionary<string, string>();
        static string _language;

        /// <summary>Code of the language in use.</summary>
        public static string Language { get { Load(); return _language; } }

        // the editor can keep static fields from one play to the next
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Texts.Clear();
            _language = null;
        }

        // ---------------------------------------------------------------- Choosing the language

        /// <summary>Reads the texts, if not done yet. Called at start-up once Steam is there: it knows the player's language.</summary>
        public static void Load()
        {
            if (_language != null) return;
            string chosen = Profile.Data.language;
            Read(IndexOf(chosen) >= 0 ? chosen : Guess());
        }

        /// <summary>The player's choice, saved. What is already on screen does not change: the menu has to be built again.</summary>
        public static void Choose(string code)
        {
            if (IndexOf(code) < 0) return;
            Profile.Data.language = code;
            Profile.Save();
            Read(code);
        }

        public static int IndexOf(string code) => Array.FindIndex(Languages, l => l.code == code);

        /// <summary>First launch: the language of the game in Steam, else the one of the computer, else English.</summary>
        static string Guess()
        {
            string steam = SteamBootstrap.GameLanguage;
            if (!string.IsNullOrEmpty(steam)) return steam == "french" ? "fr" : "en";
            return Application.systemLanguage == SystemLanguage.French ? "fr" : "en";
        }

        static void Read(string code)
        {
            _language = code;
            Texts.Clear();
            if (!LocalizationSettings.HasSettings)
            {
                Debug.LogError("[PanicOnBoard] Textes introuvables : lance « Panic on Board > Textes > Ajouter ce qui manque ».");
                return;
            }
            LocalizationSettings.InitializationOperation.WaitForCompletion();
            Fill(Source);
            if (code != Source) Fill(code);
            var locale = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(code));
            if (locale != null) LocalizationSettings.SelectedLocale = locale;
        }

        static void Fill(string code)
        {
            var locale = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(code));
            var table = locale != null ? LocalizationSettings.StringDatabase.GetTable(Table, locale) : null;
            if (table == null) { Debug.LogError("[PanicOnBoard] Pas de table de textes « " + Table + " » en " + code + "."); return; }
            foreach (var entry in table.Values)
                if (entry.Key != null && !string.IsNullOrEmpty(entry.LocalizedValue)) Texts[entry.Key] = entry.LocalizedValue;
        }

        // ---------------------------------------------------------------- Asking for a text

        public static bool Has(string key)
        {
            Load();
            return key != null && Texts.ContainsKey(key);
        }

        /// <summary>The text of a key. A missing one shows its key, to be seen and fixed.</summary>
        public static string T(string key)
        {
            Load();
            return key != null && Texts.TryGetValue(key, out var text) ? text : key;
        }

        /// <summary>A text with values in it: {0}, {1}...</summary>
        public static string T(string key, params object[] values)
        {
            string text = T(key);
            try { return string.Format(text, values); }
            catch (FormatException) { Debug.LogError("[PanicOnBoard] Texte mal écrit (accolades) : " + key + " en " + _language); return text; }
        }

        /// <summary>
        /// A text that depends on a number: key.one or key.other. {0} is the number, and the other values follow.
        /// French says "0 joueur", English "0 players".
        /// </summary>
        public static string N(string key, int number, params object[] values)
        {
            Load();
            var all = new object[values.Length + 1];
            all[0] = number;
            values.CopyTo(all, 1);
            bool one = _language == "fr" ? number < 2 : number == 1;
            return T(key + (one ? ".one" : ".other"), all);
        }

        /// <summary>The text of this key if there is one, else <paramref name="text"/> as it is (names in the data and in the credits).</summary>
        public static string Or(string key, string text) => Has(key) ? T(key) : text;

        /// <summary>"2026-12-23" written in full, as it is said in this language.</summary>
        public static string Date(string day)
        {
            if (!DateTime.TryParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) return day;
            var months = List("date.months");
            return months.Length < 12 ? day : T("date.full", d.Day, months[d.Month - 1], d.Year);
        }

        /// <summary>A text that is a list, separated by vertical bars.</summary>
        public static string[] List(string key) => T(key).Split('|');

        // ---------------------------------------------------------------- Messages of the host: everybody reads them in his own language

        const char Mark = '\u0001', Between = '\u001f', KeyMark = '\u0002', NumberMark = '\u0003';

        /// <summary>A text for the other computers: its key and its values, translated by the one who receives it (<see cref="Unpack"/>).</summary>
        public static string Pack(string key, params object[] values)
        {
            var s = new StringBuilder().Append(Mark).Append(key);
            foreach (var v in values) s.Append(Between).Append(v);
            return s.ToString();
        }

        /// <summary>The same for a text that depends on a number (<see cref="N"/>).</summary>
        public static string PackN(string key, int number, params object[] values)
        {
            var s = new StringBuilder().Append(Mark).Append(NumberMark).Append(key).Append(Between).Append(number);
            foreach (var v in values) s.Append(Between).Append(v);
            return s.ToString();
        }

        /// <summary>For <see cref="Pack"/>: a value that is itself a text to translate.</summary>
        public static string Key(string key) => KeyMark + key;

        /// <summary>Reads a message made by <see cref="Pack"/> or <see cref="PackN"/>. Any other text comes back unchanged.</summary>
        public static string Unpack(string message)
        {
            if (string.IsNullOrEmpty(message) || message[0] != Mark) return message;
            var parts = message.Substring(1).Split(Between);
            bool counted = parts[0].Length > 0 && parts[0][0] == NumberMark;
            string key = counted ? parts[0].Substring(1) : parts[0];
            int first = counted ? 2 : 1;
            int number = 0;
            if (counted && (parts.Length < 2 || !int.TryParse(parts[1], out number))) return T(key);
            var values = new object[Mathf.Max(0, parts.Length - first)];
            for (int i = 0; i < values.Length; i++)
            {
                string v = parts[first + i];
                values[i] = v.Length > 0 && v[0] == KeyMark ? T(v.Substring(1)) : v;
            }
            return counted ? N(key, number, values) : T(key, values);
        }
    }
}
