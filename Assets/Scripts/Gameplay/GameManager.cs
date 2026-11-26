using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    public enum GamePhase : byte { Lobby, Countdown, Playing, Explosion, Pick, Place, Results }

    /// <summary>Titres de fin de partie (bitmask dans ResultEntry.awards).</summary>
    public enum Award { HotPotato, Sniper, Architect, Kamikaze, Untouchable, Collector }

    public struct ResultEntry : INetworkSerializable
    {
        public ulong clientId;
        public int score, rank, passes, throwHits, trapKills, bombDeaths, awards;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref clientId);
            s.SerializeValue(ref score);
            s.SerializeValue(ref rank);
            s.SerializeValue(ref passes);
            s.SerializeValue(ref throwHits);
            s.SerializeValue(ref trapKills);
            s.SerializeValue(ref bombDeaths);
            s.SerializeValue(ref awards);
        }
    }

    /// <summary>
    /// Machine à états de la partie (serveur) : Lobby → Compte à rebours → Jeu → Explosion →
    /// Choix dans la caisse → Placement → manche suivante… jusqu'à ce qu'un joueur tombe à 0 point.
    /// </summary>
    public class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        public readonly NetworkVariable<GamePhase> Phase = new NetworkVariable<GamePhase>(GamePhase.Lobby);
        public readonly NetworkVariable<double> PhaseEnd = new NetworkVariable<double>(0);
        public readonly NetworkVariable<int> Round = new NetworkVariable<int>(0);
        /// <summary>Niveau des bots ajoutés (0 facile, 1 normal, 2 difficile), réglé par l'hôte.</summary>
        public readonly NetworkVariable<byte> BotLevel = new NetworkVariable<byte>(1);
        /// <summary>Mode de jeu choisi par l'hôte dans le salon.</summary>
        public readonly NetworkVariable<GameMode> Mode = new NetworkVariable<GameMode>(GameMode.Classic);
        /// <summary>Mode Infection : instant où toutes les bombes explosent (0 = mèche pas encore allumée).</summary>
        public readonly NetworkVariable<double> InfectionEnd = new NetworkVariable<double>(0);

        public bool IsInfection => Mode.Value == GameMode.Infection;
        public double InfectionRemaining => InfectionEnd.Value > 0 ? Math.Max(0, InfectionEnd.Value - Now) : double.PositiveInfinity;
        public int SurvivorCount => Players.Count(p => !p.Infected.Value && !p.Dead.Value);
        public static string ModeName(GameMode m) => m == GameMode.Infection ? "Infection" : "Classique";
        public static string ModeDescription(GameMode m) => m == GameMode.Infection
            ? "Chaque contact transforme un survivant en bombe (+temps). Survivants : tenez jusqu'à l'explosion !"
            : "Une seule bombe à refiler avant qu'elle n'explose.";

        public event Action<GamePhase, GamePhase> PhaseChanged;
        public ResultEntry[] LastResults { get; private set; }
        public event Action<ResultEntry[]> ResultsReceived;

        static GameConfig C => GameDatabase.Config;
        static double Now => PlayerState.Now;
        public double PhaseRemaining => Math.Max(0, PhaseEnd.Value - Now);

        BuildManager _build;
        ulong _lastVictim = ulong.MaxValue;
        ulong _nextBotId = PlayerState.BotIdBase;
        static readonly string[] BotNames =
        {
            "Barbe-Grise", "Jambe-de-Bois", "Crochet", "Mille-Sabords", "Calamar", "Sardine",
            "Gouvernail", "Boussole", "Tonnerre", "Coquillage", "Vieux Loup", "Œil-de-Verre"
        };
        bool _gameOverPending;

        void Awake()
        {
            _build = GetComponent<BuildManager>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Phase.OnValueChanged += OnPhaseValueChanged;
            if (!IsServer) return;

            NetworkManager.OnClientDisconnectCallback += ServerOnClientDisconnected;
            NetworkManager.SceneManager.OnSynchronizeComplete += ServerSpawnPlayer;

            var bomb = Instantiate(GameDatabase.I.bombPrefab, ArenaMap.Instance.PracticeBombSpot, Quaternion.identity);
            bomb.GetComponent<NetworkObject>().Spawn(true);

            foreach (var id in NetworkManager.ConnectedClientsIds) ServerSpawnPlayer(id);
            ServerEnterLobby();
        }

        public override void OnNetworkDespawn()
        {
            Phase.OnValueChanged -= OnPhaseValueChanged;
            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback -= ServerOnClientDisconnected;
                if (NetworkManager.SceneManager != null) NetworkManager.SceneManager.OnSynchronizeComplete -= ServerSpawnPlayer;
            }
            if (Instance == this) Instance = null;
        }

        void OnPhaseValueChanged(GamePhase previous, GamePhase current) => PhaseChanged?.Invoke(previous, current);

        // ================================================================ Joueurs

        void ServerSpawnPlayer(ulong clientId)
        {
            if (!IsServer || PlayerState.ById.ContainsKey(clientId)) return;
            if (NetworkManager.ConnectedClients.TryGetValue(clientId, out var cc) && cc.PlayerObject != null) return;
            int slot = FreeSlot();
            Vector2 pos = ArenaMap.Instance.SpawnPosition(slot);
            var go = Instantiate(GameDatabase.I.playerPrefab, pos, Quaternion.identity);
            var state = go.GetComponent<PlayerState>();
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            // NetworkVariables écrites une fois l'objet spawné (sinon avertissement Netcode)
            state.Slot.Value = slot;
            state.Score.Value = C.startScore;
            state.Hearts.Value = C.startHearts;
        }

        int FreeSlot()
        {
            var used = new HashSet<int>(PlayerState.ById.Values.Where(p => p != null).Select(p => p.Slot.Value));
            for (int i = 0; i < 64; i++) if (!used.Contains(i)) return i;
            return 0;
        }

        // ================================================================ Bots

        public int BotCount => Players.Count(p => p.IsBot);

        public void ServerAddBot()
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby) return;
            if (Players.Count() >= C.maxPlayers) { AnnounceRpc("Salon complet."); return; }
            int slot = FreeSlot();
            var go = Instantiate(GameDatabase.I.playerPrefab, ArenaMap.Instance.SpawnPosition(slot), Quaternion.identity);
            var brain = go.AddComponent<BotBrain>();
            brain.Level = BotLevel.Value;
            var used = new HashSet<string>(Players.Select(p => p.Name));
            var free = BotNames.Where(n => !used.Contains(n + " (bot)")).ToList();
            string name = (free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : "Matelot") + " (bot)";
            PlayerState.PendingBotId = ++_nextBotId;
            PlayerState.PendingBotName = name;
            var state = go.GetComponent<PlayerState>();
            try { go.GetComponent<NetworkObject>().Spawn(true); }
            finally { PlayerState.PendingBotId = 0; PlayerState.PendingBotName = null; }
            state.Slot.Value = slot;
            state.Score.Value = C.startScore;
            state.Hearts.Value = C.startHearts;
            state.BotLevel.Value = BotLevel.Value;
            AnnounceRpc($"{name} monte à bord ({BotBrain.LevelNames[BotLevel.Value]}).");
        }

        public void ServerRemoveBot()
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby) return;
            var bot = Players.Where(p => p.IsBot).OrderByDescending(p => p.PlayerId).FirstOrDefault();
            if (bot == null) return;
            ulong id = bot.PlayerId;
            Bomb.Instance?.ServerOnPlayerLeft(id);
            _build?.ServerOnPlayerLeft(id);
            AnnounceRpc($"{bot.Name} quitte le navire.");
            bot.NetworkObject.Despawn(true);
        }

        /// <summary>Change le niveau des bots (appliqué aussi à ceux déjà présents).</summary>
        public void ServerCycleBotLevel()
        {
            if (!IsServer) return;
            BotLevel.Value = (byte)((BotLevel.Value + 1) % BotBrain.LevelNames.Length);
            foreach (var p in Players)
            {
                if (!p.IsBot) continue;
                p.BotLevel.Value = BotLevel.Value;
                var brain = p.GetComponent<BotBrain>();
                if (brain != null) brain.Level = BotLevel.Value;
            }
        }

        void ServerOnClientDisconnected(ulong clientId)
        {
            if (!IsServer) return;
            Bomb.Instance?.ServerOnPlayerLeft(clientId);
            _build?.ServerOnPlayerLeft(clientId);
            // l'objet joueur est détruit par NGO ; on vérifie s'il reste assez de monde (bots compris)
            int remaining = Players.Count(p => p.PlayerId != clientId);
            if (Phase.Value != GamePhase.Lobby && Phase.Value != GamePhase.Results && remaining < Mathf.Max(1, C.minPlayersToStart))
            {
                AnnounceRpc("Plus assez de joueurs : retour au salon.");
                ServerEnterLobby();
            }
        }

        public IEnumerable<PlayerState> Players => PlayerState.ById.Values.Where(p => p != null && p.IsSpawned);

        // ================================================================ Transitions

        void SetPhase(GamePhase p, float duration)
        {
            PhaseEnd.Value = duration > 0 ? Now + duration : 0;
            Phase.Value = p;
        }

        void ServerEnterLobby()
        {
            _gameOverPending = false;
            _build.ServerClearAll();
            foreach (var p in Players)
            {
                p.ServerResetForGame();
                p.HeldItem.Value = -1;
                p.ServerTeleportToSpawn();
            }
            Round.Value = 0;
            Bomb.Instance?.ServerSetPractice(ArenaMap.Instance.PracticeBombSpot);
            SetPhase(GamePhase.Lobby, 0);
        }

        public void ServerTryStartGame()
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby) return;
            int count = Players.Count();
            if (count < C.minPlayersToStart)
            {
                AnnounceRpc($"Il faut au moins {C.minPlayersToStart} joueurs pour lancer.");
                return;
            }
            _lastVictim = ulong.MaxValue;
            foreach (var p in Players) p.ServerResetForGame();
            _build.ServerClearAll();
            _build.ServerSpawnLayoutItems();
            ServerStartRound();
        }

        public void ServerBackToLobby()
        {
            if (IsServer && Phase.Value == GamePhase.Results) ServerEnterLobby();
        }

        public void ServerCycleMode()
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby) return;
            Mode.Value = Mode.Value == GameMode.Classic ? GameMode.Infection : GameMode.Classic;
            AnnounceRpc($"Mode : {ModeName(Mode.Value)} — {ModeDescription(Mode.Value)}");
        }

        void ServerStartRound()
        {
            Round.Value++;
            InfectionEnd.Value = 0;
            var players = Players.ToList();
            foreach (var p in players)
            {
                p.ServerResetForRound();
                p.HeldItem.Value = -1;
                p.ServerTeleportToSpawn();
            }
            _build.ServerResetRoundState();

            // tirage du porteur : aléatoire, en évitant la dernière victime si possible
            var pool = players.Where(p => !(C.excludeLastVictim && p.PlayerId == _lastVictim)).ToList();
            if (pool.Count == 0) pool = players;
            var holder = pool[UnityEngine.Random.Range(0, pool.Count)];
            if (IsInfection)
            {
                Bomb.Instance.ServerHide();
                holder.Infected.Value = true; // patient zéro
            }
            else Bomb.Instance.ServerPrepare(holder.PlayerId);
            // départ groupé (même point d'apparition) : les autres ont le temps de s'éparpiller
            float grace = ArenaMap.Instance != null ? ArenaMap.Instance.startGrace : 0f;
            if (grace > 0f)
                foreach (var p in players)
                    if (p != holder) p.ImmuneUntil.Value = Now + C.roundCountdown + grace;
            RoundStartRpc(holder.PlayerId, Round.Value);
            SetPhase(GamePhase.Countdown, C.roundCountdown);
        }

        public void ServerOnBombExploded(ulong victim, Vector2 pos)
        {
            if (!IsServer || Phase.Value != GamePhase.Playing) return;
            _lastVictim = victim;
            // la phase passe d'abord en Explosion : un score à 0 attend la fin de la cinématique
            SetPhase(GamePhase.Explosion, C.explosionCinematic);
            if (PlayerState.ById.TryGetValue(victim, out var v) && v != null)
            {
                v.Dead.Value = true;
                v.Stats.bombDeaths++;
                v.ServerAddScore(-C.bombDeathPenalty);
                Coin.ServerDropFrom(v, pos);
            }
            // souffle : ceux qui traînaient à côté du porteur trinquent aussi
            if (C.explosionSplashPenalty > 0)
            {
                var hit = new List<string>();
                foreach (var p in Players.ToList())
                {
                    if (p.PlayerId == victim || p.Dead.Value) continue;
                    if (Vector2.Distance(p.BodyCenter, pos) > C.explosionRadius) continue;
                    p.ServerAddScore(-C.explosionSplashPenalty);
                    hit.Add(p.Name);
                }
                if (hit.Count > 0) AnnounceRpc($"Pris dans le souffle (-{C.explosionSplashPenalty}) : {string.Join(", ", hit)}");
            }
            Coin.ServerRoundEnd(); // les survivants encaissent leurs pièces
        }

        /// <summary>Appelé à chaque changement de score : fin de partie dès qu'un joueur atteint 0.</summary>
        public void ServerOnScoreChanged(PlayerState p)
        {
            if (!IsServer || p.Score.Value > 0) return;
            if (Phase.Value == GamePhase.Explosion) { _gameOverPending = true; return; }
            if (Phase.Value == GamePhase.Playing || Phase.Value == GamePhase.Countdown) ServerEndGame();
        }

        void ServerEndGame()
        {
            Bomb.Instance?.ServerHide();
            var results = BuildResults();
            SetPhase(GamePhase.Results, 0);
            ResultsRpc(results);
        }

        void Update()
        {
            if (!IsServer || !IsSpawned) return;
            var phase = Phase.Value;
            bool timeUp = PhaseEnd.Value > 0 && Now >= PhaseEnd.Value;
            switch (phase)
            {
                case GamePhase.Countdown:
                    if (timeUp)
                    {
                        if (IsInfection) InfectionEnd.Value = Now + UnityEngine.Random.Range(C.infectionFuseMin, C.infectionFuseMax);
                        else Bomb.Instance.ServerArm(UnityEngine.Random.Range(C.fuseMin, C.fuseMax));
                        SetPhase(GamePhase.Playing, 0);
                    }
                    break;
                case GamePhase.Playing:
                    if (IsInfection) ServerUpdateInfection();
                    break;
                case GamePhase.Explosion:
                    if (timeUp)
                    {
                        bool over = _gameOverPending || Players.Any(p => p.Score.Value <= 0);
                        if (over) ServerEndGame();
                        else
                        {
                            foreach (var p in Players) { p.Dead.Value = false; p.Infected.Value = false; }
                            _build.ServerBeginPick();
                            SetPhase(GamePhase.Pick, C.pickDuration);
                        }
                    }
                    break;
                case GamePhase.Pick:
                    if (timeUp || _build.ServerAllPicked())
                    {
                        _build.ServerFinishPick();
                        SetPhase(GamePhase.Place, C.placeDuration);
                    }
                    break;
                case GamePhase.Place:
                    if (timeUp || _build.ServerAllPlaced())
                    {
                        _build.ServerFinishPlace();
                        ServerStartRound();
                    }
                    break;
            }
        }

        // ================================================================ Mode Infection (serveur)

        /// <summary>Contact d'une bombe sur un survivant : il devient bombe à son tour, la mèche s'allonge.</summary>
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
            Coin.ServerDropFrom(to, to.BodyCenter); // contaminé : ses pièces tombent
            from.Stats.passes++;
            from.ServerAddScore(C.infectionReward);
            InfectionEnd.Value += C.infectionTimeBonus;
            int left = SurvivorCount;
            InfectFxRpc(actor, targetId, left);
            if (left == 0) ServerInfectionOver(to);
        }

        /// <summary>Un survivant tué par un piège (dernier cœur) devient une bombe à son tour.</summary>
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
            // patient zéro parti : on en tire un autre
            if (!players.Any(p => p.Infected.Value))
            {
                var pool = players.Where(p => !p.Dead.Value).ToList();
                if (pool.Count > 0) pool[UnityEngine.Random.Range(0, pool.Count)].Infected.Value = true;
                return;
            }
            if (SurvivorCount == 0) { ServerInfectionOver(null); return; }
            if (InfectionEnd.Value > 0 && Now >= InfectionEnd.Value) ServerInfectionBoom();
        }

        /// <summary>La mèche est à zéro : toutes les bombes explosent, les survivants gagnent la manche.</summary>
        void ServerInfectionBoom()
        {
            var bombers = Players.Where(p => p.Infected.Value && !p.Dead.Value).ToList();
            var survivors = Players.Where(p => !p.Infected.Value && !p.Dead.Value).ToList();
            SetPhase(GamePhase.Explosion, C.explosionCinematic);
            var positions = bombers.Select(b => b.BodyCenter).ToArray();
            var ids = bombers.Select(b => b.PlayerId).ToArray();
            // plus il reste de survivants, plus chaque bombe perd gros
            int penalty = C.infectionBomberPenaltyPerSurvivor * Mathf.Max(1, survivors.Count);
            foreach (var b in bombers)
            {
                b.Dead.Value = true;
                b.Stats.bombDeaths++;
                b.ServerAddScore(-penalty);
            }
            // seul rescapé : il est récompensé
            if (survivors.Count == 1 && C.infectionLoneSurvivorReward > 0)
            {
                survivors[0].ServerAddScore(C.infectionLoneSurvivorReward);
                AnnounceRpc($"{survivors[0].Name} est le SEUL SURVIVANT ! (+{C.infectionLoneSurvivorReward})");
            }
            // les survivants restés collés à une bombe prennent le souffle
            var splashed = new List<string>();
            foreach (var s in survivors)
                if (C.explosionSplashPenalty > 0 && positions.Any(pos => Vector2.Distance(s.BodyCenter, pos) <= C.explosionRadius))
                {
                    s.ServerAddScore(-C.explosionSplashPenalty);
                    splashed.Add(s.Name);
                }
            Coin.ServerRoundEnd();
            InfectionEndRpc(positions, ids, false, survivors.Count);
            if (bombers.Count > 0) AnnounceRpc($"Chaque bombe perd {penalty} points ({survivors.Count} survivant{(survivors.Count > 1 ? "s" : "")}).");
            if (splashed.Count > 0) AnnounceRpc($"Pris dans le souffle (-{C.explosionSplashPenalty}) : {string.Join(", ", splashed)}");
        }

        /// <summary>Plus aucun survivant : les bombes gagnent, le dernier attrapé explose.</summary>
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
            bool involved = b.IsMe || (a != null && a.IsMe);
            AudioFx.Play(db.sfx.pass, involved ? 1f : 0.6f);
            AudioFx.Play(db.sfx.tickHot, 0.7f, 0f, 1.2f);
            b.Visual.Squash(1.4f, 0.65f);
            b.Visual.ShowBubble(true);
            Fx.Burst(b.BodyCenter, new Color(1f, 0.45f, 0.2f), 16, 7f);
            HudUI.FloatingText(b.BodyCenter + Vector2.up * 1.1f, $"CONTAMINÉ ! +{C.infectionTimeBonus:0} s", new Color(1f, 0.5f, 0.25f), 1.1f);
            if (b.IsMe)
            {
                HudUI.Banner("TU ES UNE BOMBE !", new Color(1f, 0.4f, 0.25f), 1.2f, 1f);
                HudUI.Feed("Touche les survivants avant l'explosion !", b.Color);
            }
            else HudUI.Feed(a != null ? $"{a.Name} a contaminé {b.Name} ! ({survivorsLeft} survivant{(survivorsLeft > 1 ? "s" : "")})" : $"{b.Name} s'est fait avoir par un piège : contaminé ! ({survivorsLeft} survivant{(survivorsLeft > 1 ? "s" : "")})", b.Color);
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
            HudUI.Banner(bombsWon ? "LES BOMBES GAGNENT !" : (survivors > 0 ? $"{survivors} SURVIVANT{(survivors > 1 ? "S" : "")} !" : "BOUM !"),
                bombsWon ? new Color(1f, 0.45f, 0.25f) : new Color(0.5f, 1f, 0.6f), 1.4f, 1.2f);

            // recul pour les joueurs simulés ici (moi, et les bots chez l'hôte)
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

        // ================================================================ Résultats

        ResultEntry[] BuildResults()
        {
            var ps = Players.OrderByDescending(p => p.Score.Value).ToList();
            var entries = new ResultEntry[ps.Count];
            int rank = 0, lastScore = int.MinValue;
            for (int i = 0; i < ps.Count; i++)
            {
                if (ps[i].Score.Value != lastScore) { rank = i + 1; lastScore = ps[i].Score.Value; }
                var s = ps[i].Stats;
                entries[i] = new ResultEntry
                {
                    clientId = ps[i].PlayerId,
                    score = ps[i].Score.Value,
                    rank = rank,
                    passes = s.passes,
                    throwHits = s.throwHits,
                    trapKills = s.trapKills,
                    bombDeaths = s.bombDeaths
                };
            }
            if (ps.Count > 1)
            {
                GiveAward(entries, ps, Award.HotPotato, p => p.Stats.passes);
                GiveAward(entries, ps, Award.Sniper, p => p.Stats.throwHits);
                GiveAward(entries, ps, Award.Architect, p => p.Stats.trapKills);
                GiveAward(entries, ps, Award.Kamikaze, p => p.Stats.bombDeaths);
                GiveAward(entries, ps, Award.Collector, p => p.Stats.potions);
                GiveAward(entries, ps, Award.Untouchable, p => -p.Stats.heartsLost, allowZero: true);
            }
            return entries;
        }

        static void GiveAward(ResultEntry[] entries, List<PlayerState> ps, Award award, Func<PlayerState, int> metric, bool allowZero = false)
        {
            int best = ps.Max(metric);
            if (!allowZero && best <= 0) return;
            var winners = ps.Where(p => metric(p) == best).ToList();
            if (winners.Count == ps.Count) return; // tout le monde à égalité : pas de titre
            for (int i = 0; i < entries.Length; i++)
                if (winners.Any(w => w.PlayerId == entries[i].clientId)) entries[i].awards |= 1 << (int)award;
        }

        public static string AwardName(Award a)
        {
            switch (a)
            {
                case Award.HotPotato: return "Patate chaude";
                case Award.Sniper: return "Tireur d'élite";
                case Award.Architect: return "Architecte du chaos";
                case Award.Kamikaze: return "Kamikaze";
                case Award.Untouchable: return "Intouchable";
                case Award.Collector: return "Alchimiste";
                default: return a.ToString();
            }
        }

        public static string AwardDescription(Award a)
        {
            switch (a)
            {
                case Award.HotPotato: return "le plus de passes";
                case Award.Sniper: return "le plus de lancers réussis";
                case Award.Architect: return "le plus d'éliminations par piège";
                case Award.Kamikaze: return "a explosé le plus souvent";
                case Award.Untouchable: return "le moins de cœurs perdus";
                case Award.Collector: return "le plus de potions bues";
                default: return "";
            }
        }

        // ================================================================ RPC

        [Rpc(SendTo.ClientsAndHost)]
        void RoundStartRpc(ulong holder, int round)
        {
            PlayerState.ById.TryGetValue(holder, out var h);
            HudUI.Banner($"MANCHE {round}", Color.white, 1.4f, 0.9f);
            Prop.ResetAll();
            if (h != null)
            {
                if (IsInfection) HudUI.Feed(h.IsMe ? "C'est TOI le patient zéro : contamine tout le monde !" : $"{h.Name} est le patient zéro : fuyez !", h.Color);
                else HudUI.Feed(h.IsMe ? "C'est TOI qui as la bombe !" : $"{h.Name} a la bombe !", h.Color);
            }
            AudioFx.Play(GameDatabase.I.sfx.whoosh, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ResultsRpc(ResultEntry[] results)
        {
            LastResults = results;
            ResultsReceived?.Invoke(results);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void AnnounceRpc(string message)
        {
            HudUI.Feed(message, Color.white);
        }
    }
}