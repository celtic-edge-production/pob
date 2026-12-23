using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Fills the tables of Unity's Localization package from Assets/Localization/Textes.csv: a "Key" column, then one column
    /// per language with its code in brackets, "French(fr)". A new language is a new column here, and a line in <see cref="Loc.Languages"/>.
    /// </summary>
    public static class TextTables
    {
        const string Folder = "Assets/Localization", Csv = Folder + "/Textes.csv";

        [MenuItem("Panic on Board/Textes/Ajouter ce qui manque", priority = 30)]
        static void MenuAdd() => EditorUtility.DisplayDialog("Textes du jeu", AddMissing(), "OK");

        [MenuItem("Panic on Board/Textes/Reprendre tout depuis Textes.csv", priority = 31)]
        static void MenuReplace()
        {
            if (EditorUtility.DisplayDialog("Textes du jeu", "Les tables vont redevenir identiques à Textes.csv.\nCe qui a été changé à la main dans la fenêtre Localization Tables sera perdu.", "Reprendre", "Annuler"))
                EditorUtility.DisplayDialog("Textes du jeu", Fill(true), "OK");
        }

        /// <summary>A new line in Textes.csv goes to the tables by itself: when Unity opens or compiles, and when the file changes.</summary>
        [InitializeOnLoadMethod]
        static void Watch() => EditorApplication.delayCall += Sync;

        class CsvChanged : AssetPostprocessor
        {
            static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (Array.IndexOf(imported, Csv) >= 0) EditorApplication.delayCall += Sync;
            }
        }

        static void Sync()
        {
            // the virtual players of Multiplayer Play Mode share these files: only the main editor writes them
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Contains("/VP/") || !File.Exists(Csv)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Sync; return; }
            // no tables at all: creating them stays a choice (the menu, or the setup)
            var collection = LocalizationEditorSettings.GetStringTableCollection(Loc.Table);
            if (collection == null) return;
            var rows = Read(File.ReadAllText(Csv, Encoding.UTF8));
            if (rows.Skip(1).Any(r => r[0].Length > 0 && collection.SharedData.GetEntry(r[0]) == null)) AddMissing();
        }

        /// <summary>Creates what does not exist yet; a text already in the tables is left as it is.</summary>
        public static string AddMissing() => Fill(false);

        static string Fill(bool replace)
        {
            var rows = Read(File.ReadAllText(Csv, Encoding.UTF8));
            var codes = rows[0].Skip(1).Select(CodeOf).ToArray();
            EnsureSettings();
            var locales = codes.Select(EnsureLocale).ToList();

            var collection = LocalizationEditorSettings.GetStringTableCollection(Loc.Table);
            if (collection == null) collection = LocalizationEditorSettings.CreateStringTableCollection(Loc.Table, Folder, locales);
            foreach (var locale in locales)
                if (!collection.ContainsTable(locale.Identifier)) collection.AddNewTable(locale.Identifier);
            // loaded with the package itself, before the menu
            collection.SetPreloadTableFlag(true);

            int added = 0, changed = 0, removed = 0;
            var keys = new HashSet<string>();
            for (int r = 1; r < rows.Count; r++)
            {
                string key = rows[r][0];
                if (key.Length == 0) continue;
                if (!keys.Add(key)) Debug.LogWarning("[PanicOnBoard] Textes.csv : la clé « " + key + " » est là deux fois.");
                for (int c = 0; c < codes.Length; c++)
                {
                    string text = c + 1 < rows[r].Count ? rows[r][c + 1] : "";
                    if (text.Length == 0) { Debug.LogWarning("[PanicOnBoard] Textes.csv : « " + key + " » n'est pas traduit en " + codes[c] + "."); continue; }
                    var table = (StringTable)collection.GetTable(locales[c].Identifier);
                    var entry = table.GetEntry(key);
                    if (entry == null || string.IsNullOrEmpty(entry.Value)) { table.AddEntry(key, text); added++; }
                    else if (replace && entry.Value != text) { entry.Value = text; changed++; }
                }
            }
            if (replace)
                foreach (string old in collection.SharedData.Entries.Select(e => e.Key).Where(k => !keys.Contains(k)).ToArray())
                {
                    collection.RemoveEntry(old);
                    removed++;
                }

            EditorUtility.SetDirty(collection.SharedData);
            foreach (var table in collection.StringTables) EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            string report = $"{keys.Count} textes, en {string.Join(", ", codes)}.\n{added} ajouté(s), {changed} changé(s), {removed} retiré(s).";
            Debug.Log("[PanicOnBoard] Textes du jeu : " + report.Replace('\n', ' '));
            return report;
        }

        static void EnsureSettings()
        {
            if (LocalizationEditorSettings.ActiveLocalizationSettings != null) return;
            const string path = Folder + "/Localization Settings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                settings.name = "Localization Settings";
                AssetDatabase.CreateAsset(settings, path);
            }
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }

        static Locale EnsureLocale(string code)
        {
            var locale = LocalizationEditorSettings.GetLocales().FirstOrDefault(l => l.Identifier.Code == code);
            if (locale != null) return locale;
            string path = Folder + "/" + code + ".asset";
            locale = AssetDatabase.LoadAssetAtPath<Locale>(path);
            if (locale == null)
            {
                locale = Locale.CreateLocale(new LocaleIdentifier(code));
                AssetDatabase.CreateAsset(locale, path);
            }
            LocalizationEditorSettings.AddLocale(locale);
            return locale;
        }

        /// <summary>"French(fr)" gives "fr".</summary>
        static string CodeOf(string title)
        {
            int a = title.LastIndexOf('('), b = title.LastIndexOf(')');
            if (a < 0 || b < a) throw new FormatException("Textes.csv : la colonne « " + title + " » doit finir par le code de la langue, comme French(fr).");
            return title.Substring(a + 1, b - a - 1).Trim();
        }

        /// <summary>Reads a CSV: cells in quotes can hold commas, line breaks, and quotes written twice.</summary>
        public static List<List<string>> Read(string csv)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            void EndCell() { row.Add(cell.ToString()); cell.Clear(); }
            void EndRow()
            {
                EndCell();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            for (int i = csv.Length > 0 && csv[0] == '\ufeff' ? 1 : 0; i < csv.Length; i++)
            {
                char c = csv[i];
                if (c == '\r') continue;
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',') EndCell();
                else if (c == '\n') EndRow();
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) EndRow();
            return rows;
        }
    }
}
