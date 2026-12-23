using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Keeps <see cref="GameDatabase.inputPrompts"/> equal to the content of the Input Prompts folder: an icon added,
    /// removed or renamed there is picked up by itself, without running the setup again.
    /// </summary>
    public class InputPromptsSync : AssetPostprocessor
    {
        const string Tail = "/Art/Pack/Input Prompts";

        /// <summary>The icons' folder, wherever the game's Art folder is in the project.</summary>
        static string Folder
        {
            get
            {
                foreach (var d in System.IO.Directory.GetDirectories("Assets", "Input Prompts", System.IO.SearchOption.AllDirectories))
                {
                    string p = d.Replace('\\', '/');
                    if (p.EndsWith(Tail)) return p;
                }
                return "Assets" + Tail;
            }
        }

        /// <summary>Every sprite of the folder, sorted by name.</summary>
        public static Sprite[] Collect() =>
            AssetDatabase.FindAssets("t:Sprite", new[] { Folder })
                .Select(g => AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null).OrderBy(s => s.name).ToArray();

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            bool touched = imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.Contains(Tail + "/"));
            // after the import has finished: the new sprites can be loaded safely then
            if (touched) EditorApplication.delayCall += Sync;
        }

        [MenuItem("Panic on Board/Régénérer/Icônes de touches")]
        static void Sync()
        {
            var sprites = Collect();
            foreach (var guid in AssetDatabase.FindAssets("t:GameDatabase"))
            {
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                if (db == null) continue;
                if (db.inputPrompts != null && db.inputPrompts.SequenceEqual(sprites)) continue;
                db.inputPrompts = sprites;
                db.RefreshPrompts();
                EditorUtility.SetDirty(db);
                Debug.Log($"[PanicOnBoard] {sprites.Length} icônes de touches dans {db.name}");
            }
            AssetDatabase.SaveAssets();
        }
    }
}
