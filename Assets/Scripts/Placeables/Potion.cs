using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    public enum PotionKind : byte { Heal, Speed, Poison }

    /// <summary>Health potion to pick up: +1 heart. Comes back after a delay. (Speed and poison were removed from the game.)</summary>
    public class Potion : Placeable
    {
        public PotionKind kind;
        public SpriteRenderer sprite;
        public SpriteRenderer glow;

        public readonly NetworkVariable<bool> Available = new NetworkVariable<bool>(true);
        double _respawnAt;
        bool _requested;

        public override void ServerResetForRound()
        {
            Available.Value = true;
        }

        public override void OnLocalPlayerTouch(PlayerState player, Collider2D collider)
        {
            if (!Playing || !Available.Value || _requested) return;
            _requested = true;
            if (kind == PotionKind.Poison) player.LocalHit((Vector2)transform.position + Vector2.down, this, 7f);
            ConsumeRpc(player.PlayerId);
        }

        [Rpc(SendTo.Server)]
        void ConsumeRpc(ulong actor, RpcParams rpcParams = default)
        {
            ulong sender = actor;
            if (!Available.Value || !Playing || !PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var p)) { ResetRequestRpc(); return; }
            Available.Value = false;
            _respawnAt = Now + C.potionRespawn;
            switch (kind)
            {
                case PotionKind.Heal: p.ServerHeal(); break;
                case PotionKind.Speed: p.ServerBoost(); break;
                case PotionKind.Poison: p.Stats.potions++; break; // damage goes through LocalHit (credit to the placer)
            }
            ConsumeFxRpc(sender);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ResetRequestRpc() { _requested = false; }

        [Rpc(SendTo.ClientsAndHost)]
        void ConsumeFxRpc(ulong who)
        {
            _requested = false;
            PlayerState.ById.TryGetValue(who, out var p);
            bool mine = p != null && p.IsHere;
            Vector2 pos = transform.position;
            switch (kind)
            {
                case PotionKind.Heal:
                    AudioFx.Play(Db.sfx.heal, mine ? 1f : 0.4f);
                    Fx.Burst(pos, new Color(1f, 0.4f, 0.45f), 14, 4f);
                    if (p != null) { HudUI.FloatingText(p.BodyCenter + Vector2.up, Loc.T("fx.heart"), new Color(1f, 0.45f, 0.5f)); Fx.Play(Db.fx.heartGain, p.BodyCenter + Vector2.up * 0.8f, 1.5f, false, 80); }
                    break;
                case PotionKind.Speed:
                    AudioFx.Play(Db.sfx.speed, mine ? 1f : 0.4f);
                    Fx.Burst(pos, new Color(0.4f, 0.7f, 1f), 14, 5f);
                    if (p != null) HudUI.FloatingText(p.BodyCenter + Vector2.up, Loc.T("fx.speed"), new Color(0.5f, 0.8f, 1f));
                    break;
                case PotionKind.Poison:
                    AudioFx.Play(Db.sfx.poison, mine ? 1f : 0.4f);
                    Fx.Burst(pos, new Color(0.5f, 0.9f, 0.3f), 18, 4f);
                    if (p != null) HudUI.FloatingText(p.BodyCenter + Vector2.up, Loc.T("fx.poison"), new Color(0.55f, 0.95f, 0.35f));
                    break;
            }
        }

        protected override void Update()
        {
            base.Update();
            bool on = Available.Value;
            if (sprite != null)
            {
                sprite.enabled = on;
                sprite.transform.localPosition = new Vector3(0, Mathf.Sin(Time.time * 3f + CellX.Value) * 0.08f, 0);
            }
            if (glow != null)
            {
                glow.enabled = on;
                Color gc = kind == PotionKind.Heal ? new Color(1f, 0.35f, 0.4f) : kind == PotionKind.Speed ? new Color(0.35f, 0.6f, 1f) : new Color(0.45f, 1f, 0.35f);
                gc.a = 0.25f + 0.15f * Mathf.Sin(Time.time * 4f);
                glow.color = gc;
            }
            if (IsServer && !on && Now >= _respawnAt && _respawnAt > 0)
            {
                _respawnAt = 0;
                Available.Value = true;
            }
        }

        // ================================================================ Item behaviour (called on the prefab too)

        public override Vector2Int? SupportSide(int rot) => Vector2Int.down;

        public override float BotPlacementScore(BotPlacementQuery q, ItemData item, Vector2 center, int rot)
            => !q.OnFloor(item, center) && rot == 0 ? BotPlacementQuery.Never : q.Traffic(center, 2f) * 0.4f;
    }
}
