using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    public enum BombState : byte { Hidden, Held, Thrown, Loose, Swallowed }

    /// <summary>
    /// The bomb, server authoritative. Split in three files:
    /// <list type="bullet">
    /// <item>Bomb.cs: state, server API for the GameManager, server loop and physics (environment, whales, deflects).</item>
    /// <item>Bomb.Passes.cs: changes of holder: pass on contact, throw, pick up, punch (with the "save" rollback), overtime.</item>
    /// <item>Bomb.Effects.cs: effect RPCs played on every peer.</item>
    /// </list>
    /// What the bomb looks like on each screen (position, pulse, ticking, aim dots, owner tether) is in <see cref="BombView"/>.
    /// </summary>
    public partial class Bomb : NetworkBehaviour
    {
        public static Bomb Instance { get; private set; }

        public readonly NetworkVariable<BombState> State = new NetworkVariable<BombState>(BombState.Hidden);
        public readonly NetworkVariable<ulong> Holder = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<ulong> LastHolder = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<bool> Armed = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<bool> Practice = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<double> ExplodeAt = new NetworkVariable<double>(0);
        /// <summary>Next overtime fuse (-1 until the overtime starts).</summary>
        public readonly NetworkVariable<float> OvertimeNext = new NetworkVariable<float>(-1f);
        /// <summary>NetworkObjectId of the whale that swallowed the bomb (Swallowed state).</summary>
        public readonly NetworkVariable<ulong> SwallowedBy = new NetworkVariable<ulong>(0);

        [Header("Références (setup)")]
        public Rigidbody2D body;
        public Transform visualRoot;
        public SpriteRenderer sprite;
        public SpriteAnimator animator;
        public SpriteRenderer glow;

        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;
        static double Now => PlayerState.Now;

        // server
        ulong _thrower = ulong.MaxValue;
        double _thrownAt, _lastTransfer;
        float _slowTime, _lastBounceFx;
        double _spitAt, _deflectReadyAt;
        Whale _whale;
        int _whaleChain;
        float _springCooldown;

        /// <summary>Server: where the bomb was lately. A client sees it a little late, so his punch is
        /// judged against where it was on his screen.</summary>
        readonly PositionHistory _history = new PositionHistory(40);

        BombView _view;

        /// <summary>Server: seconds since the last throw or punch.</summary>
        public double ServerThrownAge => Now - _thrownAt;
        public bool IsHeldBy(ulong id) => State.Value == BombState.Held && Holder.Value == id;
        public double Remaining => Armed.Value ? Math.Max(0, ExplodeAt.Value - Now) : double.PositiveInfinity;
        public bool InOvertime => FuseRules.InOvertime(Armed.Value, OvertimeNext.Value, Remaining, C.finalPhaseThreshold);
        public Vector2 VisualPosition => visualRoot.position;

        void Awake()
        {
            NetTuning.Apply(GetComponent<Unity.Netcode.Components.NetworkTransform>());
            if (!TryGetComponent(out _view)) _view = gameObject.AddComponent<BombView>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (IsServer)
            {
                body.bodyType = RigidbodyType2D.Kinematic;
                body.gravityScale = C.bombGravityScale;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
            if (_view) _view.Clear();
            _history.Clear();
        }

        // ================================================================ Server API (GameManager)

        public void ServerSetPractice(Vector2 pos)
        {
            Armed.Value = false;
            OvertimeNext.Value = -1f;
            Practice.Value = true;
            Holder.Value = ulong.MaxValue;
            LastHolder.Value = ulong.MaxValue;
            _thrower = ulong.MaxValue;
            SetLoose(pos);
        }

        public void ServerPrepare(ulong holder)
        {
            Practice.Value = false;
            Armed.Value = false;
            OvertimeNext.Value = -1f;
            GiveTo(holder);
        }

        public void ServerArm(float fuse)
        {
            ExplodeAt.Value = Now + fuse;
            OvertimeNext.Value = -1f;
            Armed.Value = true;
        }

        public void ServerHide()
        {
            Armed.Value = false;
            OvertimeNext.Value = -1f;
            State.Value = BombState.Hidden;
            Holder.Value = ulong.MaxValue;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.linearVelocity = Vector2.zero;
        }

        /// <summary>The holder left the game: the bomb goes to another player at random.</summary>
        public void ServerOnPlayerLeft(ulong clientId)
        {
            if (State.Value == BombState.Hidden) return;
            if (Holder.Value != clientId && LastHolder.Value != clientId) return;
            var candidates = new List<PlayerState>();
            foreach (var p in PlayerState.ById.Values)
                if (p != null && p.PlayerId != clientId) candidates.Add(p);
            if (candidates.Count == 0) { ServerHide(); return; }
            if (Practice.Value) { ServerSetPractice(ArenaMap.Instance.PracticeBombSpot); return; }
            GiveTo(candidates[UnityEngine.Random.Range(0, candidates.Count)].PlayerId);
        }

        /// <summary>The bomb fell in the water: back in its last holder's hand (fuse untouched), else put back on the practice spot.</summary>
        void ServerReturnFromWater(ArenaMap arena)
        {
            Vector2 at = new Vector2(body.position.x, arena.WaterSurface);
            ulong owner = LastHolder.Value;
            bool ok = !Practice.Value && PlayerState.ById.TryGetValue(owner, out var p) && p != null && !p.Dead.Value;
            _whaleChain = 0;
            if (ok)
            {
                GiveTo(owner);
                _thrower = ulong.MaxValue;
            }
            else if (Practice.Value) ServerSetPractice(arena.PracticeBombSpot);
            else SetLoose(arena.PracticeBombSpot);
            WaterFxRpc(at, ok ? owner : ulong.MaxValue);
        }

        void SetLoose(Vector2 pos)
        {
            State.Value = BombState.Loose;
            Holder.Value = ulong.MaxValue;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.position = pos;
            transform.position = pos;
            body.linearVelocity = Vector2.zero;
        }

        void GiveTo(ulong clientId)
        {
            State.Value = BombState.Held;
            Holder.Value = clientId;
            LastHolder.Value = clientId;
            _lastTransfer = Now;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.rotation = 0f;
        }

        /// <summary>Sends the bomb flying, owned by <paramref name="thrower"/> for the catch rules.</summary>
        /// <param name="catchableNow">The thrower may catch it back at once (bounces, spits), instead of after the catch delay.</param>
        void Launch(ulong thrower, Vector2 velocity, float spin, bool catchableNow)
        {
            State.Value = BombState.Thrown;
            Holder.Value = ulong.MaxValue;
            _thrower = thrower;
            _thrownAt = catchableNow ? Now - C.throwerCatchDelay : Now;
            _slowTime = 0f;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
        }

        static bool GameplayActive(bool allowLobby)
        {
            var gm = GameManager.Instance;
            if (gm == null) return false;
            var p = gm.Phase.Value;
            return p == GamePhase.Playing || (allowLobby && p == GamePhase.Lobby);
        }

        // ================================================================ Server loop

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            _history.Record(Now, body.position);
            // the whale chain starts over as soon as the bomb is held or lies on the ground
            if (State.Value == BombState.Held || State.Value == BombState.Loose || State.Value == BombState.Hidden) _whaleChain = 0;
            switch (State.Value)
            {
                case BombState.Held:
                    if (!PlayerState.ById.TryGetValue(Holder.Value, out var h) || h == null) { ServerOnPlayerLeft(Holder.Value); break; }
                    body.position = h.Visual.HandPosition;
                    break;
                case BombState.Thrown:
                    ServerCheckThrowHits();
                    if (State.Value != BombState.Thrown) break;
                    _slowTime = body.linearVelocity.magnitude < C.thrownSettleSpeed ? _slowTime + Time.fixedDeltaTime : 0f;
                    if (_slowTime > 0.25f || Now - _thrownAt > C.maxThrownTime) State.Value = BombState.Loose;
                    break;
                case BombState.Loose:
                    ServerCheckPickup();
                    break;
                case BombState.Swallowed:
                    if (_whale == null || !_whale.IsSpawned) { SetLoose(body.position); break; }
                    body.position = _whale.MouthPosition;
                    if (Now >= _spitAt) ServerSpit();
                    break;
            }
            if (State.Value == BombState.Thrown || State.Value == BombState.Loose) ServerEnvironment();
            var arena = ArenaMap.Instance;
            // islands map: a bomb in the water goes back to its owner
            if (arena != null && (State.Value == BombState.Thrown || State.Value == BombState.Loose) && arena.IsUnderWater(body.position, 0.2f))
                ServerReturnFromWater(arena);
            // safety: bomb out of the arena (above the open ceiling it falls back by itself)
            Vector2 bp = body.position;
            bool aboveTop = arena != null && bp.y >= arena.origin.y + arena.Size.y && bp.x >= arena.origin.x && bp.x <= arena.origin.x + arena.Size.x;
            if (arena != null && State.Value != BombState.Held && State.Value != BombState.Hidden && !aboveTop && !arena.InBounds(arena.WorldToCell(bp)))
                SetLoose(arena.PracticeBombSpot);

            if (Armed.Value && Now >= ExplodeAt.Value) ServerExplode();
        }

        void ServerExplode()
        {
            ulong victim = State.Value == BombState.Held ? Holder.Value : LastHolder.Value;
            Vector2 pos = body.position;
            if (State.Value == BombState.Held && PlayerState.ById.TryGetValue(victim, out var vp) && vp != null) pos = vp.BodyCenter;
            ServerHide();
            ExplodeRpc(pos, victim);
            GameManager.Instance?.ServerOnBombExploded(victim, pos);
        }

        void OnCollisionEnter2D(Collision2D col)
        {
            if (!IsServer || State.Value != BombState.Thrown && State.Value != BombState.Loose) return;
            if (col.relativeVelocity.magnitude > 3f && Time.time - _lastBounceFx > 0.08f)
            {
                _lastBounceFx = Time.time;
                BounceFxRpc(col.relativeVelocity.magnitude);
            }
        }

        // ================================================================ Environment (server)

        /// <summary>
        /// A ball (cannon or pendulum) hits the loose or flying bomb: it bounces off with the given velocity and
        /// stays its last holder's (so it can hit someone and be passed to him).
        /// </summary>
        public bool ServerDeflect(Vector2 velocity, Vector2 from)
        {
            if (!IsServer || Now < _deflectReadyAt) return false;
            if (State.Value != BombState.Thrown && State.Value != BombState.Loose) return false;
            _deflectReadyAt = Now + 0.25;
            Launch(LastHolder.Value, Vector2.ClampMagnitude(velocity, 22f), -Mathf.Sign(velocity.x) * 900f, true);
            DeflectFxRpc(body.position, from);
            return true;
        }

        public void ServerSwallow(Whale whale)
        {
            if (State.Value != BombState.Thrown && State.Value != BombState.Loose) return;
            _whale = whale;
            _whaleChain++;
            if (PlayerState.ById.TryGetValue(LastHolder.Value, out var feeder) && feeder != null) feeder.ServerFeat(Feat.WhaleFed);
            SwallowedBy.Value = whale.NetworkObjectId;
            State.Value = BombState.Swallowed;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            _spitAt = Now + C.whaleSwallowTime;
            whale.SwallowFxRpc();
        }

        void ServerSpit()
        {
            var whale = _whale;
            _whale = null;
            Vector2 dir = whale.SpitDirection;
            // still its last holder's, who may catch it back
            Launch(LastHolder.Value, dir * C.whaleSpitSpeed + Vector2.up * 2f, body.angularVelocity, true);
            body.position = whale.MouthPosition + dir * 0.5f;
            whale.ServerOnSpit();
        }

        void ServerEnvironment()
        {
            Vector2 pos = body.position;
            // fans
            Vector2 wind = Fan.ForceAt(pos);
            if (wind.sqrMagnitude > 0.01f) body.linearVelocity += wind * 0.6f * Time.fixedDeltaTime;
            // springs
            _springCooldown -= Time.fixedDeltaTime;
            if (_springCooldown <= 0f)
            {
                var spring = Spring.At(pos, 0.55f); // radius of a one-tile spring, smaller for small ones
                if (spring != null)
                {
                    _springCooldown = 0.25f;
                    Vector2 up = spring.Up;
                    Vector2 v = body.linearVelocity;
                    v = v - Vector2.Dot(v, up) * up + up * C.springSpeed * 0.85f;
                    body.linearVelocity = v;
                    if (State.Value == BombState.Loose) { State.Value = BombState.Thrown; _thrownAt = Now - C.throwerCatchDelay; _thrower = LastHolder.Value; }
                    spring.BounceFxRpc();
                }
            }
            // pendulum ball: bats the bomb away
            foreach (var pen in Pendulum.AllPendulums)
            {
                if (pen == null || Now < _deflectReadyAt) break;
                Vector2 bp = pen.BallPosition(Now);
                if (Vector2.Distance(bp, pos) > Pendulum.BallRadius * pen.Scale + 0.3f) continue;
                Vector2 bv = pen.BallVelocity(Now);
                ServerDeflect(bv * 1.4f + (pos - bp).normalized * 7f + Vector2.up * 2f, bp);
                break;
            }
            // whales: black hole suction, then gulp (unless the bomb already went through several whales)
            if (_whaleChain >= C.whaleMaxChain) return;
            foreach (var w in Whale.AllWhales)
                if (w != null && w.Ready && !w.Busy)
                {
                    Vector2 rel = w.MouthPosition - pos;
                    float d = rel.magnitude;
                    if (d < C.whaleSuckRadius && d > 0.05f)
                        body.linearVelocity += rel / d * C.whaleSuckForce * 0.55f * (1f - d / C.whaleSuckRadius * 0.7f) * Time.fixedDeltaTime;
                }
            var whale = Whale.Near(pos, 0.75f);
            if (whale != null) ServerSwallow(whale);
        }
    }
}