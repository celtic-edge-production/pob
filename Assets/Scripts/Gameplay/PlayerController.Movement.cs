using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Movement physics, run by the owner: run, jump with coyote time and buffer, double jump, wall-slide / wall-jump,
    /// dash, dropping through platforms, environment (moving platforms, rum puddles, fans).
    /// </summary>
    public partial class PlayerController
    {
        void FixedUpdate()
        {
            if (!IsOwner || !Driven || _buildMode) return;
            float dt = Time.fixedDeltaTime;

            if (CheckArenaSafety()) return;

            Vector2 v = Body.linearVelocity;
            // the player's own speed (without a moving platform's carry)
            v.x -= _lastCarry.x;

            RestoreIgnored(false);

            GroundCheck(v);
            WallCheck();
            if (Grounded)
            {
                _coyote = C.coyoteTime;
                _airJumpsLeft = C.airJumps;
                if (!_wasGrounded && v.y <= 0.1f)
                {
                    _landUntil = Time.time + 0.12f;
                    Landed?.Invoke();
                }
            }
            else _coyote -= dt;
            _wasGrounded = Grounded;
            _jumpBuffer -= dt;

            if (_wallDir != 0) { _wallCoyote = C.wallCoyote; _lastWallDir = _wallDir; }
            else _wallCoyote -= dt;

            bool stunned = Stunned;
            bool frozen = Frozen;
            float slow = RumPuddle.SlowAt(Box != null ? Box.bounds : new Bounds(Body.position, Vector3.one * 0.6f));
            WallSlideDir = 0;

            if (IsDashing && !stunned)
            {
                v = _dashDir * C.dashSpeed;
            }
            else
            {
                v.x = Run(v.x, slow, stunned || frozen, dt);

                if (_dropHeld && Grounded && !stunned && !frozen && TryDropThrough())
                {
                    v.y = Mathf.Min(v.y, -3f);
                    Grounded = false;
                }

                if (_jumpBuffer > 0f && !stunned && !frozen) v = Jump(v, slow);

                v.y = Fall(v.y, frozen, dt);

                // wall-slide: slide slowly while pushing against a wall
                if (!Grounded && _wallDir != 0 && _move.x * _wallDir > 0.3f && v.y < 0f && !stunned && !frozen)
                {
                    v.y = Mathf.Max(v.y, -C.wallSlideSpeed);
                    WallSlideDir = _wallDir;
                    FacingRight = _wallDir < 0;
                }
            }

            // fans blowing
            v += Fan.ForceAt(Body.position + new Vector2(0, 0.4f)) * dt;

            // carried by a moving platform
            Vector2 carry = Grounded && _platform != null ? _platform.Velocity : Vector2.zero;
            v.x += carry.x;
            if (carry.y < 0f && Grounded && v.y <= 0.01f) v.y = carry.y;
            _lastCarry = carry;

            Body.linearVelocity = v;

            if (_state.IsHolder && !stunned && !frozen && Time.time >= _nextTagCheck) CheckTag();
        }

        /// <summary>Out of the arena: back to the spawn (returns true). In the islands' water: drowned (the server sends back to spawn).</summary>
        bool CheckArenaSafety()
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return false;
            Vector2 p = Body.position;
            if (p.y < arena.origin.y - 2f || p.y > arena.origin.y + arena.Size.y + 4f || p.x < arena.origin.x - 2f || p.x > arena.origin.x + arena.Size.x + 2f)
            {
                Teleport(arena.SpawnPosition(_state.Slot.Value));
                return true;
            }
            if (arena.IsUnderWater(p, 0.3f)) _state.LocalDrown();
            return false;
        }

        /// <summary>Horizontal speed toward the input, with the holder, immunity, boost, charge and puddle multipliers.</summary>
        float Run(float vx, float slow, bool still, float dt)
        {
            float mult = slow;
            if (_state.IsHolder) mult *= C.holderSpeedMultiplier;
            if (_state.IsImmune) mult *= C.immuneSpeedMultiplier;
            if (_state.HasBoost) mult *= C.speedBoostMultiplier;
            if (_charging) mult *= C.chargeMoveMultiplier;
            float target = still ? 0f : _move.x * C.moveSpeed * mult;
            bool accelerating = Mathf.Abs(target) > 0.01f;
            float accel = Grounded ? (accelerating ? C.groundAccel : C.groundDecel) : (accelerating ? C.airAccel : C.airDecel);
            if (Time.time < _knockLockUntil || Time.time < _launchLockUntil) accel *= 0.2f;
            if (Time.time < _wallJumpLockUntil) accel *= 0.3f;
            return Mathf.MoveTowards(vx, target, accel * dt);
        }

        /// <summary>A buffered jump: drop through (down + jump), ground jump, wall-jump or air jump, in that order.</summary>
        Vector2 Jump(Vector2 v, float slow)
        {
            if (_move.y < -0.5f && Grounded && TryDropThrough())
            {
                _jumpBuffer = 0f;
                v.y = -3f;
            }
            else if (_coyote > 0f)
            {
                v.y = C.jumpVelocity * Mathf.Lerp(0.65f, 1f, slow);
                _coyote = 0f;
                _jumpBuffer = 0f;
                Grounded = false;
                Jumped?.Invoke();
            }
            else if (_wallCoyote > 0f && _lastWallDir != 0)
            {
                // wall-jump: away from the wall, double jump refilled
                v = new Vector2(-_lastWallDir * C.wallJumpX, C.wallJumpY);
                FacingRight = _lastWallDir < 0;
                _wallJumpLockUntil = Time.time + C.wallJumpLock;
                _wallCoyote = 0f;
                _jumpBuffer = 0f;
                _airJumpsLeft = C.airJumps;
                WallJumped?.Invoke();
            }
            else if (_airJumpsLeft > 0)
            {
                v.y = C.airJumpVelocity;
                _airJumpsLeft--;
                _jumpBuffer = 0f;
                AirJumped?.Invoke();
            }
            return v;
        }

        /// <summary>Gravity: heavier when falling or when jump is released, lighter at the apex, faster holding down.</summary>
        float Fall(float vy, bool frozen, float dt)
        {
            float g = C.gravity;
            if (vy < 0f) g *= C.fallGravityMult;
            else if (vy > 0f && !_jumpHeld && Time.time > _launchLockUntil) g *= C.lowJumpGravityMult;
            if (Mathf.Abs(vy) < C.apexThreshold && _jumpHeld) g *= C.apexGravityMult;
            if (vy < 0 && _move.y < -0.5f && !frozen) g *= 1.4f; // fast fall
            vy -= g * dt;
            return Mathf.Max(vy, -C.maxFallSpeed);
        }

        void GroundCheck(Vector2 v)
        {
            Bounds b = Box.bounds;
            var center = new Vector2(b.center.x, b.min.y - 0.04f);
            var size = new Vector2(b.size.x * 0.9f, 0.08f);
            Grounded = false;
            _platform = null;
            if (v.y > 0.1f + Mathf.Max(0f, _lastCarry.y)) return;
            foreach (var h in Physics2D.OverlapBoxAll(center, size, 0f, Layers.SolidMask))
            {
                if (h == null || h.isTrigger || IsIgnored(h)) continue;
                Grounded = true;
                var mp = h.GetComponentInParent<MovingPlatform>();
                if (mp == null) { var carried = h.GetComponentInParent<Placeable>(); if (carried != null) mp = carried.Carrier; }
                if (mp != null) _platform = mp;
            }
        }

        void WallCheck()
        {
            _wallDir = 0;
            if (Grounded) return;
            Bounds b = Box.bounds;
            var size = new Vector2(0.08f, b.size.y * 0.6f);
            float y = b.center.y;
            if (Physics2D.OverlapBox(new Vector2(b.max.x + 0.05f, y), size, 0f, Layers.WallMask) != null) _wallDir = 1;
            else if (Physics2D.OverlapBox(new Vector2(b.min.x - 0.05f, y), size, 0f, Layers.WallMask) != null) _wallDir = -1;
        }

        bool TryDropThrough()
        {
            Bounds b = Box.bounds;
            var hits = Physics2D.OverlapBoxAll(new Vector2(b.center.x, b.min.y - 0.05f), new Vector2(b.size.x * 0.9f, 0.1f), 0f, 1 << Layers.OneWay);
            bool any = false;
            // every platform under the feet (two touching platforms: drop through both)
            foreach (var h in hits)
            {
                if (h == null || h.isTrigger) continue;
                Physics2D.IgnoreCollision(Box, h, true);
                int i = _ignored.FindIndex(e => e.col == h);
                if (i >= 0) _ignored[i] = (h, Time.time + 0.3f);
                else _ignored.Add((h, Time.time + 0.3f));
                any = true;
            }
            return any;
        }

        bool IsIgnored(Collider2D c)
        {
            for (int i = 0; i < _ignored.Count; i++) if (_ignored[i].col == c) return true;
            return false;
        }

        /// <summary>Collides again with the platforms dropped through (expired ones, or all: teleport, new round...).</summary>
        void RestoreIgnored(bool all)
        {
            for (int i = _ignored.Count - 1; i >= 0; i--)
            {
                var e = _ignored[i];
                if (!all && Time.time <= e.until) continue;
                if (e.col != null && Box != null) Physics2D.IgnoreCollision(Box, e.col, false);
                _ignored.RemoveAt(i);
            }
        }

        void StartDash()
        {
            Vector2 dir = _move.sqrMagnitude > 0.1f ? _move.normalized : new Vector2(FacingRight ? 1 : -1, 0);
            if (Grounded && dir.y < 0) dir.y = 0;
            _dashDir = dir.normalized;
            _dashUntil = Time.time + C.dashDuration;
            _dashReady = Time.time + C.dashCooldown;
            Dashed?.Invoke();
        }
    }
}
