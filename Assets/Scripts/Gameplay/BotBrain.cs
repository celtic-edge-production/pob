using System.Collections.Generic;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// A bot's brain (exists on the host only, which owns and simulates the bot like a local player).
    /// Every frame it produces the same commands as a gamepad (<see cref="ControlIntent"/>), so the bot follows
    /// exactly the same physics and network rules as a human. Split in four files:
    /// <list type="bullet">
    /// <item>BotBrain.cs: skills, state, what to do (hunt, flee, retrieve, wander) and where to go.</item>
    /// <item>BotBrain.Actions.cs: punch, dash, charged throw with ballistics, dodging or sending back a throw, taunts.</item>
    /// <item>BotBrain.Movement.cs: following the path (walk, jump, double jump, wall climb, drop through) and unsticking.</item>
    /// <item>BotBrain.Build.cs: build phase, picking an item from the crate and placing it where it hurts.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public partial class BotBrain : MonoBehaviour
    {
        public const int Levels = 3;
        public static string LevelKey(int level) => "bot.level" + Mathf.Clamp(level, 0, Levels - 1);
        public static string LevelName(int level) => Loc.T(LevelKey(level));

        struct Skill
        {
            public float react, aimNoise, throwRate, punch, dash, danger, speed, deflect, build;
        }

        static readonly Skill[] Skills =
        {
            new Skill { react = 0.42f, aimNoise = 13f, throwRate = 0.35f, punch = 0.2f, dash = 0.12f, danger = 0.4f, speed = 0.8f, deflect = 0f, build = 0.6f },
            new Skill { react = 0.24f, aimNoise = 6f, throwRate = 0.8f, punch = 0.5f, dash = 0.35f, danger = 1f, speed = 0.95f, deflect = 0.3f, build = 1f },
            new Skill { react = 0.12f, aimNoise = 2f, throwRate = 1.4f, punch = 0.85f, dash = 0.6f, danger = 1.6f, speed = 1f, deflect = 0.85f, build = 1.6f },
        };

        enum Mode { Idle, Wander, Hunt, Flee, Retrieve }

        public int Level { get; set; } = 1;
        Skill S => Skills[Mathf.Clamp(Level, 0, Skills.Length - 1)];
        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        PlayerState _me;
        PlayerController _ctrl;
        int _seed;

        // decision
        Mode _mode;
        bool _infection;
        float _nextDecision, _wanderUntil;
        int _goal = -1, _startNode = -1, _pathIdx;
        List<BotNav.Step> _path = new List<BotNav.Step>();
        PlayerState _target, _threat;

        // execution
        bool _jumpNeedsDouble, _usedDouble, _inJump;
        float _wallJumpAt = -10f, _nextWallJump;
        float _stuckTimer, _lastProgressX, _samePlaceSince;
        int _curFrom = -1, _curTo = -1, _lastNode = -1;
        float _nodeSince;
        Vector2 _lastPlacePos;
        int _stuckCount;
        float _randomUntil, _randomDir;
        bool _wasHolder;
        bool _charging;
        float _wantPower, _chargeStarted;
        PlayerState _throwTarget;
        // actions decided at the last tick (used by the next frame)
        bool _doPunch, _doDash, _doTaunt, _doJump;
        Vector2 _actionMove, _punchAim;
        bool _punchHasAim;

        // build phase
        GamePhase _lastPhase = GamePhase.Lobby;
        float _actAt;
        int _pickSlot = -1;
        Vector2 _cursor;
        bool _placeChosen;
        Vector2Int _placeCell;
        int _placeRot;
        Vector2 _placeCursor;

        void Awake()
        {
            _me = GetComponent<PlayerState>();
            _ctrl = GetComponent<PlayerController>();
            _seed = Random.Range(1, 100000);
        }

        // ================================================================ Game (called by PlayerController.Update)

        public ControlIntent Think()
        {
            var it = new ControlIntent();
            var gm = GameManager.Instance;
            if (gm == null || ArenaMap.Instance == null) return it;
            BotNav.EnsureFresh();
            if (!BotNav.Ready) return it;

            if (Time.time >= _nextDecision)
            {
                _nextDecision = Time.time + S.react * Random.Range(0.8f, 1.25f);
                Decide(gm);
            }
            // taunt after passing the bomb on
            if (_wasHolder && !_me.IsHolder && gm.Phase.Value == GamePhase.Playing && Random.value < 0.35f) _doTaunt = true;
            _wasHolder = _me.IsHolder;
            Steer(ref it);
            AvoidLooseBomb(ref it);
            Act(ref it);
            it.move.x = Mathf.Clamp(it.move.x, -1f, 1f) * S.speed;

            // bots dance too: on the results screen, and now and then in the lobby while wandering
            var ph = gm.Phase.Value;
            if (_ctrl.Dance == 0 && _ctrl.Grounded && Mathf.Abs(it.move.x) < 0.1f)
            {
                if (ph == GamePhase.Results && Random.value < 0.02f) it.dancePressed = true;
                else if (ph == GamePhase.Lobby && _mode == Mode.Wander && _pathIdx >= _path.Count && Random.value < 0.004f) it.dancePressed = true;
            }
            else if (_ctrl.Dance > 0 && ph == GamePhase.Results && Random.value < 0.004f) it.dancePressed = true; // next dance
            return it;
        }

        float Hash(int n)
        {
            unchecked
            {
                uint h = (uint)(n * 374761393 + _seed * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h & 0xffff) / 65535f;
            }
        }

        IEnumerable<PlayerState> Others()
        {
            foreach (var p in PlayerState.ById.Values)
                if (p != null && p != _me && p.IsSpawned && !p.Dead.Value) yield return p;
        }

        void Decide(GameManager gm)
        {
            var phase = gm.Phase.Value;
            var bomb = Bomb.Instance;
            var prevMode = _mode;
            _target = null;
            _threat = null;
            if (phase != GamePhase.Playing && phase != GamePhase.Lobby) { _mode = Mode.Idle; _path.Clear(); return; }

            int myNode = BotNav.NearestNode(_me.FeetPosition);
            if (myNode < 0) { _mode = Mode.Idle; return; }
            var distMe = BotNav.DistancesFrom(myNode, S.danger, out var prev, out var kinds);
            if (distMe == null) return;

            bool lobby = phase == GamePhase.Lobby;
            _infection = gm.IsInfection && !lobby;
            // only a bomb on the ground: running after one's own throw would catch it in mid-air
            bool bombFree = bomb != null && bomb.State.Value == BombState.Loose;
            int goal = -1;

            if (_me.IsHolder && (bomb != null || _infection))
            {
                _mode = Mode.Hunt;
                float best = float.MaxValue;
                foreach (var p in Others())
                {
                    if (_infection && p.Infected.Value) continue; // hunt survivors only
                    int n = BotNav.NearestNode(p.FeetPosition);
                    float cost = n >= 0 ? distMe[n] : float.PositiveInfinity;
                    if (float.IsInfinity(cost)) cost = 60f + Vector2.Distance(p.FeetPosition, _me.FeetPosition) * 3f;
                    if (p.IsImmune) cost += 12f;
                    cost += Hash(p.Slot.Value + 7) * 3f;
                    if (cost < best) { best = cost; _target = p; goal = n; }
                }
                if (_target == null) { _mode = Mode.Wander; }
            }
            else if (_infection)
            {
                // survivor: flee the closest bomb
                _mode = Mode.Flee;
                float bd = float.MaxValue;
                foreach (var p in Others())
                {
                    if (!p.Infected.Value) continue;
                    float d = Vector2.Distance(p.FeetPosition, _me.FeetPosition);
                    if (d < bd) { bd = d; _threat = p; }
                }
                if (_threat == null) _mode = Mode.Wander;
                else goal = FleeGoal(_threat.FeetPosition, distMe, prevMode == Mode.Flee);
            }
            else if (MyMissedBomb(bomb, out bool settled))
            {
                // missed throw: the bomb is still mine, go and get it back (or I am the one who explodes)
                if (settled) { _mode = Mode.Retrieve; goal = BotNav.NearestNode(bomb.VisualPosition); }
                else { _mode = Mode.Idle; _path.Clear(); return; } // let it finish its flight (it may still hit someone)
            }
            else if (bombFree && bomb.Practice.Value && IClosestTo(bomb.VisualPosition))
            {
                _mode = Mode.Retrieve;
                goal = BotNav.NearestNode(bomb.VisualPosition);
            }
            else if (!lobby && bomb != null)
            {
                _mode = Mode.Flee;
                Vector2 threatPos = bomb.VisualPosition;
                ulong tid = bomb.State.Value == BombState.Held ? bomb.Holder.Value : bomb.LastHolder.Value;
                if (PlayerState.ById.TryGetValue(tid, out var t) && t != null && t != _me) { _threat = t; threatPos = t.FeetPosition; }
                goal = FleeGoal(threatPos, distMe, prevMode == Mode.Flee);
            }
            else
            {
                _mode = Mode.Wander;
            }

            if (_mode == Mode.Wander)
            {
                int coinNode = CoinGoal(distMe);
                if (coinNode >= 0) goal = coinNode;
                else if (Time.time >= _wanderUntil || _goal < 0 || !BotNav.IsStandable(_goal))
                {
                    _wanderUntil = Time.time + Random.Range(2.5f, 6f);
                    var nodes = BotNav.Nodes;
                    for (int k = 0; k < 12 && nodes.Count > 0; k++)
                    {
                        int n = nodes[Random.Range(0, nodes.Count)];
                        if (!float.IsInfinity(distMe[n]) && distMe[n] < 30f) { goal = n; break; }
                    }
                }
                else goal = _goal;
            }

            // goal out of reach (wall, closed room): aim at the closest reachable node instead of running into the wall
            if (goal >= 0 && float.IsInfinity(distMe[goal])) goal = ReachableNear(BotNav.FeetOf(goal), distMe);
            if (goal < 0) goal = _mode == Mode.Wander ? myNode : goal;
            _goal = goal;
            _startNode = myNode;
            _path = goal >= 0 && !float.IsInfinity(distMe[goal]) ? BotNav.PathTo(goal, prev, kinds) : new List<BotNav.Step>();
            _pathIdx = 0;
            if (prevMode != _mode) Note($"{prevMode} → {_mode}");
            if (goal >= 0 && _path.Count == 0 && goal != myNode) Note($"aucun chemin vers {Cell(goal)}");

            DecideActions(bomb, lobby);
        }

        /// <summary>My bomb (classic mode) is no longer in my hand. <paramref name="settled"/>: it has finished its flight.</summary>
        bool MyMissedBomb(Bomb bomb, out bool settled)
        {
            settled = false;
            if (bomb == null || bomb.Practice.Value || bomb.LastHolder.Value != _me.PlayerId) return false;
            var st = bomb.State.Value;
            if (st == BombState.Loose || st == BombState.Swallowed) { settled = true; return true; }
            if (st != BombState.Thrown) return false;
            settled = bomb.ServerThrownAge > 0.7 || bomb.body.linearVelocity.magnitude < 5f;
            return true;
        }

        /// <summary>Reachable node closest to a position (as the crow flies, then by path cost).</summary>
        static int ReachableNear(Vector2 pos, float[] distMe)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            foreach (int n in BotNav.Nodes)
            {
                if (float.IsInfinity(distMe[n])) continue;
                float score = Vector2.Distance(BotNav.FeetOf(n), pos) * 3f + distMe[n] * 0.1f;
                if (score < bestScore) { bestScore = score; best = n; }
            }
            return best;
        }

        /// <summary>Nothing solid between me and this point (otherwise follow the path instead of running straight).</summary>
        bool ClearLine(Vector2 to)
        {
            Vector2 from = _me.BodyCenter;
            to += new Vector2(0f, 0.42f);
            return Physics2D.Linecast(from, to, Layers.WallMask).collider == null
                && Physics2D.Linecast(from + Vector2.down * 0.3f, to + Vector2.down * 0.3f, Layers.WallMask).collider == null;
        }

        bool IClosestTo(Vector2 pos)
        {
            float mine = Vector2.Distance(_me.FeetPosition, pos);
            foreach (var p in Others())
                if (Vector2.Distance(p.FeetPosition, pos) < mine - 0.5f) return false;
            return true;
        }

        /// <summary>A free, reachable gold coin not too far (and not inside a trap): its node, else -1.</summary>
        int CoinGoal(float[] distMe)
        {
            if (_infection && _me.Infected.Value) return -1;
            int best = -1;
            float bestD = 22f;
            foreach (var coin in Coin.AllCoins)
            {
                if (coin == null || (coin.CoinNow != CoinState.Home && coin.CoinNow != CoinState.Dropped)) continue;
                int n = BotNav.NearestNode((Vector2)coin.transform.position + Vector2.down * 0.4f);
                if (n < 0 || float.IsInfinity(distMe[n]) || BotNav.Danger(n) >= 3f) continue;
                if (Vector2.Distance(BotNav.FeetOf(n), coin.transform.position) > 1.4f) continue; // in the air: out of reach
                if (distMe[n] < bestD) { bestD = distMe[n]; best = n; }
            }
            return best;
        }

        /// <summary>Node farthest from the threat (by path), reachable, safe and not too far.</summary>
        int FleeGoal(Vector2 threatPos, float[] distMe, bool wasFleeing)
        {
            int threatNode = BotNav.NearestNode(threatPos);
            var distT = threatNode >= 0 ? BotNav.DistancesFrom(threatNode, 0f, out _, out _) : null;
            int best = -1;
            float bestScore = float.MinValue, currentScore = float.MinValue;
            foreach (int n in BotNav.Nodes)
            {
                if (float.IsInfinity(distMe[n])) continue;
                Vector2 feet = BotNav.FeetOf(n);
                float dT = distT != null && !float.IsInfinity(distT[n]) ? Mathf.Min(distT[n], 40f) : 40f;
                float euclid = Vector2.Distance(feet, threatPos);
                float score = dT * 0.8f + Mathf.Min(euclid, 14f) * 0.8f - distMe[n] * 0.25f - BotNav.Danger(n) * S.danger + Hash(n) * 4f;
                // do not all huddle at the same spot
                foreach (var p in Others())
                {
                    float dd = Vector2.Distance(p.FeetPosition, feet);
                    if (p != _threat && dd < 2f) score -= 2f;
                    // Infection mode: every bomb is a threat
                    if (_infection && p.Infected.Value && p != _threat && dd < 4.5f) score -= (4.5f - dd) * 2.5f;
                }
                // a gold coin to pick up while fleeing, if it is not inside a trap
                foreach (var coin in Coin.AllCoins)
                    if (coin != null && (coin.CoinNow == CoinState.Home || coin.CoinNow == CoinState.Dropped)
                        && Vector2.Distance((Vector2)coin.transform.position + Vector2.down * 0.4f, feet) < 0.9f && BotNav.Danger(n) < 3f) score += 4f;
                // a bomb on the ground is picked up by walking on it
                if (Bomb.Instance != null && Bomb.Instance.State.Value == BombState.Loose && Vector2.Distance(Bomb.Instance.VisualPosition, feet) < 1.8f) score -= 10f;
                // running through the threat to flee makes no sense
                if (distT != null && distMe[n] > 4f && !float.IsInfinity(distT[n]) && distT[n] < distMe[n] * 0.5f) score -= 6f;
                if (score > bestScore) { bestScore = score; best = n; }
                if (n == _goal) currentScore = score;
            }
            // keep the current goal while it stays good (no dithering)
            if (_goal >= 0 && wasFleeing && currentScore > bestScore - 3f) return _goal;
            return best;
        }

        /// <summary>A bomb on the ground is picked up by walking on it: jump over it (unless we want it back).</summary>
        void AvoidLooseBomb(ref ControlIntent it)
        {
            var bomb = Bomb.Instance;
            if (bomb == null || bomb.State.Value != BombState.Loose || bomb.Practice.Value) return;
            if (_mode == Mode.Retrieve || _me.IsImmune || !_ctrl.Grounded || Mathf.Abs(it.move.x) < 0.2f) return;
            Vector2 rel = bomb.VisualPosition - _me.FeetPosition;
            if (Mathf.Abs(rel.y) < 0.9f && Mathf.Sign(rel.x) == Mathf.Sign(it.move.x) && Mathf.Abs(rel.x) < 1.5f)
            {
                it.jumpPressed = true;
                it.jumpHeld = true;
            }
        }
    }
}
