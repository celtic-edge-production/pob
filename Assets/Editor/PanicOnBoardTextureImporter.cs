using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>Automatic import settings for the game's sprites: pixel art, 64 PPU, suitable pivots.</summary>
    public class PanicOnBoardTextureImporter : AssetPostprocessor
    {
        /// <summary>Game sprites: everything under an Art/Pack or Art/Generated folder, and the pictures of the main menu.</summary>
        public static bool IsGameArt(string path) => path.Contains("/Art/Pack/") || path.Contains("/Art/Generated/") || path.Contains("/Resources/Menu/");

        // horizontal centre of the body (px) / image width, feet at the bottom of the image
        static readonly Dictionary<string, Vector2> CharacterPivots = new Dictionary<string, Vector2>
        {
            { "1-Player-Bomb Guy", new Vector2(27f / 58f, 0f) },
            { "2-Enemy-Bald Pirate", new Vector2(28.5f / 63f, 0f) },
            { "3-Enemy-Cucumber", new Vector2(33f / 64f, 0f) },
            { "4-Enemy-Big Guy", new Vector2(32f / 77f, 0f) },
            { "5-Enemy-Captain", new Vector2(34f / 80f, 0f) },
            { "6-Enemy-Whale", new Vector2(35f / 68f, 0f) },
        };

        void OnPreprocessTexture()
        {
            if (!IsGameArt(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 64;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            // readable characters: chromas (recolouring) and head position for hats
            ti.isReadable = IsCharacter(assetPath);

            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = PivotFor(assetPath);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteBorder = BorderFor(assetPath);
            s.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(s);
        }

        public static bool IsCharacter(string path)
        {
            if (path.Contains("/Generated/Dances/")) return true;
            foreach (var kv in CharacterPivots) if (path.Contains("/" + kv.Key + "/")) return true;
            return false;
        }

        public static Vector2 PivotFor(string path)
        {
            // generated dances: body centred, feet at the bottom (before the character pivots, same folder name)
            if (path.Contains("/Generated/Dances/")) return new Vector2(0.5f, 0f);
            foreach (var kv in CharacterPivots)
                if (path.Contains("/" + kv.Key + "/")) return kv.Value;
            if (path.Contains("/1-BOMB/")) return new Vector2(49f / 96f, 1f - 69.5f / 108f);
            if (path.Contains("Particles/") || path.Contains("Dialog/") || path.Contains("/2-Door/") || path.Contains("/6-Candle/"))
                return new Vector2(0.5f, 0f);
            if (path.Contains("Chain/")) return new Vector2(0.5f, 1f);
            // The Archipelago: palms, flags and splashes pivoted at the bottom
            if (path.Contains("/Generated/Isles/palm_") || path.Contains("/Generated/Isles/flag_") || path.Contains("/Generated/Isles/splash_"))
                return new Vector2(0.5f, 0f);
            if (path.Contains("/8-Window Light/")) return new Vector2(0f, 1f);
            if (path.EndsWith("Generated/cursor.png")) return new Vector2(3f / 32f, 1f - 3f / 32f);
            return new Vector2(0.5f, 0.5f);
        }

        static Vector4 BorderFor(string path)
        {
            if (path.EndsWith("Generated/panel.png") || path.EndsWith("Generated/panel_outline.png")) return new Vector4(8, 8, 8, 8);
            return Vector4.zero;
        }
    }
}
