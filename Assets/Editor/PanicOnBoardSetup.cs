using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
#if PB_URP
using UnityEngine.Rendering.Universal;
#endif
using Object = UnityEngine.Object;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Generates all the game content from the sprites: data, skins, items, network prefabs,
    /// tiles, scenes and project settings. Safe to run again (GUIDs are kept).
    /// </summary>
    public static class PanicOnBoardSetup
    {
        // Root found automatically: the folder can be copied anywhere under Assets/
        static readonly string Root = FindRoot();
        static readonly string Art = Root + "/Art";
        static readonly string Pack = Art + "/Pack";
        static readonly string Gen = Art + "/Generated";
        static readonly string DataDir = Root + "/Data";
        static readonly string SkinDir = DataDir + "/Skins";
        static readonly string ItemDir = DataDir + "/Items";
        static readonly string TileDir = DataDir + "/Tiles";
        static readonly string PrefabDir = Root + "/Prefabs";
        static readonly string SceneDir = Root + "/Scenes";
        static readonly string ResDir = Root + "/Resources";
        static readonly string AudioDir = Root + "/Audio";

        static string FindRoot()
        {
            foreach (var d in Directory.GetDirectories("Assets", "Generated", SearchOption.AllDirectories))
            {
                string p = d.Replace('\\', '/');
                if (p.EndsWith("/Art/Generated") && File.Exists(p + "/white.png"))
                    return p.Substring(0, p.Length - "/Art/Generated".Length);
            }
            return "Assets/PanicOnBoard";
        }

        /// <summary>
        /// '~' empty (navy background), '#' wall, '.' room, '=' pass-through shelf, 'S' spawn, 'B' practice bomb,
        /// 'w' porthole, 'k' chain, 'c' candle; physical props: 'b' barrel, 'p' bottle, 'x' skull, 'h' chair, 't' table.
        /// </summary>
        public static readonly string[] Layout =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~#######~~~############~~~#######~",
            "~################################~",
            "~##..k.......##~~~~##.......k..##~",
            "~##.w......w.##~~~~##.w......w.##~",
            "~##....S.....########.....S....##~",
            "~##..======.k........k.======..##~",
            "~##............................##~",
            "~##.....S.c............cS......##~",
            "~~###.======..........======.###~~",
            "~~###........................###~~",
            "~##...........c.S..c...........##~",
            "~##....S.....========......S...##~",
            "~##..====................====..##~",
            "~##............................##~",
            "~##.S.bb..p.t.h.B.h.x.p...b..S.##~",
            "~################################~",
            "~################################~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        /// <summary>
        /// The Fortress: big map, common start in the central hall. Closed rooms
        /// (potions 'H' / 'V' inside) to open with the demolition bomb; trapdoor to the hold.
        /// </summary>
        public static readonly string[] LayoutFort =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~##############################################################~",
            "~##############################################################~",
            "~##..w..........k...##..w..............w..##...k..........w..##~",
            "~##.................##....................##.................##~",
            "~##.......V.........##.........H..........##........x........##~",
            "~##.....======......##......========......##......======.....##~",
            "~##.................##....................##.................##~",
            "~##......x..........##..............k.....##...........p.....##~",
            "~##...===========...##...======..======...##...===========...##~",
            "~##.................##....................##.................##~",
            "~##..b..t.h......H..##..h..t.........b.p..##..b..t........V..##~",
            "~##############################################################~",
            "~##......w..........##...w............w...##..........w......##~",
            "~##.................##....................##.................##~",
            "~##.................##.........kk.........##.................##~",
            "~##........======...##.....==========.....##...======........##~",
            "~##.................##....................##.................##~",
            "~##..........................................................##~",
            "~##...======............======....======............======...##~",
            "~##..........................................................##~",
            "~##..b..t.......h.......b.B...SSSS...t.h......h...t.......b..##~",
            "~############################======############################~",
            "~##..k..............##....................##..............k..##~",
            "~##.................##....................##.................##~",
            "~##.................##........====........##.................##~",
            "~##..........H......##........p...........##....V............##~",
            "~##........======...##......========......##..======.........##~",
            "~##.................##....................##.................##~",
            "~##.....p...........##....................##........x........##~",
            "~##...======........##..======....======..##.....======......##~",
            "~##.................##....................##.................##~",
            "~##..b.b.....t......##..b......t.......b..##......t......b...##~",
            "~##############################################################~",
            "~##############################################################~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        /// <summary>
        /// The Archipelago (Treasure Hunters scenery, inspired by Ultimate Chicken Horse's "Islands"): two tall islands dug
        /// with caves, a big gap between them and two boats floating on the water. The tide changes every round
        /// (low, high, low...): the water kills, a bomb that falls in goes back to its owner.
        /// Every block can be dug out, up to the open sea behind the islands (ArenaMap closes the map's sides, out of sight).
        /// 'T' pass-through palm platform,
        /// 'K'/'k' boat facing right / left, 'P' decorative palm, 'F' flag, 'H' potion, 'V' coin.
        /// </summary>
        public static readonly string[] LayoutIsles =
        {
            "..........................................................................",
            "..........................................................................",
            "..........................................................................",
            "..........................................................................",
            "..........................................................................",
            "..........................................................................",
            ".........T......................................................T.........",
            "................T........................................T................",
            "....#P..............................................................P#....",
            "....###......S...B.P.F..............................F.P.....S......###....",
            "....##################..............................##################....",
            "....##################..............................##################....",
            "....##################..............................##################....",
            "....##################.T..........................T.##################....",
            "....########..................................................########....",
            "....########..................................................########....",
            "....#########..V..........................................V..#########....",
            "....####################..........................####################....",
            "....##################..............................##################....",
            "....#####################........................#####################....",
            "....#####################........................#####################....",
            "....##################..............................##################....",
            "....####################..........................####################....",
            "....##################..............................##################....",
            "....##################..............................##################....",
            "....#########..........T..........................T..........#########....",
            "....#########................................................#########....",
            "....#########................................................#########....",
            "....##########...H......................................H...##########....",
            "....####################..........................####################....",
            "....####################..........................####################....",
            "....####################..........................####################....",
            "....####################..........................####################....",
            "....####################..........................####################....",
            "....####################..........................####################....",
            "....####################........K........k........####################....",
        };
        const float IslesWaterLow = 5f, IslesWaterHigh = 15f;

        static int LGround, LOneWay, LPlayer, LBomb, LHazard, LProps;

        // ================================================================ Menus

        /// <summary>
        /// False (default): create only what is missing, never touch an asset or a scene that exists, so that
        /// whatever was edited by hand stays. True: the explicit "Régénérer" menus, which overwrite.
        /// </summary>
        static bool _overwrite;
        static int _created, _kept;

        [MenuItem("Panic on Board/Setup complet du projet", priority = 0)]
        public static void SetupAll()
        {
            _overwrite = false;
            _created = _kept = 0;
            try
            {
                Step("Couches physiques", 0.02f);
                EnsureLayers();
                EnsureFolders();
                Step("Import des sprites (peut prendre une minute)", 0.05f);
                ImportArt();
                Step("Données du jeu", 0.35f);
                var db = BuildDatabase();
                Step("Textes", 0.5f);
                TextTables.AddMissing();
                Step("Prefabs réseau", 0.55f);
                BuildPrefabs(db);
                Step("Scènes", 0.75f);
                BuildScenes(db);
                Step("Réglages du projet", 0.95f);
                ConfigureProject();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                EditorUtility.ClearProgressBar();
                EditorSceneManager.OpenScene(SceneDir + "/Bootstrap.unity");
                EditorUtility.DisplayDialog("Panic on Board!",
                    $"Setup terminé : {_created} élément(s) créé(s), {_kept} existant(s) laissé(s) tels quels.\n\n" +
                    "Le setup ne crée que ce qui manque. Pour écraser des données, des prefabs ou des scènes, utilise Panic on Board > Régénérer.\n\n" +
                    "• Appuie sur Play (scène Bootstrap).\n• « Héberger » en LAN pour tester seul (mets minPlayersToStart à 1 dans Data/GameConfig).\n• Window > Multiplayer > Multiplayer Play Mode pour lancer jusqu'à 4 joueurs dans l'éditeur.\n• Relay : lie le projet à Unity Cloud (Project Settings > Services).", "En avant !");
            }
            catch (Exception e)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Panic on Board!", "Le setup a échoué : " + e.Message + "\nVoir la console.", "OK");
            }
        }

        [MenuItem("Panic on Board/Régénérer/Données (objets, skins, effets, sons)", priority = 20)]
        public static void RegenerateData()
        {
            if (!Confirm("Régénérer les données ?",
                "Les réglages des objets (nom, description, taille, poids...), des skins, des chromas, des effets et des sons sont remis à leurs valeurs du code. " +
                "Tout ce qui a été modifié à la main dans ces assets est perdu. GameConfig n'est pas touché.")) return;
            RunOverwrite(() => { EnsureLayers(); EnsureFolders(); BuildDatabase(); });
        }

        [MenuItem("Panic on Board/Régénérer/Prefabs (joueur, bombe, objets)", priority = 21)]
        public static void RegeneratePrefabs()
        {
            if (!Confirm("Régénérer les prefabs ?",
                "Les prefabs du joueur, de la bombe, du GameManager et de tous les objets posables sont reconstruits. Tout ce qui a été modifié à la main dans ces prefabs est perdu.")) return;
            RunOverwrite(() =>
            {
                EnsureLayers();
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(ResDir + "/PanicOnBoardDatabase.asset");
                if (db == null) { Debug.LogWarning("[PanicOnBoard] Base de données introuvable : lance d'abord le setup complet."); return; }
                BuildPrefabs(db);
            });
        }

        [MenuItem("Panic on Board/Régénérer/Scènes (Bootstrap, menu, cartes)", priority = 22)]
        public static void RebuildScenesOnly()
        {
            if (!Confirm("Régénérer les scènes ?",
                "Bootstrap, Menu, Game, Game_Fort et Game_Isles sont reconstruites à partir du code. Tout ce qui a été modifié à la main dans ces scènes est perdu.")) return;
            RunOverwrite(() =>
            {
                EnsureLayers();
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(ResDir + "/PanicOnBoardDatabase.asset");
                if (db == null) { Debug.LogWarning("[PanicOnBoard] Base de données introuvable : lance d'abord le setup complet."); return; }
                BuildScenes(db);
            });
        }

        [MenuItem("Panic on Board/Régénérer/Carte L'Archipel seulement", priority = 23)]
        public static void RebuildIslesOnly()
        {
            // the open scene could be this one, or have changes to keep
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!Confirm("Régénérer L'Archipel ?",
                "Game_Isles est reconstruite à partir du code. Tout ce qui a été modifié à la main dans cette scène est perdu. Les autres scènes ne sont pas touchées.")) return;
            RunOverwrite(() =>
            {
                EnsureLayers();
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(ResDir + "/PanicOnBoardDatabase.asset");
                if (db == null) { Debug.LogWarning("[PanicOnBoard] Base de données introuvable : lance d'abord le setup complet."); return; }
                BuildIslesScene(db);
            });
        }

        static void BuildIslesScene(GameDatabase db) =>
            BuildGameScene(db, LayoutIsles, "Game_Isles", "L'Archipel", 1f, true, ArenaMap.TileStyle.Island);

        static bool Confirm(string title, string message) =>
            EditorUtility.DisplayDialog(title, message, "Écraser", "Annuler");

        static void RunOverwrite(Action work)
        {
            _overwrite = true;
            _created = _kept = 0;
            try
            {
                work();
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Panic on Board!", "La régénération a échoué : " + e.Message + "\nVoir la console.", "OK");
            }
            finally { _overwrite = false; }
        }

        static void Step(string msg, float p) => EditorUtility.DisplayProgressBar("Panic on Board!", msg, p);

        // ================================================================ Project

        static void EnsureLayers()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            var so = new SerializedObject(assets[0]);
            var layers = so.FindProperty("layers");
            LGround = SetLayer(layers, 8, Layers.GroundName);
            LOneWay = SetLayer(layers, 9, Layers.OneWayName);
            LPlayer = SetLayer(layers, 10, Layers.PlayerName);
            LBomb = SetLayer(layers, 11, Layers.BombName);
            LHazard = SetLayer(layers, 12, Layers.HazardName);
            LProps = SetLayer(layers, 13, Layers.PropsName);
            SetLayer(layers, 14, Layers.BarrierName);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static int SetLayer(SerializedProperty layers, int preferred, string name)
        {
            for (int i = 8; i < layers.arraySize; i++)
                if (layers.GetArrayElementAtIndex(i).stringValue == name) return i;
            var p = layers.GetArrayElementAtIndex(preferred);
            if (string.IsNullOrEmpty(p.stringValue)) { p.stringValue = name; return preferred; }
            for (int i = 8; i < layers.arraySize; i++)
            {
                var q = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(q.stringValue)) { q.stringValue = name; return i; }
            }
            throw new Exception("Plus de couche libre pour " + name);
        }

        static void EnsureFolders()
        {
            foreach (var f in new[] { DataDir, SkinDir, ItemDir, TileDir, PrefabDir, SceneDir, ResDir })
                EnsureFolder(f);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void ImportArt()
        {
            var paths = Directory.GetFiles(Art, "*.png", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).ToList();
            var toFix = new List<string>();
            foreach (var p in paths)
            {
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) { toFix.Add(p); continue; }
                var s = new TextureImporterSettings();
                ti.ReadTextureSettings(s);
                if (ti.textureType != TextureImporterType.Sprite || Math.Abs(ti.spritePixelsPerUnit - 64) > 0.01f || ti.filterMode != FilterMode.Point
                    || (s.spritePivot - PanicOnBoardTextureImporter.PivotFor(p)).sqrMagnitude > 0.0001f
                    || ti.isReadable != PanicOnBoardTextureImporter.IsCharacter(p))
                    toFix.Add(p);
            }
            if (toFix.Count == 0) return;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in toFix) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        static void ConfigureProject()
        {
            // both name the folder of the saves: changing one means bringing the profiles along (Profile.BringOldProfile)
            PlayerSettings.companyName = "Celtic Edge Production";
            PlayerSettings.productName = "Panic on Board!";
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "1.0") PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            // the game's scenes first, in order; scenes added by hand to the build stay after them
            var required = new[] { "Bootstrap", "Menu", "Game", "Game_Fort", "Game_Isles" }.Select(n => SceneDir + "/" + n + ".unity").ToList();
            var scenes = required.Select(path => new EditorBuildSettingsScene(path, true)).ToList();
            foreach (var sc in EditorBuildSettings.scenes)
                if (!required.Contains(sc.path)) scenes.Add(sc);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ================================================================ Asset helpers

        static T LoadOrCreate<T>(string path) where T : ScriptableObject => LoadOrCreate<T>(path, out _);

        static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            created = a == null;
            if (!created) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        /// <summary>Keeps a reference set in the inspector (unless regenerating); fills it only when empty.</summary>
        static T Fill<T>(T current, Func<T> make) where T : Object
        {
            if (!_overwrite && current != null) return current;
            return make();
        }

        static SpriteAnim Fill(SpriteAnim current, Func<SpriteAnim> make)
        {
            if (!_overwrite && current != null && current.IsValid) return current;
            return make();
        }

        static T[] Fill<T>(T[] current, Func<T[]> make)
        {
            if (!_overwrite && current != null && current.Length > 0) return current;
            return make();
        }

        /// <summary>Should a generated asset be (re)written? Counts what is created and what is kept.</summary>
        static bool ShouldWrite(bool created)
        {
            if (created || _overwrite) { _created++; return true; }
            _kept++;
            return false;
        }

        static Sprite S(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) Debug.LogWarning("[PanicOnBoard] Sprite introuvable : " + path);
            return s;
        }

        static Sprite[] Frames(string folder)
        {
            if (!Directory.Exists(folder)) { Debug.LogWarning("[PanicOnBoard] Dossier introuvable : " + folder); return new Sprite[0]; }
            return Directory.GetFiles(folder, "*.png")
                .Select(f => f.Replace('\\', '/'))
                .OrderBy(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out int n) ? n : 0)
                .Select(f => AssetDatabase.LoadAssetAtPath<Sprite>(f))
                .Where(s => s != null)
                .ToArray();
        }

        static SpriteAnim Anim(string name, Sprite[] frames, float fps, bool loop) => new SpriteAnim { name = name, frames = frames, fps = fps, loop = loop };
        static SpriteAnim Anim(string folder, float fps, bool loop) => Anim(Path.GetFileName(folder), Frames(folder), fps, loop);

        static AudioClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + name + ".wav");
            if (c == null) Debug.LogWarning("[PanicOnBoard] Son introuvable : " + name);
            return c;
        }

        // ================================================================ Data

        static GameDatabase BuildDatabase()
        {
            var config = LoadOrCreate<GameConfig>(DataDir + "/GameConfig.asset");
            var db = LoadOrCreate<GameDatabase>(ResDir + "/PanicOnBoardDatabase.asset");
            db.config = config;
            db.font = Fill(db.font, () => AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/PixelifySans-400.ttf"));
            db.fontBold = Fill(db.fontBold, () => AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/PixelifySans-700.ttf"));

            // Utility sprites
            db.white = Fill(db.white, () => S(Gen + "/white.png"));
            db.circle = Fill(db.circle, () => S(Gen + "/circle.png"));
            db.ring = Fill(db.ring, () => S(Gen + "/ring.png"));
            db.glow = Fill(db.glow, () => S(Gen + "/glow.png"));
            db.dot = Fill(db.dot, () => S(Gen + "/dot.png"));
            db.vignette = Fill(db.vignette, () => S(Gen + "/vignette.png"));
            db.cursor = Fill(db.cursor, () => S(Gen + "/cursor.png"));
            db.indicator = Fill(db.indicator, () => S(Gen + "/indicator.png"));
            db.panel = Fill(db.panel, () => S(Gen + "/panel.png"));
            db.panelOutline = Fill(db.panelOutline, () => S(Gen + "/panel_outline.png"));
            db.lockIcon = Fill(db.lockIcon, () => S(Gen + "/lock.png"));
            db.crown = Fill(db.crown, () => S(Gen + "/crown.png"));
            db.heart = Fill(db.heart, () => S(Pack + "/7-Objects/11-Health Bar/Heart.png"));
            db.heartEmpty = Fill(db.heartEmpty, () => db.heart);

            // Effects & scenery
            string o = Pack + "/7-Objects";
            var fx = db.fx ?? new FxLibrary();
            fx.runDust = Fill(fx.runDust, () => Anim(o + "/13-Run Particles", 18, false));
            fx.jumpDust = Fill(fx.jumpDust, () => Anim(o + "/14-Jump Particles", 18, false));
            fx.landDust = Fill(fx.landDust, () => Anim(o + "/15-Fall Particles", 18, false));
            fx.explosion = Fill(fx.explosion, () => Anim(o + "/1-BOMB/3-Explotion", 16, false));
            fx.bombOn = Fill(fx.bombOn, () => Anim(o + "/1-BOMB/2-Bomb On", 14, true));
            fx.bombOff = Fill(fx.bombOff, () => Anim(o + "/1-BOMB/1-Bomb Off", 1, true));
            fx.exclamation = Fill(fx.exclamation, () => Anim(o + "/5-Exclamation Dialog/1-Opening", 12, false));
            fx.interrogation = Fill(fx.interrogation, () => Anim(o + "/4-Interrogation Dialog/1-Opening", 12, false));
            fx.doorOpening = Fill(fx.doorOpening, () => Anim(o + "/2-Door/2-Opening", 12, false));
            fx.doorClosing = Fill(fx.doorClosing, () => Anim(o + "/2-Door/3-Closing", 12, false));
            fx.heartIdle = Fill(fx.heartIdle, () => Anim(o + "/17-Heart/1-Idle", 12, true));
            fx.heartGain = Fill(fx.heartGain, () => Anim(o + "/17-Heart/2-Live+1", 10, false));
            fx.candle = Fill(fx.candle, () => Anim(o + "/6-Candle", 10, true));
            var cannonFrames = Enumerable.Range(1, 9).Select(i => S(Gen + $"/cannon_{i}.png")).Where(s => s != null).ToArray();
            fx.cannonFire = Fill(fx.cannonFire, () => Anim("Cannon Fire", cannonFrames, 18, false));
            fx.cannonIdle = Fill(fx.cannonIdle, () => S(Gen + "/cannon_0.png"));
            fx.cannonBall = Fill(fx.cannonBall, () => S(o + "/16-Enemy-Cannon/3-Cannon Ball/1.png"));
            fx.chainBig = Fill(fx.chainBig, () => S(o + "/10-Big Chain/1.png"));
            fx.chainSmall = Fill(fx.chainSmall, () => S(o + "/9-Small Chain/1.png"));
            fx.window = Fill(fx.window, () => S(o + "/12-Other Objects/Windows.png"));
            fx.windowLight = Fill(fx.windowLight, () => S(o + "/8-Window Light/1.png"));
            fx.table = Fill(fx.table, () => S(o + "/12-Other Objects/Table.png"));
            fx.chair = Fill(fx.chair, () => S(o + "/12-Other Objects/Chair.png"));
            fx.skull = Fill(fx.skull, () => S(o + "/12-Other Objects/Skull.png"));
            fx.barrel = Fill(fx.barrel, () => S(o + "/12-Other Objects/Barrel.png"));
            fx.bottles = Fill(fx.bottles, () => new[] { S(o + "/12-Other Objects/Blue Bottle.png"), S(o + "/12-Other Objects/Green Bottle.png"), S(o + "/12-Other Objects/Red Bottle.png") });
            fx.chargeBar = Fill(fx.chargeBar, () => Anim(o + "/3-Bomb Bar/1-Charging Bar", 1, false));
            fx.chargeFull = Fill(fx.chargeFull, () => Anim(o + "/3-Bomb Bar/2-Full (Intermitent)", 14, true));
            fx.whaleIdle = Fill(fx.whaleIdle, () => Anim(Pack + "/6-Enemy-Whale/1-Idle", 14, true));
            fx.whaleSwallow = Fill(fx.whaleSwallow, () => Anim(Pack + "/6-Enemy-Whale/8-Swalow (Bomb)", 16, false));
            fx.whaleSpit = Fill(fx.whaleSpit, () => Anim(Pack + "/6-Enemy-Whale/7-Attack", 20, false));
            fx.springIdle = Fill(fx.springIdle, () => Anim("Spring Idle", new[] { S(Gen + "/spring_0.png") }, 1, true));
            fx.springBounce = Fill(fx.springBounce, () => Anim("Spring Bounce", new[] { S(Gen + "/spring_1.png"), S(Gen + "/spring_0.png"), S(Gen + "/spring_1.png"), S(Gen + "/spring_0.png") }, 16, false));
            fx.fanSpin = Fill(fx.fanSpin, () => Anim("Fan", new[] { S(Gen + "/fan_0.png"), S(Gen + "/fan_1.png"), S(Gen + "/fan_2.png") }, 20, true));
            fx.star = Fill(fx.star, () => S(Gen + "/star.png"));
            fx.impact = Fill(fx.impact, () => S(Gen + "/impact.png"));
            fx.swing = Fill(fx.swing, () => S(Gen + "/swing.png"));
            fx.saw = Fill(fx.saw, () => S(Gen + "/saw.png"));
            fx.pendulumAnchor = Fill(fx.pendulumAnchor, () => S(Gen + "/pendulum_anchor.png"));
            fx.chainLink = Fill(fx.chainLink, () => S(o + "/9-Small Chain/1.png"));
            fx.arrow = Fill(fx.arrow, () => S(Gen + "/arrow.png"));
            fx.sawBar = Fill(fx.sawBar, () => S(Gen + "/saw_bar.png"));
            fx.pendulumBlock = Fill(fx.pendulumBlock, () => S(Gen + "/pendulum_block.png"));
            fx.springBase = Fill(fx.springBase, () => S(Gen + "/spring_0.png"));
            fx.splash = Fill(fx.splash, () => Anim("Splash", new[] { S(Gen + "/Isles/splash_0.png"), S(Gen + "/Isles/splash_1.png"), S(Gen + "/Isles/splash_2.png"), S(Gen + "/Isles/splash_3.png"), S(Gen + "/Isles/splash_4.png") }, 14, false));
            fx.coinSpin = Fill(fx.coinSpin, () => Anim("Coin", new[] { S(Gen + "/coin_0.png"), S(Gen + "/coin_1.png"), S(Gen + "/coin_2.png"), S(Gen + "/coin_3.png"), S(Gen + "/coin_4.png"), S(Gen + "/coin_5.png") }, 12, true));
            fx.fanWideSpin = Fill(fx.fanWideSpin, () => Anim("Fan Wide", new[] { S(Gen + "/fanw_0.png"), S(Gen + "/fanw_1.png"), S(Gen + "/fanw_2.png") }, 20, true));
            db.fx = fx;

            // Sounds
            var sfx = db.sfx ?? new SfxLibrary();
            sfx.jump = Fill(sfx.jump, () => Clip("jump")); sfx.doubleJump = Fill(sfx.doubleJump, () => Clip("double_jump")); sfx.land = Fill(sfx.land, () => Clip("land")); sfx.dash = Fill(sfx.dash, () => Clip("dash"));
            sfx.throwBomb = Fill(sfx.throwBomb, () => Clip("throw")); sfx.bounce = Fill(sfx.bounce, () => Clip("bounce")); sfx.pickup = Fill(sfx.pickup, () => Clip("pickup")); sfx.pass = Fill(sfx.pass, () => Clip("pass"));
            sfx.tick = Fill(sfx.tick, () => Clip("tick")); sfx.tickHot = Fill(sfx.tickHot, () => Clip("tick_hot")); sfx.explosion = Fill(sfx.explosion, () => Clip("explosion")); sfx.keg = Fill(sfx.keg, () => Clip("keg"));
            sfx.cannon = Fill(sfx.cannon, () => Clip("cannon")); sfx.hit = Fill(sfx.hit, () => Clip("hit")); sfx.heal = Fill(sfx.heal, () => Clip("heal")); sfx.speed = Fill(sfx.speed, () => Clip("speed")); sfx.poison = Fill(sfx.poison, () => Clip("poison"));
            sfx.countdown = Fill(sfx.countdown, () => Clip("countdown")); sfx.go = Fill(sfx.go, () => Clip("go")); sfx.uiClick = Fill(sfx.uiClick, () => Clip("ui_click")); sfx.uiHover = Fill(sfx.uiHover, () => Clip("ui_hover"));
            sfx.place = Fill(sfx.place, () => Clip("place")); sfx.pick = Fill(sfx.pick, () => Clip("pick")); sfx.denied = Fill(sfx.denied, () => Clip("denied")); sfx.scoreDown = Fill(sfx.scoreDown, () => Clip("score_down"));
            sfx.scoreUp = Fill(sfx.scoreUp, () => Clip("score_up")); sfx.taunt = Fill(sfx.taunt, () => Clip("taunt")); sfx.respawn = Fill(sfx.respawn, () => Clip("respawn")); sfx.shield = Fill(sfx.shield, () => Clip("shield"));
            sfx.win = Fill(sfx.win, () => Clip("win")); sfx.whoosh = Fill(sfx.whoosh, () => Clip("whoosh")); sfx.music = Fill(sfx.music, () => Clip("music_main")); sfx.musicIsles = Fill(sfx.musicIsles, () => Clip("music_isles")); sfx.musicWin = Fill(sfx.musicWin, () => Clip("music_win")); sfx.achievement = Fill(sfx.achievement, () => Clip("achievement"));
            sfx.punch = Fill(sfx.punch, () => Clip("punch")); sfx.swing = Fill(sfx.swing, () => Clip("swing")); sfx.glass = Fill(sfx.glass, () => Clip("glass")); sfx.boing = Fill(sfx.boing, () => Clip("boing"));
            sfx.gulp = Fill(sfx.gulp, () => Clip("gulp")); sfx.spit = Fill(sfx.spit, () => Clip("spit")); sfx.wallJump = Fill(sfx.wallJump, () => Clip("walljump")); sfx.charge = Fill(sfx.charge, () => Clip("charge"));
            db.sfx = sfx;

            // always the folder's content (nothing set by hand here); also kept in sync on import, see InputPromptsSync
            db.inputPrompts = InputPromptsSync.Collect();
            db.skins = BuildSkins(db.skins);
            // Chromas: reference colour per clothing slot (main, secondary, accessory)
            db.variants = Fill(db.variants, () => new[]
            {
                new SkinVariant { name = "Classique", unlockLevel = 1 },
                new SkinVariant { name = "Océan", targets = Cols("#4d8fe0", "#3fb6b0", "#d9b27c"), unlockLevel = 2 },
                new SkinVariant { name = "Royal", targets = Cols("#9a5ad8", "#e0b84a", "#e0b84a"), unlockLevel = 3 },
                new SkinVariant { name = "Corsaire noir", targets = Cols("#55556a", "#d84848", "#8a5a40"), unlockLevel = 4 },
                new SkinVariant { name = "Jungle", targets = Cols("#58b84a", "#e88a3a", "#b8a060"), unlockLevel = 5 },
                new SkinVariant { name = "Givre", targets = Cols("#a8dcf0", "#e0ecff", "#c0c8d8"), unlockLevel = 6 },
                new SkinVariant { name = "Lave", targets = Cols("#ff6a2a", "#6a4040", "#ffd040"), unlockLevel = 8 },
                new SkinVariant { name = "Or massif", targets = Cols("#f0c040", "#f0c040", "#f0c040"), unlockLevel = 10 },
                new SkinVariant { name = "Fantôme", targets = Cols("#c8e0ff", "#e8f0ff", "#c8e0ff"), tint = new Color(1f, 1f, 1f, 0.7f), unlockLevel = 12 },
            });
            db.items = BuildItems(db.items);
            EditorUtility.SetDirty(config);
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            return db;
        }

        /// <summary>Generated skins, in the code's order; skins added by hand to the list stay after them.</summary>
        static SkinData[] BuildSkins(SkinData[] current)
        {
            var defs = new (string folder, string name, bool right, int level, Vector2 hand)[]
            {
                ("1-Player-Bomb Guy", "Bomb Guy", true, 1, new Vector2(0.3f, 0.36f)),
                ("2-Enemy-Bald Pirate", "Pirate Chauve", true, 2, new Vector2(0.32f, 0.42f)),
                ("3-Enemy-Cucumber", "Concombre", false, 3, new Vector2(0.3f, 0.45f)),
                ("4-Enemy-Big Guy", "Gros Bras", true, 5, new Vector2(0.28f, 0.55f)),
                ("6-Enemy-Whale", "Baleine", false, 7, new Vector2(0.45f, 0.3f)),
                ("5-Enemy-Captain", "Capitaine", true, 10, new Vector2(0.34f, 0.45f)),
            };
            var result = new List<SkinData>();
            int keys = Enum.GetValues(typeof(AnimKey)).Length;
            foreach (var d in defs)
            {
                string folder = Pack + "/" + d.folder;
                var skin = LoadOrCreate<SkinData>(SkinDir + "/" + d.folder + ".asset", out bool created);
                result.Add(skin);
                if (!ShouldWrite(created)) continue;
                skin.displayName = d.name;
                skin.facesRight = d.right;
                skin.unlockLevel = d.level;
                skin.handOffset = d.hand;
                skin.palette = Palette(d.folder);
                skin.anims = new SpriteAnim[keys];
                foreach (var sub in Directory.GetDirectories(folder).Select(x => x.Replace('\\', '/')))
                {
                    string n = Path.GetFileName(sub).ToLowerInvariant();
                    if (!TryMapAnim(n, out var key, out float fps, out bool loop)) continue;
                    skin.anims[(int)key] = Anim(sub, fps, loop);
                }
                // dances (emotes) generated from the pack's poses
                string dances = Gen + "/Dances/" + d.folder;
                if (Directory.Exists(dances))
                    foreach (var sub in Directory.GetDirectories(dances).Select(x => x.Replace('\\', '/')))
                    {
                        string n = Path.GetFileName(sub).ToLowerInvariant();
                        if (n.Contains("disco")) skin.anims[(int)AnimKey.Dance1] = Anim(sub, 8f, true);
                        else if (n.Contains("vague")) skin.anims[(int)AnimKey.Dance2] = Anim(sub, 12f, true);
                        else if (n.Contains("ressort")) skin.anims[(int)AnimKey.Dance3] = Anim(sub, 10f, true);
                        else if (n.Contains("toupie")) skin.anims[(int)AnimKey.Dance4] = Anim(sub, 14f, true);
                    }
                EditorUtility.SetDirty(skin);
            }
            return KeepExtras(result, current);
        }

        static Color[] Cols(params string[] hex)
        {
            var r = new Color[hex.Length];
            for (int i = 0; i < hex.Length; i++) ColorUtility.TryParseHtmlString(hex[i], out r[i]);
            return r;
        }

        static PaletteSlot Slot(params string[] hex)
        {
            var c = Cols(hex);
            var r = new Color32[c.Length];
            for (int i = 0; i < c.Length; i++) r[i] = c[i];
            return new PaletteSlot { colors = r };
        }

        /// <summary>Exact clothing colours (taken from the pack): main, secondary, accessory.</summary>
        static PaletteSlot[] Palette(string folder)
        {
            switch (folder)
            {
                case "1-Player-Bomb Guy": return new[] { Slot("#e86363", "#bd3b53"), Slot("#36a57c", "#23787e"), Slot("#c58d71", "#a45b51", "#deb892") };
                case "2-Enemy-Bald Pirate": return new[] { Slot("#e86363", "#bd3b53") };
                case "3-Enemy-Cucumber": return new[] { Slot("#5fd194", "#36a57c", "#23787e"), Slot("#e79ab4", "#bc6d9f", "#fad2d7") };
                case "4-Enemy-Big Guy": return new[] { Slot("#69c8eb", "#4d89cb") };
                case "5-Enemy-Captain": return new[] { Slot("#e79ab4", "#bc6d9f"), Slot("#b8b7d4", "#6d718e"), Slot("#ffef8e", "#ffee87", "#e1bd6e") };
                case "6-Enemy-Whale": return new[] { Slot("#5fd194", "#36a57c", "#23787e"), Slot("#fad2d7", "#e79ab4", "#bc6d9f", "#bc72a1") };
                default: return new PaletteSlot[0];
            }
        }

        static bool TryMapAnim(string n, out AnimKey key, out float fps, out bool loop)
        {
            key = AnimKey.Idle; fps = 14; loop = true;
            if (n.Contains("idle (bomb)")) { key = AnimKey.HoldIdle; return true; }
            if (n.Contains("run (bomb)")) { key = AnimKey.HoldRun; fps = 16; return true; }
            if (n.Contains("throw")) { key = AnimKey.Throw; fps = 24; loop = false; return true; }
            if (n.Contains("pick") || n.Contains("scare")) return false;
            if (n.Contains("wick") || n.Contains("swalow")) { key = AnimKey.Taunt; fps = 16; loop = false; return true; }
            if (n.Contains("dead ground")) { key = AnimKey.DeadGround; fps = 10; loop = false; return true; }
            if (n.Contains("dead hit")) { key = AnimKey.DeadHit; fps = 14; loop = false; return true; }
            if (n.Contains("jump anticipation")) { key = AnimKey.JumpAnticipation; fps = 10; loop = false; return true; }
            if (n.Contains("door in")) { key = AnimKey.DoorIn; fps = 16; loop = false; return true; }
            if (n.Contains("door out")) { key = AnimKey.DoorOut; fps = 16; loop = false; return true; }
            if (n.Contains("idle")) { key = AnimKey.Idle; fps = 14; return true; }
            if (n.Contains("run")) { key = AnimKey.Run; fps = 18; return true; }
            if (n.Contains("jump")) { key = AnimKey.Jump; fps = 12; loop = false; return true; }
            if (n.Contains("fall")) { key = AnimKey.Fall; fps = 12; return true; }
            if (n.Contains("ground")) { key = AnimKey.Ground; fps = 18; loop = false; return true; }
            if (n.Contains("hit")) { key = AnimKey.Hit; fps = 16; loop = false; return true; }
            if (n.Contains("attack")) { key = AnimKey.Punch; fps = 26; loop = false; return true; }
            return false;
        }

        struct ItemDef
        {
            public string id, name, desc, icon;
            public ItemCategory cat;
            public Vector2Int size;
            public RotationMode rot;
            public float weight;
            public bool tool;
            public bool fixedVisual;
            public bool sideways;
            public bool surface;   // spikes / honey can stick to it
            public float scale;    // world size of one item cell (0 = 1 tile)
            public bool overlay;   // takes no cell (honey)
        }

        static readonly ItemDef[] ItemDefs =
        {
            new ItemDef { id = "plank1", name = "Planche (1)", desc = "Plateforme traversable par en dessous, 1 case. R : tourner.", icon = "item_plank_1", cat = ItemCategory.Obstacle, size = new Vector2Int(1, 1), rot = RotationMode.Four, weight = 0.22f, surface = true },
            new ItemDef { id = "plank2", name = "Planche (2)", desc = "Plateforme traversable par en dessous, 2 cases. R : tourner.", icon = "item_plank_2", cat = ItemCategory.Obstacle, size = new Vector2Int(2, 1), rot = RotationMode.Four, weight = 0.24f, surface = true },
            new ItemDef { id = "plank3", name = "Planche (3)", desc = "Plateforme traversable par en dessous, 3 cases. R : tourner.", icon = "item_plank_3", cat = ItemCategory.Obstacle, size = new Vector2Int(3, 1), rot = RotationMode.Four, weight = 0.24f, surface = true },
            new ItemDef { id = "plank4", name = "Planche (4)", desc = "Plateforme traversable par en dessous, 4 cases. R : tourner.", icon = "item_plank_4", cat = ItemCategory.Obstacle, size = new Vector2Int(4, 1), rot = RotationMode.Four, weight = 0.2f, surface = true },
            new ItemDef { id = "plank5", name = "Planche (5)", desc = "Plateforme traversable par en dessous, 5 cases. R : tourner.", icon = "item_plank_5", cat = ItemCategory.Obstacle, size = new Vector2Int(5, 1), rot = RotationMode.Four, weight = 0.18f, surface = true },
            new ItemDef { id = "plank6", name = "Planche (6)", desc = "Plateforme traversable par en dessous, 6 cases. R : tourner.", icon = "item_plank_6", cat = ItemCategory.Obstacle, size = new Vector2Int(6, 1), rot = RotationMode.Four, weight = 0.16f, surface = true },
            new ItemDef { id = "crate", name = "Caisse", desc = "Un bloc plein. Simple, efficace.", icon = "item_crate", cat = ItemCategory.Obstacle, size = Vector2Int.one, weight = 0.9f, surface = true },
            new ItemDef { id = "wall", name = "Mur", desc = "Trois blocs d'un coup. R : tourner.", icon = "item_wall", cat = ItemCategory.Obstacle, size = new Vector2Int(1, 3), rot = RotationMode.Four, weight = 0.8f, surface = true },
            new ItemDef { id = "platform", name = "Plateforme mobile", desc = "Fait des allers-retours et emporte ce qui est collé dessus. R : horizontal / vertical.", icon = "item_platform", cat = ItemCategory.Obstacle, size = new Vector2Int(2, 1), rot = RotationMode.Four, fixedVisual = true, weight = 0.8f, surface = true },
            new ItemDef { id = "spring", name = "Ressort", desc = "Socle plein, plateau qui propulse joueurs et bombe (pas les boulets). R : tourner.", icon = "spring_0", cat = ItemCategory.Obstacle, size = Vector2Int.one, rot = RotationMode.Four, weight = 0.9f, surface = true },
            new ItemDef { id = "fan", name = "Ventilateur", desc = "Souffle joueurs, bombe et boulets. R : tourner.", icon = "fan_0", cat = ItemCategory.Obstacle, size = Vector2Int.one, rot = RotationMode.Four, weight = 0.8f, surface = true },
            new ItemDef { id = "spikes", name = "Pics", desc = "-1 cœur au contact. Se colle contre une surface (la flèche montre laquelle). R : tourner.", icon = "item_spikes", cat = ItemCategory.Trap, size = Vector2Int.one, rot = RotationMode.Four, weight = 1.2f },
            new ItemDef { id = "cannon", name = "Canon", desc = "Tire un boulet régulièrement, renvoie la bombe. R : 8 directions.", icon = "cannon_0", cat = ItemCategory.Trap, size = Vector2Int.one, rot = RotationMode.Eight, sideways = true, weight = 1f, surface = true },
            new ItemDef { id = "saw", name = "Scie sur rail", desc = "Barre basse de 3 cases où l'on marche ; la lame fait l'aller-retour dessus. R : tourner.", icon = "item_saw", cat = ItemCategory.Trap, size = new Vector2Int(3, 1), rot = RotationMode.Four, weight = 0.8f, surface = true },
            new ItemDef { id = "pendulum", name = "Boulier", desc = "Poutre avec un boulet qui se balance dessous : blesse, renvoie bombe et boulets.", icon = "item_pendulum", cat = ItemCategory.Trap, size = Vector2Int.one, weight = 0.8f, surface = true },
            new ItemDef { id = "keg", name = "Tonneau de poudre", desc = "On peut monter dessus... il explose peu après, puis disparaît !", icon = "item_keg", cat = ItemCategory.Trap, size = Vector2Int.one, weight = 0.8f },
            new ItemDef { id = "puddle", name = "Miel de rhum", desc = "Enduit une face d'un bloc (n'occupe pas de case) : ralentit qui le touche. Colle les objets aux plateformes mobiles. R : face.", icon = "item_puddle", cat = ItemCategory.Trap, size = Vector2Int.one, rot = RotationMode.Four, weight = 0.7f, overlay = true },
            new ItemDef { id = "whale", name = "Baleine affamée", desc = "Aspire la bombe et les boulets comme un trou noir, puis les recrache. R : 8 directions.", icon = "item_whale", cat = ItemCategory.Obstacle, size = Vector2Int.one, rot = RotationMode.Eight, sideways = true, weight = 0.6f },
            new ItemDef { id = "door", name = "Porte magique", desc = "Se relie à la porte suivante. Ouverte : les joueurs y entrent et ressortent par l'autre.", icon = "item_door", cat = ItemCategory.Obstacle, size = new Vector2Int(1, 2), weight = 0.65f },
            new ItemDef { id = "potion_heal", name = "Potion de vie", desc = "Rend un cœur. Réapparaît après un moment.", icon = "item_potion_red", cat = ItemCategory.Bonus, size = Vector2Int.one, weight = 0.55f },
            new ItemDef { id = "coin", name = "Pièce d'or", desc = "Ramasse-la et survis : +10 points (elle est alors consommée). Si tu meurs, elle tombe !", icon = "item_coin", cat = ItemCategory.Bonus, size = Vector2Int.one, weight = 0.6f },
            new ItemDef { id = "demo1", name = "Démolition (1x1)", desc = "Détruit l'objet ou le bloc visé (et ce qui y est collé). Pas la coque.", icon = "item_demolition_1", cat = ItemCategory.Tool, size = new Vector2Int(1, 1), weight = 0.4f, tool = true },
            new ItemDef { id = "demo3", name = "Démolition (3x3)", desc = "Détruit objets posés et blocs du décor sur 3x3 cases (pas la coque).", icon = "item_demolition_3", cat = ItemCategory.Tool, size = new Vector2Int(3, 3), weight = 0.35f, tool = true },
            new ItemDef { id = "demo5", name = "Démolition (5x5)", desc = "Grosse charge : détruit tout sur 5x5 cases (pas la coque).", icon = "item_demolition_5", cat = ItemCategory.Tool, size = new Vector2Int(5, 5), weight = 0.15f, tool = true },
        };

        /// <summary>Generated items, in the code's order; items added by hand to the list stay after them.</summary>
        static ItemData[] BuildItems(ItemData[] current)
        {
            var list = new List<ItemData>();
            foreach (var d in ItemDefs)
            {
                var item = LoadOrCreate<ItemData>(ItemDir + "/" + d.id + ".asset", out bool created);
                list.Add(item);
                if (!ShouldWrite(created)) continue;
                item.id = d.id;
                item.displayName = d.name;
                item.description = d.desc;
                item.category = d.cat;
                item.icon = S(Gen + "/" + d.icon + ".png");
                item.size = d.size;
                item.rotation = d.rot;
                item.weight = d.weight;
                item.isTool = d.tool;
                item.rotateVisual = !d.fixedVisual;
                item.facesSideways = d.sideways;
                item.isSurface = d.surface;
                item.overlay = d.overlay;
                item.scale = d.scale > 0f ? d.scale : 1f;
                EditorUtility.SetDirty(item);
            }
            return KeepExtras(list, current);
        }

        /// <summary>The generated list, then whatever was added by hand to the current one (not regenerating).</summary>
        static T[] KeepExtras<T>(List<T> generated, T[] current) where T : Object
        {
            if (!_overwrite && current != null)
                foreach (var c in current)
                    if (c != null && !generated.Contains(c)) generated.Add(c);
            return generated.ToArray();
        }

        // ================================================================ Prefabs

        static GameObject NewGO(string name, Transform parent = null, int layer = 0)
        {
            var go = new GameObject(name);
            go.layer = layer;
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        static SpriteRenderer AddSprite(GameObject go, Sprite s, int order)
        {
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sortingOrder = order;
            return sr;
        }

        static GameObject SavePrefab(GameObject go, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            // forces Netcode to generate the GlobalObjectIdHash on the asset
            var no = prefab.GetComponent<NetworkObject>();
            if (no != null)
            {
                var m = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                try { m?.Invoke(no, null); }
                catch (Exception e) { Debug.LogWarning("[PanicOnBoard] OnValidate NetworkObject : " + e.Message); }
                EditorUtility.SetDirty(prefab);
                AssetDatabase.SaveAssetIfDirty(prefab);
            }
            return prefab;
        }

        static PhysicsMaterial2D Material(string name, float friction, float bounce)
        {
            string path = DataDir + "/" + name + ".physicsMaterial2D";
            var m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
            if (m == null)
            {
                m = new PhysicsMaterial2D(name);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (!_overwrite) return m; // tuned in the inspector: keep it
            m.friction = friction;
            m.bounciness = bounce;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ConfigureTransform(NetworkTransform nt, bool rotation)
        {
            nt.SyncPositionX = true;
            nt.SyncPositionY = true;
            nt.SyncPositionZ = false;
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleY = false;
            nt.SyncRotAngleZ = rotation;
            nt.SyncScaleX = false;
            nt.SyncScaleY = false;
            nt.SyncScaleZ = false;
            nt.Interpolate = true;
            nt.PositionThreshold = 0.005f;
            NetTuning.Apply(nt);
        }

        static void BuildPrefabs(GameDatabase db)
        {
            var frictionless = Material("Frictionless", 0f, 0f);
            var bouncy = Material("BombBounce", 0.4f, 0.45f);

            db.playerPrefab = PrefabOrBuild(PrefabDir + "/Player.prefab", () => BuildPlayer(db, frictionless));
            db.bombPrefab = PrefabOrBuild(PrefabDir + "/Bomb.prefab", () => BuildBomb(db, bouncy));
            db.gameManagerPrefab = PrefabOrBuild(PrefabDir + "/GameManager.prefab", () =>
            {
                var gm = NewGO("GameManager");
                gm.AddComponent<NetworkObject>();
                gm.AddComponent<GameManager>();
                gm.AddComponent<BuildManager>();
                return SavePrefab(gm, PrefabDir + "/GameManager.prefab");
            });

            foreach (var item in db.items)
            {
                if (item == null) continue;
                if (item.isTool) { item.prefab = null; EditorUtility.SetDirty(item); continue; }
                if (!_overwrite && item.prefab != null) { _kept++; continue; }
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Item_" + item.id + ".prefab");
                if (!_overwrite && existing != null) { item.prefab = existing; _kept++; }
                else { item.prefab = BuildPlaceable(item, db); _created++; }
                EditorUtility.SetDirty(item);
            }
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The prefab at <paramref name="path"/> if it exists (unless regenerating), else built.</summary>
        static GameObject PrefabOrBuild(string path, Func<GameObject> build)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!_overwrite && existing != null) { _kept++; return existing; }
            _created++;
            return build();
        }

        static GameObject BuildPlayer(GameDatabase db, PhysicsMaterial2D mat)
        {
            var root = NewGO("Player", null, LPlayer);
            root.AddComponent<NetworkObject>();
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
            var box = root.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.5f, 0.76f);
            box.offset = new Vector2(0f, 0.41f);
            box.edgeRadius = 0.03f;
            box.sharedMaterial = mat;
            ConfigureTransform(root.AddComponent<OwnerNetworkTransform>(), false);
            root.AddComponent<NetworkRigidbody2D>();
            root.AddComponent<PlayerState>();
            root.AddComponent<PlayerController>();
            var vis = root.AddComponent<PlayerVisual>();

            var squash = NewGO("Squash", root.transform, LPlayer);
            var body = NewGO("Body", squash.transform, LPlayer);
            vis.squashRoot = squash.transform;
            vis.body = AddSprite(body, db.Skin(0).Portrait, 10);
            vis.animator = body.AddComponent<SpriteAnimator>();
            vis.animator.spriteRenderer = vis.body;

            var ind = NewGO("Indicator", root.transform, LPlayer);
            ind.transform.localPosition = new Vector3(0, 1.2f, 0);
            vis.indicator = AddSprite(ind, db.indicator, 11);

            var shield = NewGO("Shield", root.transform, LPlayer);
            shield.transform.localPosition = new Vector3(0, 0.42f, 0);
            vis.shield = AddSprite(shield, db.ring, 12);
            vis.shield.enabled = false;

            var bubble = NewGO("Bubble", root.transform, LPlayer);
            var bsr = AddSprite(bubble, db.fx.exclamation.IsValid ? db.fx.exclamation.frames[0] : null, 12);
            vis.bubble = bubble.AddComponent<SpriteAnimator>();
            vis.bubble.spriteRenderer = bsr;
            vis.bubble.randomStart = false;
            bubble.SetActive(false);

            return SavePrefab(root, PrefabDir + "/Player.prefab");
        }

        static GameObject BuildBomb(GameDatabase db, PhysicsMaterial2D mat)
        {
            var root = NewGO("Bomb", null, LBomb);
            root.AddComponent<NetworkObject>();
            var rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 2.2f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            var col = root.AddComponent<CircleCollider2D>();
            col.radius = 0.22f;
            col.sharedMaterial = mat;
            ConfigureTransform(root.AddComponent<NetworkTransform>(), true);
            root.AddComponent<NetworkRigidbody2D>();
            var bomb = root.AddComponent<Bomb>();
            bomb.body = rb;

            var visual = NewGO("Visual", root.transform, LBomb);
            bomb.visualRoot = visual.transform;
            var glow = NewGO("Glow", visual.transform, LBomb);
            bomb.glow = AddSprite(glow, db.glow, 19);
            bomb.glow.color = new Color(1, 0.3f, 0.15f, 0);
            var spr = NewGO("Sprite", visual.transform, LBomb);
            bomb.sprite = AddSprite(spr, db.fx.bombOff.IsValid ? db.fx.bombOff.frames[0] : null, 20);
            bomb.animator = spr.AddComponent<SpriteAnimator>();
            bomb.animator.spriteRenderer = bomb.sprite;
            bomb.animator.randomStart = false;
            return SavePrefab(root, PrefabDir + "/Bomb.prefab");
        }

        static GameObject BuildPlaceable(ItemData item, GameDatabase db)
        {
            var root = NewGO("Item_" + item.id);
            root.AddComponent<NetworkObject>();
            var visual = NewGO("Visual", root.transform);
            Placeable pl;
            switch (item.id)
            {
                case "plank1":
                case "plank2":
                case "plank3":
                case "plank4":
                case "plank5":
                case "plank6":
                {
                    pl = root.AddComponent<Placeable>();
                    AddSprite(visual, item.icon, 5);
                    visual.layer = LOneWay;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(item.size.x, 0.22f);
                    c.offset = new Vector2(0f, 0.39f);
                    c.usedByEffector = true;
                    var eff = visual.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    eff.surfaceArc = 160f;
                    eff.useSideFriction = false;
                    break;
                }
                case "crate":
                case "wall":
                {
                    pl = root.AddComponent<Placeable>();
                    AddSprite(visual, item.icon, 5);
                    visual.layer = LGround;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(item.size.x, item.size.y);
                    break;
                }
                case "spikes":
                {
                    pl = root.AddComponent<Spikes>();
                    AddSprite(visual, item.icon, 5);
                    visual.layer = LHazard;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.isTrigger = true;
                    c.size = new Vector2(0.84f, 0.3f);
                    c.offset = new Vector2(0f, -0.35f); // low spikes: the hitbox sticks to the surface
                    break;
                }
                case "cannon":
                {
                    var cannon = root.AddComponent<Cannon>();
                    pl = cannon;
                    var sr = AddSprite(visual, db.fx.cannonIdle, 6);
                    cannon.animator = visual.AddComponent<SpriteAnimator>();
                    cannon.animator.spriteRenderer = sr;
                    cannon.animator.randomStart = false;
                    visual.layer = LGround;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(0.9f, 0.7f);
                    c.offset = new Vector2(0f, -0.15f);
                    break;
                }
                case "keg":
                {
                    var keg = root.AddComponent<PowderKeg>();
                    pl = keg;
                    var sprGo = NewGO("Sprite", visual.transform, LGround);
                    keg.sprite = AddSprite(sprGo, item.icon, 5);
                    visual.layer = LGround;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(0.66f, 0.68f);
                    c.offset = new Vector2(0f, -0.16f);
                    keg.solid = c;
                    break;
                }
                case "platform":
                {
                    var mp = root.AddComponent<MovingPlatform>();
                    pl = mp;
                    var mover = NewGO("Mover", root.transform, LOneWay);
                    var rb = mover.AddComponent<Rigidbody2D>();
                    rb.bodyType = RigidbodyType2D.Kinematic;
                    rb.interpolation = RigidbodyInterpolation2D.Interpolate;
                    mp.mover = rb;
                    var sprGo = NewGO("Sprite", mover.transform, LOneWay);
                    AddSprite(sprGo, item.icon, 6);
                    var c = mover.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(2f, 0.24f);
                    c.offset = new Vector2(0f, 0.38f);
                    c.usedByEffector = true;
                    var eff = mover.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    eff.surfaceArc = 160f;
                    eff.useSideFriction = false;
                    break;
                }
                case "spring":
                {
                    var sp = root.AddComponent<Spring>();
                    pl = sp;
                    var sr = AddSprite(visual, item.icon, 6);
                    sp.animator = visual.AddComponent<SpriteAnimator>();
                    sp.animator.spriteRenderer = sr;
                    sp.animator.randomStart = false;
                    // solid base (ground)
                    var baseGo = NewGO("Base", visual.transform, LGround);
                    var b = baseGo.AddComponent<BoxCollider2D>();
                    b.size = new Vector2(0.98f, 0.34f);
                    b.offset = new Vector2(0f, -0.33f);
                    // bouncing pad
                    var padGo = NewGO("Pad", visual.transform, LHazard);
                    var c = padGo.AddComponent<BoxCollider2D>();
                    c.isTrigger = true;
                    c.size = new Vector2(0.9f, 0.5f);
                    c.offset = new Vector2(0f, 0.08f);
                    break;
                }
                case "fan":
                {
                    var fan = root.AddComponent<Fan>();
                    pl = fan;
                    var sr = AddSprite(visual, item.icon, 6);
                    fan.animator = visual.AddComponent<SpriteAnimator>();
                    fan.animator.spriteRenderer = sr;
                    fan.animator.randomStart = false;
                    visual.layer = LGround;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(0.9f, 0.68f);
                    c.offset = new Vector2(0f, -0.16f);
                    break;
                }
                case "saw":
                {
                    var saw = root.AddComponent<Saw>();
                    pl = saw;
                    // low bar (half a cell, at the bottom of the row) to walk on
                    var barGo = NewGO("Bar", visual.transform, LGround);
                    barGo.transform.localPosition = new Vector3(0f, -0.5f + 15f / 64f, 0f);
                    AddSprite(barGo, db.fx.sawBar != null ? db.fx.sawBar : db.white, 5);
                    var c = barGo.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(3f, 30f / 64f);
                    // blade set in the slot (top row)
                    var blade = NewGO("Blade", visual.transform);
                    blade.transform.localPosition = new Vector3(0f, Saw.BladeLocalY, 0f);
                    AddSprite(blade, db.fx.saw, 4);
                    blade.transform.localScale = Vector3.one * 1.15f; // 1 cell wide: half above the bar
                    saw.blade = blade.transform;
                    break;
                }
                case "pendulum":
                {
                    var pen = root.AddComponent<Pendulum>();
                    pl = pen;
                    // thin beam at the top of the cell: platform passable from below
                    AddSprite(visual, db.fx.pendulumBlock != null ? db.fx.pendulumBlock : db.fx.pendulumAnchor, 6);
                    visual.layer = LOneWay;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(1f, 0.26f);
                    c.offset = new Vector2(0f, 0.37f);
                    c.usedByEffector = true;
                    var eff = visual.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    eff.surfaceArc = 160f;
                    eff.useSideFriction = false;
                    var ball = NewGO("Ball", root.transform);
                    AddSprite(ball, db.fx.cannonBall, 7);
                    ball.transform.localScale = Vector3.one * 1.5f;
                    pen.ball = ball.transform;
                    break;
                }
                case "puddle":
                {
                    pl = root.AddComponent<RumPuddle>();
                    AddSprite(visual, item.icon, 8); // over the coated block
                    break;
                }
                case "coin":
                {
                    var coin = root.AddComponent<Coin>();
                    pl = coin;
                    var sprGo = NewGO("Sprite", visual.transform, LHazard);
                    coin.sprite = AddSprite(sprGo, db.fx.coinSpin.IsValid ? db.fx.coinSpin.frames[0] : item.icon, 9);
                    sprGo.transform.localScale = Vector3.one * 1.4f;
                    coin.animator = sprGo.AddComponent<SpriteAnimator>();
                    coin.animator.spriteRenderer = coin.sprite;
                    visual.layer = LHazard;
                    var c = visual.AddComponent<CircleCollider2D>();
                    c.isTrigger = true;
                    c.radius = 0.32f;
                    coin.pickup = c;
                    break;
                }
                case "whale":
                {
                    var whale = root.AddComponent<Whale>();
                    pl = whale;
                    var body = NewGO("Body", visual.transform);
                    body.transform.localPosition = new Vector3(0f, -0.5f, 0f);
                    var sr = AddSprite(body, db.fx.whaleIdle.IsValid ? db.fx.whaleIdle.frames[0] : item.icon, 6);
                    whale.animator = body.AddComponent<SpriteAnimator>();
                    whale.animator.spriteRenderer = sr;
                    whale.animator.randomStart = false;
                    break;
                }
                case "door":
                {
                    var door = root.AddComponent<Door>();
                    pl = door;
                    var glowGo = NewGO("Glow", visual.transform);
                    glowGo.transform.localPosition = new Vector3(0f, -0.2f, 0f);
                    glowGo.transform.localScale = new Vector3(1.6f, 2.2f, 1f);
                    door.glow = AddSprite(glowGo, db.glow, 3);
                    var sprGo = NewGO("Sprite", visual.transform);
                    sprGo.transform.localPosition = new Vector3(0f, -1f, 0f); // door pivot at the bottom
                    door.sprite = AddSprite(sprGo, db.fx.doorOpening.IsValid ? db.fx.doorOpening.frames[0] : item.icon, 4);
                    door.animator = sprGo.AddComponent<SpriteAnimator>();
                    door.animator.spriteRenderer = door.sprite;
                    door.animator.randomStart = false;
                    visual.layer = LHazard;
                    var c = visual.AddComponent<BoxCollider2D>();
                    c.isTrigger = true;
                    c.size = new Vector2(0.6f, 1.3f);
                    c.offset = new Vector2(0f, -0.3f);
                    break;
                }
                default: // potions
                {
                    var potion = root.AddComponent<Potion>();
                    pl = potion;
                    potion.kind = PotionKind.Heal;
                    var glowGo = NewGO("Glow", visual.transform, LHazard);
                    potion.glow = AddSprite(glowGo, db.glow, 4);
                    glowGo.transform.localScale = Vector3.one * 1.1f;
                    var sprGo = NewGO("Sprite", visual.transform, LHazard);
                    potion.sprite = AddSprite(sprGo, item.icon, 5);
                    visual.layer = LHazard;
                    var c = visual.AddComponent<CircleCollider2D>();
                    c.isTrigger = true;
                    c.radius = 0.34f;
                    break;
                }
            }
            pl.visualRoot = visual.transform;
            return SavePrefab(root, PrefabDir + "/Item_" + item.id + ".prefab");
        }

        // ================================================================ Scenes

        static void BuildScenes(GameDatabase db)
        {
            if (SceneNeeded("Bootstrap")) BuildBootstrapScene();
            if (SceneNeeded("Menu")) BuildMenuScene(db);
            if (SceneNeeded("Game")) BuildGameScene(db, Layout, "Game", "Le Navire", 0f, false);
            if (SceneNeeded("Game_Fort")) BuildGameScene(db, LayoutFort, "Game_Fort", "La Forteresse", 2f, true);
            if (SceneNeeded("Game_Isles")) BuildIslesScene(db);
        }

        /// <summary>Build this scene? Only if it does not exist yet, unless regenerating.</summary>
        static bool SceneNeeded(string name)
        {
            bool exists = File.Exists(SceneDir + "/" + name + ".unity");
            return ShouldWrite(!exists);
        }

        static Camera MakeCamera(Color bg, float size = 8.7f)
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = size;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.transform.position = new Vector3(0, 0, -10);
            go.AddComponent<AudioListener>();
            return cam;
        }

        static readonly Color Navy = new Color(50 / 255f, 52 / 255f, 67 / 255f);

        static void BuildBootstrapScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MakeCamera(Navy);
            var go = new GameObject("NetworkManager");
            var nm = go.AddComponent<NetworkManager>();
            var utp = go.AddComponent<UnityTransport>();
            go.AddComponent<NetBootstrap>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.EnableSceneManagement = true;
            nm.NetworkConfig.TickRate = 50;
            nm.NetworkConfig.PlayerPrefab = null;
            utp.SetConnectionData("127.0.0.1", DirectIpService.DefaultPort, "0.0.0.0");
            EditorUtility.SetDirty(nm);
            EditorSceneManager.SaveScene(scene, SceneDir + "/Bootstrap.unity");
        }

        static void BuildMenuScene(GameDatabase db)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MakeCamera(new Color(0.13f, 0.11f, 0.16f));
            new GameObject("Menu").AddComponent<MenuUI>();
            EditorSceneManager.SaveScene(scene, SceneDir + "/Menu.unity");
        }

        static readonly Color IslesSky = new Color(221 / 255f, 198 / 255f, 161 / 255f);

        static void BuildGameScene(GameDatabase db, string[] Layout, string sceneName, string displayName, float startGrace, bool guaranteeDemolition,
            ArenaMap.TileStyle style = ArenaMap.TileStyle.Ship)
        {
            bool isles = style == ArenaMap.TileStyle.Island;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            int h = Layout.Length, w = Layout[0].Length;
            char At(int x, int y) => (x < 0 || y < 0 || x >= w || y >= h) ? '~' : Layout[h - 1 - y][x];
            bool Solid(int x, int y) => At(x, y) == '#';
            // what each side of a wall sees: s = wall, i = inside a room, v = void
            char Kind(int x, int y) { char c = At(x, y); return c == '#' ? 's' : c == '~' ? 'v' : 'i'; }

            var cam = MakeCamera(isles ? IslesSky : Navy);
            var rig = cam.gameObject.AddComponent<CameraRig>();
            rig.arenaSize = new Vector2(w, h);
            rig.arenaCenter = new Vector2(w * 0.5f, h * 0.5f);
            cam.transform.position = new Vector3(w * 0.5f, h * 0.5f, -10);

#if PB_URP
            var gl = new GameObject("Global Light 2D").AddComponent<Light2D>();
            gl.lightType = Light2D.LightType.Global;
            gl.intensity = 0.85f;
            gl.color = new Color(1f, 0.95f, 0.9f);
            ApplyToAllSortingLayers(gl);
#endif

            // Logical arena
            var arenaGo = new GameObject("Arena");
            var arena = arenaGo.AddComponent<ArenaMap>();
            arena.layout = string.Join("\n", Layout);
            arena.origin = Vector2.zero;
            arena.displayName = displayName;
            arena.startGrace = startGrace;
            arena.guaranteeDemolition = guaranteeDemolition;
            arena.tileStyle = style;
            if (isles)
            {
                arena.tidalWater = true;
                arena.waterLow = IslesWaterLow;
                arena.waterHigh = IslesWaterHigh;
            }

            // Tilemaps
            var tiles = BuildTiles();
            var grid = new GameObject("Grid").AddComponent<Grid>();
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(grid.transform, false);
            var bg = bgGo.AddComponent<Tilemap>();
            bgGo.AddComponent<TilemapRenderer>().sortingOrder = -100;
            var groundGo = new GameObject("Ground") { layer = LGround };
            groundGo.transform.SetParent(grid.transform, false);
            var ground = groundGo.AddComponent<Tilemap>();
            groundGo.AddComponent<TilemapRenderer>().sortingOrder = 0;
            // collisions: generated at start by ArenaMap from the layout

            // back wall only in rooms; the void stays navy (camera background colour)
            // (islands: no back wall, it is sky and sea)
            char IsleKind(int x, int y) => Solid(x, y) ? 's' : 'a';
            if (!isles)
                for (int x = 0; x < w; x++)
                    for (int y = 0; y < h; y++)
                        if (Kind(x, y) == 'i') bg.SetTile(new Vector3Int(x, y, 0), tiles.bg);
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (!Solid(x, y)) continue;
                    var pos = new Vector3Int(x, y, 0);
                    if (isles) ground.SetTile(pos, IsleTile("" + IsleKind(x, y + 1) + IsleKind(x + 1, y) + IsleKind(x, y - 1) + IsleKind(x - 1, y)));
                    else ground.SetTile(pos, tiles.Get("" + Kind(x, y + 1) + Kind(x + 1, y) + Kind(x, y - 1) + Kind(x - 1, y)));
                }
            if (isles) BuildIslesBackdrop(db, Layout);

            // Pass-through platforms
            var platforms = new GameObject("Platforms");
            for (int y = 0; y < h; y++)
            {
                int x = 0;
                while (x < w)
                {
                    if (At(x, y) != '=') { x++; continue; }
                    int start = x;
                    while (x < w && At(x, y) == '=') x++;
                    BuildPlatform(platforms.transform, start, y, x - start);
                }
            }

            if (isles)
            {
                var palms = new GameObject("Palm Platforms");
                var boats = new GameObject("Boats");
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        char c = At(x, y);
                        if (c == 'T')
                        {
                            int below = y - 1;
                            while (below >= 0 && !Solid(x, below)) below--;
                            BuildPalmPlatform(palms.transform, x, y, below + 1);
                        }
                        else if (c == 'K' || c == 'k') BuildBoat(boats.transform, x, c == 'k');
                        else if (Solid(x, y) && !Solid(x, y + 1) && At(x, y + 1) == '.' && (x * 7 + y * 3) % 5 == 0)
                        {
                            // grass tufts on top of the islands
                            var grass = NewGO("Grass", palms.transform);
                            grass.transform.position = new Vector3(x + 0.5f, y + 1.5f, 0);
                            AddSprite(grass, S(Gen + "/Isles/grass_" + ((x + y) % 2) + ".png"), -7);
                            PlantOn(grass, x, y);
                        }
                    }
            }

            // Scenery
            var decor = new GameObject("Decor");
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, y);
                    // common start (several 'S' side by side): a decorative door every other one
                    if (c == 'S') { int k = 0; while (At(x - 1 - k, y) == 'S') k++; if (k % 2 == 1) c = '.'; }
                    if (isles && c == 'S') continue; // no hold door on an island
                    BuildDecor(decor.transform, db, c, x, y);
                }

            arena.groundTilemap = ground;
            arena.backgroundTilemap = isles ? null : bg;
            arena.backgroundTile = isles ? null : tiles.bg;
            var entries = new List<ArenaMap.TileEntry>();
            string kinds = isles ? "sa" : "siv";
            foreach (var t in kinds)
                foreach (var r in kinds)
                    foreach (var b in kinds)
                        foreach (var l in kinds)
                        {
                            string key = "" + t + r + b + l;
                            entries.Add(new ArenaMap.TileEntry { key = key, tile = isles ? IsleTile(key) : tiles.Get(key) });
                        }
            arena.wallTiles = entries.ToArray();
            AssetDatabase.SaveAssets();
            new GameObject("HUD").AddComponent<HudUI>();

            EditorSceneManager.SaveScene(scene, SceneDir + "/" + sceneName + ".unity");
        }

