using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Baleine affamée, façon trou noir : aspire la bombe et les boulets de canon qui passent à portée,
    /// les avale puis les recrache dans sa direction. La bombe reste à son dernier porteur
    /// (la mèche continue de brûler dans le ventre !), le boulet garde son tireur.
    /// </summary>
    public class Whale : Placeable
    {
        public static readonly List<Whale> AllWhales = new List<Whale>();
        public SpriteAnimator animator;
        double _readyAt;

        protected override void OnPlacedSpawn()
        {
            AllWhales.Add(this);
            if (animator != null) animator.Play(Db.fx.whaleIdle, true);
        }

        protected override void OnPlacedDespawn() { AllWhales.Remove(this); BallsInside = 0; }

        /// <summary>Le sprite regarde à gauche à rotation 0.</summary>
        public Vector2 SpitDirection => (Vector2)(transform.rotation * Vector3.left);
        public Vector2 MouthPosition => (Vector2)transform.position + SpitDirection * 0.35f - (Vector2)(transform.rotation * Vector3.up) * (UpsideDownFix(Item, Rot.Value) ? -0.15f : 0.15f);

        /// <summary>Prête à avaler la bombe (délai après un recrachat).</summary>
        public bool Ready => Now >= _readyAt;
        /// <summary>Boulets actuellement dans le ventre (simulation locale des boulets).</summary>
        [System.NonSerialized] public int BallsInside;
        public bool HasBomb => Bomb.Instance != null && Bomb.Instance.State.Value == BombState.Swallowed && Bomb.Instance.SwallowedBy.Value == NetworkObjectId;
        /// <summary>Bouche pleine : n'aspire ni n'avale rien tant qu'elle n'a pas recraché.</summary>
        public bool Busy => BallsInside > 0 || HasBomb;

        /// <summary>
        /// Aspiration cumulée à une position (accélération vers la gueule, plus forte de près).
        /// <paramref name="ignore"/> : baleine qui vient de recracher l'objet.
        /// </summary>
        public static Vector2 SuctionAt(Vector2 p, Whale ignore = null, bool anyPhase = false)
        {
            Vector2 total = Vector2.zero;
            if (AllWhales.Count == 0) return total;
            var gm = GameManager.Instance;
            if (!anyPhase && gm != null && gm.Phase.Value != GamePhase.Playing) return total;
            foreach (var w in AllWhales)
            {
                if (w == null || w == ignore || w.Busy) continue;
                Vector2 rel = w.MouthPosition - p;
                float d = rel.magnitude;
                if (d > C.whaleSuckRadius || d < 0.05f) continue;
                float k = 1f - d / C.whaleSuckRadius;
                total += rel / d * C.whaleSuckForce * (0.35f + 0.65f * k * k * 2f);
            }
            return total;
        }

        /// <summary>Baleine dont la gueule est à portée, sans délai (boulets).</summary>
        public static Whale MouthAt(Vector2 pos, float radius, Whale ignore = null)
        {
            foreach (var w in AllWhales)
                if (w != null && w != ignore && !w.Busy && Vector2.Distance(w.MouthPosition, pos) < radius) return w;
            return null;
        }

        public static Whale Near(Vector2 pos, float radius)
        {
            foreach (var w in AllWhales)
                if (w != null && Now >= w._readyAt && !w.Busy && Vector2.Distance(w.MouthPosition, pos) < radius) return w;
            return null;
        }

        public void ServerOnSpit()
        {
            _readyAt = Now + 0.9f;
            SpitFxRpc();
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void SwallowFxRpc() => SwallowFx(true);

        [Rpc(SendTo.ClientsAndHost)]
        void SpitFxRpc() => SpitFx(true);

        /// <summary>Effets locaux (les boulets sont simulés sur chaque machine, pas besoin de RPC).</summary>
        public void SwallowFx(bool big)
        {
            if (animator != null) animator.Play(Db.fx.whaleSwallow, true);
            AudioFx.Play(Db.sfx.gulp, big ? 1f : 0.7f, 0.08f, big ? 1f : 1.15f);
            Fx.Burst(MouthPosition, new Color(0.5f, 0.95f, 0.7f), big ? 6 : 4, 3f);
            HudUI.FloatingText(MouthPosition + Vector2.up * 0.9f, big ? "GLOUP !" : "gloup", new Color(0.5f, 0.95f, 0.7f), big ? 1f : 0.7f);
        }

        public void SpitFx(bool big)
        {
            if (animator != null) animator.Play(Db.fx.whaleSpit, true);
            AudioFx.Play(Db.sfx.spit, big ? 1f : 0.75f, 0.05f, big ? 1f : 1.1f);
            Fx.Burst(MouthPosition, new Color(0.6f, 0.85f, 1f), big ? 12 : 8, 6f, 0.07f, 0.5f);
            CameraRig.Shake(big ? 0.2f : 0.1f);
        }

        float _suckFx;

        protected override void Update()
        {
            base.Update();
            if (animator != null && animator.IsDone) animator.Play(Db.fx.whaleIdle, true);
            // filets d'aspiration vers la gueule (lisibilité du "trou noir")
            if (!Playing || (_suckFx -= Time.deltaTime) > 0f) return;
            _suckFx = 0.09f;
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector2 from = MouthPosition + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * C.whaleSuckRadius * Random.Range(0.55f, 0.95f);
            Fx.Streak(from, (MouthPosition - from) * 2.2f, 0.4f, new Color(0.6f, 0.95f, 0.85f, 0.3f));
        }
    }
}
