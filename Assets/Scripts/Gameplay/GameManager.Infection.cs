using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Infection mode: every survivor touched by a bomb becomes one; the survivors win if they last until the fuse is out.</summary>
    public partial class GameManager
    {
        /// <summary>A bomb touches a survivor: he becomes a bomb in turn, the fuse gets longer.</summary>
        [Rpc(SendTo.Server)]
        public void InfectRpc(ulong actor, ulong targetId, RpcParams rpcParams = default)
        {
            if (!PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var from)) return;
            if (!IsInfection || Phase.Value != GamePhase.Playing) return;
            if (!PlayerState.ById.TryGetValue(targetId, out var to) || to == null || to == from) return;
            if (!from.Infected.Value || from.Dead.Value || from.IsStunned) return;
            if (to.Infected.Value || to.Dead.Value || to.IsImmune) return;
            if (!Bomb.ServerContactCounts(from, to, rpcParams.Receive.SenderClientId)) return;

            to.Infected.Value = true;
            Coin.ServerDropFrom(to, to.BodyCenter); // infected: his coins drop
            from.Stats.passes++;
            from.ServerFeat(Feat.Pass);
            from.ServerFeat(Feat.InfectedInGame, from.Stats.passes); // in this mode, every pass is an infection
            from.ServerAddScore(C.infectionReward);
            InfectionEnd.Value += C.infectionTimeBonus;
            int left = SurvivorCount;
            InfectFxRpc(actor, targetId, left);
            if (left == 0) ServerInfectionOver(to);
        }

        /// <summary>A survivor killed by a trap (last heart) becomes a bomb in turn.</summary>
        public void ServerInfectByTrap(PlayerState victim)
        {
            if (!IsServer || !IsInfection || Phase.Value != GamePhase.Playing || victim == null || victim.Infected.Value) return;
            victim.Infected.Value = true;
            InfectionEnd.Value += C.infectionTimeBonus;
            int left = SurvivorCount;
            InfectFxRpc(ulong.MaxValue, victim.PlayerId, left);
            if (left == 0) ServerInfectionOver(victim);
        }

        void ServerUpdateInfection()
        {
            var players = Players.ToList();
            if (players.Count == 0) return;
            // patient zero left: draw another one
            if (!players.Any(p => p.Infected.Value))
            {
                var pool = players.Where(p => !p.Dead.Value).ToList();
                if (pool.Count > 0) pool[UnityEngine.Random.Range(0, pool.Count)].Infected.Value = true;
                return;
            }
            if (SurvivorCount == 0) { ServerInfectionOver(null); return; }
            if (InfectionEnd.Value > 0 && Now >= InfectionEnd.Value) ServerInfectionBoom();
        }

        /// <summary>The fuse is out: every bomb explodes, the survivors win the round.</summary>
        void ServerInfectionBoom()
        {
            var bombers = Players.Where(p => p.Infected.Value && !p.Dead.Value).ToList();
            var survivors = Players.Where(p => !p.Infected.Value && !p.Dead.Value).ToList();
            SetPhase(GamePhase.Explosion, C.explosionCinematic);
            var positions = bombers.Select(b => b.BodyCenter).ToArray();
            var ids = bombers.Select(b => b.PlayerId).ToArray();
            // the more survivors left, the more each bomb loses
            int penalty = InfectionRules.BomberPenalty(C.infectionBomberPenaltyPerSurvivor, survivors.Count);
            foreach (var b in bombers)
            {
                b.Dead.Value = true;
                b.Stats.bombDeaths++;
                b.ServerFeat(Feat.Explosion);
                b.ServerAddScore(-penalty);
            }
            // lone survivor: rewarded
            int bonus = InfectionRules.LoneSurvivorBonus(survivors.Count, C.infectionLoneSurvivorReward);
            if (bonus > 0)
            {
                survivors[0].ServerAddScore(bonus);
                AnnounceRpc(Loc.Pack("msg.loneSurvivor", survivors[0].Name, bonus));
            }
            // alone against several bombs, not in a duel
            if (survivors.Count == 1 && bombers.Count > 1) survivors[0].ServerFeat(Feat.LoneSurvivor);
            // survivors who stayed next to a bomb get the blast
            var splashed = new List<string>();
            foreach (var s in survivors)
                if (positions.Any(pos => BlastRules.Splashed(Vector2.Distance(s.BodyCenter, pos), C.explosionRadius, C.explosionSplashPenalty)))
                {
                    s.ServerAddScore(-C.explosionSplashPenalty);
                    splashed.Add(s.Name);
                }
            Coin.ServerRoundEnd();
            InfectionEndRpc(positions, ids, false, survivors.Count);
            if (bombers.Count > 0) AnnounceRpc(Loc.PackN("msg.bombsLose", survivors.Count, penalty));
            if (splashed.Count > 0) AnnounceRpc(Loc.Pack("msg.splash", C.explosionSplashPenalty, string.Join(", ", splashed)));
        }

        /// <summary>No survivor left: the bombs win, the last one caught explodes.</summary>
        void ServerInfectionOver(PlayerState lastCaught)
        {
            SetPhase(GamePhase.Explosion, C.explosionCinematic);
            var positions = new Vector2[0];
            var ids = new ulong[0];
            if (lastCaught != null)
            {
                _lastVictim = lastCaught.PlayerId;
                lastCaught.Dead.Value = true;
                lastCaught.Stats.bombDeaths++;
                lastCaught.ServerFeat(Feat.Explosion);
                lastCaught.ServerAddScore(-C.infectionLastSurvivorPenalty);
                positions = new[] { lastCaught.BodyCenter };
                ids = new[] { lastCaught.PlayerId };
            }
            Coin.ServerRoundEnd();
            InfectionEndRpc(positions, ids, true, 0);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void InfectFxRpc(ulong from, ulong to, int survivorsLeft)
        {
            PlayerState.ById.TryGetValue(from, out var a);
            PlayerState.ById.TryGetValue(to, out var b);
            if (b == null) return;
            var db = GameDatabase.I;
            bool involved = b.IsHere || (a != null && a.IsHere);
            AudioFx.Play(db.sfx.pass, involved ? 1f : 0.6f);
            AudioFx.Play(db.sfx.tickHot, 0.7f, 0f, 1.2f);
            b.Visual.Squash(1.4f, 0.65f);
            b.Visual.ShowBubble(true);
            Fx.Burst(b.BodyCenter, new Color(1f, 0.45f, 0.2f), 16, 7f);
            HudUI.FloatingText(b.BodyCenter + Vector2.up * 1.1f, Loc.T("fx.infected", C.infectionTimeBonus), new Color(1f, 0.5f, 0.25f), 1.1f);
            if (b.IsYou)
            {
                HudUI.Banner(Loc.T("fx.youBomb"), new Color(1f, 0.4f, 0.25f), 1.2f, 1f);
                HudUI.Feed(Loc.T("msg.touchThem"), b.Color);
            }
            else HudUI.Feed(a != null ? Loc.T("msg.infects", a.Name, b.Name, Loc.N("hud.survivors", survivorsLeft)) : Loc.T("msg.trapInfects", b.Name, Loc.N("hud.survivors", survivorsLeft)), b.Color);
            if (involved) { TimeFx.Hitstop(0.06f); CameraRig.Shake(0.3f); CameraRig.Punch(0.35f); }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void InfectionEndRpc(Vector2[] positions, ulong[] ids, bool bombsWon, int survivors)
        {
            var db = GameDatabase.I;
            Vector2 center = Vector2.zero;
            foreach (var pos in positions)
            {
                Fx.Play(db.fx.explosion, pos, 1.9f, false, 60);
                Fx.Burst(pos, new Color(1f, 0.8f, 0.4f), 20, 10f, 0.1f, 0.8f);
                Fx.Burst(pos, new Color(0.25f, 0.22f, 0.3f), 10, 6f, 0.14f, 1.1f);
                Prop.Blast(pos, C.explosionRadius * 2.2f, 22f);
                center += pos;
            }
            if (positions.Length > 0)
            {
                center /= positions.Length;
                AudioFx.Play(db.sfx.explosion, 1f, 0.02f);
                AudioFx.Duck(0.25f);
                CameraRig.Shake(1f);
                CameraRig.Punch(1.2f);
                CameraRig.Focus(center, 1f);
                TimeFx.SlowMo(0.25f, 0.8f);
                HudUI.ScreenFlash(new Color(1f, 0.95f, 0.8f, 0.85f));
            }
            AudioFx.MusicPitch(1f);
            HudUI.Banner(bombsWon ? Loc.T("fx.bombsWin") : (survivors > 0 ? Loc.N("fx.survivors", survivors) : Loc.T("fx.boom")),
                bombsWon ? new Color(1f, 0.45f, 0.25f) : new Color(0.5f, 1f, 0.6f), 1.4f, 1.2f);

            // knockback for the players simulated here (mine, and the bots on the host)
            foreach (var local in PlayerState.Simulated)
            {
                if (local == null) continue;
                bool exploded = System.Array.IndexOf(ids, local.PlayerId) >= 0;
                if (exploded) { local.Controller.ApplyKnockback(new Vector2(UnityEngine.Random.Range(-6f, 6f), 16f), 3f); continue; }
                foreach (var pos in positions)
                {
                    Vector2 d = local.BodyCenter - pos;
                    if (d.magnitude >= C.explosionRadius * 1.6f) continue;
                    float k = 1f - d.magnitude / (C.explosionRadius * 1.6f);
                    local.Controller.ApplyKnockback((d.normalized + Vector2.up * 0.5f).normalized * C.explosionKnockback * k, 0.35f * k);
                    break;
                }
            }
        }
    }
}
