using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Actions with the bomb and the other players: charged throw, punch, pass on contact.
    /// The owner only asks; the server judges (see <see cref="Bomb"/>).
    /// </summary>
    public partial class PlayerController
    {
        // ================================================================ Charged throw

        void UpdateCharge()
        {
            var bomb = Bomb.Instance;
            bool canThrow = _state.IsHolder && bomb != null && bomb.State.Value == BombState.Held;
            if (!canThrow) { CancelCharge(); return; }

            if (!_charging && _intent.throwPressed)
            {
                _charging = true;
                _charge = 0f;
                _nextChargeTick = 0f;
            }
            if (!_charging) return;

            _charge = Mathf.Min(1f, _charge + Time.deltaTime / Mathf.Max(0.05f, C.throwChargeTime));
            // small beep rising with the charge
            if (_charge < 1f && Time.time >= _nextChargeTick && _state.IsHere)
            {
                _nextChargeTick = Time.time + 0.09f;
                AudioFx.Play(GameDatabase.I.sfx.charge, 0.35f, 0f, 0.8f + _charge * 1.2f);
            }
            byte q = (byte)Mathf.RoundToInt(_charge * 20f);
            if (_state.Charge.Value != q) _state.Charge.Value = q;

            if (!_intent.throwHeld)
            {
                float power = _charge;
                CancelCharge();
                TryThrow(power);
            }
        }

        void CancelCharge()
        {
            if (!_charging && _state.Charge.Value == 0) return;
            _charging = false;
            _charge = 0f;
            if (IsOwner && _state.IsSpawned && _state.Charge.Value != 0) _state.Charge.Value = 0;
        }

        void TryThrow(float power)
        {
            var bomb = Bomb.Instance;
            if (bomb == null || bomb.State.Value != BombState.Held) return;
            Vector2 hand = HandPosition;
            Vector2 dir = AimDirection(hand);
            bomb.RequestThrowRpc(_state.PlayerId, dir, hand, power);
            _throwAnimUntil = Time.time + 0.3f;
            Thrown?.Invoke();
            if (power > 0.85f && _state.IsHere) CameraRig.Punch(0.35f);
        }

        public static float ThrowSpeed(float power) => Mathf.Lerp(C.throwMinSpeed, C.throwMaxSpeed, Mathf.Pow(Mathf.Clamp01(power), 0.8f));

        // ================================================================ Punch

        void DoPunch()
        {
            _punchReady = Time.time + C.punchCooldown;
            _punchAnimUntil = Time.time + 0.28f;
            Punched?.Invoke();

            Vector2 dir = _move.y > 0.6f && Mathf.Abs(_move.x) < 0.4f ? Vector2.up : new Vector2(FacingRight ? 1 : -1, 0);
            Bounds b = Box.bounds;
            Vector2 center = (Vector2)b.center + dir * 0.6f;
            Vector2 size = dir.y > 0 ? new Vector2(0.9f, 0.9f) : new Vector2(0.95f, 0.8f);

            // small lunge forward
            if (dir.y == 0 && !Stunned) Body.linearVelocity = new Vector2(Body.linearVelocity.x + dir.x * 3f, Body.linearVelocity.y);

            PunchPlayer(center, size, dir);
            PunchBomb(center, dir, b.center);
        }

        /// <summary>The closest player in the punch box is hit.</summary>
        void PunchPlayer(Vector2 center, Vector2 size, Vector2 dir)
        {
            PlayerState best = null;
            float bestDist = float.MaxValue;
            foreach (var h in Physics2D.OverlapBoxAll(center, size, 0f, Layers.PlayerMask))
            {
                var other = h != null ? h.GetComponentInParent<PlayerState>() : null;
                if (other == null || other == _state || other.Dead.Value) continue;
                float d = Vector2.Distance(other.BodyCenter, center);
                if (d < bestDist) { bestDist = d; best = other; }
            }
            if (best == null) return;
            _state.PunchRpc(best.PlayerId, dir);
            if (_state.IsHere) TimeFx.Hitstop(0.07f);
        }

        /// <summary>
        /// A loose or flying bomb is sent back (without becoming ours: we hit it before it hit us).
        /// Just received by a throw: the punch may still save us (the server checks the lag window).
        /// </summary>
        void PunchBomb(Vector2 center, Vector2 dir, Vector2 bodyCenter)
        {
            var bomb = Bomb.Instance;
            bool free = bomb != null && (bomb.State.Value == BombState.Loose || bomb.State.Value == BombState.Thrown)
                        && Vector2.Distance(bomb.VisualPosition, center) < 1f;
            bool justHit = bomb != null && bomb.IsHeldBy(_state.PlayerId) && Time.time - _becameHolderAt < 0.3f;
            if (!free && !justHit) return;
            Vector2 aim = _intent.hasAim ? _intent.aim
                : _input != null && _input.MouseActive ? (_input.MouseWorld(CameraRig.Cam) - bodyCenter) : dir + Vector2.up * 0.35f;
            _state.PunchBombRpc(aim.normalized, center);
            if (_state.IsHere) TimeFx.Hitstop(0.05f);
        }

        // ================================================================ Pass on contact

        /// <summary>Pass on contact: we ask the server, which checks distance and immunity.</summary>
        void CheckTag()
        {
            var gm = GameManager.Instance;
            if (gm != null && gm.IsInfection && _state.Infected.Value)
            {
                // Infection mode: every survivor touched becomes a bomb
                var target = FirstTouched(true);
                if (target == null) return;
                gm.InfectRpc(_state.PlayerId, target.PlayerId);
                _nextTagCheck = Time.time + 0.15f;
                return;
            }
            var bomb = Bomb.Instance;
            if (bomb == null || bomb.State.Value != BombState.Held) return;
            var other = FirstTouched(false);
            if (other == null) return;
            bomb.RequestTagRpc(_state.PlayerId, other.PlayerId);
            _nextTagCheck = Time.time + 0.15f;
        }

        /// <summary>The first other player touching us who can take a pass (alive, not immune, not infected if asked).</summary>
        PlayerState FirstTouched(bool skipInfected)
        {
            Bounds b = Box.bounds;
            foreach (var h in Physics2D.OverlapBoxAll(b.center, (Vector2)b.size + new Vector2(0.2f, 0.1f), 0f, Layers.PlayerMask))
            {
                var other = h != null ? h.GetComponentInParent<PlayerState>() : null;
                if (other == null || other == _state || other.Dead.Value || other.IsImmune) continue;
                if (skipInfected && other.Infected.Value) continue;
                return other;
            }
            return null;
        }
    }
}
