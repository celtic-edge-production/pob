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

namespace PirateBomb.EditorTools
{
    /// <summary>
    /// Génère tout le contenu du jeu à partir des sprites : données, skins, objets, prefabs réseau,
    /// tuiles, scènes et réglages du projet. Ré-exécutable sans risque (les GUID sont conservés).
    /// </summary>
    public static class PirateBombSetup
    {
        // Racine détectée automatiquement : le dossier peut être copié n'importe où sous Assets/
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
            return "Assets/PirateBomb";
        }

        /// <summary>
        /// '~' vide (fond marine), '#' mur, '.' salle, '=' étagère traversable, 'S' spawn, 'B' bombe d'entraînement,
        /// 'w' hublot, 'k' chaîne, 'c' bougie ; décor physique : 'b' tonneau, 'p' bouteille, 'x' crâne, 'h' chaise, 't' table.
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
        /// La Forteresse : grande carte, départ commun dans le hall central. Salles fermées
        /// (potions 'H' / 'V' à l'intérieur) à ouvrir avec la bombe de démolition ; trappe vers la cale.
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
        /// L'Archipel (décor Treasure Hunters, inspiré de « Islands » d'Ultimate Chicken Horse) : deux hautes îles creusées
        /// de grottes, un grand vide entre les deux et deux bateaux qui flottent sur l'eau. La marée change à chaque manche
        /// (basse, haute, basse...) : l'eau tue, la bombe qui y tombe revient à son propriétaire.
        /// '|' murs invisibles collés au flanc extérieur des îles (pas de wall-jump), 'T' palmier-plateforme traversable,
        /// 'K'/'k' bateau tourné vers la droite / la gauche, 'P' palmier de décor, 'F' drapeau, 'H' potion, 'V' pièce.
        /// </summary>
        public static readonly string[] LayoutIsles =
        {
            "...|..................................................................|...",
            "...|..................................................................|...",
            "...|..................................................................|...",
            "...|..................................................................|...",
            "...|..................................................................|...",
            "...|..................................................................|...",
            "...|.....T......................................................T.....|...",
            "...|............T........................................T............|...",
            "...|#P..............................................................P#|...",
            "...|###......S...B.P.F..............................F.P.....S......###|...",
            "...|##################..............................##################|...",
            "...|##################..............................##################|...",
            "...|##################..............................##################|...",
            "...|##################.T..........................T.##################|...",
            "...|########..................................................########|...",
            "...|########..................................................########|...",
            "...|#########..V..........................................V..#########|...",
            "...|####################..........................####################|...",
            "...|##################..............................##################|...",
            "...|#####################........................#####################|...",
            "...|#####################........................#####################|...",
            "...|##################..............................##################|...",
            "...|####################..........................####################|...",
            "...|##################..............................##################|...",
            "...|##################..............................##################|...",
            "...|#########..........T..........................T..........#########|...",
            "...|#########................................................#########|...",
            "...|#########................................................#########|...",
            "...|##########...H......................................H...##########|...",
            "...|####################..........................####################|...",
            "...|####################..........................####################|...",
            "...|####################..........................####################|...",
            "...|####################..........................####################|...",
            "...|####################..........................####################|...",
            "...|####################..........................####################|...",
            "...|####################........K........k........####################|...",
        };
        const float IslesWaterLow = 5f, IslesWaterHigh = 15f;

        static int LGround, LOneWay, LPlayer, LBomb, LHazard, LProps;

        // ================================================================ Menus

