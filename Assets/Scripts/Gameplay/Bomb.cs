using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    public enum BombState : byte { Hidden, Held, Thrown, Loose, Swallowed }

    /// <summary>
    /// La bombe, autorité serveur. Passes au contact (avec immunité du passeur) ou par lancer,
    /// mèche aléatoire, surtemps : sous 10 s, chaque passe remet la mèche à 10, puis 8, 6... jusqu'à 0.
    /// </summary>
    public class Bomb : NetworkBehaviour
    {
        public static Bomb Instance { get; private set; }

        public readonly NetworkVariable<BombState> State = new NetworkVariable<BombState>(BombState.Hidden);
        public readonly NetworkVariable<ulong> Holder = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<ulong> LastHolder = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<bool> Armed = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<bool> Practice = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<double> ExplodeAt = new NetworkVariable<double>(0);
        /// <summary>Prochaine valeur du surtemps (-1 tant qu'on n'y est pas entré).</summary>
        public readonly NetworkVariable<float> OvertimeNext = new NetworkVariable<float>(-1f);
        /// <summary>NetworkObjectId de la baleine qui a avalé la bombe (état Swallowed).</summary>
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

        // serveur
        ulong _thrower = ulong.MaxValue;
        double _thrownAt, _lastTransfer;
        float _slowTime, _lastBounceFx;
        double _spitAt, _deflectReadyAt;
        Whale _whale;
        int _whaleChain;
        float _springCooldown;

        // client
        float _nextTick;
        readonly List<SpriteRenderer> _dots = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> _tether = new List<SpriteRenderer>();
        Vector3 _visualOffset;

        /// <summary>Serveur : secondes depuis le dernier lancer / frappe.</summary>
        public double ServerThrownAge => Now - _thrownAt;
        public bool IsHeldBy(ulong id) => State.Value == BombState.Held && Holder.Value == id;
        public double Remaining => Armed.Value ? Math.Max(0, ExplodeAt.Value - Now) : double.PositiveInfinity;
        public bool InOvertime => Armed.Value && (OvertimeNext.Value >= 0f || Remaining <= C.finalPhaseThreshold);
        public Vector2 VisualPosition => visualRoot.position;

        void Awake() => NetTuning.Apply(GetComponent<Unity.Netcode.Components.NetworkTransform>());

        // ---------------------------------------------------------------- compensation de latence (serveur)
        // Historique des positions de la bombe : un client voit la bombe avec un peu de retard,
        // on valide donc sa frappe contre la position qu'elle avait « sur son écran ».
        const int HistorySize = 40;
        readonly Vector2[] _histPos = new Vector2[HistorySize];
        readonly double[] _histTime = new double[HistorySize];
        int _histHead;

        // Dernière passe par lancer : si le joueur touché avait frappé la bombe « à temps » sur son écran,
        // sa frappe arrive juste après — on annule alors la passe (renvoi réussi, il ne devient pas porteur).
        struct LastHit
        {
            public ulong to, from;
            public double at, prevExplodeAt, prevImmuneUntil;
            public float prevOvertime;
            public ulong prevLastHolder;
            public Vector2 velocity;
            public bool valid;
        }
        LastHit _lastHit;
        Vector2 _netLastPos, _netVel;
        Vector3 _lead;

        void RecordHistory()
        {
            _histHead = (_histHead + 1) % HistorySize;
            _histPos[_histHead] = body.position;
            _histTime[_histHead] = Now;
        }

        /// <summary>Distance minimale entre un point et la bombe sur la fenêtre [maintenant - window, maintenant].</summary>
        float MinDistanceInWindow(Vector2 point, float window)
        {
            float best = Vector2.Distance(point, body.position);
            for (int i = 0; i < HistorySize; i++)
            {
                if (Now - _histTime[i] > window) continue;
                best = Mathf.Min(best, Vector2.Distance(point, _histPos[i]));
            }
            return best;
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
            foreach (var d in _dots) if (d) Destroy(d.gameObject);
            _dots.Clear();
            foreach (var d in _tether) if (d) Destroy(d.gameObject);
            _tether.Clear();
            AudioFx.MusicPitch(1f);
        }

        // ================================================================ API serveur (GameManager)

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

        /// <summary>Le porteur a quitté la partie : la bombe passe à un autre joueur au hasard.</summary>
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

        /// <summary>Bombe tombée à l'eau : rendue en main à son dernier porteur (mèche intacte), sinon reposée au point d'entraînement.</summary>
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

        [Rpc(SendTo.ClientsAndHost)]
        void WaterFxRpc(Vector2 at, ulong owner)
        {
            var db = GameDatabase.I;
            if (db.fx.splash.IsValid) Fx.Play(db.fx.splash, at, 2f);
            Fx.Burst(at, new Color(0.75f, 0.88f, 1f), 14, 6f);
            AudioFx.Play(db.sfx.whoosh, 0.8f, 0.1f, 0.8f);
            if (PlayerState.ById.TryGetValue(owner, out var p) && p != null)
            {
                Fx.Burst(p.BodyCenter + Vector2.up * 0.6f, p.Color, 12, 5f);
                if (p.IsMe) HudUI.Feed("Plouf ! La bombe te revient...", new Color(1f, 0.7f, 0.4f));
            }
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

        static bool GameplayActive(bool allowLobby)
        {
            var gm = GameManager.Instance;
            if (gm == null) return false;
            var p = gm.Phase.Value;
            return p == GamePhase.Playing || (allowLobby && p == GamePhase.Lobby);
        }

        // ================================================================ Boucle serveur

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            RecordHistory();
            // la chaîne de baleines repart à zéro dès que la bombe est tenue ou posée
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
            // carte des îles : la bombe tombée à l'eau revient à son propriétaire
            if (arena != null && (State.Value == BombState.Thrown || State.Value == BombState.Loose) && arena.IsUnderWater(body.position, 0.2f))
                ServerReturnFromWater(arena);
            // sécurité : bombe sortie de l'arène (au-dessus du plafond ouvert, elle retombe toute seule)
            Vector2 bp = body.position;
            bool aboveTop = arena != null && bp.y >= arena.origin.y + arena.Size.y && bp.x >= arena.origin.x && bp.x <= arena.origin.x + arena.Size.x;
            if (arena != null && State.Value != BombState.Held && State.Value != BombState.Hidden && !aboveTop && !arena.InBounds(arena.WorldToCell(bp)))
                SetLoose(arena.PracticeBombSpot);

            if (Armed.Value && Now >= ExplodeAt.Value) ServerExplode();
        }

        void ServerCheckThrowHits()
        {
            var hits = Physics2D.OverlapCircleAll(body.position, C.throwHitRadius, Layers.PlayerMask);
            foreach (var hit in hits)
            {
                var p = hit != null ? hit.GetComponentInParent<PlayerState>() : null;
                if (p == null || p.Dead.Value) continue;
                if (p.PlayerId == _thrower)
                {
                    if (Now - _thrownAt > C.throwerCatchDelay) { ServerTransfer(p, false, false); return; }
                    continue;
                }
                if (!ServerThrowHitCounts(p)) continue;
                ServerTransfer(p, true, true);
                return;
            }
        }

        void ServerCheckPickup()
        {
            var hits = Physics2D.OverlapCircleAll(body.position, C.pickupRadius, Layers.PlayerMask);
            foreach (var hit in hits)
            {
                var p = hit != null ? hit.GetComponentInParent<PlayerState>() : null;
                if (p == null || p.Dead.Value) continue;
                // bombe au sol : le premier qui marche dessus la ramasse (sauf s'il vient de la passer : immunité).
                // Si personne ne la ramasse, c'est le dernier porteur qui explose.
                bool allowed = Practice.Value || p.PlayerId == LastHolder.Value || !p.IsImmune;
                if (p.PlayerId == _thrower && Now - _thrownAt < C.throwerCatchDelay) allowed = false;
                if (!allowed) continue;
                ServerTransfer(p, false, false);
                return;
            }
        }

        /// <summary>Change de porteur. isPass : vraie passe (immunité, surtemps, stats) ; sinon simple ramassage.</summary>
        void ServerTransfer(PlayerState to, bool isPass, bool byThrow)
        {
            ulong from = State.Value == BombState.Held ? Holder.Value : _thrower;
            _lastHit = new LastHit
            {
                valid = byThrow,
                to = to.PlayerId,
                from = from,
                at = Now,
                prevExplodeAt = ExplodeAt.Value,
                prevOvertime = OvertimeNext.Value,
                prevLastHolder = LastHolder.Value,
                prevImmuneUntil = PlayerState.ById.TryGetValue(from, out var g0) && g0 != null ? g0.ImmuneUntil.Value : 0,
                velocity = body.linearVelocity,
            };
            if (isPass && PlayerState.ById.TryGetValue(from, out var giver) && giver != null)
            {
                giver.ImmuneUntil.Value = Now + C.passImmunity;
                giver.Stats.passes++;
                if (byThrow) giver.Stats.throwHits++;
            }
            float overtime = -1f;
            if (isPass && Armed.Value && !Practice.Value) overtime = ApplyOvertime();
            GiveTo(to.PlayerId);
            _thrower = ulong.MaxValue;
            TransferFxRpc(from, to.PlayerId, isPass, byThrow, overtime);
        }

        /// <summary>Règle de surtemps. Retourne la nouvelle durée de mèche, ou -1 si non appliquée.</summary>
        float ApplyOvertime()
        {
            double rem = ExplodeAt.Value - Now;
            if (OvertimeNext.Value < 0f && rem > C.finalPhaseThreshold) return -1f;
            float next = OvertimeNext.Value < 0f ? C.finalPhaseThreshold : OvertimeNext.Value;
            ExplodeAt.Value = Now + Mathf.Max(next, C.finalPhaseMinDelay);
            OvertimeNext.Value = Mathf.Max(0f, next - C.finalPhaseStep);
            return next;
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

        // ================================================================ Frappe, baleine, environnement (serveur)

        /// <summary>Un joueur frappe la bombe libre/en vol : elle repart dans sa direction et devient la sienne.</summary>
        /// <summary>
        /// Frappe de la bombe (renvoi). La bombe ne change PAS de propriétaire : on la renvoie avant d'avoir été touché,
        /// donc on ne devient pas porteur. Si elle touche quelqu'un, il la récupère ; si elle tombe sans toucher personne,
        /// c'est toujours son propriétaire qui risque d'exploser.
        /// </summary>
        /// <param name="punchCenter">Centre du coup vu par le client (compensation de latence).</param>
        public void ServerPunch(PlayerState puncher, Vector2 dir, Vector2 punchCenter)
        {
            if (!GameplayActive(true)) return;
            float lag = Mathf.Clamp(NetTuning.RttSeconds(puncher.OwnerClientId) + 0.1f, 0.1f, 0.45f);
            // le centre annoncé doit rester cohérent avec la position connue du joueur
            if (Vector2.Distance(punchCenter, puncher.BodyCenter) > 1.6f + C.moveSpeed * lag) punchCenter = puncher.BodyCenter;

            bool saved = false;
            if (State.Value == BombState.Held && Holder.Value == puncher.PlayerId)
            {
                // la bombe vient de le toucher sur le serveur, mais il l'a frappée à temps sur son écran
                if (!_lastHit.valid || _lastHit.to != puncher.PlayerId || Now - _lastHit.at > lag) return;
                saved = true;
            }
            else if (State.Value != BombState.Loose && State.Value != BombState.Thrown) return;
            if (!saved && MinDistanceInWindow(punchCenter, lag) > 1.35f) return;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;

            if (saved)
            {
                // on annule la passe : propriétaire, mèche et immunité redeviennent ce qu'ils étaient
                ExplodeAt.Value = _lastHit.prevExplodeAt;
                OvertimeNext.Value = _lastHit.prevOvertime;
                LastHolder.Value = _lastHit.prevLastHolder;
                if (PlayerState.ById.TryGetValue(_lastHit.from, out var giver) && giver != null)
                {
                    giver.ImmuneUntil.Value = _lastHit.prevImmuneUntil;
                    giver.Stats.passes = Mathf.Max(0, giver.Stats.passes - 1);
                    giver.Stats.throwHits = Mathf.Max(0, giver.Stats.throwHits - 1);
                }
                body.position = puncher.Visual != null ? puncher.Visual.HandPosition : puncher.BodyCenter;
                _lastHit.valid = false;
            }
            State.Value = BombState.Thrown;
            Holder.Value = ulong.MaxValue;
            // propriétaire inchangé (LastHolder) : le renvoi ne nous attribue pas la bombe
            _thrower = puncher.PlayerId;
            _thrownAt = Now;
            _slowTime = 0f;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.linearVelocity = dir.normalized * C.punchBombSpeed;
            body.angularVelocity = -Mathf.Sign(dir.x) * 1080f;
            PunchedFxRpc(body.position, puncher.PlayerId);
        }

        /// <summary>
        /// Boulet (canon ou pendule) qui percute la bombe libre/en vol : elle est renvoyée avec la vitesse
        /// donnée et reste à son dernier porteur (elle peut donc toucher quelqu'un et lui être passée).
        /// </summary>
        public bool ServerDeflect(Vector2 velocity, Vector2 from)
        {
            if (!IsServer || Now < _deflectReadyAt) return false;
            if (State.Value != BombState.Thrown && State.Value != BombState.Loose) return false;
            _deflectReadyAt = Now + 0.25;
            State.Value = BombState.Thrown;
            Holder.Value = ulong.MaxValue;
            _thrower = LastHolder.Value;
            _thrownAt = Now - C.throwerCatchDelay;
            _slowTime = 0f;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.linearVelocity = Vector2.ClampMagnitude(velocity, 22f);
            body.angularVelocity = -Mathf.Sign(velocity.x) * 900f;
            DeflectFxRpc(body.position, from);
            return true;
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DeflectFxRpc(Vector2 pos, Vector2 from)
        {
            AudioFx.Play(Db.sfx.bounce, 1f, 0.05f, 0.7f);
            AudioFx.Play(Db.sfx.punch, 0.6f, 0.1f, 0.8f);
            Fx.Pop(Db.fx.impact, (pos + from) * 0.5f, 1f, UnityEngine.Random.Range(0f, 45f), 0.15f, new Color(1f, 0.9f, 0.6f));
            Fx.Burst(pos, new Color(1f, 0.75f, 0.35f), 10, 7f);
            HudUI.FloatingText(pos + Vector2.up * 0.7f, "PONG !", new Color(1f, 0.85f, 0.4f), 0.9f);
            CameraRig.Shake(0.25f);
        }

        public void ServerSwallow(Whale whale)
        {
            if (State.Value != BombState.Thrown && State.Value != BombState.Loose) return;
            _whale = whale;
            _whaleChain++;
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
            State.Value = BombState.Thrown;
            _thrower = LastHolder.Value; // elle appartient toujours à son dernier porteur
            _thrownAt = Now - C.throwerCatchDelay; // le propriétaire peut la rattraper
            _slowTime = 0f;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.position = whale.MouthPosition + dir * 0.5f;
            body.linearVelocity = dir * C.whaleSpitSpeed + Vector2.up * 2f;
            whale.ServerOnSpit();
        }

        void ServerEnvironment()
        {
            Vector2 pos = body.position;
            // ventilateurs
            Vector2 wind = Fan.ForceAt(pos);
            if (wind.sqrMagnitude > 0.01f) body.linearVelocity += wind * 0.6f * Time.fixedDeltaTime;
            // ressorts
            _springCooldown -= Time.fixedDeltaTime;
            if (_springCooldown <= 0f)
            {
                var spring = Spring.At(pos, 0.55f); // rayon pour un ressort d'une tuile, réduit pour les petits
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
            // boulet de pendule : renvoie la bombe
            foreach (var pen in Pendulum.AllPendulums)
            {
                if (pen == null || Now < _deflectReadyAt) break;
                Vector2 bp = pen.BallPosition(Now);
                if (Vector2.Distance(bp, pos) > Pendulum.BallRadius * pen.Scale + 0.3f) continue;
                Vector2 bv = pen.BallVelocity(Now);
                ServerDeflect(bv * 1.4f + (pos - bp).normalized * 7f + Vector2.up * 2f, bp);
                break;
            }
            // baleines : aspiration façon trou noir, puis gloup (sauf si la bombe sort déjà de plusieurs baleines)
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

        // ================================================================ Requêtes des clients

        /// <param name="actor">Joueur qui agit (le client lui-même, ou un bot piloté par l'hôte).</param>
        [Rpc(SendTo.Server)]
        public void RequestTagRpc(ulong actor, ulong targetId, RpcParams rpcParams = default)
        {
            if (!PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var from)) return;
            if (State.Value != BombState.Held || Holder.Value != actor || !GameplayActive(true)) return;
            if (Now - _lastTransfer < C.tagCooldown) return;
            if (!PlayerState.ById.TryGetValue(targetId, out var to)) return;
            if (from == null || to == null || to == from || to.Dead.Value || to.IsImmune || from.IsStunned) return;
            if (!ServerContactCounts(from, to, rpcParams.Receive.SenderClientId)) return;
            ServerTransfer(to, true, false);
        }

        [Rpc(SendTo.Server)]
        public void RequestThrowRpc(ulong actor, Vector2 dir, Vector2 handPos, float power, RpcParams rpcParams = default)
        {
            if (!PlayerState.TryGetControlled(actor, rpcParams.Receive.SenderClientId, out var from)) return;
            ulong sender = actor;
            if (State.Value != BombState.Held || Holder.Value != sender || !GameplayActive(true)) return;
            if (from.IsStunned || from.Dead.Value) return;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();

            Vector2 center = from.BodyCenter;
            Vector2 start = (handPos - (Vector2)from.transform.position).magnitude < 2.5f ? handPos : from.Visual.HandPosition;
            // ne jamais lancer depuis l'intérieur d'un mur
            var wallHit = Physics2D.Linecast(center, start, Layers.WallMask);
            if (wallHit.collider != null) start = wallHit.point - (start - center).normalized * 0.25f;

            State.Value = BombState.Thrown;
            Holder.Value = ulong.MaxValue;
            LastHolder.Value = sender;
            _thrower = sender;
            _thrownAt = Now;
            _slowTime = 0f;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = C.bombGravityScale;
            body.position = start;
            transform.position = start;
            body.linearVelocity = dir * PlayerController.ThrowSpeed(power);
            body.angularVelocity = -Mathf.Sign(dir.x) * 720f;
            ThrowFxRpc(start, sender, Mathf.Clamp01(power));
        }

        /// <summary>
        /// A pass on contact counts when both screens roughly agree: the target was within range on the
        /// passer's screen (the target rewound by the passer's lag), and is not already far away now.
        /// The advantage goes to whoever flees: the worst feeling is getting the bomb from a player who was far.
        /// Also used by the Infection mode's contacts.
        /// </summary>
        public static bool ServerContactCounts(PlayerState from, PlayerState to, ulong senderClientId)
        {
            Vector2 passer = from.BodyCenter;
            float seen = Vector2.Distance(passer, to.BodyCenterSeenBy(senderClientId));
            float now = Vector2.Distance(passer, to.BodyCenter);
            bool counts = seen <= C.tagServerRange && now <= C.tagServerRange + C.tagFleeMargin;
            if (NetTuning.LogContacts)
                Debug.Log($"[PirateBomb] Contact {from.Name} -> {to.Name}: {(counts ? "accepted" : "refused")} (seen {seen:0.00}, now {now:0.00}, range {C.tagServerRange:0.00} + {C.tagFleeMargin:0.00})");
            return counts;
        }

        /// <summary>
        /// A thrown bomb that reaches a client on the server may have missed him on his own screen, where he is
        /// ahead by his lag: it misses when he is clearly out of reach there. Host and bots are judged as is.
        /// </summary>
        bool ServerThrowHitCounts(PlayerState target)
        {
            const float BodyRadius = 0.5f;
            float own = Vector2.Distance(body.position, target.BodyCenterOnOwnScreen());
            bool counts = own <= C.throwHitRadius + BodyRadius + C.tagFleeMargin;
            if (!counts && NetTuning.LogContacts)
                Debug.Log($"[PirateBomb] Throw missed {target.Name} on his screen ({own:0.00})");
            return counts;
        }

        // ================================================================ Effets (tous les pairs)

        [Rpc(SendTo.ClientsAndHost)]
        void TransferFxRpc(ulong from, ulong to, bool isPass, bool byThrow, float overtime)
        {
            PlayerState.ById.TryGetValue(to, out var receiver);
            PlayerState.ById.TryGetValue(from, out var giver);
            if (receiver == null) return;
            bool localInvolved = receiver.IsMe || (giver != null && giver.IsMe);
            if (isPass)
            {
                AudioFx.Play(Db.sfx.pass, localInvolved ? 1f : 0.6f);
                receiver.Visual.ShowBubble(true);
                receiver.Visual.Squash(1.4f, 0.65f);
                Fx.Burst(receiver.BodyCenter, new Color(1f, 0.6f, 0.2f), 12, 6f);
                if (giver != null) AudioFx.Play(Db.sfx.shield, giver.IsMe ? 0.7f : 0.25f);
                HudUI.FloatingText(receiver.BodyCenter + Vector2.up * 1.1f, byThrow ? "EN PLEINE TÊTE !" : "TOUCHÉ !", new Color(1f, 0.75f, 0.3f), byThrow ? 1.2f : 1f);
                if (localInvolved)
                {
                    TimeFx.Hitstop(byThrow ? 0.09f : 0.06f);
                    CameraRig.Shake(byThrow ? 0.35f : 0.25f);
                    CameraRig.Punch(0.4f);
                }
                if (overtime >= 0f)
                {
                    HudUI.Banner(overtime <= 0.01f ? "MÈCHE À ZÉRO !" : $"SURTEMPS : {overtime:0} s", new Color(1f, 0.35f, 0.25f), 1.1f, 0.8f);
                    AudioFx.Play(Db.sfx.tickHot, 1f, 0f, 0.8f);
                }
            }
            else
            {
                AudioFx.Play(Db.sfx.pickup, receiver.IsMe ? 0.9f : 0.4f);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ThrowFxRpc(Vector2 start, ulong thrower, float power)
        {
            AudioFx.Play(Db.sfx.throwBomb, 0.6f + power * 0.4f, 0.04f, 0.85f + power * 0.4f);
            if (power > 0.85f) Fx.Burst(start, new Color(1f, 0.7f, 0.3f), 10, 6f, 0.08f, 0.35f);
            _visualOffset = visualRoot.position - (Vector3)start;
            if (PlayerState.ById.TryGetValue(thrower, out var p) && p.IsMe) CameraRig.Punch(0.2f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PunchedFxRpc(Vector2 pos, ulong who)
        {
            AudioFx.Play(Db.sfx.punch, 1f, 0.1f, 1.15f);
            Fx.Pop(Db.fx.impact, pos, 1.2f, UnityEngine.Random.Range(0f, 45f), 0.18f, new Color(1f, 0.85f, 0.5f));
            Fx.Burst(pos, new Color(1f, 0.6f, 0.2f), 14, 8f);
            _visualOffset = Vector3.zero;
            if (PlayerState.ById.TryGetValue(who, out var p))
                HudUI.FloatingText(pos + Vector2.up * 0.8f, p.IsMe ? "RENVOYÉE !" : p.Name + " LA RENVOIE !", p.Color, 0.9f);
            CameraRig.Shake(0.3f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void BounceFxRpc(float strength)
        {
            AudioFx.Play(Db.sfx.bounce, Mathf.Clamp01(strength / 12f));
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

        // ================================================================ Visuel (tous les pairs)

        void LateUpdate()
        {
            if (!IsSpawned) return;
            var state = State.Value;
            bool visible = state != BombState.Hidden && state != BombState.Swallowed;
            if (visualRoot.gameObject.activeSelf != visible) visualRoot.gameObject.SetActive(visible);
            UpdateDots(false);
            UpdateTether();
            if (!visible)
            {
                // en mode Infection, c'est le HUD qui gère le tempo de la musique
                if (GameManager.Instance == null || !GameManager.Instance.IsInfection) AudioFx.MusicPitch(1f);
                return;
            }

            // position : dans la main du porteur (vue locale), sinon suit le corps réseau en douceur
            if (state == BombState.Held && PlayerState.ById.TryGetValue(Holder.Value, out var holder) && holder != null)
            {
                bool hidden = GameManager.Instance != null && (GameManager.Instance.Phase.Value == GamePhase.Pick || GameManager.Instance.Phase.Value == GamePhase.Place);
                sprite.enabled = !hidden;
                visualRoot.position = Vector3.Lerp(visualRoot.position, holder.Visual.HandPosition, 1f - Mathf.Exp(-40f * Time.deltaTime));
                visualRoot.rotation = Quaternion.identity;
                _visualOffset = Vector3.zero;
                if (holder.IsMe && !hidden) UpdateDots(true, holder);
            }
            else
            {
                sprite.enabled = true;
                _visualOffset = Vector3.Lerp(_visualOffset, Vector3.zero, 1f - Mathf.Exp(-14f * Time.deltaTime));
                // client : la bombe en vol est affichée là où elle est « maintenant » sur le serveur (extrapolation
                // de son retard réseau), pour pouvoir la frapper au bon moment
                Vector3 lead = Vector3.zero;
                if (!IsServer && state == BombState.Thrown && Time.deltaTime > 0f)
                {
                    Vector2 p = transform.position;
                    Vector2 v = (p - _netLastPos) / Time.deltaTime;
                    if (v.sqrMagnitude < 40f * 40f) _netVel = Vector2.Lerp(_netVel, v, 1f - Mathf.Exp(-20f * Time.deltaTime));
                    _netLastPos = p;
                    float t = NetTuning.ClientViewLag();
                    Vector2 g = Physics2D.gravity * C.bombGravityScale;
                    lead = (Vector3)(_netVel * t + 0.5f * g * t * t);
                    // pas d'extrapolation à travers un mur
                    if (Physics2D.Linecast(p, p + (Vector2)lead, Layers.WallMask).collider != null) lead = Vector3.zero;
                }
                else { _netLastPos = transform.position; _netVel = Vector2.zero; }
                _lead = Vector3.Lerp(_lead, lead, 1f - Mathf.Exp(-25f * Time.deltaTime));
                visualRoot.localPosition = Quaternion.Inverse(transform.rotation) * (_visualOffset + _lead);
                visualRoot.localRotation = Quaternion.identity;
            }

            // animation et pulsation selon le temps restant
            animator.Play(Armed.Value ? Db.fx.bombOn : Db.fx.bombOff);
            float scale = 1f;
            Color tint = Color.white;
            float glowA = 0f;
            if (Armed.Value)
            {
                float rem = (float)Remaining;
                float danger = 1f - Mathf.Clamp01(rem / 15f);
                float freq = Mathf.Lerp(1.5f, 12f, danger * danger);
                float pulse = Mathf.Abs(Mathf.Sin(Time.time * freq * Mathf.PI * 0.5f));
                scale = 1f + 0.1f * pulse + 0.15f * danger;
                if (rem < 6f) tint = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f), pulse);
                glowA = danger * (0.35f + 0.35f * pulse);

                if (Time.time >= _nextTick)
                {
                    _nextTick = Time.time + Mathf.Clamp(rem / 12f, 0.09f, 0.9f);
                    bool hot = InOvertime;
                    var local = PlayerState.Local;
                    float vol = local != null && local.IsHolder ? 1f : 0.55f;
                    AudioFx.Play(hot ? Db.sfx.tickHot : Db.sfx.tick, vol, 0.02f);
                }
                AudioFx.MusicPitch(InOvertime ? 1.12f : 1f);
            }
            else AudioFx.MusicPitch(1f);

            sprite.transform.localScale = Vector3.one * scale;
            sprite.color = tint;
            if (glow != null)
            {
                glow.color = new Color(1f, 0.3f, 0.15f, glowA);
                glow.transform.localScale = Vector3.one * (1.6f + glowA * 1.5f);
            }
        }

        /// <summary>Fil en pointillés entre une bombe lancée / au sol et son propriétaire (c'est lui qui explosera).</summary>
        void UpdateTether()
        {
            const int n = 10;
            PlayerState owner = null;
            var st = State.Value;
            bool show = Armed.Value && !Practice.Value && (st == BombState.Thrown || st == BombState.Loose)
                        && PlayerState.ById.TryGetValue(LastHolder.Value, out owner) && owner != null && !owner.Dead.Value;
            while (show && _tether.Count < n)
            {
                var go = new GameObject("owner-tether");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.dot;
                sr.sortingOrder = 65;
                _tether.Add(sr);
            }
            for (int i = 0; i < _tether.Count; i++)
            {
                var d = _tether[i];
                if (!d) continue;
                d.enabled = show;
                if (!show) continue;
                float t = (i + 1f) / (n + 1f);
                Vector2 a = owner.BodyCenter, b = VisualPosition;
                float sag = Mathf.Sin(t * Mathf.PI) * Mathf.Min(0.6f, Vector2.Distance(a, b) * 0.06f);
                d.transform.position = Vector2.Lerp(a, b, t) + Vector2.down * sag;
                d.transform.localScale = Vector3.one * 0.55f;
                var c = owner.Color;
                c.a = 0.25f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * 5f - t * 6f));
                d.color = c;
            }
        }

        /// <summary>Trajectoire en pointillés pour le porteur local.</summary>
        void UpdateDots(bool show, PlayerState holder = null)
        {
            const int count = 22;
            if (!show)
            {
                foreach (var d in _dots) if (d && d.enabled) d.enabled = false;
                return;
            }
            while (_dots.Count < count)
            {
                var go = new GameObject("aim-dot");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = Db.dot;
                sr.sortingOrder = 70;
                go.transform.localScale = Vector3.one * 0.9f;
                _dots.Add(sr);
            }
            var ctrl = holder.Controller;
            if (ctrl.Input == null || holder.IsStunned) { UpdateDots(false); return; }
            Vector2 p = ctrl.HandPosition;
            float power = ctrl.IsCharging ? ctrl.ChargeAmount : 0f;
            Vector2 v = ctrl.AimDirection(p) * PlayerController.ThrowSpeed(power);
            Vector2 g = Physics2D.gravity * C.bombGravityScale;
            const float step = 0.045f;
            bool stopped = false;
            for (int i = 0; i < count; i++)
            {
                Vector2 next = p + v * step;
                if (!stopped)
                {
                    var hit = Physics2D.Linecast(p, next, Layers.WallMask);
                    if (hit.collider != null) { next = hit.point; stopped = true; }
                }
                v += g * step;
                p = next;
                var d = _dots[i];
                d.enabled = !stopped || i == 0;
                d.transform.position = p;
                float a = (1f - i / (float)count) * (ctrl.IsCharging ? 0.95f : 0.35f);
                var col = Color.Lerp(holder.Color, new Color(1f, 0.25f, 0.15f), power);
                d.color = new Color(col.r, col.g, col.b, a);
                d.transform.localScale = Vector3.one * (0.7f + power * 0.6f);
                if (stopped) for (int j = i + 1; j < count; j++) _dots[j].enabled = false;
                if (stopped) break;
            }
        }
    }
}