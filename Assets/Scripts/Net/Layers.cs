using UnityEngine;

namespace PirateBomb
{
    /// <summary>Couches physiques (créées par le setup) et matrice de collision appliquée au lancement.</summary>
    public static class Layers
    {
        public const string GroundName = "Ground", OneWayName = "OneWay", PlayerName = "Player", BombName = "Bomb", HazardName = "Hazard", PropsName = "Props", BarrierName = "Barrier";
        /// <summary>Barrier : murs invisibles (bloquent joueurs et bombe, mais ni wall-jump ni glissade).</summary>
        public static int Ground = 8, OneWay = 9, Player = 10, Bomb = 11, Hazard = 12, Props = 13, Barrier = 14;

        public static int SolidMask => (1 << Ground) | (1 << OneWay);
        public static int WallMask => 1 << Ground;
        public static int PlayerMask => 1 << Player;
        public static int PropsMask => 1 << Props;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Init()
        {
            Ground = Resolve(GroundName, 8);
            OneWay = Resolve(OneWayName, 9);
            Player = Resolve(PlayerName, 10);
            Bomb = Resolve(BombName, 11);
            Hazard = Resolve(HazardName, 12);
            Props = Resolve(PropsName, 13);
            Barrier = Resolve(BarrierName, 14);
            Physics2D.IgnoreLayerCollision(Barrier, Hazard, true);

            Physics2D.IgnoreLayerCollision(Player, Player, true);
            Physics2D.IgnoreLayerCollision(Player, Bomb, true);
            Physics2D.IgnoreLayerCollision(Bomb, Hazard, true);
            Physics2D.IgnoreLayerCollision(Bomb, Bomb, true);
            Physics2D.IgnoreLayerCollision(Hazard, Hazard, true);
            Physics2D.IgnoreLayerCollision(Hazard, Ground, true);
            Physics2D.IgnoreLayerCollision(Hazard, OneWay, true);
            // décor physique : réagit au monde sans jamais gêner joueurs ni bombe
            Physics2D.IgnoreLayerCollision(Props, Player, true);
            Physics2D.IgnoreLayerCollision(Props, Bomb, true);
            Physics2D.IgnoreLayerCollision(Props, Hazard, true);
        }

        static int Resolve(string name, int fallback)
        {
            int l = LayerMask.NameToLayer(name);
            if (l < 0)
            {
                Debug.LogWarning($"[PirateBomb] Couche '{name}' absente, utilisation de {fallback}. Relance le setup.");
                return fallback;
            }
            return l;
        }
    }
}
