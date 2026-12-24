using System;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Frame by frame animation (no Mecanim: simpler to sync).</summary>
    [Serializable]
    public class SpriteAnim
    {
        public string name;
        public Sprite[] frames;
        public float fps = 14f;
        public bool loop = true;
        public bool IsValid => frames != null && frames.Length > 0;
        public float Duration => IsValid ? frames.Length / Mathf.Max(1f, fps) : 0f;
    }

    public enum AnimKey : byte
    {
        Idle, Run, JumpAnticipation, Jump, Fall, Ground, Hit, DeadHit, DeadGround,
        Taunt, DoorIn, DoorOut, HoldIdle, HoldRun, Throw, Dash, Punch, WallSlide,
        Dance1, Dance2, Dance3, Dance4
    }

    /// <summary>Source colours of a clothing slot (the pack's exact palette).</summary>
    [Serializable]
    public class PaletteSlot
    {
        public Color32[] colors = new Color32[0];
    }

    /// <summary>
    /// Chroma: new reference colour per clothing slot (palette swap,
    /// shadows kept). No targets = original colours. The tint stays available for effects (ghost).
    /// </summary>
    [Serializable]
    public class SkinVariant
    {
        public string name = "Classique";
        /// <summary>Shown to the player: the text "outfit." + the French name, else this name.</summary>
        public string Name => Loc.Or("outfit." + name, name);
        public Color[] targets = new Color[0];
        public Color tint = Color.white;
        public int unlockLevel;
    }



    /// <summary>Classic: one bomb passed around. Infection: every contact turns a survivor into a bomb.</summary>
    public enum GameMode : byte { Classic, Infection }

    public enum ItemCategory : byte { Obstacle, Trap, Bonus, Tool }

    /// <summary>None : fixe · Flip : gauche/droite · Four : 4 directions (90°) · Eight : 8 directions (45°, canon, baleine).</summary>
    public enum RotationMode : byte { None, Flip, Four, Eight }

    /// <summary>Reusable visual effects and scenery.</summary>
    [Serializable]
    public class FxLibrary
    {
        public SpriteAnim runDust, jumpDust, landDust, explosion, exclamation, interrogation, doorOpening, doorClosing, heartIdle, heartGain, candle, bombOn, bombOff, cannonFire;
        public Sprite cannonIdle, cannonBall, chainBig, chainSmall, window, windowLight, table, chair, skull, barrel;
        public Sprite[] bottles;
        public SpriteAnim chargeBar, chargeFull, whaleIdle, whaleSwallow, whaleSpit, springIdle, springBounce, fanSpin;
        public Sprite star, impact, swing, saw, pendulumAnchor, chainLink, arrow, sawBar, pendulumBlock, springBase;
        public SpriteAnim coinSpin, fanWideSpin, splash;
    }

    [Serializable]
    public class SfxLibrary
    {
        public AudioClip jump, doubleJump, land, dash, throwBomb, bounce, pickup, pass, tick, tickHot, explosion, keg, cannon, hit,
            heal, speed, poison, countdown, go, uiClick, uiHover, place, pick, denied, scoreDown, scoreUp, taunt, respawn, shield, win, whoosh,
            punch, swing, glass, boing, gulp, spit, wallJump, charge, achievement;
        public AudioClip music;
        /// <summary>The Archipelago has its own tune.</summary>
        public AudioClip musicIsles;
        /// <summary>The winner on his crate (<see cref="ResultsShow"/>).</summary>
        public AudioClip musicWin;

        /// <summary>The music of a map (name of its scene).</summary>
        public AudioClip MusicOf(string scene) => scene == "Game_Isles" && musicIsles != null ? musicIsles : music;
    }
}
