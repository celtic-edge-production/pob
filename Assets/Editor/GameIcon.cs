using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// The icon of the game for Windows and Linux: Assets/Art/Icone/icone_(size).png. Set by itself when the project has none; an icon chosen
    /// by hand in Project Settings > Player is left alone.
    /// </summary>
    public static class GameIcon
    {
        const string Path = "Assets/Art/Icone/icone_{0}.png";
        static readonly int[] Drawn = { 16, 32, 48, 128, 256, 512, 1024 };

        [InitializeOnLoadMethod]
        static void Watch() => EditorApplication.delayCall += Sync;

        static void Sync()
        {
            // the virtual players of Multiplayer Play Mode share these files: only the main editor writes them
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Contains("/VP/")) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Sync; return; }
            if (PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application).Any(t => t != null)) return;
            Apply();
        }

        [MenuItem("Panic on Board/Builds/Remettre l'icône du jeu", priority = 60)]
        static void Apply()
        {
            foreach (int size in Drawn)
                if (!File.Exists(string.Format(Path, size))) { Debug.LogWarning("[PanicOnBoard] Icône introuvable : " + string.Format(Path, size)); return; }
            foreach (int size in Drawn) Import(string.Format(Path, size));
            var sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application);
            // the drawing of that size, else the next larger one
            var icons = sizes.Select(s => AssetDatabase.LoadAssetAtPath<Texture2D>(string.Format(Path, Drawn.Where(d => d >= s).DefaultIfEmpty(1024).First()))).ToArray();
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Application);
            AssetDatabase.SaveAssets();
            Debug.Log("[PanicOnBoard] Icône du jeu en place (" + string.Join(", ", sizes) + ").");
        }

        /// <summary>Kept as drawn: no compression, no blur, no change of size.</summary>
        static void Import(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            if (ti.isReadable && ti.npotScale == TextureImporterNPOTScale.None && ti.textureCompression == TextureImporterCompression.Uncompressed) return;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.isReadable = true;
            ti.SaveAndReimport();
        }
    }
}
