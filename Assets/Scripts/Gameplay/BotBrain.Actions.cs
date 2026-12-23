using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Actions: punch, dash, charged throw with ballistics, dodging or sending back a throw, taunts.</summary>
    public partial class BotBrain
    {
        void DecideActions(Bomb bomb, bool lobby)
        {
            _doPunch = _doDash = _doJump = false;
            _punchHasAim = false;
            if (bomb == null) return;
            Vector2 me = _me.BodyCenter;

            if (_mode == Mode.Hunt && _target != null && !_charging && _infection)
            {
                // no throw in Infection: the bomb sticks to the hand, rush in
                if (_ctrl.CanDash && Random.value < S.dash)
                {
                    Vector2 rel = _target.BodyCenter - me;
                    if (rel.magnitude < 3.4f && Mathf.Abs(rel.y) < 1f) { _doDash = true; _actionMove = new Vector2(Mathf.Sign(rel.x), 0); }
                }
            }
            else if (_mode == Mode.Hunt && _target != null && !_charging)
            {
                // throw: target in sight, clear path
                float urgency = bomb.Armed.Value ? Mathf.Clamp01(1f - (float)bomb.Remaining / 4f) : 0f;
                foreach (var p in Others())
                {
                    float d = Vector2.Distance(p.BodyCenter, me);
                    if (d < 2f || d > 12f) continue;
                    bool hard = p.IsImmune || p == _target && d > 4f;
                    float chance = S.throwRate * S.react * (hard ? 2f : 1f) * (p == _target ? 1.3f : 0.6f) + urgency;
                    if (Random.value > chance) continue;
                    Vector2 lead = p.BodyCenter + p.Visual.Velocity * Mathf.Clamp(d / 14f, 0.05f, 0.6f);
                    if (!SolveThrow(_ctrl.HandPosition, lead, out _, out float power)) continue;
                    _charging = true;
                    _wantPower = power;
                    _chargeStarted = Time.time;
                    _throwTarget = p;
                    break;
                }
                // dash to tag
                if (!_charging && _ctrl.CanDash && Random.value < S.dash)
                {
                    Vector2 rel = _target.BodyCenter - me;
                    if (rel.magnitude < 3.2f && Mathf.Abs(rel.y) < 1f) { _doDash = true; _actionMove = new Vector2(Mathf.Sign(rel.x), 0); }
                }
            }

            if (_mode == Mode.Flee && _threat != null)
            {
                Vector2 rel = _threat.BodyCenter - me;
                // the holder comes into contact: punch him away
                if (_threat.IsHolder && Mathf.Abs(rel.x) < 1.35f && Mathf.Abs(rel.y) < 0.9f && _ctrl.CanPunch && Random.value < S.punch)
                {
                    _doPunch = true;
                    _actionMove = new Vector2(Mathf.Sign(rel.x), 0);
                }
                else if (rel.magnitude < 2.6f && _ctrl.CanDash && Random.value < S.dash)
                {
                    _doDash = true;
                    _actionMove = new Vector2(-Mathf.Sign(rel.x == 0 ? 1 : rel.x), Random.value < 0.4f ? 0.6f : 0f);
                }
            }

            // bomb thrown at me: send it back (punch) or dodge (jump)
            if (bomb.State.Value == BombState.Thrown && bomb.LastHolder.Value != _me.PlayerId && !lobby)
            {
                Vector2 bp = bomb.body.position, bv = bomb.body.linearVelocity;
                Vector2 rel = me - bp;
                float d = rel.magnitude;
                if (d < 3.5f && Vector2.Dot(bv, rel) > 0f)
                {
                    if (d < 1.3f && _ctrl.CanPunch && Random.value < S.deflect)
                    {
                        _doPunch = true;
                        _actionMove = new Vector2(-Mathf.Sign(rel.x == 0 ? 1 : rel.x), 0);
                        var victim = NearestOther(bp, _me);
                        _punchHasAim = victim != null;
                        if (victim != null) _punchAim = (victim.BodyCenter - bp).normalized + Vector2.up * 0.2f;
                    }
                    else if (_ctrl.Grounded && Random.value < S.dash + 0.25f && bp.y < me.y + 0.6f) _doJump = true;
                }
            }

        }

        PlayerState NearestOther(Vector2 pos, PlayerState exclude)
        {
            PlayerState best = null;
            float bd = float.MaxValue;
            foreach (var p in Others())
            {
                if (p == exclude) continue;
                float d = Vector2.Distance(p.BodyCenter, pos);
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        void Act(ref ControlIntent it)
        {
            // charged throw: hold until the wanted power, aiming all along
            if (_charging)
            {
                bool valid = _me.IsHolder && _throwTarget != null && _throwTarget.IsSpawned && !_throwTarget.Dead.Value && Time.time - _chargeStarted < C.throwChargeTime * 2.5f;
                if (!valid) { _charging = false; }
                else
                {
                    Vector2 hand = _ctrl.HandPosition;
                    float d = Vector2.Distance(_throwTarget.BodyCenter, hand);
                    Vector2 lead = _throwTarget.BodyCenter + _throwTarget.Visual.Velocity * Mathf.Clamp(d / 14f, 0.05f, 0.6f);
                    Vector2 dir;
                    if (!SolveThrow(hand, lead, out dir, out float p)) dir = (lead - hand).normalized + Vector2.up * 0.3f;
                    else _wantPower = Mathf.Max(_wantPower, p);
                    float noise = Hash((int)(_chargeStarted * 10f)) * 2f - 1f;
                    dir = Quaternion.Euler(0, 0, noise * S.aimNoise) * dir;
                    it.hasAim = true;
                    it.aim = dir.normalized;
                    bool started = _ctrl.IsCharging;
                    it.throwPressed = !started;
                    it.throwHeld = !started || _ctrl.ChargeAmount < _wantPower - 0.02f;
                    if (started && !it.throwHeld) _charging = false;
                    it.move.x *= 0.5f;
                }
            }

            if (_doDash)
            {
                it.dashPressed = true;
                it.move = _actionMove;
                _doDash = false;
            }
            if (_doPunch)
            {
                it.punchPressed = true;
                it.move.x = _actionMove.x;
                if (_punchHasAim) { it.hasAim = true; it.aim = _punchAim; }
                _doPunch = false;
            }
            if (_doJump)
            {
                it.jumpPressed = true;
                it.jumpHeld = true;
                _doJump = false;
            }
            if (_doTaunt && _ctrl.Grounded && Mathf.Abs(it.move.x) < 0.1f)
            {
                it.tauntPressed = true;
                _doTaunt = false;
            }
        }


        /// <summary>Direction and power to reach <paramref name="to"/> with a flat arc, on a clear path.</summary>
        bool SolveThrow(Vector2 from, Vector2 to, out Vector2 dir, out float power)
        {
            dir = Vector2.right;
            power = 0f;
            float g = -Physics2D.gravity.y * C.bombGravityScale;
            float dx = to.x - from.x, dy = to.y - from.y, ax = Mathf.Abs(dx);
            if (ax < 0.4f) return false;
            for (float p = 1f; p >= -0.01f; p -= 0.125f)
            {
                float v = PlayerController.ThrowSpeed(p);
                float v2 = v * v;
                float disc = v2 * v2 - g * (g * ax * ax + 2f * dy * v2);
                if (disc < 0f) continue;
                float ang = Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (g * ax));
                var d = new Vector2(Mathf.Sign(dx) * Mathf.Cos(ang), Mathf.Sin(ang));
                float t = ax / (v * Mathf.Cos(ang));
                if (t > 1.5f) continue;
                if (!TrajectoryClear(from, d * v, to, t, g)) continue;
                dir = d;
                power = Mathf.Max(0f, p);
                return true;
            }
            return false;
        }

        static bool TrajectoryClear(Vector2 p, Vector2 v, Vector2 to, float time, float g)
        {
            const float dt = 0.03f;
            for (float t = 0f; t < time + 0.05f; t += dt)
            {
                Vector2 n = p + v * dt;
                v.y -= g * dt;
                var hit = Physics2D.Linecast(p, n, Layers.WallMask);
                if (hit.collider != null) return Vector2.Distance(hit.point, to) < 0.7f;
                if (Vector2.Distance(n, to) < 0.5f) return true;
                p = n;
            }
            return true;
        }
    }
}