#if PB_URP
        static void ApplyToAllSortingLayers(Light2D light)
        {
            var so = new SerializedObject(light);
            var p = so.FindProperty("m_ApplyToSortingLayers");
            if (p == null || !p.isArray) return;
            var layers = SortingLayer.layers;
            p.arraySize = layers.Length;
            for (int i = 0; i < layers.Length; i++) p.GetArrayElementAtIndex(i).intValue = layers[i].id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
#endif

        class TileSet
        {
            public TileBase bg;
            readonly Dictionary<string, TileBase> _cache = new Dictionary<string, TileBase>();

            /// <summary>Tile made of the tileset's real pixels for an up/right/down/left configuration.</summary>
            public TileBase Get(string key)
            {
                if (_cache.TryGetValue(key, out var t)) return t;
                var tile = LoadOrCreate<Tile>(TileDir + "/Wall_" + key + ".asset");
                tile.sprite = S(Gen + "/Tiles/tile_" + key + ".png");
                tile.colliderType = Tile.ColliderType.None;
                EditorUtility.SetDirty(tile);
                _cache[key] = tile;
                return tile;
            }
        }

        static readonly Dictionary<string, TileBase> _isleTiles = new Dictionary<string, TileBase>();

        /// <summary>Island tile (Treasure Hunters pack) for an up/right/down/left configuration (s = block, a = air).</summary>
        static TileBase IsleTile(string key)
        {
            if (_isleTiles.TryGetValue(key, out var t) && t != null) return t;
            var tile = LoadOrCreate<Tile>(TileDir + "/Isle_" + key + ".asset");
            tile.sprite = S(Gen + "/Isles/isle_" + key + ".png");
            tile.colliderType = Tile.ColliderType.None;
            EditorUtility.SetDirty(tile);
            _isleTiles[key] = tile;
            return tile;
        }

        /// <summary>Repeated sprite (Tiled mode) covering a world rectangle, centred.</summary>
        static SpriteRenderer TiledSprite(Transform parent, string name, Sprite s, Vector2 center, Vector2 size, int order)
        {
            var go = NewGO(name, parent);
            go.transform.position = center;
            var sr = AddSprite(go, s, order);
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            sr.size = size;
            return sr;
        }

        /// <summary>Flat colour (stretched 8 px sprite) covering a world rectangle.</summary>
        static void FillRect(Transform parent, string name, Sprite s, Vector2 min, Vector2 max, int order)
        {
            var go = NewGO(name, parent);
            go.transform.position = (min + max) * 0.5f;
            var sr = AddSprite(go, s, order);
            Vector2 sz = s != null ? (Vector2)s.bounds.size : Vector2.one;
            go.transform.localScale = new Vector3((max.x - min.x) / sz.x, (max.y - min.y) / sz.y, 1f);
        }

        /// <summary>
        /// The Archipelago: evening sky, clouds, horizon and distant sea with its glints (each plane follows the camera, see BackdropLayer), then the deadly water in the foreground
        /// (animated waves, semi-transparent to show the foot of the islands).
        /// </summary>
        static void BuildIslesBackdrop(GameDatabase db, string[] layout)
        {
            int h = layout.Length, w = layout[0].Length;
            float surface = IslesWaterHigh;     // the horizon lines up with the high tide
            const float margin = 8f;
            float x0 = -margin, x1 = w + margin, width = x1 - x0, cx = (x0 + x1) * 0.5f;
            string I = Gen + "/Isles/";
            var root = new GameObject("Backdrop").transform;

            float horizon = surface + 3.5f;
            var sky = S(I + "bg_sky.png");
            var clouds = S(I + "clouds_big.png");
            float skyH = sky != null ? sky.bounds.size.y : 5f, cloudH = clouds != null ? clouds.bounds.size.y : 3f;
            FillRect(root, "Sky", S(I + "sky_fill.png"), new Vector2(x0, horizon + skyH - 0.05f), new Vector2(x1, h + margin), -210);
            TiledSprite(root, "Sky Gradient", sky, new Vector2(cx, horizon + skyH * 0.5f), new Vector2(width, skyH), -200);
            // the bank of clouds on the horizon: one more picture on each side, for the wind and the camera
            float bank = clouds != null ? clouds.bounds.size.x : 14f;
            var far = TiledSprite(root, "Clouds", clouds, new Vector2(cx, horizon + cloudH * 0.5f), new Vector2(width + bank * 2f, cloudH), -195);
            FollowCamera(far.gameObject, 0.6f, cx, 0.12f, bank);
            FillRect(root, "Sea", S(I + "sea_fill.png"), new Vector2(x0, -margin), new Vector2(x1, horizon), -190);
            FillRect(root, "Horizon", S(Gen + "/white.png"), new Vector2(x0, horizon - 0.0625f), new Vector2(x1, horizon), -189);

            // small drifting clouds, nearer than the bank
            var drifting = NewGO("Small Clouds", root).transform;
            FollowCamera(drifting.gameObject, 0.45f, cx);
            float[] cy = { h - 4f, h - 2f, h - 6.5f, h - 3f, h - 8f };
            for (int i = 0; i < cy.Length; i++)
            {
                var c = NewGO("Cloud", drifting);
                c.transform.position = new Vector3(w * (0.12f + 0.21f * i), cy[i], 0);
                AddSprite(c, S(I + "cloud_" + (i % 3) + ".png"), -185);
                var d = c.AddComponent<Drift>();
                d.speed = 0.15f + 0.07f * (i % 3);
                d.minX = x0;
                d.maxX = x1;
            }

            // glints on the sea: small and close together near the horizon, large and spread out near us. Low tide uncovers the lowest rows
            var rows = new (string size, float y, float step)[]
            {
                ("small", horizon - 0.5f, 7f), ("small", horizon - 1.1f, 8f), ("medium", horizon - 1.9f, 9f), ("medium", horizon - 3f, 10f),
                ("big", horizon - 4.4f, 15f), ("big", horizon - 6.4f, 17f), ("big", horizon - 8.8f, 18f), ("big", horizon - 11.4f, 20f),
            };
            for (int row = 0; row < rows.Length; row++)
            {
                var (size, y, step) = rows[row];
                var line = NewGO("Glints", root).transform;
                FollowCamera(line.gameObject, Mathf.Lerp(0.35f, 0.1f, row / (rows.Length - 1f)), cx);
                var frames = new Sprite[4];
                for (int i = 0; i < 4; i++) frames[i] = S(I + "glint_" + size + "_" + i + ".png");
                int n = 0;
                for (float x = x0 - 6f + row * 3.7f % step; x < x1 + 6f; x += step, n++)
                {
                    var g = NewGO("Glint", line);
                    // irregular, but the same at every generation
                    g.transform.position = new Vector3(x + (n * 7 + row * 3) % 5 * 0.6f, y + (n * 5 + row) % 3 * 0.15f, 0);
                    var gsr = AddSprite(g, frames[0], -188);
                    var ga = g.AddComponent<SpriteAnimator>();
                    ga.spriteRenderer = gsr;
                    ga.autoPlay = Anim("Glint", frames, 10f, true); // started on a random frame: they do not blink together
                }
            }

            // foreground water (deadly): follows the tide (WaterRig), wave tops 0.2 above the logical surface
            var water = NewGO("Water", root);
            water.transform.position = new Vector3(0, IslesWaterLow + 0.2f, 0);
            water.AddComponent<WaterRig>().surfaceOffset = 0.2f;
            var tops = new Sprite[4];
            for (int i = 0; i < 4; i++) tops[i] = S(I + "water_top_" + i + ".png");
            var top = TiledSprite(water.transform, "Water Surface", tops[0], new Vector2(cx, IslesWaterLow + 0.2f - 0.5f), new Vector2(width, 1f), 60);
            var anim = top.gameObject.AddComponent<SpriteAnimator>();
            anim.spriteRenderer = top;
            anim.randomStart = false;
            anim.autoPlay = Anim("Water", tops, 7f, true);
            float depth = h + margin * 2f;      // deep enough for both high and low tide
            TiledSprite(water.transform, "Water Body", S(I + "water_body.png"), new Vector2(cx, IslesWaterLow + 0.2f - 1f - depth * 0.5f), new Vector2(width, depth), 60);
        }

        /// <summary>This scenery stands on a block of the map: it disappears with it when it is dug out.</summary>
        static void PlantOn(GameObject go, int x, int y) => go.AddComponent<Rooted>().ground = new Vector2Int(x, y);

        /// <summary>Makes a piece of scenery follow the camera (see <see cref="BackdropLayer"/>).</summary>
        static void FollowCamera(GameObject go, float follow, float centreX, float wind = 0f, float period = 0f)
        {
            var layer = go.AddComponent<BackdropLayer>();
            layer.follow = follow;
            layer.centreX = centreX;
            layer.wind = wind;
            layer.period = period;
        }

        /// <summary>Palm platform: pass-through foliage (like a plank), decorative trunk down to the ground.</summary>
        static void BuildPalmPlatform(Transform parent, int x, int y, int groundTop)
        {
            var go = NewGO("Palm Platform", parent, LOneWay);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0);
            PlantOn(go, x, groundTop - 1);
            var frames = new Sprite[4];
            for (int i = 0; i < 4; i++) frames[i] = S(Gen + "/Isles/palmtop_" + i + ".png");
            var top = NewGO("Fronds", go.transform, LOneWay);
            var sr = AddSprite(top, frames[0], 2);
            var anim = top.AddComponent<SpriteAnimator>();
            anim.spriteRenderer = sr;
            anim.autoPlay = Anim("Palm Top", frames, 6f, true);
            for (int yy = groundTop; yy < y; yy++)
            {
                var trunk = NewGO("Trunk", go.transform);
                trunk.transform.position = new Vector3(x + 0.5f, yy, 0); // its picture is held by the bottom, like the other palms
                AddSprite(trunk, S(Gen + "/Isles/palm_trunk.png"), -6);
            }
            var c = go.AddComponent<BoxCollider2D>();
            c.size = new Vector2(1.2f, 0.22f);
            c.offset = new Vector2(0, 0.36f);
            c.usedByEffector = true;
            var eff = go.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true;
            eff.surfaceArc = 160f;
            eff.useSideFriction = false;
        }

        /// <summary>Archipelago boat: solid floating platform (rises and falls with the tide).</summary>
        static void BuildBoat(Transform parent, int x, bool faceLeft)
        {
            var go = NewGO("Boat", parent, LGround);
            go.transform.position = new Vector3(x + 0.5f, IslesWaterLow + 0.1f, 0);
            var body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            var boat = go.AddComponent<FloatingBoat>();
            boat.draft = 0.1f;
            var hullFrames = new Sprite[6];
            for (int i = 0; i < 6; i++) hullFrames[i] = S(Gen + "/Isles/boat_" + i + ".png");
            var hull = NewGO("Hull", go.transform, LGround);
            var sr = AddSprite(hull, hullFrames[0], 3);
            sr.flipX = faceLeft;
            var anim = hull.AddComponent<SpriteAnimator>();
            anim.spriteRenderer = sr;
            anim.autoPlay = Anim("Boat", hullFrames, 8f, true);
            var sailFrames = new Sprite[8];
            for (int i = 0; i < 8; i++) sailFrames[i] = S(Gen + "/Isles/sail_" + i + ".png");
            var sail = NewGO("Sail", go.transform);
            sail.transform.localPosition = new Vector3(faceLeft ? -0.1f : 0.1f, 0.375f + 0.78f, 0);
            var ss = AddSprite(sail, sailFrames[0], -3);
            ss.flipX = faceLeft;
            var sanim = sail.AddComponent<SpriteAnimator>();
            sanim.spriteRenderer = ss;
            sanim.autoPlay = Anim("Sail", sailFrames, 8f, true);
            var c = go.AddComponent<BoxCollider2D>();
            c.size = new Vector2(2.3f, 0.6f);
            c.offset = new Vector2(0f, 0.075f);
        }

        static TileSet BuildTiles()
        {
            var set = new TileSet();
            var bg = LoadOrCreate<Tile>(TileDir + "/Background.asset");
            bg.sprite = S(Gen + "/Tiles/bg_wall.png");
            bg.colliderType = Tile.ColliderType.None;
            EditorUtility.SetDirty(bg);
            set.bg = bg;
            return set;
        }

        static void BuildPlatform(Transform parent, int x, int y, int length)
        {
            var go = NewGO("Platform", parent, LOneWay);
            go.transform.position = new Vector3(x + length * 0.5f, y + 0.5f, 0);
            for (int i = 0; i < length; i++)
            {
                string spr = length == 1 ? "platform_single" : i == 0 ? "platform_left" : i == length - 1 ? "platform_right" : "platform_mid";
                var piece = NewGO("piece", go.transform, LOneWay);
                piece.transform.localPosition = new Vector3(-length * 0.5f + i + 0.5f, 0, 0);
                AddSprite(piece, S(Gen + "/" + spr + ".png"), 1);
            }
            var c = go.AddComponent<BoxCollider2D>();
            c.size = new Vector2(length, 0.22f);
            c.offset = new Vector2(0, 0.39f);
            c.usedByEffector = true;
            var eff = go.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true;
            eff.surfaceArc = 160f;
            eff.useSideFriction = false;
        }

        static void BuildDecor(Transform parent, GameDatabase db, char c, int x, int y)
        {
            var fx = db.fx;
            Vector3 bottom = new Vector3(x + 0.5f, y, 0);
            Vector3 center = new Vector3(x + 0.5f, y + 0.5f, 0);
            switch (c)
            {
                case 'P':
                {
                    // animated palm (Treasure Hunters pack), behind the players
                    var go = NewGO("Palm", parent);
                    go.transform.position = bottom;
                    PlantOn(go, x, y - 1);
                    var frames = new Sprite[4];
                    for (int i = 0; i < 4; i++) frames[i] = S(Gen + "/Isles/palm_" + i + ".png");
                    var sr = AddSprite(go, frames[0], -8);
                    var anim = go.AddComponent<SpriteAnimator>();
                    anim.spriteRenderer = sr;
                    anim.autoPlay = Anim("Palm", frames, 6f, true);
                    break;
                }
                case 'F':
                {
                    var go = NewGO("Flag", parent);
                    go.transform.position = bottom;
                    PlantOn(go, x, y - 1);
                    var frames = new Sprite[9];
                    for (int i = 0; i < 9; i++) frames[i] = S(Gen + "/Isles/flag_" + i + ".png");
                    var sr = AddSprite(go, frames[0], -8);
                    var anim = go.AddComponent<SpriteAnimator>();
                    anim.spriteRenderer = sr;
                    anim.autoPlay = Anim("Flag", frames, 10f, true);
                    break;
                }
                case 'c':
                {
                    var go = NewGO("Candle", parent);
                    go.transform.position = bottom;
                    var sr = AddSprite(go, fx.candle.IsValid ? fx.candle.frames[0] : null, -5);
                    var anim = go.AddComponent<SpriteAnimator>();
                    anim.spriteRenderer = sr;
                    anim.autoPlay = fx.candle;
                    var glow = NewGO("Glow", go.transform);
                    glow.transform.localPosition = new Vector3(0, 0.45f, 0);
                    glow.transform.localScale = Vector3.one * 2.6f;
                    var gsr = AddSprite(glow, db.glow, -6);
                    gsr.color = new Color(1f, 0.72f, 0.4f, 0.22f);
                    var flicker = glow.AddComponent<LightFlicker>();
                    flicker.halo = gsr;
#if PB_URP
                    var lgo = NewGO("Light", go.transform);
                    lgo.transform.localPosition = new Vector3(0, 0.45f, 0);
                    var l = lgo.AddComponent<Light2D>();
                    l.lightType = Light2D.LightType.Point;
                    l.pointLightOuterRadius = 3.6f;
                    l.pointLightInnerRadius = 0.2f;
                    l.intensity = 0.9f;
                    l.color = new Color(1f, 0.7f, 0.4f);
                    ApplyToAllSortingLayers(l);
                    lgo.AddComponent<LightFlicker>();
#endif
                    break;
                }
                case 'w':
                {
                    var go = NewGO("Window", parent);
                    go.transform.position = center;
                    AddSprite(go, fx.window, -20);
                    var ray = NewGO("Light", go.transform);
                    ray.transform.localPosition = new Vector3(-0.2f, 0.2f, 0);
                    var rsr = AddSprite(ray, fx.windowLight, -19);
                    rsr.color = new Color(1f, 1f, 1f, 0.25f);
                    break;
                }
                case 'k':
                {
                    var go = NewGO("Chain", parent);
                    go.transform.position = new Vector3(x + 0.5f, y + 1f, 0);
                    var sr = AddSprite(go, fx.chainBig, -15);
                    var anim = go.AddComponent<SpriteAnimator>();
                    anim.spriteRenderer = sr;
                    anim.autoPlay = Anim(Pack + "/7-Objects/10-Big Chain", 8, true);
                    break;
                }
                case 't':
                    PhysicsProp(parent, "Table", fx.table, bottom, 2.5f, false, Color.white);
                    // two bottles on the table
                    for (int i = 0; i < 2; i++)
                    {
                        var bs = fx.bottles[(x + i) % fx.bottles.Length];
                        PhysicsProp(parent, "Bottle", bs, bottom + new Vector3(-0.3f + i * 0.55f, fx.table.bounds.size.y, 0), 0.3f, true, BottleColor(bs));
                    }
                    break;
                case 'h': PhysicsProp(parent, "Chair", fx.chair, bottom, 1.2f, false, Color.white); break;
                case 'b': PhysicsProp(parent, "Barrel", fx.barrel, bottom, 3f, false, Color.white); break;
                case 'x': PhysicsProp(parent, "Skull", fx.skull, bottom, 0.4f, false, Color.white); break;
                case 'p':
                {
                    var bs = fx.bottles[(x * 7 + y) % fx.bottles.Length];
                    PhysicsProp(parent, "Bottle", bs, bottom, 0.3f, true, BottleColor(bs));
                    break;
                }
                case 'S':
                {
                    var go = NewGO("Door", parent);
                    go.transform.position = bottom;
                    var sr = AddSprite(go, fx.doorOpening.IsValid ? fx.doorOpening.frames[0] : null, -12);
                    sr.color = new Color(0.85f, 0.85f, 0.9f);
                    break;
                }
            }
        }

        static Color BottleColor(Sprite s)
        {
            string n = s != null ? s.name.ToLowerInvariant() : "";
            if (n.Contains("blue")) return new Color(0.45f, 0.65f, 1f);
            if (n.Contains("green")) return new Color(0.5f, 0.9f, 0.5f);
            return new Color(1f, 0.45f, 0.45f);
        }

        /// <summary>Physical prop (Props layer: blocks neither the players nor the bomb).</summary>
        static void PhysicsProp(Transform parent, string name, Sprite sprite, Vector3 bottom, float mass, bool breakable, Color shards)
        {
            if (sprite == null) return;
            var go = NewGO(name, parent, LProps);
            // centred pivot: the prop sits on the surface
            go.transform.position = bottom + new Vector3(0, sprite.bounds.extents.y + 0.01f, 0);
            AddSprite(go, sprite, 3);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.mass = mass;
            rb.gravityScale = 2f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.sleepMode = RigidbodySleepMode2D.StartAsleep;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = (Vector2)sprite.bounds.size * 0.92f;
            var prop = go.AddComponent<PanicOnBoard.Prop>();
            prop.breakable = breakable;
            prop.shardColor = shards;
            prop.nudge = breakable ? 0.6f : 1f;
        }
    }
}
