using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Effects of the bomb, sent by the server and played on every peer. Nothing here changes the game.</summary>
    public partial class Bomb
    {
        [Rpc(SendTo.ClientsAndHost)]
        void TransferFxRpc(ulong from, ulong to, bool isPass, bool byThrow, float overtime)
        {
            PlayerState.ById.TryGetValue(to, out var receiver);
            PlayerState.ById.TryGetValue(from, out var giver);
            if (receiver == null) return;
            bool localInvolved = receiver.IsHere || (giver != null && giver.IsHere);
            if (isPass)
            {
                AudioFx.Play(Db.sfx.pass, localInvolved ? 1f : 0.6f);
                receiver.Visual.ShowBubble(true);
                receiver.Visual.Squash(1.4f, 0.65f);
                Fx.Burst(receiver.BodyCenter, new Color(1f, 0.6f, 0.2f), 12, 6f);
                if (giver != null) AudioFx.Play(Db.sfx.shield, giver.IsHere ? 0.7f : 0.25f);
                HudUI.FloatingText(receiver.BodyCenter + Vector2.up * 1.1f, byThrow ? Loc.T("fx.headshot") : Loc.T("fx.touched"), new Color(1f, 0.75f, 0.3f), byThrow ? 1.2f : 1f);
                if (localInvolved)
                {
                    TimeFx.Hitstop(byThrow ? 0.09f : 0.06f);
                    CameraRig.Shake(byThrow ? 0.35f : 0.25f);
                    CameraRig.Punch(0.4f);
                }
                if (overtime >= 0f)
                {
                    HudUI.Banner(overtime <= 0.01f ? Loc.T("fx.fuseZero") : Loc.T("fx.overtime", overtime), new Color(1f, 0.35f, 0.25f), 1.1f, 0.8f);
                    AudioFx.Play(Db.sfx.tickHot, 1f, 0f, 0.8f);
                }
            }
            else
            {
                AudioFx.Play(Db.sfx.pickup, receiver.IsHere ? 0.9f : 0.4f);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ThrowFxRpc(Vector2 start, ulong thrower, float power)
        {
            AudioFx.Play(Db.sfx.throwBomb, 0.6f + power * 0.4f, 0.04f, 0.85f + power * 0.4f);
            if (power > 0.85f) Fx.Burst(start, new Color(1f, 0.7f, 0.3f), 10, 6f, 0.08f, 0.35f);
            _view.OnThrownFrom(start);
            if (PlayerState.ById.TryGetValue(thrower, out var p) && p.IsHere) CameraRig.Punch(0.2f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PunchedFxRpc(Vector2 pos, ulong who)
        {
            AudioFx.Play(Db.sfx.punch, 1f, 0.1f, 1.15f);
            Fx.Pop(Db.fx.impact, pos, 1.2f, UnityEngine.Random.Range(0f, 45f), 0.18f, new Color(1f, 0.85f, 0.5f));
            Fx.Burst(pos, new Color(1f, 0.6f, 0.2f), 14, 8f);
            _view.SnapToBody();
            if (PlayerState.ById.TryGetValue(who, out var p))
                HudUI.FloatingText(pos + Vector2.up * 0.8f, p.IsYou ? Loc.T("fx.returned") : Loc.T("fx.returnedBy", p.Name), p.Color, 0.9f);
            CameraRig.Shake(0.3f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DeflectFxRpc(Vector2 pos, Vector2 from)
        {
            AudioFx.Play(Db.sfx.bounce, 1f, 0.05f, 0.7f);
            AudioFx.Play(Db.sfx.punch, 0.6f, 0.1f, 0.8f);
            Fx.Pop(Db.fx.impact, (pos + from) * 0.5f, 1f, UnityEngine.Random.Range(0f, 45f), 0.15f, new Color(1f, 0.9f, 0.6f));
            Fx.Burst(pos, new Color(1f, 0.75f, 0.35f), 10, 7f);
            HudUI.FloatingText(pos + Vector2.up * 0.7f, Loc.T("fx.pong"), new Color(1f, 0.85f, 0.4f), 0.9f);
            CameraRig.Shake(0.25f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void BounceFxRpc(float strength)
        {
            AudioFx.Play(Db.sfx.bounce, Mathf.Clamp01(strength / 12f));
        }

        [Rpc(SendTo.ClientsAndHost)]
        void WaterFxRpc(Vector2 at, ulong owner)
        {
            if (Db.fx.splash.IsValid) Fx.Play(Db.fx.splash, at, 2f);
            Fx.Burst(at, new Color(0.75f, 0.88f, 1f), 14, 6f);
            AudioFx.Play(Db.sfx.whoosh, 0.8f, 0.1f, 0.8f);
            if (PlayerState.ById.TryGetValue(owner, out var p) && p != null)
            {
                Fx.Burst(p.BodyCenter + Vector2.up * 0.6f, p.Color, 12, 5f);
                if (p.IsYou) HudUI.Feed(Loc.T("msg.splashBack"), new Color(1f, 0.7f, 0.4f));
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ExplodeRpc(Vector2 pos, ulong victim)
        {
            Fx.Play(Db.fx.explosion, pos, 1.9f, false, 60);
            Fx.Burst(pos, new Color(1f, 0.8f, 0.4f), 26, 11f, 0.1f, 0.8f);
            Fx.Burst(pos, new Color(0.25f, 0.22f, 0.3f), 14, 7f, 0.14f, 1.1f);
            AudioFx.Play(Db.sfx.explosion, 1f, 0.02f);
            AudioFx.Duck(0.25f);
            AudioFx.MusicPitch(1f);
            CameraRig.Shake(1f);
            CameraRig.Punch(1.2f);
            CameraRig.Focus(pos, 1f);
            TimeFx.SlowMo(0.25f, 0.8f);
            Prop.Blast(pos, C.explosionRadius * 2.2f, 22f);
            HudUI.ScreenFlash(new Color(1f, 0.95f, 0.8f, 0.85f));

            // the blast pushes the players this peer simulates (its own, and the host's bots)
            foreach (var local in PlayerState.Simulated)
            {
                if (local == null || local.Dead.Value) continue;
                Vector2 d = local.BodyCenter - pos;
                if (local.PlayerId == victim)
                    local.Controller.ApplyKnockback(new Vector2(Mathf.Sign(d.x == 0 ? 1 : d.x) * 6f, 16f), 3f);
                else if (d.magnitude < C.explosionRadius * 1.6f)
                {
                    float k = 1f - d.magnitude / (C.explosionRadius * 1.6f);
                    local.Controller.ApplyKnockback((d.normalized + Vector2.up * 0.5f).normalized * C.explosionKnockback * k, 0.35f * k);
                }
            }
        }
    }
}
