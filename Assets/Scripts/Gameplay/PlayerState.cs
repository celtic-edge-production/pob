using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Statistiques de partie (serveur uniquement), utilisées pour les titres de fin.</summary>
    public struct PlayerStats
    {
        public int passes, throwHits, trapKills, trapDeaths, bombDeaths, heartsLost, potions, placed;
    }

    /// <summary>
    /// État réseau d'un joueur : identité, score, cœurs, statuts temporisés, données de construction.
    /// Le serveur fait autorité sur le score/les cœurs ; le propriétaire sur son apparence et son curseur.
    /// Les bots sont des joueurs possédés par le serveur, identifiés par un <see cref="PlayerId"/> synthétique.
    /// </summary>
    public class PlayerState : NetworkBehaviour
    {
        /// <summary>Joueurs par identifiant de jeu (= client réseau pour un humain, identifiant synthétique pour un bot).</summary>
        public static readonly Dictionary<ulong, PlayerState> ById = new Dictionary<ulong, PlayerState>();
        /// <summary>Joueurs simulés sur cette machine (le joueur local, plus les bots chez l'hôte) : ce sont eux qui détectent les pièges.</summary>
        public static readonly List<PlayerState> Simulated = new List<PlayerState>();
        public static PlayerState Local { get; private set; }
        public static event Action<PlayerState> Added, Removed;

        /// <summary>Premier identifiant de bot (très loin des identifiants de clients NGO).</summary>
        public const ulong BotIdBase = 1UL << 40;
        /// <summary>Renseigné par le serveur juste avant le Spawn d'un bot (OnNetworkSpawn s'exécute pendant Spawn).</summary>
        internal static ulong PendingBotId;
        internal static string PendingBotName;

        const NetworkVariableReadPermission R = NetworkVariableReadPermission.Everyone;
        const NetworkVariableWritePermission Owner = NetworkVariableWritePermission.Owner;

        // Propriétaire
        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(default, R, Owner);
        public readonly NetworkVariable<int> Skin = new NetworkVariable<int>(0, R, Owner);
        public readonly NetworkVariable<int> Variant = new NetworkVariable<int>(0, R, Owner);
        public readonly NetworkVariable<byte> Anim = new NetworkVariable<byte>(0, R, Owner);
        public readonly NetworkVariable<Vector2> Cursor = new NetworkVariable<Vector2>(default, R, Owner);
        public readonly NetworkVariable<byte> CursorRot = new NetworkVariable<byte>(0, R, Owner);
        /// <summary>Charge du lancer (0-20), visible par tous pour la jauge au-dessus de la tête.</summary>
        public readonly NetworkVariable<byte> Charge = new NetworkVariable<byte>(0, R, Owner);

        // Serveur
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
        /// <summary>0 pour un humain, sinon identifiant du bot.</summary>
        public readonly NetworkVariable<ulong> BotId = new NetworkVariable<ulong>(0);
        public readonly NetworkVariable<byte> BotLevel = new NetworkVariable<byte>(0);
        /// <summary>Mode Infection : ce joueur est devenu une bombe.</summary>
        public readonly NetworkVariable<bool> Infected = new NetworkVariable<bool>(false);

        public PlayerStats Stats;
        public PlayerController Controller { get; private set; }
        public PlayerVisual Visual { get; private set; }

        float _localHitGuard;
        double _punchImmuneUntil, _lastPunchAt = -10;

        public static double Now => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening ? NetworkManager.Singleton.ServerTime.Time : 0d;
        static GameConfig C => GameDatabase.Config;

        public Color Color => GameDatabase.I.PlayerColor(Slot.Value);
        public string Name => PlayerName.Value.ToString();
        public SkinData SkinData => GameDatabase.I.Skin(Skin.Value);
        public bool IsStunned => Now < StunUntil.Value;
        public bool IsInvulnerable => Now < InvulnUntil.Value;
        public bool IsImmune => Now < ImmuneUntil.Value;
        public bool HasBoost => Now < BoostUntil.Value;
        public bool IsHolder => Infected.Value || (Bomb.Instance != null && Bomb.Instance.IsHeldBy(PlayerId));
        public bool IsBot => BotId.Value != 0;
        /// <summary>
        /// Mode classique : la bombe est en l'air ou au sol (pas en main) mais c'est toujours la sienne :
        /// si personne ne la ramasse, c'est lui qui explose.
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
        /// <summary>Identifiant de jeu : client réseau pour un humain, identifiant synthétique pour un bot.</summary>
        public ulong PlayerId => BotId.Value != 0 ? BotId.Value : OwnerClientId;
        /// <summary>C'est le joueur humain de cette machine (retours caméra, sons au premier plan, « TOI »...).</summary>
        public bool IsMe => IsOwner && BotId.Value == 0;

        /// <summary>Le joueur <paramref name="id"/> peut-il être piloté par l'expéditeur d'un RPC ? (les bots : seulement par l'hôte)</summary>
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
            // sécurité : si l'identifiant de bot arrive après le spawn chez un client, on réindexe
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
                string n = string.IsNullOrWhiteSpace(p.playerName) ? Profile.RandomName() : p.playerName.Trim();
                if (n.Length > 20) n = n.Substring(0, 20);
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

        // ================================================================ Propriétaire

        /// <summary>Changement de skin (lobby uniquement), sauvegardé dans le profil.</summary>
        public void CycleSkin(int dir)
        {
            if (!IsMe) return;
            var db = GameDatabase.I;
            int s = Skin.Value;
            for (int i = 0; i < db.skins.Length; i++)
            {
                s = (s + dir + db.skins.Length) % db.skins.Length;
                if (Profile.IsSkinUnlocked(s)) break;
            }
            Skin.Value = s;
            Profile.Data.skin = s;
            Profile.Save();
        }

        public void CycleVariant(int dir)
        {
            if (!IsMe) return;
            var db = GameDatabase.I;
            int v = Variant.Value;
            for (int i = 0; i < db.variants.Length; i++)
            {
                v = (v + dir + db.variants.Length) % db.variants.Length;
                if (Profile.IsVariantUnlocked(v)) break;
            }
            Variant.Value = v;
            Profile.Data.variant = v;
            Profile.Save();
        }

        /// <summary>
        /// Le joueur local touche un danger : recul immédiat (prédiction), dégâts confirmés par le serveur.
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

        // ================================================================ Serveur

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

        public void ServerTeleportToSpawn()
        {
            History.Clear(); // no rewinding across a teleport
            var arena = ArenaMap.Instance;
            Vector2 pos = arena != null ? arena.SpawnPosition(Slot.Value) : Vector2.zero;
            TeleportRpc(pos);
        }

        /// <summary>Dégât de piège : -1 cœur, étourdissement ; au dernier cœur, retour au spawn et transfert de points.</summary>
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
        /// Mort par piège ou noyade : points au poseur (sauf suicide), pièces lâchées, retour au spawn,
        /// pénalité, et contamination en mode Infection.
        /// </summary>
        void ServerLastHeart(ulong attacker, bool drowned)
        {
            var gm = GameManager.Instance;
            Stats.trapDeaths++;
            ulong killer = attacker;
            // mode Infection : le poseur n'est récompensé que si la victime était encore un survivant
            bool infection = gm.IsInfection && gm.Phase.Value == GamePhase.Playing;
            bool wasSurvivor = !Infected.Value;
            if (killer != PlayerId && (!infection || wasSurvivor) && ById.TryGetValue(killer, out var k) && k != null)
            {
                k.Stats.trapKills++;
                k.ServerAddScore(C.trapKillReward);
            }
            Hearts.Value = C.startHearts;
            StunUntil.Value = 0;
            InvulnUntil.Value = Now + 2f;
            if (drowned) DrownFxRpc(FeetPosition);
            else TrapDeathFxRpc(BodyCenter, killer);
            Coin.ServerDropFrom(this, BodyCenter); // ses pièces tombent sur place (ou retournent à leur place si c'est dans l'eau)
            ServerTeleportToSpawn();
            ServerAddScore(-C.trapDeathPenalty);
            // mode Infection : mort par piège = contaminé
            if (infection && wasSurvivor) gm.ServerInfectByTrap(this);
        }

        float _drownGuard;

        /// <summary>Le joueur local est tombé dans l'eau (carte des îles) : le serveur le tue.</summary>
        public void LocalDrown()
        {
            if (!IsOwner || Time.time < _drownGuard) return;
            _drownGuard = Time.time + 0.6f;
            DrownRpc();
        }

        [Rpc(SendTo.Server)]
        void DrownRpc() => ServerDrown();

        /// <summary>Noyade : la mort d'un dernier cœur, quels que soient les cœurs et l'invulnérabilité ; hors manche, simple retour au spawn.</summary>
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
            if (gm != null && gm.Phase.Value == GamePhase.Playing) HudUI.Feed($"{Name} est tombé à l'eau !", Color);
            if (IsMe) CameraRig.Shake(0.4f);
        }

        public void ServerHeal()
        {
            Hearts.Value = Mathf.Min(C.startHearts, Hearts.Value + 1);
            Stats.potions++;
        }

        public void ServerBoost()
        {
            BoostUntil.Value = Now + C.speedBoostDuration;
            Stats.potions++;
        }

        // ================================================================ Coup de poing

        static bool PunchAllowed()
        {
            var gm = GameManager.Instance;
            if (gm == null) return false;
            var p = gm.Phase.Value;
            return p == GamePhase.Lobby || p == GamePhase.Playing;
        }

        /// <summary>Frappe d'un autre joueur : recul + étourdissement, aucun cœur perdu.</summary>
        [Rpc(SendTo.Server)]
        public void PunchRpc(ulong targetId, Vector2 dir)
        {
            if (!PunchAllowed() || Dead.Value || IsStunned) return;
            if (Now - _lastPunchAt < C.punchCooldown * 0.8f) return;
            if (!ById.TryGetValue(targetId, out var target) || target == null || target == this || target.Dead.Value) return;
            // tolérance de latence : les deux joueurs ont pu bouger pendant le trajet du message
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
            bool involved = IsMe || (target != null && target.IsMe);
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
                HudUI.FloatingText(target.BodyCenter + Vector2.up * 1.1f, UnityEngine.Random.value > 0.5f ? "POW !" : "BAM !", new Color(1f, 0.9f, 0.4f), 1.1f);
            }
            if (involved)
            {
                TimeFx.Hitstop(0.09f);
                CameraRig.Shake(0.4f);
                CameraRig.Punch(0.5f);
            }
            else CameraRig.Shake(0.12f);
        }

        // ================================================================ RPC visuels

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
            if (IsMe) AudioFx.Play(delta > 0 ? sfx.scoreUp : sfx.scoreDown, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HitFxRpc(Vector2 from, int heartsLeft)
        {
            var db = GameDatabase.I;
            Visual.Flash(new Color(1f, 0.3f, 0.3f), 0.15f);
            AudioFx.Play(db.sfx.hit, IsMe ? 1f : 0.5f);
            Fx.Burst(BodyCenter, new Color(1f, 0.85f, 0.8f), 8, 5f);
            HudUI.HeartPop(this, heartsLeft);
            if (IsMe)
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
            HudUI.Feed(killerName != null ? $"{killerName} a eu {Name} avec un piège !" : $"{Name} s'est fait avoir...", Color);
            if (IsMe) CameraRig.Shake(0.5f);
        }
    }
}