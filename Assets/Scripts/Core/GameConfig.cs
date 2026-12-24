using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>What is behind the main menu.</summary>
    public enum MenuDecor { Ile, Cale, SceneMenu, Bateau }

    /// <summary>All the game's rules and tuning constants, editable in the inspector.</summary>
    [CreateAssetMenu(menuName = "Panic on Board/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [Header("Partie")]
        [Tooltip("Mettre à 1 pour tester seul.")]
        public int minPlayersToStart = 2;
        public int maxPlayers = 8;
        public int startScore = 100;
        public int bombDeathPenalty = 20;
        public int trapDeathPenalty = 10;
        public int trapKillReward = 10;
        public int startHearts = 3;
        [Tooltip("Le dernier mort ne peut pas recevoir la bombe au début de la manche suivante.")]
        public bool excludeLastVictim = true;

        [Header("Bombe - mèche")]
        public float fuseMin = 22f;
        public float fuseMax = 38f;
        [Tooltip("En dessous de ce temps restant, chaque passe remet la mèche à la valeur courante du surtemps.")]
        public float finalPhaseThreshold = 10f;
        [Tooltip("10 s, puis 8, 6, 4, 2, 0...")]
        public float finalPhaseStep = 2f;
        [Tooltip("Délai minimum (lisibilité) quand le surtemps tombe à 0.")]
        public float finalPhaseMinDelay = 0.45f;

        [Header("Bombe - passes")]
        [Tooltip("Durée pendant laquelle celui qui vient de passer la bombe ne peut pas la récupérer par contact (un lancer passe outre).")]
        public float passImmunity = 2.5f;
        public float tagCooldown = 0.2f;
        [Tooltip("Distance max validée par le serveur pour un contact (latence comprise).")]
        public float tagServerRange = 1.9f;
        [Tooltip("Advantage to whoever flees: a contact counts if the target was within range on the passer's screen AND is not further than range + this margin now. A thrown bomb misses a client who is this far beyond its reach on his own screen.")]
        public float tagFleeMargin = 0.6f;
        [Tooltip("Lancer à charger : vitesse min (tapotement) et max (charge complète).")]
        public float throwMinSpeed = 7f;
        public float throwMaxSpeed = 20f;
        public float throwChargeTime = 0.8f;
        public float chargeMoveMultiplier = 0.75f;
        public float bombGravityScale = 2.2f;
        public float throwUpBias = 0.35f;
        public float thrownSettleSpeed = 1.5f;
        public float maxThrownTime = 2.2f;
        public float throwerCatchDelay = 0.3f;
        public float pickupRadius = 0.65f;
        public float throwHitRadius = 0.55f;
        public float explosionRadius = 2.6f;
        public float explosionKnockback = 17f;
        [Tooltip("Points perdus par ceux qui se trouvent dans le souffle de la bombe (hors victime).")]
        public int explosionSplashPenalty = 10;
        public float holderSpeedMultiplier = 1.08f;
        public float immuneSpeedMultiplier = 1.12f;

        [Header("Mode Infection")]
        [Tooltip("Mèche commune au début de la manche (aléatoire entre min et max).")]
        public float infectionFuseMin = 20f;
        public float infectionFuseMax = 28f;
        [Tooltip("Secondes ajoutées à la mèche à chaque contamination.")]
        public float infectionTimeBonus = 4f;
        [Tooltip("Mèche à zéro : chaque bombe perd ces points PAR survivant encore en vie (3 survivants → -15).")]
        public int infectionBomberPenaltyPerSurvivor = 5;
        [Tooltip("Points gagnés par le survivant s'il est le seul à tenir jusqu'à l'explosion.")]
        public int infectionLoneSurvivorReward = 20;
        [Tooltip("Points perdus par le dernier survivant attrapé (les bombes ont gagné).")]
        public int infectionLastSurvivorPenalty = 20;
        [Tooltip("Points gagnés par une bombe à chaque contamination.")]
        public int infectionReward = 5;

        [Header("Coup de poing")]
        public float punchCooldown = 0.45f;
        public float punchServerRange = 2.2f;
        public float punchKnockback = 13f;
        public float punchLift = 7f;
        public float punchStun = 0.9f;
        [Tooltip("Durée pendant laquelle un joueur frappé ne peut pas être refrappé (anti stun-lock).")]
        public float punchImmunity = 1.1f;
        public float punchBombSpeed = 17f;

        [Header("Pièges / dégâts")]
        public float stunDuration = 0.7f;
        public float invulnDuration = 1.5f;
        public float hazardKnockback = 11f;
        public float speedBoostDuration = 4f;
        public float speedBoostMultiplier = 1.35f;
        public float potionRespawn = 10f;
        public float cannonPeriod = 2.6f;
        public float cannonBallSpeed = 7.5f;
        public float kegFuse = 0.45f;
        public float kegRadius = 1.9f;
        public float firecrackerRadius = 1.6f;
        public float springSpeed = 21f;
        public float fanForce = 55f;
        public float fanRange = 4.5f;
        public float sawTravel = 1.5f;
        public float sawSpeed = 1.6f;
        [Tooltip("(ancienne scie 6 cases, plus utilisé)")]
        public float sawRailTravel = 2.4f;
        [Tooltip("Course de la lame de la scie (de part et d'autre du centre de la barre de 3 cases).")]
        public float sawTrackTravel = 1f;
        [Tooltip("Longueur de la chaîne du boulier (cases).")]
        public float pendulumChain = 1.6f;
        [Tooltip("Points gagnés par pièce d'or si on finit la manche vivant avec.")]
        public int coinReward = 10;
        public float pendulumLength = 2.3f;
        public float pendulumAngle = 65f;
        public float pendulumSpeed = 1.8f;
        public float whaleSwallowTime = 0.7f;
        public float whaleSpitSpeed = 16f;
        public float puddleSlow = 0.45f;
        public float platformTravel = 2f;
        public float platformSpeed = 1.1f;
        [Tooltip("Aspiration de la baleine (façon trou noir) : attire boulets, bombe et décor vers sa gueule.")]
        public float whaleSuckRadius = 3.2f;
        public float whaleSuckForce = 28f;
        [Tooltip("Temps que le boulet reste dans la baleine avant d'être recraché.")]
        public float whaleBallHold = 0.45f;
        [Tooltip("Le boulet recraché va plus vite que le boulet avalé.")]
        public float whaleBallSpeedMult = 1.35f;
        [Tooltip("Nombre max de baleines qui peuvent s'enchaîner un même objet (évite le ping-pong infini).")]
        public int whaleMaxChain = 2;
        [Tooltip("Porte magique : durée d'un cycle ouverte + fermée, et part du cycle où elle est ouverte.")]
        public float doorPeriod = 5f;
        [Range(0.1f, 0.9f)] public float doorOpenRatio = 0.5f;

        [Header("Phases (s)")]
        public float roundCountdown = 3f;
        public float explosionCinematic = 3f;
        public float pickDuration = 12f;
        public float placeDuration = 25f;
        [Tooltip("Objets dans la caisse = joueurs + extra.")]
        public int crateExtraItems = 1;

        [Header("Mouvement")]
        public float moveSpeed = 8.5f;
        public float groundAccel = 85f;
        public float groundDecel = 100f;
        public float airAccel = 55f;
        public float airDecel = 25f;
        public float jumpVelocity = 16f;
        public float airJumpVelocity = 12.5f;
        public int airJumps = 1;
        public float gravity = 40f;
        public float fallGravityMult = 1.65f;
        public float lowJumpGravityMult = 2.3f;
        public float apexThreshold = 1.6f;
        public float apexGravityMult = 0.55f;
        public float maxFallSpeed = 22f;
        public float coyoteTime = 0.1f;
        public float jumpBuffer = 0.12f;
        public float dashSpeed = 19f;
        public float dashDuration = 0.14f;
        public float dashCooldown = 0.9f;
        public float cursorSpeed = 14f;
        public float wallSlideSpeed = 3f;
        public float wallJumpX = 9.5f;
        public float wallJumpY = 15f;
        public float wallJumpLock = 0.16f;
        public float wallCoyote = 0.12f;

        [Header("Menu principal")]
        [Tooltip("Décor de l'accueil : le bateau, l'île, la cale, ou ce qui est posé dans la scène Menu (décor à composer soi-même).")]
        public MenuDecor menuDecor = MenuDecor.Bateau;

        [Header("Progression")]
        [Tooltip("Test : tous les personnages et chromas disponibles sans condition de niveau. À désactiver pour la version publique.")]
        public bool unlockAllCosmetics = true;
        public int xpParticipation = 50;
        public int xpWin = 100;
        public int xpPerPass = 4;
        public int xpPerTrapKill = 15;
        public int xpPerAward = 25;
    }
}