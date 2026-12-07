using System.Collections.Generic;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Cerveau d'un bot (n'existe que sur l'hôte, qui possède et simule le bot comme un joueur local).
    /// Produit chaque image les mêmes commandes qu'une manette (<see cref="ControlIntent"/>) :
    /// le bot obéit donc exactement aux mêmes règles physiques et réseau qu'un humain.
    /// Comportements : chasser avec la bombe (contact, lancer chargé avec balistique), fuir le porteur,
    /// récupérer sa bombe ratée, frapper le porteur qui s'approche, esquiver ou renvoyer un lancer,
    /// et pendant l'édition : choisir un objet dans la caisse puis le poser intelligemment.
    /// </summary>
    [DisallowMultipleComponent]
    public class BotBrain : MonoBehaviour
    {
        public static readonly string[] LevelNames = { "Facile", "Normal", "Difficile" };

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

        // décision
        Mode _mode;
        bool _infection;
        float _nextDecision, _wanderUntil;
        int _goal = -1, _startNode = -1, _pathIdx;
        List<BotNav.Step> _path = new List<BotNav.Step>();
        PlayerState _target, _threat;

        // exécution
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
        // actions décidées au dernier tick (consommées par l'image suivante)
        bool _doPunch, _doDash, _doTaunt, _doJump;
        Vector2 _actionMove, _punchAim;
        bool _punchHasAim;

        // édition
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

        // ================================================================ Jeu (appelé par PlayerController.Update)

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
            // provocation après avoir refilé la bombe
            if (_wasHolder && !_me.IsHolder && gm.Phase.Value == GamePhase.Playing && Random.value < 0.35f) _doTaunt = true;
            _wasHolder = _me.IsHolder;
            Steer(ref it);
            AvoidLooseBomb(ref it);
            Act(ref it);
            it.move.x = Mathf.Clamp(it.move.x, -1f, 1f) * S.speed;

            // les bots dansent aussi : au tableau des scores, et de temps en temps dans le salon quand ils flânent
            var ph = gm.Phase.Value;
            if (_ctrl.Dance == 0 && _ctrl.Grounded && Mathf.Abs(it.move.x) < 0.1f)
            {
                if (ph == GamePhase.Results && Random.value < 0.02f) it.dancePressed = true;
                else if (ph == GamePhase.Lobby && _mode == Mode.Wander && _pathIdx >= _path.Count && Random.value < 0.004f) it.dancePressed = true;
            }
            else if (_ctrl.Dance > 0 && ph == GamePhase.Results && Random.value < 0.004f) it.dancePressed = true; // change de danse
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
            // seulement une bombe posée : courir après son propre lancer le rattraperait en plein vol
            bool bombFree = bomb != null && bomb.State.Value == BombState.Loose;
            int goal = -1;

            if (_me.IsHolder && (bomb != null || _infection))
            {
                _mode = Mode.Hunt;
                float best = float.MaxValue;
                foreach (var p in Others())
                {
                    if (_infection && p.Infected.Value) continue; // on ne chasse que les survivants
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
                // survivant : on fuit la bombe la plus proche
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
                // lancer raté : la bombe est toujours à moi, je vais la rechercher (sinon c'est moi qui explose)
                if (settled) { _mode = Mode.Retrieve; goal = BotNav.NearestNode(bomb.VisualPosition); }
                else { _mode = Mode.Idle; _path.Clear(); return; } // on la laisse finir son vol (elle peut encore toucher quelqu'un)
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

            // objectif inaccessible (mur, salle fermée) : on vise la case accessible la plus proche au lieu de foncer dans le mur
            if (goal >= 0 && float.IsInfinity(distMe[goal])) goal = ReachableNear(BotNav.FeetOf(goal), distMe);
            if (goal < 0) goal = _mode == Mode.Wander ? myNode : goal;
            _goal = goal;
            _startNode = myNode;
            _path = goal >= 0 && !float.IsInfinity(distMe[goal]) ? BotNav.PathTo(goal, prev, kinds) : new List<BotNav.Step>();
            _pathIdx = 0;

            DecideActions(bomb, lobby);
        }

        /// <summary>Ma bombe (mode classique) n'est plus dans ma main. <paramref name="settled"/> : elle a fini son vol.</summary>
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

        /// <summary>Case accessible la plus proche d'une position (à vol d'oiseau, puis en coût de trajet).</summary>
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

        /// <summary>Rien de solide entre moi et ce point (sinon on suit le chemin au lieu de foncer tout droit).</summary>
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

        /// <summary>Pièce d'or libre et accessible pas trop loin (et pas au milieu d'un piège) : sa case, sinon -1.</summary>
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
                if (Vector2.Distance(BotNav.FeetOf(n), coin.transform.position) > 1.4f) continue; // en l'air : hors de portée
                if (distMe[n] < bestD) { bestD = distMe[n]; best = n; }
            }
            return best;
        }

        /// <summary>Case la plus éloignée de la menace (distance de parcours), accessible, sûre et pas trop loin.</summary>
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
                // ne pas tous se coller au même endroit
                foreach (var p in Others())
                {
                    float dd = Vector2.Distance(p.FeetPosition, feet);
                    if (p != _threat && dd < 2f) score -= 2f;
                    // mode Infection : toutes les bombes sont des menaces
                    if (_infection && p.Infected.Value && p != _threat && dd < 4.5f) score -= (4.5f - dd) * 2.5f;
                }
                // une pièce d'or à ramasser en fuyant, si elle n'est pas dans un piège
                foreach (var coin in Coin.AllCoins)
                    if (coin != null && (coin.CoinNow == CoinState.Home || coin.CoinNow == CoinState.Dropped)
                        && Vector2.Distance((Vector2)coin.transform.position + Vector2.down * 0.4f, feet) < 0.9f && BotNav.Danger(n) < 3f) score += 4f;
                // une bombe au sol se ramasse en marchant dessus
                if (Bomb.Instance != null && Bomb.Instance.State.Value == BombState.Loose && Vector2.Distance(Bomb.Instance.VisualPosition, feet) < 1.8f) score -= 10f;
                // traverser la menace pour fuir n'a pas de sens
                if (distT != null && distMe[n] > 4f && !float.IsInfinity(distT[n]) && distT[n] < distMe[n] * 0.5f) score -= 6f;
                if (score > bestScore) { bestScore = score; best = n; }
                if (n == _goal) currentScore = score;
            }
            // garde l'objectif courant s'il reste bon (évite les hésitations)
            if (_goal >= 0 && wasFleeing && currentScore > bestScore - 3f) return _goal;
            return best;
        }

        /// <summary>Une bombe au sol se ramasse en marchant dessus : on saute par-dessus (sauf si on veut la récupérer).</summary>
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

        // ================================================================ Actions (frappe, dash, lancer, provocation)

        void DecideActions(Bomb bomb, bool lobby)
        {
            _doPunch = _doDash = _doJump = false;
            _punchHasAim = false;
            if (bomb == null) return;
            Vector2 me = _me.BodyCenter;

            if (_mode == Mode.Hunt && _target != null && !_charging && _infection)
            {
                // pas de lancer en Infection : la bombe colle à la main, on fonce
                if (_ctrl.CanDash && Random.value < S.dash)
                {
                    Vector2 rel = _target.BodyCenter - me;
                    if (rel.magnitude < 3.4f && Mathf.Abs(rel.y) < 1f) { _doDash = true; _actionMove = new Vector2(Mathf.Sign(rel.x), 0); }
                }
            }
            else if (_mode == Mode.Hunt && _target != null && !_charging)
            {
                // lancer : cible à vue, trajectoire libre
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
                // dash pour toucher
                if (!_charging && _ctrl.CanDash && Random.value < S.dash)
                {
                    Vector2 rel = _target.BodyCenter - me;
                    if (rel.magnitude < 3.2f && Mathf.Abs(rel.y) < 1f) { _doDash = true; _actionMove = new Vector2(Mathf.Sign(rel.x), 0); }
                }
            }

            if (_mode == Mode.Flee && _threat != null)
            {
                Vector2 rel = _threat.BodyCenter - me;
                // le porteur arrive au contact : coup de poing pour l'éjecter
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

            // bombe lancée vers moi : renvoi (frappe) ou esquive (saut)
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
            // lancer chargé : on tient jusqu'à la puissance voulue, en visant en continu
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

        // ================================================================ Balistique

        /// <summary>Direction et puissance pour atteindre <paramref name="to"/> avec un arc tendu, trajectoire libre.</summary>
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

        // ================================================================ Déplacement

        /// <summary>Debout sur une plateforme traversable (et pas sur un sol plein) ?</summary>
        bool OnOneWay()
        {
            var b = _ctrl.Box.bounds;
            var center = new Vector2(b.center.x, b.min.y - 0.05f);
            var size = new Vector2(b.size.x * 0.9f, 0.1f);
            return Physics2D.OverlapBox(center, size, 0f, 1 << Layers.OneWay) != null
                && Physics2D.OverlapBox(center, size, 0f, Layers.WallMask) == null;
        }

        /// <summary>« S » : traverser la plateforme sous ses pieds (bas + saut, comme un joueur).</summary>
        static void PressDown(ref ControlIntent it)
        {
            it.move = new Vector2(0f, -1f);
            it.jumpPressed = true;
            it.jumpHeld = false;
        }

        /// <summary>Là où le bot veut aller en ce moment (cible, bombe, objectif du chemin).</summary>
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

            // objectif nettement plus bas, juste en dessous : on traverse la plateforme
            bool oneWay = grounded && OnOneWay();
            if (oneWay)
            {
                var want = DesiredPosition();
                if (want.HasValue && want.Value.y < feet.y - 1.2f && Mathf.Abs(want.Value.x - feet.x) < 2.2f) { PressDown(ref it); return; }
                // coincé sur une plateforme sans bouger depuis un moment : on descend
                if (Vector2.Distance(feet, _lastPlacePos) > 0.4f) { _lastPlacePos = feet; _samePlaceSince = Time.time; }
                else if (Time.time - _samePlaceSince > 2.5f && want.HasValue && Vector2.Distance(want.Value, feet) > 1.5f)
                {
                    _samePlaceSince = Time.time;
                    PressDown(ref it);
                    return;
                }
            }
            else { _lastPlacePos = feet; _samePlaceSince = Time.time; }

            // déblocage : petite errance aléatoire
            if (Time.time < _randomUntil)
            {
                it.move.x = _randomDir;
                if (grounded && Random.value < 0.05f) { it.jumpPressed = true; it.jumpHeld = true; }
                return;
            }

            // poursuite directe quand la cible est à portée (plus réactif que le graphe)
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

            // progression le long du chemin
            if (grounded)
            {
                int cur = BotNav.NearestNode(feet);
                // toujours sur la même case alors que le chemin mène ailleurs (saut raté contre un plafond...) : détour
                if (cur != _lastNode) { _lastNode = cur; _nodeSince = Time.time; }
                else if (Time.time - _nodeSince > 3.5f && _curTo >= 0 && _curTo != cur)
                {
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
                    else if (!_inJump || vy <= 0.1f) _nextDecision = 0f; // hors chemin : on replanifie
                }
            }

            if (_pathIdx >= _path.Count)
            {
                _curFrom = _curTo = -1;
                // arrivé : on se centre sur la case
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
                        // la plateforme couvre toute la case : pas besoin d'être parfaitement centré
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

            // tous les sauts : on garde le bouton tant qu'on monte et qu'on n'a pas dépassé la cible
            if (!grounded && _inJump && vy > 0f && feet.y < target.y + 0.6f) it.jumpHeld = true;

            Unstick(ref it, feet, grounded, oneWay);
        }

        void Jump(ref ControlIntent it, BotNav.Step step, Vector2 feet, Vector2 from, Vector2 target, bool grounded, float vy)
        {
            float dx = target.x - feet.x;
            float dy = target.y - feet.y;
            if (grounded)
            {
                // prise d'élan : se placer au-dessus de la case de départ (saut vertical) ou y foncer
                float off = from.x - feet.x;
                bool vertical = Mathf.Abs(target.x - from.x) < 0.5f;
                if (vertical && Mathf.Abs(off) > 0.18f) { it.move.x = Mathf.Sign(off) * 0.6f; return; }
                if (!vertical && Mathf.Abs(off) > 0.45f) { it.move.x = Mathf.Sign(off); return; }
                it.jumpPressed = true;
                it.jumpHeld = true;
                _inJump = true;
                _usedDouble = false;
                _jumpNeedsDouble = step.kind == BotNav.Move.DoubleJump;
                // saut vers le haut collé à un rebord : d'abord monter, puis avancer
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
            // ne pas se cogner sous le rebord : avancer seulement quand on est assez haut
            var box = _ctrl.Box.bounds;
            bool blocked = Physics2D.Raycast(new Vector2(box.center.x, box.min.y + 0.1f), new Vector2(sx, 0), box.extents.x + 0.3f, Layers.WallMask).collider != null;
            it.move.x = Mathf.Abs(dx) > 0.1f ? (blocked && below ? 0f : sx) : 0f;
        }

        /// <summary>
        /// Escalade d'un mur trop haut : saut contre le mur, glissade, wall-jump, retour vers le mur
        /// (double saut rechargé à chaque wall-jump), jusqu'à passer au-dessus du rebord.
        /// </summary>
        void Climb(ref ControlIntent it, Vector2 feet, Vector2 from, Vector2 target, bool grounded, float vy)
        {
            float side = Mathf.Sign(target.x - from.x); // côté du mur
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
                // au-dessus du rebord : on se pose dessus
                it.move.x = side;
                return;
            }
            if (_ctrl.OnWall && Time.time >= _nextWallJump && vy < 7f)
            {
                // contre le mur : wall-jump (on repart à l'opposé, double saut rechargé)
                it.jumpPressed = true;
                it.jumpHeld = true;
                _wallJumpAt = Time.time;
                _nextWallJump = Time.time + 0.22f;
                _usedDouble = false;
                it.move.x = side;
                return;
            }
            // juste après le wall-jump on se laisse écarter, puis on revient vers le mur
            it.move.x = Time.time - _wallJumpAt < 0.1f ? -side : side;
            // en haut de l'arc sans avoir rattrapé le mur : double saut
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
                // un essai sur deux : passer par en dessous si on est sur une plateforme traversable
                if (oneWay && _stuckCount % 2 == 1) PressDown(ref it);
                else { it.jumpPressed = true; it.jumpHeld = true; }
                // coincé deux fois sur le même passage : obstacle que le graphe ignore → on l'évite et on cherche un détour
                if (_stuckCount >= 1 && _curFrom >= 0 && _curTo >= 0)
                {
                    BotNav.Penalize(_curFrom, _curTo, 12f);
                    _nextDecision = 0f;
                }
                if (++_stuckCount >= 3)
                {
                    _stuckCount = 0;
                    _randomUntil = Time.time + Random.Range(0.6f, 1.2f);
                    _randomDir = Random.value < 0.5f ? -1f : 1f;
                    _nextDecision = _randomUntil;
                }
            }
        }

        // ================================================================ Édition (caisse puis pose)

        void Update()
        {
            if (_me == null || !_me.IsSpawned || !_me.IsServer) return;
            var gm = GameManager.Instance;
            var bm = BuildManager.Instance;
            if (gm == null || bm == null) return;
            var phase = gm.Phase.Value;
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                OnPhase(phase);
            }
            if (phase == GamePhase.Pick) UpdatePick(bm);
            else if (phase == GamePhase.Place) UpdatePlace(gm, bm);
        }

        void OnPhase(GamePhase phase)
        {
            _charging = false;
            _path.Clear();
            _goal = -1;
            var arena = ArenaMap.Instance;
            if (phase == GamePhase.Pick)
            {
                _pickSlot = -1;
                _actAt = Time.time + Random.Range(1.2f, 3.8f) / S.build;
                _cursor = arena != null ? arena.Center + new Vector2(Random.Range(-6f, 6f), Random.Range(-4f, 2f)) : Vector2.zero;
            }
            else if (phase == GamePhase.Place)
            {
                _placeChosen = false;
                _actAt = Time.time + Random.Range(2.5f, 7f) / S.build;
            }
        }

        bool MoveCursor(Vector2 target, float speedMult = 1f)
        {
            _cursor = Vector2.MoveTowards(_cursor, target, C.cursorSpeed * 0.75f * speedMult * S.build * Time.deltaTime);
            if ((_me.Cursor.Value - _cursor).sqrMagnitude > 0.0004f) _me.Cursor.Value = _cursor;
            return (_cursor - target).sqrMagnitude < 0.01f;
        }

        void UpdatePick(BuildManager bm)
        {
            if (_me.HeldItem.Value >= 0 || bm.CrateItems.Count == 0) return;
            if (_pickSlot < 0 || _pickSlot >= bm.CrateTaker.Count || bm.CrateTaker[_pickSlot] != BuildManager.Free) _pickSlot = ChooseSlot(bm);
            if (_pickSlot < 0) return;
            bool reached = MoveCursor(bm.SlotPosition(_pickSlot));
            if (reached && Time.time >= _actAt && !bm.ServerPick(_me, _pickSlot)) _pickSlot = -1;
        }

        int ChooseSlot(BuildManager bm)
        {
            int best = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < bm.CrateItems.Count; i++)
            {
                if (bm.CrateTaker[i] != BuildManager.Free) continue;
                var item = Db.Item(bm.CrateItems[i]);
                if (item == null) continue;
                float s = Random.value * 1.5f;
                switch (item.category)
                {
                    case ItemCategory.Trap: s += 2f; break;   // les points se gagnent avec les pièges
                    case ItemCategory.Bonus: s += 0.6f; break;
                    case ItemCategory.Tool: s += 0.3f; break;
                    default: s += 0.8f; break;
                }
                if (s > bestScore) { bestScore = s; best = i; }
            }
            return best;
        }

        void UpdatePlace(GameManager gm, BuildManager bm)
        {
            if (_me.HasPlaced.Value || _me.HeldItem.Value < 0) return;
            var item = Db.Item(_me.HeldItem.Value);
            if (item == null) return;
            if (!_placeChosen)
            {
                _placeChosen = ChoosePlacement(item);
                if (!_placeChosen) return;
                if ((_me.CursorRot.Value) != _placeRot) _me.CursorRot.Value = (byte)_placeRot;
            }
            bool hurry = gm.PhaseRemaining < 2.5;
            bool reached = MoveCursor(_placeCursor, hurry ? 4f : 1f);
            if ((reached && Time.time >= _actAt) || (hurry && reached))
            {
                if (!bm.ServerPlace(_me, _placeCell.x, _placeCell.y, (byte)_placeRot, _placeCursor))
                {
                    _placeChosen = false; // la case vient d'être prise : on en cherche une autre
                    _actAt = Time.time + 0.3f;
                }
            }
        }

        static int[] RotationsFor(ItemData item)
        {
            switch (item.rotation)
            {
                case RotationMode.Flip: return new[] { 0, 2 };
                case RotationMode.Four: return new[] { 0, 1, 2, 3 };
                case RotationMode.Eight: return new[] { 0, 1, 2, 3, 4, 5, 6, 7 };
                default: return new[] { 0 };
            }
        }

        bool ChoosePlacement(ItemData item)
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return false;
            BotNav.EnsureFresh();
            float bestScore = float.MinValue;
            bool found = false;
            var rots = RotationsFor(item);
            for (int t = 0; t < 480; t++)
            {
                // outils : une tuile du décor ; objets : une case de pose (plus fine)
                var cell = item.isTool
                    ? new Vector2Int(Random.Range(1, arena.Width - 1), Random.Range(1, arena.Height - 1))
                    : new Vector2Int(Random.Range(BuildGrid.Sub, (arena.Width - 1) * BuildGrid.Sub), Random.Range(BuildGrid.Sub, (arena.Height - 1) * BuildGrid.Sub));
                if (item.isTool)
                {
                    Vector2 pos = arena.CellCenter(cell);
                    int size = Mathf.Max(1, item.size.x);
                    int destroyed = PlacementRules.DemolitionCells(pos, size).Count;
                    var area = PlacementRules.DemolitionArea(pos, size);
                    int traps = 0;
                    foreach (var pl in Placeable.All)
                        if (pl != null && pl.Item != null && pl.Item.category != ItemCategory.Bonus && PlacementRules.InDemolition(pl, area)) traps++;
                    if (destroyed + traps == 0) continue;
                    if (size >= 5 && destroyed + traps < 4) continue; // la grosse charge, pas pour une seule caisse
                    float s = destroyed * 0.6f + traps * 2.5f - Vector2.Distance(pos, arena.Center) * 0.08f + Random.value * 2f;
                    if (s > bestScore) { bestScore = s; found = true; _placeCell = cell; _placeRot = 0; _placeCursor = pos; }
                    continue;
                }
                foreach (int rot in rots)
                {
                    if (!PlacementRules.CanPlace(item, cell, rot)) continue;
                    var fp = item.Footprint(rot);
                    Vector2 center = BuildGrid.FootprintCenter(cell, fp);
                    float s = ScorePlacement(item, arena, cell, rot, center) + Random.value * 2.5f;
                    if (s > bestScore) { bestScore = s; found = true; _placeCell = cell; _placeRot = rot; _placeCursor = center; }
                }
            }
            return found;
        }

        static int Traffic(Vector2 center, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (int i in BotNav.Nodes)
                if ((BotNav.FeetOf(i) + new Vector2(0, 0.4f) - center).sqrMagnitude <= r2) n++;
            return n;
        }

        static bool SolidAt(ArenaMap arena, Vector2 p) => Physics2D.OverlapPoint(p, Layers.SolidMask) != null || arena.IsSolid(arena.WorldToCell(p));

        float ScorePlacement(ItemData item, ArenaMap arena, Vector2Int cell, int rot, Vector2 center)
        {
            Vector2 up = ItemData.Up(rot);
            float reach = item.scale * 0.5f + 0.25f;               // du centre jusqu'à juste derrière l'objet
            bool backed = SolidAt(arena, center - up * reach);       // appuyé contre une surface (côté « dos »)
            bool floor = SolidAt(arena, center + Vector2.down * reach);
            float s = 0f;
            // pas de piège collé aux points d'apparition
            foreach (var sc in arena.SpawnCells)
                if (Vector2.Distance(arena.CellCenter(sc), center) < 1.8f) s -= 8f;

            switch (item.id)
            {
                case "spikes":
                    if (!backed) return -100f;
                    s += Traffic(center, 1.6f) * 2f;
                    break;
                case "saw":
                {
                    Vector2 axis = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.right;
                    Vector2 rail = center + up * Saw.BladeLocalY * item.scale;
                    float travel = C.sawTrackTravel * item.scale;
                    for (float k = -travel; k <= travel; k += 0.75f) s += Traffic(rail + axis * k, 1f);
                    break;
                }
                case "pendulum":
                    s += Traffic(center + Vector2.down * Pendulum.LengthFor(item.scale) * 0.8f, 2.2f) * 1.5f;
                    break;
                case "cannon":
                {
                    Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
                    for (int k = 1; k <= 12; k++)
                    {
                        Vector2 p = center + dir * k;
                        if (SolidAt(arena, p)) break;
                        s += Traffic(p, 0.9f) * 0.8f;
                    }
                    if (SolidAt(arena, center + dir * 0.9f)) return -100f; // canon face au mur
                    break;
                }
                case "keg":
                    if (!floor) return -100f;
                    s += Traffic(center, 2f) * 1.2f;
                    break;
                case "puddle":
                    // le miel est dans le bloc : on vise une face où l'on passe
                    s += Traffic(center + up * 0.7f, 1.2f) * 1.1f;
                    break;
                case "coin":
                    // une pièce dangereuse à aller chercher : près des pièges
                    if (!floor) return -100f;
                    s += Mathf.Min(Traffic(center, 2f), 4) * 0.3f;
                    foreach (var pl in Placeable.All)
                        if (pl != null && pl.Item != null && pl.Item.category == ItemCategory.Trap && Vector2.Distance(pl.Center, center) < 2.5f) s += 1.5f;
                    break;
                case "potion_heal":
                case "spring":
                    if (!floor && rot == 0) return -100f;
                    s += Traffic(center, 2f) * 0.4f;
                    break;
                case "whale":
                {
                    Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
                    s += Vector2.Dot(dir, (arena.Center - center).normalized) * 4f - Vector2.Distance(center, arena.Center) * 0.15f;
                    break;
                }
                case "fan":
                    s += Traffic(center + up * 2f, 2f) * 0.5f;
                    break;
                case "plank1":
                case "plank2":
                case "plank3":
                case "plank4":
                case "plank5":
                case "plank6":
                case "platform":
                    if (floor) s -= 3f;
                    s += Mathf.Min(Traffic(center, 3f), 6) * 0.3f;
                    break;
                default:
                    s += Mathf.Min(Traffic(center, 2.5f), 8) * 0.4f;
                    break;
            }
            return s;
        }
    }
}
