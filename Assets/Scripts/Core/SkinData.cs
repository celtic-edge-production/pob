using System;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Un personnage jouable (skin).</summary>
    [CreateAssetMenu(menuName = "Panic on Board/Skin", fileName = "Skin")]
    public class SkinData : ScriptableObject
    {
        public string displayName = "Pirate";
        /// <summary>Shown to the player: the text "skin." + the name of this asset, else <see cref="displayName"/>.</summary>
        public string Name => Loc.Or("skin." + name, displayName);
        [Tooltip("Sens dans lequel regardent les sprites source.")]
        public bool facesRight = true;
        public int unlockLevel;
        [Tooltip("Indexé par AnimKey.")]
        public SpriteAnim[] anims = new SpriteAnim[Enum.GetValues(typeof(AnimKey)).Length];
        [Tooltip("Couleurs exactes des vêtements, par emplacement (du plus clair au plus foncé) : base des chromas.")]
        public PaletteSlot[] palette = new PaletteSlot[0];
        [Tooltip("Décalage de la main (bombe tenue), en unités, sprite regardant à droite.")]
        public Vector2 handOffset = new Vector2(0.32f, 0.42f);

        public Sprite Portrait => Get(AnimKey.Idle)?.frames[0];

        public SpriteAnim Get(AnimKey key)
        {
            var a = Raw(key);
            if (a != null && a.IsValid) return a;
            switch (key)
            {
                case AnimKey.HoldIdle: return Get(AnimKey.Idle);
                case AnimKey.HoldRun: return Get(AnimKey.Run);
                case AnimKey.Throw: return null;
                case AnimKey.Taunt: return Get(AnimKey.JumpAnticipation);
                case AnimKey.Dash: return Get(AnimKey.Jump);
                case AnimKey.Punch: return Get(AnimKey.JumpAnticipation);
                case AnimKey.WallSlide: return Get(AnimKey.Fall);
                case AnimKey.DeadGround: return Get(AnimKey.DeadHit);
                case AnimKey.Dance1:
                case AnimKey.Dance2:
                case AnimKey.Dance3:
                case AnimKey.Dance4: return Get(AnimKey.Taunt);
                case AnimKey.DoorIn:
                case AnimKey.DoorOut: return null;
                case AnimKey.Idle: return null;
                default: return Get(AnimKey.Idle);
            }
        }

        SpriteAnim Raw(AnimKey key)
        {
            int i = (int)key;
            return anims != null && i < anims.Length ? anims[i] : null;
        }
    }
}
