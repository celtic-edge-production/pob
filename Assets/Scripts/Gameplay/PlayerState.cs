using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Game statistics (server only), used for the end of game titles.</summary>
    public struct PlayerStats
    {
        public int passes, throwHits, trapKills, trapDeaths, bombDeaths, heartsLost, potions, placed;
    }

    /// <summary>
    /// A player's network state: identity, score, hearts, timed statuses, build data.
    /// The server has authority over score and hearts; the owner over his looks and his cursor.
    /// Bots, and the guests of a local game (<see cref="Couch"/>), are players owned by the server, identified by a synthetic <see cref="PlayerId"/>.
    /// </summary>
    public class PlayerState : NetworkBehaviour
    {
        /// <summary>Players by game id (= network client for a human, synthetic id for a bot).</summary>
        public static readonly Dictionary<ulong, PlayerState> ById = new Dictionary<ulong, PlayerState>();
        /// <summary>Players simulated on this machine (the local player, plus the bots on the host): they are the ones that detect traps.</summary>
        public static readonly List<PlayerState> Simulated = new List<PlayerState>();
        public static PlayerState Local { get; private set; }
        public static event Action<PlayerState> Added, Removed;

        /// <summary>First bot id (very far from NGO client ids).</summary>
        public const ulong BotIdBase = 1UL << 40;
        /// <summary>First guest id: guests are players 2 to 4 of a local game.</summary>
        public const ulong GuestIdBase = 1UL << 41;
        /// <summary>Set by the server right before a bot's Spawn (OnNetworkSpawn runs during Spawn).</summary>
        internal static ulong PendingBotId;
        internal static string PendingBotName;

        const NetworkVariableReadPermission R = NetworkVariableReadPermission.Everyone;
        const NetworkVariableWritePermission Owner = NetworkVariableWritePermission.Owner;

        // Owner
        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(default, R, Owner);
        public readonly NetworkVariable<int> Skin = new NetworkVariable<int>(0, R, Owner);
        public readonly NetworkVariable<int> Variant = new NetworkVariable<int>(0, R, Owner);
        public readonly NetworkVariable<byte> Anim = new NetworkVariable<byte>(0, R, Owner);
        public readonly NetworkVariable<Vector2> Cursor = new NetworkVariable<Vector2>(default, R, Owner);
        public readonly NetworkVariable<byte> CursorRot = new NetworkVariable<byte>(0, R, Owner);
        /// <summary>Throw charge (0-20), visible to all for the gauge above the head.</summary>
        public readonly NetworkVariable<byte> Charge = new NetworkVariable<byte>(0, R, Owner);

        // Server
        public readonly NetworkVariable<int> Slot = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Score = new NetworkVariable<int>(100);
        public readonly NetworkVariable<int> Hearts = new NetworkVariable<int>(3);
        public readonly NetworkVariable<double> StunUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<double> InvulnUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<double> ImmuneUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<double> BoostUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<bool> Dead = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<int> HeldItem = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<bool> HasPlaced = new NetworkVariable<bool>(false);
        /// <summary>0 for a human with his own machine, otherwise the bot's or the guest's id.</summary>
        public readonly NetworkVariable<ulong> BotId = new NetworkVariable<ulong>(0);
        public readonly NetworkVariable<byte> BotLevel = new NetworkVariable<byte>(0);
        /// <summary>Infection mode: this player has become a bomb.</summary>
        public readonly NetworkVariable<bool> Infected = new NetworkVariable<bool>(false);

        public PlayerStats Stats;
        public PlayerController Controller { get; private set; }
        public PlayerVisual Visual { get; private set; }

        float _localHitGuard;
        double _punchImmuneUntil, _lastPunchAt = -10;

        /// <summary>The game's clock: the network's, which stops during the pause of a local game.</summary>
        public static double Now => Couch.GameTime(NetworkNow);
        public static double NetworkNow => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening ? NetworkManager.Singleton.ServerTime.Time : 0d;
        static GameConfig C => GameDatabase.Config;

        public Color Color => GameDatabase.I.PlayerColor(Slot.Value);
        public string Name => PlayerName.Value.ToString();
        public SkinData SkinData => GameDatabase.I.Skin(Skin.Value);
        public bool IsStunned => Now < StunUntil.Value;
        public bool IsInvulnerable => Now < InvulnUntil.Value;
        public bool IsImmune => Now < ImmuneUntil.Value;
        public bool HasBoost => Now < BoostUntil.Value;
        public bool IsHolder => Infected.Value || (Bomb.Instance != null && Bomb.Instance.IsHeldBy(PlayerId));
        public bool IsBot => BotId.Value != 0 && !IsGuest;
        /// <summary>Player 2, 3 or 4 of a local game.</summary>
        public bool IsGuest => BotId.Value >= GuestIdBase;
        /// <summary>
        /// Classic mode: the bomb is in the air or on the ground (not in hand) but it is still his:
        /// if nobody picks it up, he is the one who explodes.
        /// </summary>
        public bool IsBombOwner
        {
            get
            {
                var b = Bomb.Instance;
                if (b == null || b.Practice.Value || !b.Armed.Value) return false;
                var st = b.State.Value;
                return (st == BombState.Thrown || st == BombState.Loose || st == BombState.Swallowed) && b.LastHolder.Value == PlayerId;
            }
        }
        /// <summary>Game id: network client for a human, synthetic id for a bot or a guest.</summary>
        public ulong PlayerId => BotId.Value != 0 ? BotId.Value : OwnerClientId;
        /// <summary>The player of this machine's profile (player 1 of a local game).</summary>
        public bool IsMe => IsOwner && BotId.Value == 0;
        /// <summary>He plays on this machine: me, or a guest of a local game (camera feedback, sounds in front).</summary>
        public bool IsHere => IsMe || IsGuest;
        /// <summary>The texts can call him "you": he is the only one in front of this screen.</summary>
        public bool IsYou => IsMe && !Couch.Active;

        /// <summary>May the sender of an RPC drive player <paramref name="id"/>? (bots: only the host)</summary>
        public static bool TryGetControlled(ulong id, ulong sender, out PlayerState p)
        {
            return ById.TryGetValue(id, out p) && p != null && p.OwnerClientId == sender;
        }

        void Awake()
        {
            Controller = GetComponent<PlayerController>();
            Visual = GetComponent<PlayerVisual>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && PendingBotId != 0)
            {
                BotId.Value = PendingBotId;
                PlayerName.Value = new FixedString32Bytes(PendingBotName ?? "Bot");
                var db = GameDatabase.I;
                Skin.Value = UnityEngine.Random.Range(0, db.skins.Length);
                Variant.Value = UnityEngine.Random.Range(0, db.variants.Length);
                PendingBotId = 0;
            }
            ById[PlayerId] = this;
            // safety: if the bot id reaches a client after the spawn, index again
            BotId.OnValueChanged += (oldId, newId) =>
            {
                ulong oldKey = oldId != 0 ? oldId : OwnerClientId;
                if (ById.TryGetValue(oldKey, out var cur) && cur == this) ById.Remove(oldKey);
                ById[PlayerId] = this;
            };
            if (IsOwner) Simulated.Add(this);
            if (IsMe)
            {
                Local = this;
                var p = Profile.Data;
                string n = NameRules.Clean(p.playerName);
                if (n.Length == 0) n = Profile.RandomName();
                PlayerName.Value = new FixedString32Bytes(n);
                Skin.Value = Profile.IsSkinUnlocked(p.skin) ? p.skin : 0;
                Variant.Value = Profile.IsVariantUnlocked(p.variant) ? p.variant : 0;
            }
            Added?.Invoke(this);
        }

        public override void OnNetworkDespawn()
        {
            if (ById.TryGetValue(PlayerId, out var s) && s == this) ById.Remove(PlayerId);
            Simulated.Remove(this);
            if (Local == this) Local = null;
            Removed?.Invoke(this);
        }

        /// <summary>Safety: a player destroyed with its scene without being despawned first must not stay in the lists.</summary>
        public override void OnDestroy()
        {
            foreach (var kv in new List<KeyValuePair<ulong, PlayerState>>(ById))
                if (ReferenceEquals(kv.Value, this)) ById.Remove(kv.Key);
            Simulated.Remove(this);
            if (ReferenceEquals(Local, this)) Local = null;
            base.OnDestroy();
        }

        public Vector2 FeetPosition => transform.position;
        public Vector2 BodyCenter => (Vector2)transform.position + new Vector2(0, 0.42f);

        /// <summary>Server: where this player's body was lately (contacts judged as the other players saw them).</summary>
        public readonly PositionHistory History = new PositionHistory(48);

        /// <summary>Server: where <paramref name="viewer"/> saw this player when acting (rewound by the viewer's lag).</summary>
        public Vector2 BodyCenterSeenBy(ulong viewerClientId) =>
            History.At(Now - NetTuning.ViewLagOf(viewerClientId), BodyCenter);

        /// <summary>Server: where this player is on his own screen, ahead of the server by his own lag.</summary>
        public Vector2 BodyCenterOnOwnScreen()
        {
            float lag = IsBot ? 0f : NetTuning.ViewLagOf(OwnerClientId);
            return lag <= 0f ? BodyCenter : BodyCenter + History.Velocity(Now, 0.1f) * lag;
        }

        void FixedUpdate()
        {
            if (IsServer && IsSpawned) History.Record(Now, BodyCenter);
        }

        // ================================================================ Owner

        /// <summary>Skin change (lobby only), saved in the profile.</summary>
        public void CycleSkin(int dir)
        {
            if (!IsHere) return;
            var db = GameDatabase.I;
            int s = Skin.Value;
            for (int i = 0; i < db.skins.Length; i++)
            {
                s = (s + dir + db.skins.Length) % db.skins.Length;
                if (IsGuest || Profile.IsSkinUnlocked(s)) break; // guests have no profile: everything is open
            }
            Skin.Value = s;
            if (IsGuest) return;
            Profile.Data.skin = s;
            Profile.Save();
        }

        public void CycleVariant(int dir)
        {
            if (!IsHere) return;
            var db = GameDatabase.I;
            int v = Variant.Value;
            for (int i = 0; i < db.variants.Length; i++)
            {
                v = (v + dir + db.variants.Length) % db.variants.Length;
                if (IsGuest || Profile.IsVariantUnlocked(v)) break;
            }
            Variant.Value = v;
            if (IsGuest) return;
            Profile.Data.variant = v;
            Profile.Save();
        }

        /// <summary>
        /// The local player touches a danger: immediate knockback (prediction), damage confirmed by the server.
        /// <paramref name="source"/> is the trap that hit (for a cannonball, its cannon): the server reads
        /// the trap's owner itself, a client can no longer credit whoever it wants.
        /// </summary>
        public void LocalHit(Vector2 from, Placeable source, float knockback = -1f)
        {
            if (!IsOwner || Dead.Value || IsInvulnerable || Time.time < _localHitGuard) return;
            var gm = GameManager.Instance;
            if (gm == null || !(gm.Phase.Value == GamePhase.Playing || gm.Phase.Value == GamePhase.Countdown)) return;
            _localHitGuard = Time.time + 0.5f;
            Vector2 dir = (BodyCenter - from);
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
            dir = (dir.normalized + Vector2.up * 0.6f).normalized;
            Controller.ApplyKnockback(dir * (knockback > 0 ? knockback : C.hazardKnockback), C.stunDuration);
            if (source != null) ReportHitRpc(source, from);
        }

        // Only this player's owner reports its hits (the host for a bot). The trap must still exist and be
        // within reach of the player as the server sees him.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ReportHitRpc(NetworkBehaviourReference sourceRef, Vector2 from)
        {
            if (!sourceRef.TryGet(out Placeable source) || !source.IsSpawned) return;
            if (!source.CanHitAt(BodyCenter)) return;
            ServerDamage(source.Owner.Value, from);
        }

        // ================================================================ Server

        public void ServerResetForGame()
        {
            Score.Value = C.startScore;
            Stats = default;
            ServerResetForRound();
        }

        public void ServerResetForRound()
        {
            Hearts.Value = C.startHearts;
            StunUntil.Value = 0;
            InvulnUntil.Value = 0;
            ImmuneUntil.Value = 0;
            BoostUntil.Value = 0;
            Dead.Value = false;
            Infected.Value = false;
        }

        public void ServerAddScore(int delta)
        {
            if (!IsServer || delta == 0) return;
            Score.Value = Mathf.Max(0, Score.Value + delta);
            ScorePopupRpc(delta);
            if (GameManager.Instance != null) GameManager.Instance.ServerOnScoreChanged(this);
        }

        /// <summary>
        /// This player has done something the achievements count: his own machine is told. Not in the lobby, where the bomb is only for practice;
        /// neither for a bot nor for the guest of a local game, who have no profile.
        /// </summary>
        public void ServerFeat(Feat feat, int n = 1)
        {
            var gm = GameManager.Instance;
            if (!IsServer || BotId.Value != 0 || gm == null || gm.Phase.Value == GamePhase.Lobby) return;
            FeatRpc(feat, n);
        }

        [Rpc(SendTo.Owner)]
        void FeatRpc(Feat feat, int n) => Achievements.Count(feat, n);

        public void ServerTeleportToSpawn()
        {
            History.Clear(); // no rewinding across a teleport
            var arena = ArenaMap.Instance;
            Vector2 pos = arena != null ? arena.SpawnPosition(Slot.Value) : Vector2.zero;
            TeleportRpc(pos);
        }

        /// <summary>Trap damage: -1 heart, stun; on the last heart, back to spawn and points transferred.</summary>
        public void ServerDamage(ulong attacker, Vector2 from)
        {
            if (!IsServer || Dead.Value || IsInvulnerable) return;
            var gm = GameManager.Instance;
            if (gm == null || !(gm.Phase.Value == GamePhase.Playing || gm.Phase.Value == GamePhase.Countdown)) return;

            Hearts.Value = Mathf.Max(0, Hearts.Value - 1);
            Stats.heartsLost++;
            StunUntil.Value = Now + C.stunDuration;
            InvulnUntil.Value = Now + C.invulnDuration;
            HitFxRpc(from, Hearts.Value);

            if (Hearts.Value > 0) return;
            ServerLastHeart(attacker, false);
        }

        /// <summary>
        /// Death by trap or drowning: points to the placer (unless his own), coins dropped, back to spawn,
        /// penalty, and infection in Infection mode.
        /// </summary>
        void ServerLastHeart(ulong attacker, bool drowned)
        {
            var gm = GameManager.Instance;
            Stats.trapDeaths++;
            if (drowned) ServerFeat(Feat.Drowned);
            else if (attacker == PlayerId) ServerFeat(Feat.OwnTrap);
            ulong killer = attacker;
            // Infection mode: the placer is only rewarded if the victim was still a survivor
            bool infection = gm.IsInfection && gm.Phase.Value == GamePhase.Playing;
            bool wasSurvivor = !Infected.Value;
            if (killer != PlayerId && (!infection || wasSurvivor) && ById.TryGetValue(killer, out var k) && k != null)
            {
                k.Stats.trapKills++;
                k.ServerFeat(Feat.TrapKill);
                k.ServerFeat(Feat.TrapKillsInGame, k.Stats.trapKills);
                k.ServerAddScore(C.trapKillReward);
            }
            Hearts.Value = C.startHearts;
            StunUntil.Value = 0;
            InvulnUntil.Value = Now + 2f;
            if (drowned) DrownFxRpc(FeetPosition);
            else TrapDeathFxRpc(BodyCenter, killer);
            Coin.ServerDropFrom(this, BodyCenter); // his coins drop on the spot (or go back to their place if it is in the water)
            ServerTeleportToSpawn();
            ServerAddScore(-C.trapDeathPenalty);
            // Infection mode: death by trap = infected
            if (infection && wasSurvivor) gm.ServerInfectByTrap(this);
        }

        float _drownGuard;

        /// <summary>The local player fell in the water (islands map): the server kills him.</summary>
        public void LocalDrown()
        {
            if (!IsOwner || Time.time < _drownGuard) return;
            _drownGuard = Time.time + 0.6f;
            DrownRpc();
        }

        [Rpc(SendTo.Server)]
        void DrownRpc() => ServerDrown();

        /// <summary>Drowning: a last heart death, whatever the hearts and invulnerability; outside a round, simply back to spawn.</summary>
        public void ServerDrown()
        {
            if (!IsServer) return;
            var gm = GameManager.Instance;
            bool live = gm != null && (gm.Phase.Value == GamePhase.Playing || gm.Phase.Value == GamePhase.Countdown);
            if (!live || Dead.Value)
            {
                DrownFxRpc(FeetPosition);
                ServerTeleportToSpawn();
                return;
            }
            ServerLastHeart(PlayerId, true);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DrownFxRpc(Vector2 where)
        {
            var db = GameDatabase.I;
            var arena = ArenaMap.Instance;
            Vector2 surface = arena != null && arena.HasWater ? new Vector2(where.x, arena.WaterSurface) : where;
            if (db.fx.splash.IsValid) Fx.Play(db.fx.splash, surface, 2.2f);
            Fx.Burst(surface, new Color(0.75f, 0.88f, 1f), 16, 7f);
            AudioFx.Play(db.sfx.whoosh, 0.9f, 0.1f, 0.7f);
            var gm = GameManager.Instance;
            if (gm != null && gm.Phase.Value == GamePhase.Playing) HudUI.Feed(Loc.T("msg.water", Name), Color);
            if (IsHere) CameraRig.Shake(0.4f);
        }

        public void ServerHeal()
        {
            Hearts.Value = Mathf.Min(C.startHearts, Hearts.Value + 1);
            Stats.potions++;
            ServerFeat(Feat.Potion);
        }

        public void ServerBoost()
        {
            BoostUntil.Value = Now + C.speedBoostDuration;
            Stats.potions++;
            ServerFeat(Feat.Potion);
        }

        // ================================================================ Punch

        static bool PunchAllowed()
        {
            var gm = GameManager.Instance;
            if (gm == null) return false;
            var p = gm.Phase.Value;
            return p == GamePhase.Lobby || p == GamePhase.Playing;
        }

        /// <summary>Punched by another player: knockback + stun, no heart lost.</summary>
        [Rpc(SendTo.Server)]
        public void PunchRpc(ulong targetId, Vector2 dir)
        {
            if (!PunchAllowed() || Dead.Value || IsStunned) return;
            if (Now - _lastPunchAt < C.punchCooldown * 0.8f) return;
            if (!ById.TryGetValue(targetId, out var target) || target == null || target == this || target.Dead.Value) return;
            // lag tolerance: both players may have moved while the message travelled
            float lag = Mathf.Clamp(NetTuning.RttSeconds(OwnerClientId) + NetTuning.RttSeconds(target.OwnerClientId) * 0.5f, 0f, 0.4f);
            if (Vector2.Distance(BodyCenter, target.BodyCenter) > C.punchServerRange + C.moveSpeed * lag) return;
            _lastPunchAt = Now;
            if (Now < target._punchImmuneUntil) { PunchFxRpc(targetId, (BodyCenter + target.BodyCenter) * 0.5f, dir, false); return; }

            target._punchImmuneUntil = Now + C.punchImmunity;
            target.StunUntil.Value = Now + C.punchStun;
            Vector2 d = dir.sqrMagnitude > 0.01f ? dir.normalized : new Vector2(Mathf.Sign(target.BodyCenter.x - BodyCenter.x), 0);
            Vector2 vel = d.y > 0.5f
                ? new Vector2((target.BodyCenter.x - BodyCenter.x) * 4f, C.punchKnockback + C.punchLift * 0.5f)
                : new Vector2(Mathf.Sign(d.x) * C.punchKnockback, C.punchLift);
            target.KnockbackRpc(vel, C.punchStun);
            PunchFxRpc(targetId, (BodyCenter + target.BodyCenter) * 0.5f, d, true);
        }

        [Rpc(SendTo.Server)]
        public void PunchBombRpc(Vector2 dir, Vector2 punchCenter)
        {
            if (!PunchAllowed() || Dead.Value || IsStunned || Bomb.Instance == null) return;
            Bomb.Instance.ServerPunch(this, dir, punchCenter);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PunchFxRpc(ulong targetId, Vector2 point, Vector2 dir, bool landed)
        {
            var db = GameDatabase.I;
            ById.TryGetValue(targetId, out var target);
            bool involved = IsHere || (target != null && target.IsHere);
            if (!landed)
            {
                Fx.Pop(db.fx.impact, point, 0.6f, 0f, 0.15f, new Color(1, 1, 1, 0.6f));
                AudioFx.Play(db.sfx.bounce, 0.5f);
                return;
            }
            Fx.Pop(db.fx.impact, point, 1.4f, UnityEngine.Random.Range(0f, 45f), 0.2f, Color.white);
            Fx.Burst(point, new Color(1f, 0.95f, 0.7f), 12, 7f, 0.08f, 0.4f);
            Fx.Burst(point, Color, 6, 5f, 0.1f, 0.5f);
            AudioFx.Play(db.sfx.punch, involved ? 1f : 0.6f, 0.1f);
            if (target != null)
            {
                target.Visual.Squash(1.45f, 0.6f);
                target.Visual.Flash(new Color(1f, 0.75f, 0.55f), 0.1f);
                HudUI.FloatingText(target.BodyCenter + Vector2.up * 1.1f, UnityEngine.Random.value > 0.5f ? Loc.T("fx.pow") : Loc.T("fx.bam"), new Color(1f, 0.9f, 0.4f), 1.1f);
            }
            if (involved)
            {
                TimeFx.Hitstop(0.09f);
                CameraRig.Shake(0.4f);
                CameraRig.Punch(0.5f);
            }
            else CameraRig.Shake(0.12f);
        }

        // ================================================================ Visual RPCs

        [Rpc(SendTo.Owner)]
        public void TeleportRpc(Vector2 pos)
        {
            Controller.Teleport(pos);
        }

        [Rpc(SendTo.Owner)]
        public void KnockbackRpc(Vector2 velocity, float stun)
        {
            Controller.ApplyKnockback(velocity, stun);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ScorePopupRpc(int delta)
        {
            HudUI.FloatingText(BodyCenter + Vector2.up * 0.9f, (delta > 0 ? "+" : "") + delta, delta > 0 ? new Color(0.5f, 1f, 0.45f) : new Color(1f, 0.35f, 0.3f), delta > 0 ? 1f : 1.3f);
            var sfx = GameDatabase.I.sfx;
            if (IsHere) AudioFx.Play(delta > 0 ? sfx.scoreUp : sfx.scoreDown, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HitFxRpc(Vector2 from, int heartsLeft)
        {
            var db = GameDatabase.I;
            Visual.Flash(new Color(1f, 0.3f, 0.3f), 0.15f);
            AudioFx.Play(db.sfx.hit, IsHere ? 1f : 0.5f);
            Fx.Burst(BodyCenter, new Color(1f, 0.85f, 0.8f), 8, 5f);
            HudUI.HeartPop(this, heartsLeft);
            if (IsHere)
            {
                CameraRig.Shake(0.35f);
                TimeFx.Hitstop(0.05f);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void TrapDeathFxRpc(Vector2 where, ulong killer)
        {
            var db = GameDatabase.I;
            Fx.Burst(where, Color, 18, 8f);
            Fx.Play(db.fx.landDust, where, 1.6f);
            AudioFx.Play(db.sfx.respawn, 0.8f);
            string killerName = ById.TryGetValue(killer, out var k) && k != this ? k.Name : null;
            HudUI.Feed(killerName != null ? Loc.T("msg.trapKill", killerName, Name) : Loc.T("msg.trapped", Name), Color);
            if (IsHere) CameraRig.Shake(0.5f);
        }
    }
}