using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    public enum CoinState : byte { Home, Carried, Dropped, Won }

    /// <summary>
    /// Pièce d'or (bonus 1x1). On la ramasse en la touchant et elle tourne au-dessus de la tête du porteur.
    /// Finir la manche vivant avec : +10 points par pièce, et la pièce est consommée (elle disparaît de la carte).
    /// Si le porteur meurt (explosion, dernier cœur perdu sur un piège, contaminé en Infection), ses pièces tombent
    /// sur place et n'importe qui peut les ramasser. Les pièces que personne n'a gagnées retournent à leur place.
    /// </summary>
    public class Coin : Placeable
    {
        public static readonly List<Coin> AllCoins = new List<Coin>();

        public readonly NetworkVariable<byte> State = new NetworkVariable<byte>((byte)CoinState.Home);
        public readonly NetworkVariable<ulong> CarrierId = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<Vector2> DropPos = new NetworkVariable<Vector2>();
        public SpriteAnimator animator;
        public SpriteRenderer sprite;
        public Collider2D pickup;

        bool _requested;
        float _shine;
        Vector2 _shown;
        bool _shownInit;

        public CoinState CoinNow => (CoinState)State.Value;
        protected override bool MovesItself => true; // la pièce gère sa position (porteur, chute, plateforme)

        protected override void OnPlacedSpawn()
        {
            AllCoins.Add(this);
            if (animator != null && Db.fx.coinSpin != null) animator.Play(Db.fx.coinSpin, true);
        }

        protected override void OnPlacedDespawn() => AllCoins.Remove(this);

        /// <summary>Nombre de pièces portées par un joueur.</summary>
        public static int CarriedBy(ulong playerId)
        {
            int n = 0;
            foreach (var c in AllCoins) if (c != null && c.CoinNow == CoinState.Carried && c.CarrierId.Value == playerId) n++;
            return n;
        }

        // ================================================================ Ramassage

        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing || _requested || player == null || player.Dead.Value) return;
            var st = CoinNow;
            if (st != CoinState.Home && st != CoinState.Dropped) return;
            if (GameManager.Instance != null && GameManager.Instance.IsInfection && player.Infected.Value) return; // les bombes ne ramassent rien
            _requested = true;
            PickRpc(player.PlayerId);
        }

        [Rpc(SendTo.Server)]
        void PickRpc(ulong actor, RpcParams rpcParams = default)
        {
            var st = CoinNow;
            if (!Playing || (st != CoinState.Home && st != CoinState.Dropped)
                || !PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var p) || p == null || p.Dead.Value
                || Vector2.Distance(p.BodyCenter, transform.position) > 2.5f)
            { ResetRequestRpc(); return; }
            CarrierId.Value = actor;
            State.Value = (byte)CoinState.Carried;
            PickFxRpc(actor);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ResetRequestRpc() => _requested = false;

        [Rpc(SendTo.ClientsAndHost)]
        void PickFxRpc(ulong who)
        {
            _requested = false;
            PlayerState.ById.TryGetValue(who, out var p);
            bool mine = p != null && p.IsMe;
            AudioFx.Play(Db.sfx.pickup, mine ? 1f : 0.45f, 0.05f, 1.4f);
            Fx.Burst(transform.position, new Color(1f, 0.85f, 0.25f), 12, 4f, 0.05f, 0.35f);
            if (p != null) HudUI.FloatingText(p.BodyCenter + Vector2.up, $"+{C.coinReward} si tu survis !", new Color(1f, 0.85f, 0.3f), 0.8f);
        }

        // ================================================================ Serveur

        /// <summary>Le porteur meurt : ses pièces tombent là où il est (au sol, à la verticale).</summary>
        public static void ServerDropFrom(PlayerState player, Vector2 at)
        {
            if (player == null) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            var arena = ArenaMap.Instance;
            bool wet = arena != null && arena.IsUnderWater(at, -0.6f); // noyé (ou juste au-dessus de l'eau) : les pièces rentrent à leur place
            int i = 0;
            foreach (var c in AllCoins)
            {
                if (c == null || c.CoinNow != CoinState.Carried || c.CarrierId.Value != player.PlayerId) continue;
                if (wet) { c.CarrierId.Value = ulong.MaxValue; c.State.Value = (byte)CoinState.Home; c.DropFxRpc(at); continue; }
                Vector2 p = at + new Vector2((i % 2 == 0 ? 1 : -1) * 0.35f * ((i + 1) / 2), 0);
                var hit = Physics2D.Raycast(p, Vector2.down, 8f, Layers.WallMask);
                c.DropPos.Value = hit.collider != null ? hit.point + Vector2.up * 0.3f : p;
                c.CarrierId.Value = ulong.MaxValue;
                c.State.Value = (byte)CoinState.Dropped;
                c.DropFxRpc(at);
                i++;
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DropFxRpc(Vector2 from)
        {
            _shown = from;
            _shownInit = true;
            AudioFx.Play(Db.sfx.glass, 0.5f, 0.1f, 1.6f);
            Fx.Burst(from, new Color(1f, 0.85f, 0.25f), 8, 4f, 0.05f, 0.3f);
        }

        /// <summary>Fin de manche : chaque pièce portée par un joueur vivant (et non contaminé) rapporte et est consommée.</summary>
        public static void ServerRoundEnd()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            var gm = GameManager.Instance;
            var gains = new Dictionary<ulong, int>();
            foreach (var c in AllCoins)
            {
                if (c == null || c.CoinNow != CoinState.Carried) continue;
                bool ok = PlayerState.ById.TryGetValue(c.CarrierId.Value, out var p) && p != null
                          && CoinRules.CashesIn(!p.Dead.Value, gm != null && gm.IsInfection, p.Infected.Value);
                if (!ok) { c.State.Value = (byte)CoinState.Home; c.CarrierId.Value = ulong.MaxValue; continue; }
                gains.TryGetValue(p.PlayerId, out int n);
                gains[p.PlayerId] = n + 1;
                c.State.Value = (byte)CoinState.Won;
                c.WonFxRpc(p.BodyCenter + Vector2.up * 0.9f);
            }
            foreach (var kv in gains)
                if (PlayerState.ById.TryGetValue(kv.Key, out var p) && p != null)
                {
                    int payout = CoinRules.Payout(kv.Value, C.coinReward);
                    p.ServerAddScore(payout);
                    if (gm != null) gm.AnnounceRpc($"{p.Name} encaisse {kv.Value} pièce{(kv.Value > 1 ? "s" : "")} d'or (+{payout})");
                }
            // pièces tombées que personne n'a récupérées : retour à leur place
            foreach (var c in AllCoins)
                if (c != null && c.CoinNow == CoinState.Dropped) { c.State.Value = (byte)CoinState.Home; c.CarrierId.Value = ulong.MaxValue; }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void WonFxRpc(Vector2 at)
        {
            AudioFx.Play(Db.sfx.scoreUp, 0.8f, 0.05f, 1.2f);
            Fx.Burst(at, new Color(1f, 0.9f, 0.3f), 18, 5f, 0.06f, 0.5f);
            HudUI.FloatingText(at + Vector2.up * 0.4f, $"+{C.coinReward}", new Color(1f, 0.88f, 0.3f), 1.2f);
        }

        public override void ServerResetForRound()
        {
            if (CoinNow == CoinState.Won) { if (IsSpawned) NetworkObject.Despawn(true); return; }
            State.Value = (byte)CoinState.Home;
            CarrierId.Value = ulong.MaxValue;
        }

        // ================================================================ Affichage

        protected override void Update()
        {
            base.Update();
            var st = CoinNow;
            Vector2 home = Carrier != null ? PlacedPosition + Carrier.Offset : PlacedPosition;
            Vector2 target = home;
            bool visible = true;
            switch (st)
            {
                case CoinState.Carried:
                    if (PlayerState.ById.TryGetValue(CarrierId.Value, out var p) && p != null)
                    {
                        // les pièces tournent en couronne au-dessus de la tête du porteur
                        int idx = 0, count = 0;
                        foreach (var c in AllCoins)
                        {
                            if (c == null || c.CoinNow != CoinState.Carried || c.CarrierId.Value != CarrierId.Value) continue;
                            if (c == this) idx = count;
                            count++;
                        }
                        float a = Time.time * 2.5f + idx * Mathf.PI * 2f / Mathf.Max(1, count);
                        float r = count > 1 ? 0.32f : 0f;
                        target = p.BodyCenter + new Vector2(Mathf.Cos(a) * r, 0.95f + Mathf.Sin(a) * r * 0.35f);
                    }
                    break;
                case CoinState.Dropped:
                    target = DropPos.Value + Vector2.up * Mathf.Abs(Mathf.Sin(Time.time * 4f)) * 0.12f;
                    break;
                case CoinState.Won:
                    visible = false;
                    break;
                default:
                    target = home + Vector2.up * Mathf.Sin(Time.time * 3f + CellX.Value) * 0.06f;
                    break;
            }
            if (!_shownInit) { _shown = target; _shownInit = true; }
            float k = st == CoinState.Carried ? 22f : st == CoinState.Dropped ? 9f : 14f;
            _shown = Vector2.Lerp(_shown, target, 1f - Mathf.Exp(-k * Time.deltaTime));
            transform.position = _shown;
            if (sprite != null) sprite.enabled = visible;
            if (pickup != null) pickup.enabled = visible && (st == CoinState.Home || st == CoinState.Dropped);

            if (visible && (_shine -= Time.deltaTime) <= 0f)
            {
                _shine = Random.Range(0.4f, 0.9f);
                Fx.Burst(_shown + Random.insideUnitCircle * 0.25f, new Color(1f, 0.95f, 0.6f), 1, 0.6f, 0.04f, 0.3f);
            }
        }
    }
}