        [MenuItem("Pirate Bomb/Setup complet du projet", priority = 0)]
        public static void SetupAll()
        {
            try
            {
                Step("Couches physiques", 0.02f);
                EnsureLayers();
                EnsureFolders();
                Step("Import des sprites (peut prendre une minute)", 0.05f);
                ImportArt();
                Step("Données du jeu", 0.35f);
                var db = BuildDatabase();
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
                EditorUtility.DisplayDialog("Pirate Bomb Party",
                    "Setup terminé !\n\n• Appuie sur Play (scène Bootstrap).\n• « Héberger » en LAN pour tester seul (mets minPlayersToStart à 1 dans Data/GameConfig).\n• Window > Multiplayer > Multiplayer Play Mode pour lancer jusqu'à 4 joueurs dans l'éditeur.\n• Relay : lie le projet à Unity Cloud (Project Settings > Services).", "En avant !");
            }
            catch (Exception e)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Pirate Bomb Party", "Le setup a échoué : " + e.Message + "\nVoir la console.", "OK");
            }
        }

        [MenuItem("Pirate Bomb/Reconstruire uniquement les scènes", priority = 1)]
        public static void RebuildScenesOnly()
        {
            EnsureLayers();
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(ResDir + "/PirateBombDatabase.asset");
            if (db == null) { SetupAll(); return; }
            BuildScenes(db);
            AssetDatabase.SaveAssets();
        }

        static void Step(string msg, float p) => EditorUtility.DisplayProgressBar("Pirate Bomb Party", msg, p);

        // ================================================================ Projet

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
                    || (s.spritePivot - PirateBombTextureImporter.PivotFor(p)).sqrMagnitude > 0.0001f
                    || ti.isReadable != PirateBombTextureImporter.IsCharacter(p))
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
            PlayerSettings.productName = "Pirate Bomb Party";
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "1.0") PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(SceneDir + "/Bootstrap.unity", true),
                new EditorBuildSettingsScene(SceneDir + "/Menu.unity", true),
                new EditorBuildSettingsScene(SceneDir + "/Game.unity", true),
                new EditorBuildSettingsScene(SceneDir + "/Game_Fort.unity", true),
                new EditorBuildSettingsScene(SceneDir + "/Game_Isles.unity", true),
            };
        }

        // ================================================================ Utilitaires d'assets

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        static Sprite S(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) Debug.LogWarning("[PirateBomb] Sprite introuvable : " + path);
            return s;
        }

        static Sprite[] Frames(string folder)
        {
            if (!Directory.Exists(folder)) { Debug.LogWarning("[PirateBomb] Dossier introuvable : " + folder); return new Sprite[0]; }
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
            if (c == null) Debug.LogWarning("[PirateBomb] Son introuvable : " + name);
            return c;
        }

        // ================================================================ Données

        static GameDatabase BuildDatabase()
        {
            var config = LoadOrCreate<GameConfig>(DataDir + "/GameConfig.asset");
            var db = LoadOrCreate<GameDatabase>(ResDir + "/PirateBombDatabase.asset");
            db.config = config;
            db.font = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/PixelifySans-400.ttf");
            db.fontBold = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/PixelifySans-700.ttf");

            // Sprites utilitaires
            db.white = S(Gen + "/white.png");
            db.circle = S(Gen + "/circle.png");
            db.ring = S(Gen + "/ring.png");
            db.glow = S(Gen + "/glow.png");
            db.dot = S(Gen + "/dot.png");
            db.vignette = S(Gen + "/vignette.png");
            db.cursor = S(Gen + "/cursor.png");
            db.indicator = S(Gen + "/indicator.png");
            db.panel = S(Gen + "/panel.png");
            db.panelOutline = S(Gen + "/panel_outline.png");
            db.lockIcon = S(Gen + "/lock.png");
            db.crown = S(Gen + "/crown.png");
            db.heart = S(Pack + "/7-Objects/11-Health Bar/Heart.png");
            db.heartEmpty = db.heart;

            // Effets & décor
            string o = Pack + "/7-Objects";
            var fx = db.fx ?? new FxLibrary();
            fx.runDust = Anim(o + "/13-Run Particles", 18, false);
            fx.jumpDust = Anim(o + "/14-Jump Particles", 18, false);
            fx.landDust = Anim(o + "/15-Fall Particles", 18, false);
            fx.explosion = Anim(o + "/1-BOMB/3-Explotion", 16, false);
            fx.bombOn = Anim(o + "/1-BOMB/2-Bomb On", 14, true);
            fx.bombOff = Anim(o + "/1-BOMB/1-Bomb Off", 1, true);
            fx.exclamation = Anim(o + "/5-Exclamation Dialog/1-Opening", 12, false);
            fx.interrogation = Anim(o + "/4-Interrogation Dialog/1-Opening", 12, false);
            fx.doorOpening = Anim(o + "/2-Door/2-Opening", 12, false);
            fx.doorClosing = Anim(o + "/2-Door/3-Closing", 12, false);
            fx.heartIdle = Anim(o + "/17-Heart/1-Idle", 12, true);
            fx.heartGain = Anim(o + "/17-Heart/2-Live+1", 10, false);
            fx.candle = Anim(o + "/6-Candle", 10, true);
            var cannonFrames = Enumerable.Range(1, 9).Select(i => S(Gen + $"/cannon_{i}.png")).Where(s => s != null).ToArray();
            fx.cannonFire = Anim("Cannon Fire", cannonFrames, 18, false);
            fx.cannonIdle = S(Gen + "/cannon_0.png");
            fx.cannonBall = S(o + "/16-Enemy-Cannon/3-Cannon Ball/1.png");
            fx.chainBig = S(o + "/10-Big Chain/1.png");
            fx.chainSmall = S(o + "/9-Small Chain/1.png");
            fx.window = S(o + "/12-Other Objects/Windows.png");
            fx.windowLight = S(o + "/8-Window Light/1.png");
            fx.table = S(o + "/12-Other Objects/Table.png");
            fx.chair = S(o + "/12-Other Objects/Chair.png");
            fx.skull = S(o + "/12-Other Objects/Skull.png");
            fx.barrel = S(o + "/12-Other Objects/Barrel.png");
            fx.bottles = new[] { S(o + "/12-Other Objects/Blue Bottle.png"), S(o + "/12-Other Objects/Green Bottle.png"), S(o + "/12-Other Objects/Red Bottle.png") };
            fx.chargeBar = Anim(o + "/3-Bomb Bar/1-Charging Bar", 1, false);
            fx.chargeFull = Anim(o + "/3-Bomb Bar/2-Full (Intermitent)", 14, true);
            fx.whaleIdle = Anim(Pack + "/6-Enemy-Whale/1-Idle", 14, true);
            fx.whaleSwallow = Anim(Pack + "/6-Enemy-Whale/8-Swalow (Bomb)", 16, false);
            fx.whaleSpit = Anim(Pack + "/6-Enemy-Whale/7-Attack", 20, false);
            fx.springIdle = Anim("Spring Idle", new[] { S(Gen + "/spring_0.png") }, 1, true);
            fx.springBounce = Anim("Spring Bounce", new[] { S(Gen + "/spring_1.png"), S(Gen + "/spring_0.png"), S(Gen + "/spring_1.png"), S(Gen + "/spring_0.png") }, 16, false);
            fx.fanSpin = Anim("Fan", new[] { S(Gen + "/fan_0.png"), S(Gen + "/fan_1.png"), S(Gen + "/fan_2.png") }, 20, true);
            fx.star = S(Gen + "/star.png");
            fx.impact = S(Gen + "/impact.png");
            fx.swing = S(Gen + "/swing.png");
            fx.saw = S(Gen + "/saw.png");
            fx.pendulumAnchor = S(Gen + "/pendulum_anchor.png");
            fx.chainLink = S(o + "/9-Small Chain/1.png");
            fx.arrow = S(Gen + "/arrow.png");
            fx.sawBar = S(Gen + "/saw_bar.png");
            fx.pendulumBlock = S(Gen + "/pendulum_block.png");
            fx.springBase = S(Gen + "/spring_0.png");
            fx.splash = Anim("Splash", new[] { S(Gen + "/Isles/splash_0.png"), S(Gen + "/Isles/splash_1.png"), S(Gen + "/Isles/splash_2.png"), S(Gen + "/Isles/splash_3.png"), S(Gen + "/Isles/splash_4.png") }, 14, false);
            fx.coinSpin = Anim("Coin", new[] { S(Gen + "/coin_0.png"), S(Gen + "/coin_1.png"), S(Gen + "/coin_2.png"), S(Gen + "/coin_3.png"), S(Gen + "/coin_4.png"), S(Gen + "/coin_5.png") }, 12, true);
            fx.fanWideSpin = Anim("Fan Wide", new[] { S(Gen + "/fanw_0.png"), S(Gen + "/fanw_1.png"), S(Gen + "/fanw_2.png") }, 20, true);
            db.fx = fx;

            // Sons
            var sfx = db.sfx ?? new SfxLibrary();
            sfx.jump = Clip("jump"); sfx.doubleJump = Clip("double_jump"); sfx.land = Clip("land"); sfx.dash = Clip("dash");
            sfx.throwBomb = Clip("throw"); sfx.bounce = Clip("bounce"); sfx.pickup = Clip("pickup"); sfx.pass = Clip("pass");
            sfx.tick = Clip("tick"); sfx.tickHot = Clip("tick_hot"); sfx.explosion = Clip("explosion"); sfx.keg = Clip("keg");
            sfx.cannon = Clip("cannon"); sfx.hit = Clip("hit"); sfx.heal = Clip("heal"); sfx.speed = Clip("speed"); sfx.poison = Clip("poison");
            sfx.countdown = Clip("countdown"); sfx.go = Clip("go"); sfx.uiClick = Clip("ui_click"); sfx.uiHover = Clip("ui_hover");
            sfx.place = Clip("place"); sfx.pick = Clip("pick"); sfx.denied = Clip("denied"); sfx.scoreDown = Clip("score_down");
            sfx.scoreUp = Clip("score_up"); sfx.taunt = Clip("taunt"); sfx.respawn = Clip("respawn"); sfx.shield = Clip("shield");
            sfx.win = Clip("win"); sfx.whoosh = Clip("whoosh"); sfx.music = Clip("music_loop");
            sfx.punch = Clip("punch"); sfx.swing = Clip("swing"); sfx.glass = Clip("glass"); sfx.boing = Clip("boing");
            sfx.gulp = Clip("gulp"); sfx.spit = Clip("spit"); sfx.wallJump = Clip("walljump"); sfx.charge = Clip("charge");
            db.sfx = sfx;

            db.skins = BuildSkins();
            // Chromas : couleur de référence par emplacement de vêtement (principal, secondaire, accessoire)
            db.variants = new[]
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
            };
            db.items = BuildItems();
            EditorUtility.SetDirty(config);
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            return db;
        }

        static SkinData[] BuildSkins()
        {
            var defs = new (string folder, string name, bool right, int level, Vector2 hand)[]
            {
                ("1-Player-Bomb Guy", "Bomb Guy", true, 1, new Vector2(0.3f, 0.36f)),
                ("2-Enemy-Bald Pirate", "Pirate Chauve", false, 2, new Vector2(0.32f, 0.42f)),
                ("3-Enemy-Cucumber", "Concombre", false, 3, new Vector2(0.3f, 0.45f)),
                ("4-Enemy-Big Guy", "Gros Bras", false, 5, new Vector2(0.28f, 0.55f)),
                ("6-Enemy-Whale", "Baleine", false, 7, new Vector2(0.45f, 0.3f)),
                ("5-Enemy-Captain", "Capitaine", false, 10, new Vector2(0.34f, 0.45f)),
            };
            var result = new List<SkinData>();
            int keys = Enum.GetValues(typeof(AnimKey)).Length;
            foreach (var d in defs)
            {
                string folder = Pack + "/" + d.folder;
                var skin = LoadOrCreate<SkinData>(SkinDir + "/" + d.folder + ".asset");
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
                // danses (émotes) générées à partir des poses du pack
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
                result.Add(skin);
            }
            return result.ToArray();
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

        /// <summary>Couleurs exactes des vêtements (relevées dans le pack) : principal, secondaire, accessoire.</summary>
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
            public bool surface;   // on peut y coller pics / miel
            public float scale;    // taille monde d'une case d'objet (0 = 1 tuile)
            public bool overlay;   // n'occupe aucune case (miel)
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

        static ItemData[] BuildItems()
        {
            var list = new List<ItemData>();
            foreach (var d in ItemDefs)
            {
                var item = LoadOrCreate<ItemData>(ItemDir + "/" + d.id + ".asset");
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
                list.Add(item);
            }
            return list.ToArray();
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
            // force la génération du GlobalObjectIdHash de Netcode sur l'asset
            var no = prefab.GetComponent<NetworkObject>();
            if (no != null)
            {
                var m = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                try { m?.Invoke(no, null); }
                catch (Exception e) { Debug.LogWarning("[PirateBomb] OnValidate NetworkObject : " + e.Message); }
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

            db.playerPrefab = BuildPlayer(db, frictionless);
            db.bombPrefab = BuildBomb(db, bouncy);

            var gm = NewGO("GameManager");
            gm.AddComponent<NetworkObject>();
            gm.AddComponent<GameManager>();
            gm.AddComponent<BuildManager>();
            db.gameManagerPrefab = SavePrefab(gm, PrefabDir + "/GameManager.prefab");

            foreach (var item in db.items)
            {
                item.prefab = item.isTool ? null : BuildPlaceable(item, db);
                EditorUtility.SetDirty(item);
            }
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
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
                    c.offset = new Vector2(0f, -0.35f); // pics bas : la hitbox colle à la surface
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
                    // socle plein (sol)
                    var baseGo = NewGO("Base", visual.transform, LGround);
                    var b = baseGo.AddComponent<BoxCollider2D>();
                    b.size = new Vector2(0.98f, 0.34f);
                    b.offset = new Vector2(0f, -0.33f);
                    // plateau rebondissant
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
                    // barre basse (demi-case, en bas de la rangée) sur laquelle on marche
                    var barGo = NewGO("Bar", visual.transform, LGround);
                    barGo.transform.localPosition = new Vector3(0f, -0.5f + 15f / 64f, 0f);
                    AddSprite(barGo, db.fx.sawBar != null ? db.fx.sawBar : db.white, 5);
                    var c = barGo.AddComponent<BoxCollider2D>();
                    c.size = new Vector2(3f, 30f / 64f);
                    // lame montée dans la fente (rangée du haut)
                    var blade = NewGO("Blade", visual.transform);
                    blade.transform.localPosition = new Vector3(0f, Saw.BladeLocalY, 0f);
                    AddSprite(blade, db.fx.saw, 4);
                    blade.transform.localScale = Vector3.one * 1.15f; // Ø 1 case : moitié au-dessus de la barre
                    saw.blade = blade.transform;
                    break;
                }
                case "pendulum":
                {
                    var pen = root.AddComponent<Pendulum>();
                    pl = pen;
                    // poutre fine en haut de la case : plateforme traversable par en dessous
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
                    AddSprite(visual, item.icon, 8); // par-dessus le bloc enduit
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
                    sprGo.transform.localPosition = new Vector3(0f, -1f, 0f); // pivot de la porte en bas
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

        // ================================================================ Scènes

        static void BuildScenes(GameDatabase db)
        {
            BuildBootstrapScene();
            BuildMenuScene(db);
            BuildGameScene(db, Layout, "Game", "Le Navire", 0f, false);
            BuildGameScene(db, LayoutFort, "Game_Fort", "La Forteresse", 2f, true);
            BuildGameScene(db, LayoutIsles, "Game_Isles", "L'Archipel", 1f, false, ArenaMap.TileStyle.Island);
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
            // ce que voit chaque bord d'un mur : s = mur, i = intérieur de salle, v = vide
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

            // Arène logique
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
            // collisions : générées au lancement par ArenaMap à partir du layout

            // mur du fond uniquement dans les salles ; le vide reste marine (couleur de fond caméra)
            // (îles : pas de mur du fond, c'est le ciel et la mer)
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

            // Plateformes traversables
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
                            // touffes d'herbe sur le dessus des îles
                            var grass = NewGO("Grass", palms.transform);
                            grass.transform.position = new Vector3(x + 0.5f, y + 1.5f, 0);
                            AddSprite(grass, S(Gen + "/Isles/grass_" + ((x + y) % 2) + ".png"), -7);
                        }
                    }
            }

            // Décor
            var decor = new GameObject("Decor");
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, y);
                    // départ commun (plusieurs 'S' côte à côte) : une porte de décor sur deux
                    if (c == 'S') { int k = 0; while (At(x - 1 - k, y) == 'S') k++; if (k % 2 == 1) c = '.'; }
                    if (isles && c == 'S') continue; // pas de porte de cale sur une île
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

            /// <summary>Tuile composée des vrais pixels du tileset pour une configuration haut/droite/bas/gauche.</summary>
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

        /// <summary>Tuile d'île (pack Treasure Hunters) pour une configuration haut/droite/bas/gauche (s = bloc, a = air).</summary>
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

        /// <summary>Sprite répété (mode Tiled) couvrant un rectangle monde, centré.</summary>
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

        /// <summary>Aplat de couleur (sprite 8 px étiré) couvrant un rectangle monde.</summary>
        static void FillRect(Transform parent, string name, Sprite s, Vector2 min, Vector2 max, int order)
        {
            var go = NewGO(name, parent);
            go.transform.position = (min + max) * 0.5f;
            var sr = AddSprite(go, s, order);
            Vector2 sz = s != null ? (Vector2)s.bounds.size : Vector2.one;
            go.transform.localScale = new Vector3((max.x - min.x) / sz.x, (max.y - min.y) / sz.y, 1f);
        }

        /// <summary>
        /// L'Archipel : ciel du soir, nuages, horizon et mer au loin, puis l'eau mortelle au premier plan
        /// (vagues animées, semi-transparente pour laisser voir le pied des îles).
        /// </summary>
        static void BuildIslesBackdrop(GameDatabase db, string[] layout)
        {
            int h = layout.Length, w = layout[0].Length;
            float surface = IslesWaterHigh;     // l'horizon se cale sur la marée haute
            const float margin = 8f;
            float x0 = -margin, x1 = w + margin, width = x1 - x0, cx = (x0 + x1) * 0.5f;
            string I = Gen + "/Isles/";
            var root = new GameObject("Backdrop").transform;

            float horizon = surface + 3.5f;
            var sky = S(I + "bg_sky.png");
            var sea = S(I + "bg_sea.png");
            var clouds = S(I + "clouds_big.png");
            float skyH = sky != null ? sky.bounds.size.y : 5f, seaH = sea != null ? sea.bounds.size.y : 2.5f, cloudH = clouds != null ? clouds.bounds.size.y : 3f;
            FillRect(root, "Sky", S(I + "sky_fill.png"), new Vector2(x0, horizon + skyH - 0.05f), new Vector2(x1, h + margin), -210);
            TiledSprite(root, "Sky Gradient", sky, new Vector2(cx, horizon + skyH * 0.5f), new Vector2(width, skyH), -200);
            TiledSprite(root, "Clouds", clouds, new Vector2(cx, horizon + cloudH * 0.5f), new Vector2(width, cloudH), -195);
            TiledSprite(root, "Far Sea", sea, new Vector2(cx, horizon - seaH * 0.5f), new Vector2(width, seaH), -190);
            FillRect(root, "Sea", S(I + "sea_fill.png"), new Vector2(x0, -margin), new Vector2(x1, horizon - seaH + 0.05f), -190);

            // petits nuages qui dérivent
            float[] cy = { h - 4f, h - 2f, h - 6.5f, h - 3f, h - 8f };
            for (int i = 0; i < cy.Length; i++)
            {
                var c = NewGO("Cloud", root);
                c.transform.position = new Vector3(w * (0.12f + 0.21f * i), cy[i], 0);
                AddSprite(c, S(I + "cloud_" + (i % 3) + ".png"), -185);
                var d = c.AddComponent<Drift>();
                d.speed = 0.15f + 0.07f * (i % 3);
                d.minX = x0;
                d.maxX = x1;
            }

            // eau du premier plan (mortelle) : suit la marée (WaterRig), le haut des vagues 0,2 au-dessus de la surface logique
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
            float depth = h + margin * 2f;      // assez profond pour la marée haute comme basse
            TiledSprite(water.transform, "Water Body", S(I + "water_body.png"), new Vector2(cx, IslesWaterLow + 0.2f - 1f - depth * 0.5f), new Vector2(width, depth), 60);
        }

        /// <summary>Palmier-plateforme : feuillage traversable (comme une planche), tronc décoratif jusqu'au sol.</summary>
        static void BuildPalmPlatform(Transform parent, int x, int y, int groundTop)
        {
            var go = NewGO("Palm Platform", parent, LOneWay);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0);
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
                trunk.transform.position = new Vector3(x + 0.5f, yy + 0.5f, 0);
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

        /// <summary>Bateau de l'Archipel : plateforme pleine qui flotte (monte et descend avec la marée).</summary>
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
                    // palmier animé (pack Treasure Hunters), derrière les joueurs
                    var go = NewGO("Palm", parent);
                    go.transform.position = bottom;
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
                    // deux bouteilles posées sur la table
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

        /// <summary>Objet de décor physique (couche Props : ne gêne ni les joueurs ni la bombe).</summary>
        static void PhysicsProp(Transform parent, string name, Sprite sprite, Vector3 bottom, float mass, bool breakable, Color shards)
        {
            if (sprite == null) return;
            var go = NewGO(name, parent, LProps);
            // pivot centré : on pose l'objet sur la surface
            go.transform.position = bottom + new Vector3(0, sprite.bounds.extents.y + 0.01f, 0);
            AddSprite(go, sprite, 3);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.mass = mass;
            rb.gravityScale = 2f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.sleepMode = RigidbodySleepMode2D.StartAsleep;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = (Vector2)sprite.bounds.size * 0.92f;
            var prop = go.AddComponent<PirateBomb.Prop>();
            prop.breakable = breakable;
            prop.shardColor = shards;
            prop.nudge = breakable ? 0.6f : 1f;
        }
    }
}
