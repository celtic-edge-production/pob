using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Changes of holder, judged by the server: pass on contact, throw, pick up, punch, overtime.
    /// The judging itself (who counts, how the fuse moves) is in <see cref="ContactRules"/> and <see cref="FuseRules"/>.
    /// </summary>
    public partial class Bomb
    {
        /// <summary>
        /// Last pass by throw. If the player it hit had punched the bomb in time on his screen, his punch comes
        /// right after: the pass is then rolled back (a save, he does not become the holder).
        /// </summary>
        struct LastHit
        {
            public ulong to, from;
            public double at, prevExplodeAt, prevImmuneUntil;
            public float prevOvertime;
            public ulong prevLastHolder;
            public Vector2 velocity;
            public bool valid;
        }
        LastHit _lastHit;

        // ================================================================ Server checks (FixedUpdate)

        void ServerCheckThrowHits()
        {
            var hits = Physics2D.OverlapCircleAll(body.position, C.throwHitRadius, Layers.PlayerMask);
            foreach (var hit in hits)
            {
                var p = hit != null ? hit.GetComponentInParent<PlayerState>() : null;
                if (p == null || p.Dead.Value) continue;
                if (p.PlayerId == _thrower)
                {
                    if (Now - _thrownAt > C.throwerCatchDelay) { ServerTransfer(p, false, false); return; }
                    continue;
                }
                if (!ServerThrowHitCounts(p)) continue;
                ServerTransfer(p, true, true);
                return;
            }
        }

        void ServerCheckPickup()
        {
            var hits = Physics2D.OverlapCircleAll(body.position, C.pickupRadius, Layers.PlayerMask);
            foreach (var hit in hits)
            {
                var p = hit != null ? hit.GetComponentInParent<PlayerState>() : null;
                if (p == null || p.Dead.Value) continue;
                // bomb on the ground: the first one to walk on it picks it up (unless he just passed it: immunity).
                // If nobody picks it up, its last holder is the one who explodes.
                bool throwerTooSoon = p.PlayerId == _thrower && Now - _thrownAt < C.throwerCatchDelay;
                if (!ContactRules.CanPickUp(Practice.Value, p.PlayerId == LastHolder.Value, p.IsImmune, throwerTooSoon)) continue;
                ServerTransfer(p, false, false);
                return;
            }
        }

        /// <summary>Changes the holder. isPass: a real pass (immunity, overtime, stats); otherwise a mere pick up.</summary>
        void ServerTransfer(PlayerState to, bool isPass, bool byThrow)
        {
            ulong from = State.Value == BombState.Held ? Holder.Value : _thrower;
            _lastHit = new LastHit
            {
                valid = byThrow,
                to = to.PlayerId,
                from = from,
                at = Now,
                prevExplodeAt = ExplodeAt.Value,
                prevOvertime = OvertimeNext.Value,
                prevLastHolder = LastHolder.Value,
                prevImmuneUntil = PlayerState.ById.TryGetValue(from, out var g0) && g0 != null ? g0.ImmuneUntil.Value : 0,
                velocity = body.linearVelocity,
            };
            if (isPass && PlayerState.ById.TryGetValue(from, out var giver) && giver != null)
            {
                giver.ImmuneUntil.Value = Now + C.passImmunity;
                giver.Stats.passes++;
                if (byThrow) giver.Stats.throwHits++;
                giver.ServerFeat(Feat.Pass);
                if (byThrow) giver.ServerFeat(Feat.ThrowHit);
                // before the overtime gives the fuse some more
                if (Armed.Value && !Practice.Value && ExplodeAt.Value - Now < 1d) giver.ServerFeat(Feat.LastSecond);
            }
            float overtime = -1f;
            if (isPass && Armed.Value && !Practice.Value) overtime = ApplyOvertime();
            GiveTo(to.PlayerId);
            _thrower = ulong.MaxValue;
            TransferFxRpc(from, to.PlayerId, isPass, byThrow, overtime);
        }

        /// <summary>Overtime rule. Returns the fuse to announce, or -1 when it does not apply.</summary>
        float ApplyOvertime()
        {
            var overtime = FuseRules.ApplyOnPass(ExplodeAt.Value - Now, OvertimeNext.Value,
                C.finalPhaseThreshold, C.finalPhaseStep, C.finalPhaseMinDelay);
            if (!overtime.Applied) return -1f;
            ExplodeAt.Value = Now + overtime.Fuse;
            OvertimeNext.Value = overtime.NextOvertime;
            return overtime.Announced;
        }

        // ================================================================ Punch

        /// <summary>
        /// A player punches the bomb away. The bomb does NOT change owner: you send it back before it hits you,
        /// so you do not become the holder. If it hits someone, he gets it; if it lands without hitting anyone,
        /// its owner is still the one at risk.
        /// </summary>
        /// <param name="punchCenter">Centre of the punch as the client saw it (lag compensation).</param>
        public void ServerPunch(PlayerState puncher, Vector2 dir, Vector2 punchCenter)
        {
            if (!GameplayActive(true)) return;
            float lag = Mathf.Clamp(NetTuning.RttSeconds(puncher.OwnerClientId) + 0.1f, 0.1f, 0.45f);
            // the announced centre must stay consistent with the player's known position
            if (Vector2.Distance(punchCenter, puncher.BodyCenter) > 1.6f + C.moveSpeed * lag) punchCenter = puncher.BodyCenter;

            bool saved = false;
            if (State.Value == BombState.Held && Holder.Value == puncher.PlayerId)
            {
                // the bomb just hit him on the server, but he punched it in time on his screen
                if (!_lastHit.valid || _lastHit.to != puncher.PlayerId || Now - _lastHit.at > lag) return;
                saved = true;
            }
            else if (State.Value != BombState.Loose && State.Value != BombState.Thrown) return;
            if (!saved && MinDistanceSeenBy(punchCenter, lag) > 1.35f) return;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;

            if (saved)
            {
                // roll the pass back: owner, fuse and immunity go back to what they were
                ExplodeAt.Value = _lastHit.prevExplodeAt;
                OvertimeNext.Value = _lastHit.prevOvertime;
                LastHolder.Value = _lastHit.prevLastHolder;
                if (PlayerState.ById.TryGetValue(_lastHit.from, out var giver) && giver != null)
                {
                    giver.ImmuneUntil.Value = _lastHit.prevImmuneUntil;
                    giver.Stats.passes = Mathf.Max(0, giver.Stats.passes - 1);
                    giver.Stats.throwHits = Mathf.Max(0, giver.Stats.throwHits - 1);
                    giver.ServerFeat(Feat.Pass, -1);
                    giver.ServerFeat(Feat.ThrowHit, -1);
                }
                body.position = puncher.Visual != null ? puncher.Visual.HandPosition : puncher.BodyCenter;
                _lastHit.valid = false;
            }
            if (saved || (State.Value == BombState.Thrown && _thrower != puncher.PlayerId)) puncher.ServerFeat(Feat.SentBack);
            // owner unchanged (LastHolder): punching the bomb does not make it ours
            Launch(puncher.PlayerId, dir.normalized * C.punchBombSpeed, -Mathf.Sign(dir.x) * 1080f, false);
            PunchedFxRpc(body.position, puncher.PlayerId);
        }

        /// <summary>Closest the bomb came to <paramref name="point"/> over the last <paramref name="window"/> seconds.</summary>
        float MinDistanceSeenBy(Vector2 point, float window)
            => Mathf.Min(Vector2.Distance(point, body.position), _history.MinDistance(point, Now - window));

        // ================================================================ Client requests

        /// <param name="actor">Player who acts (the client himself, or a bot run by the host).</param>
        [Rpc(SendTo.Server)]
        public void RequestTagRpc(ulong actor, ulong targetId, RpcParams rpcParams = default)
        {
            if (!PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var from)) return;
            if (State.Value != BombState.Held || Holder.Value != actor || !GameplayActive(true)) return;
            if (Now - _lastTransfer < C.tagCooldown) return;
            if (!PlayerState.ById.TryGetValue(targetId, out var to)) return;
            if (from == null || to == null || to == from || to.Dead.Value || to.IsImmune || from.IsStunned) return;
            if (!ServerContactCounts(from, to, rpcParams.Receive.SenderClientId)) return;
            ServerTransfer(to, true, false);
        }

        [Rpc(SendTo.Server)]
        public void RequestThrowRpc(ulong actor, Vector2 dir, Vector2 handPos, float power, RpcParams rpcParams = default)
        {
            if (!PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var from)) return;
            ulong sender = actor;
            if (State.Value != BombState.Held || Holder.Value != sender || !GameplayActive(true)) return;
            if (from.IsStunned || from.Dead.Value) return;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();

            Vector2 center = from.BodyCenter;
            Vector2 start = (handPos - (Vector2)from.transform.position).magnitude < 2.5f ? handPos : from.Visual.HandPosition;
            // never throw from inside a wall
            var wallHit = Physics2D.Linecast(center, start, Layers.WallMask);
            if (wallHit.collider != null) start = wallHit.point - (start - center).normalized * 0.25f;

            LastHolder.Value = sender;
            body.gravityScale = C.bombGravityScale;
            body.position = start;
            transform.position = start;
            Launch(sender, dir * PlayerController.ThrowSpeed(power), -Mathf.Sign(dir.x) * 720f, false);
            ThrowFxRpc(start, sender, Mathf.Clamp01(power));
        }

        // ================================================================ Judging

        /// <summary>
        /// A pass on contact counts when both screens roughly agree: the target was within range on the
        /// passer's screen (the target rewound by the passer's lag), and is not already far away now.
        /// The advantage goes to whoever flees: the worst feeling is getting the bomb from a player who was far.
        /// Also used by the Infection mode's contacts.
        /// </summary>
        public static bool ServerContactCounts(PlayerState from, PlayerState to, ulong senderClientId)
        {
            Vector2 passer = from.BodyCenter;
            float seen = Vector2.Distance(passer, to.BodyCenterSeenBy(senderClientId));
            float now = Vector2.Distance(passer, to.BodyCenter);
            bool counts = ContactRules.PassCounts(seen, now, C.tagServerRange, C.tagFleeMargin);
            if (NetTuning.LogContacts)
                Debug.Log($"[PanicOnBoard] Contact {from.Name} -> {to.Name}: {(counts ? "accepted" : "refused")} (seen {seen:0.00}, now {now:0.00}, range {C.tagServerRange:0.00} + {C.tagFleeMargin:0.00})");
            return counts;
        }

        /// <summary>
        /// A thrown bomb that reaches a client on the server may have missed him on his own screen, where he is
        /// ahead by his lag: it misses when he is clearly out of reach there. Host and bots are judged as is.
        /// </summary>
        bool ServerThrowHitCounts(PlayerState target)
        {
            const float BodyRadius = 0.5f;
            float own = Vector2.Distance(body.position, target.BodyCenterOnOwnScreen());
            bool counts = ContactRules.ThrowHitCounts(own, C.throwHitRadius, BodyRadius, C.tagFleeMargin);
            if (!counts && NetTuning.LogContacts)
                Debug.Log($"[PanicOnBoard] Throw missed {target.Name} on his screen ({own:0.00})");
            return counts;
        }
    }
}
