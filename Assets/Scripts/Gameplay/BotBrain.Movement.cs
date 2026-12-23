using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Following the path: walk, jump, double jump, wall climb, drop through, and unsticking.</summary>
    public partial class BotBrain
    {
        /// <summary>Standing on a pass-through platform (and not on solid ground)?</summary>
        bool OnOneWay()
        {
            var b = _ctrl.Box.bounds;
            var center = new Vector2(b.center.x, b.min.y - 0.05f);
            var size = new Vector2(b.size.x * 0.9f, 0.1f);
            return Physics2D.OverlapBox(center, size, 0f, 1 << Layers.OneWay) != null
                && Physics2D.OverlapBox(center, size, 0f, Layers.WallMask) == null;
        }

        /// <summary>"S": drop through the platform underfoot (down + jump, like a player).</summary>
        static void PressDown(ref ControlIntent it)
        {
            it.move = new Vector2(0f, -1f);
            it.jumpPressed = true;
            it.jumpHeld = false;
        }

        /// <summary>Where the bot wants to go right now (target, bomb, path goal).</summary>
        Vector2? DesiredPosition()
        {
            if (_mode == Mode.Hunt && _target != null) return _target.FeetPosition;
            if (_mode == Mode.Retrieve && Bomb.Instance != null) return Bomb.Instance.VisualPosition;
            if (_goal >= 0 && BotNav.IsStandable(_goal)) return BotNav.FeetOf(_goal);
            return null;
        }

        void Steer(ref ControlIntent it)
        {
            Vector2 feet = _me.FeetPosition;
            bool grounded = _ctrl.Grounded;
            float vy = _ctrl.Body.linearVelocity.y;

            if (_mode == Mode.Idle) return;

            // goal clearly lower, right below: drop through the platform
            bool oneWay = grounded && OnOneWay();
            if (oneWay)
            {
                var want = DesiredPosition();
                if (want.HasValue && want.Value.y < feet.y - 1.2f && Mathf.Abs(want.Value.x - feet.x) < 2.2f) { PressDown(ref it); return; }
                // stuck on a platform without moving for a while: go down
                if (Vector2.Distance(feet, _lastPlacePos) > 0.4f) { _lastPlacePos = feet; _samePlaceSince = Time.time; }
                else if (Time.time - _samePlaceSince > 2.5f && want.HasValue && Vector2.Distance(want.Value, feet) > 1.5f)
                {
                    _samePlaceSince = Time.time;
                    PressDown(ref it);
                    return;
                }
            }
            else { _lastPlacePos = feet; _samePlaceSince = Time.time; }

            // unsticking: a short random wander
            if (Time.time < _randomUntil)
            {
                it.move.x = _randomDir;
                if (grounded && Random.value < 0.05f) { it.jumpPressed = true; it.jumpHeld = true; }
                return;
            }

            // direct chase when the target is close (more reactive than the graph)
            if (_mode == Mode.Hunt && _target != null)
            {
                Vector2 rel = _target.FeetPosition - feet;
                if (Mathf.Abs(rel.x) < 2.6f && Mathf.Abs(rel.y) < 0.7f && ClearLine(_target.FeetPosition)) { it.move.x = Mathf.Sign(rel.x); return; }
            }
            if (_mode == Mode.Retrieve && Bomb.Instance != null)
            {
                Vector2 rel = Bomb.Instance.VisualPosition - feet;
                if (Mathf.Abs(rel.x) < 1.5f && rel.y > -0.6f && rel.y < 1.2f && ClearLine(Bomb.Instance.VisualPosition + Vector2.down * 0.3f)) { it.move.x = Mathf.Abs(rel.x) > 0.1f ? Mathf.Sign(rel.x) : 0f; return; }
            }

            // progress along the path
            if (grounded)
            {
                int cur = BotNav.NearestNode(feet);
                // still on the same node while the path leads elsewhere (jump hit a ceiling...): detour
                if (cur != _lastNode) { _lastNode = cur; _nodeSince = Time.time; }
                else if (Time.time - _nodeSince > 3.5f && _curTo >= 0 && _curTo != cur)
                {
                    Note($"bloqué 3,5 s sur le même nœud : arête {Cell(_curFrom)}→{Cell(_curTo)} pénalisée");
                    BotNav.Penalize(_curFrom, _curTo, 12f);
                    _nodeSince = Time.time;
                    _nextDecision = 0f;
                }
                if (cur == _startNode) { _pathIdx = 0; _inJump = false; }
                else
                {
                    int found = -1;
                    for (int k = 0; k < _path.Count; k++) if (_path[k].node == cur) { found = k; break; }
                    if (found >= 0) { _pathIdx = found + 1; _inJump = false; }
                    else if (!_inJump || vy <= 0.1f) { Note($"hors du chemin en {Cell(cur)} : nouveau plan"); _nextDecision = 0f; } // off the path: plan again
                }
            }

            if (_pathIdx >= _path.Count)
            {
                _curFrom = _curTo = -1;
                // arrived: centre on the node
                if (_goal >= 0)
                {
                    float dxg = BotNav.FeetOf(_goal).x - feet.x;
                    it.move.x = Mathf.Abs(dxg) > 0.2f ? Mathf.Sign(dxg) * 0.6f : 0f;
                }
                return;
            }

            var step = _path[_pathIdx];
            Vector2 target = BotNav.FeetOf(step.node);
            int fromNode = _pathIdx > 0 ? _path[_pathIdx - 1].node : _startNode;
            _curFrom = fromNode;
            _curTo = step.node;
            Vector2 from = fromNode >= 0 ? BotNav.FeetOf(fromNode) : feet;
            float dx = target.x - feet.x;

            switch (step.kind)
            {
                case BotNav.Move.Walk:
                case BotNav.Move.Fall:
                    it.move.x = Mathf.Abs(dx) > 0.12f ? Mathf.Sign(dx) : 0f;
                    break;

                case BotNav.Move.Drop:
                    if (grounded)
                    {
                        // the platform covers the whole node: no need to be perfectly centred
                        if (oneWay) { PressDown(ref it); if (Mathf.Abs(dx) > 0.3f) it.move.x = Mathf.Sign(dx) * 0.3f; }
                        else it.move.x = Mathf.Abs(dx) > 0.12f ? Mathf.Sign(dx) * 0.6f : 0f;
                    }
                    else it.move.x = Mathf.Abs(dx) > 0.1f ? Mathf.Sign(dx) * 0.6f : 0f;
                    break;

                case BotNav.Move.Jump:
                case BotNav.Move.DoubleJump:
                    Jump(ref it, step, feet, from, target, grounded, vy);
                    break;

                case BotNav.Move.WallClimb:
                    Climb(ref it, feet, from, target, grounded, vy);
                    break;
            }

            // every jump: keep the button held while rising and below the target
            if (!grounded && _inJump && vy > 0f && feet.y < target.y + 0.6f) it.jumpHeld = true;

            Unstick(ref it, feet, grounded, oneWay);
        }

        void Jump(ref ControlIntent it, BotNav.Step step, Vector2 feet, Vector2 from, Vector2 target, bool grounded, float vy)
        {
            float dx = target.x - feet.x;
            float dy = target.y - feet.y;
            if (grounded)
            {
                // run-up: stand over the start node (vertical jump) or run to it
                float off = from.x - feet.x;
                bool vertical = Mathf.Abs(target.x - from.x) < 0.5f;
                if (vertical && Mathf.Abs(off) > 0.18f) { it.move.x = Mathf.Sign(off) * 0.6f; return; }
                if (!vertical && Mathf.Abs(off) > 0.45f) { it.move.x = Mathf.Sign(off); return; }
                it.jumpPressed = true;
                it.jumpHeld = true;
                _inJump = true;
                _usedDouble = false;
                _jumpNeedsDouble = step.kind == BotNav.Move.DoubleJump;
                // jumping up right against a ledge: rise first, then move forward
                it.move.x = dy > 0.5f && Mathf.Abs(dx) < 1.5f ? 0f : (Mathf.Abs(dx) > 0.12f ? Mathf.Sign(dx) : 0f);
                return;
            }

            bool below = feet.y < target.y + 0.1f;
            if (_inJump && !_usedDouble && _ctrl.AirJumpsLeft > 0 && below && (_jumpNeedsDouble ? vy < 2f : vy < -1.5f))
            {
                it.jumpPressed = true;
                it.jumpHeld = true;
                _usedDouble = true;
            }
            float sx = Mathf.Sign(dx);
            // do not bump under the ledge: move forward only once high enough
            var box = _ctrl.Box.bounds;
            bool blocked = Physics2D.Raycast(new Vector2(box.center.x, box.min.y + 0.1f), new Vector2(sx, 0), box.extents.x + 0.3f, Layers.WallMask).collider != null;
            it.move.x = Mathf.Abs(dx) > 0.1f ? (blocked && below ? 0f : sx) : 0f;
        }

        /// <summary>
        /// Climbing a wall too high: jump against the wall, slide, wall-jump, back to the wall
        /// (double jump refilled at each wall-jump), until above the ledge.
        /// </summary>
        void Climb(ref ControlIntent it, Vector2 feet, Vector2 from, Vector2 target, bool grounded, float vy)
        {
            float side = Mathf.Sign(target.x - from.x); // side of the wall
            bool above = feet.y > target.y + 0.05f;
            if (grounded && !above)
            {
                float off = from.x - feet.x;
                if (Mathf.Abs(off) > 0.35f) { it.move.x = Mathf.Sign(off) * 0.7f; return; }
                it.jumpPressed = true;
                it.jumpHeld = true;
                it.move.x = side;
                _inJump = true;
                _usedDouble = false;
                return;
            }
            it.jumpHeld = vy > 0f;
            if (above)
            {
                // above the ledge: land on it
                it.move.x = side;
                return;
            }
            if (_ctrl.OnWall && Time.time >= _nextWallJump && vy < 7f)
            {
                // against the wall: wall-jump (away from it, double jump refilled)
                it.jumpPressed = true;
                it.jumpHeld = true;
                _wallJumpAt = Time.time;
                _nextWallJump = Time.time + 0.22f;
                _usedDouble = false;
                it.move.x = side;
                return;
            }
            // right after the wall-jump let it push us away, then come back to the wall
            it.move.x = Time.time - _wallJumpAt < 0.1f ? -side : side;
            // top of the arc without reaching the wall: double jump
            if (!_usedDouble && vy < 1.5f && _ctrl.AirJumpsLeft > 0 && Time.time - _wallJumpAt > 0.18f)
            {
                it.jumpPressed = true;
                it.jumpHeld = true;
                _usedDouble = true;
            }
        }

        void Unstick(ref ControlIntent it, Vector2 feet, bool grounded, bool oneWay)
        {
            if (Mathf.Abs(it.move.x) > 0.4f && grounded)
            {
                if (Mathf.Abs(feet.x - _lastProgressX) > 0.25f) { _lastProgressX = feet.x; _stuckTimer = 0f; }
                else _stuckTimer += Time.deltaTime;
            }
            else { _stuckTimer = 0f; _lastProgressX = feet.x; }

            if (_stuckTimer > 0.45f)
            {
                _stuckTimer = 0f;
                // every other try: go under if standing on a pass-through platform
                if (oneWay && _stuckCount % 2 == 1) PressDown(ref it);
                else { it.jumpPressed = true; it.jumpHeld = true; }
                // stuck twice on the same edge: an obstacle the graph ignores, so avoid it and look for a detour
                Note(oneWay && _stuckCount % 2 == 1 ? "coincé : passe sous la plateforme" : "coincé : saute");
                if (_stuckCount >= 1 && _curFrom >= 0 && _curTo >= 0)
                {
                    Note($"coincé deux fois : arête {Cell(_curFrom)}→{Cell(_curTo)} pénalisée");
                    BotNav.Penalize(_curFrom, _curTo, 12f);
                    _nextDecision = 0f;
                }
                if (++_stuckCount >= 3)
                {
                    _stuckCount = 0;
                    _randomUntil = Time.time + Random.Range(0.6f, 1.2f);
                    Note("coincé trois fois : errance au hasard");
                    _randomDir = Random.value < 0.5f ? -1f : 1f;
                    _nextDecision = _randomUntil;
                }
            }
        }
    }
}
