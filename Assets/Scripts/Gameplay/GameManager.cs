using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    public enum GamePhase : byte { Lobby, Countdown, Playing, Explosion, Pick, Place, Results }

    /// <summary>End of game titles (bitmask in ResultEntry.awards).</summary>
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
    /// The game's state machine (server): Lobby → Countdown → Playing → Explosion → Pick from the crate →
    /// Place → next round… until a player drops to 0 points. Split in three files:
    /// <list type="bullet">
    /// <item>GameManager.cs: phases, players and bots joining and leaving, rounds, the classic bomb's explosion.</item>
    /// <item>GameManager.Infection.cs: the Infection mode (contacts, fuse, end of round, effects).</item>
    /// <item>GameManager.Results.cs: end of game results, ranks and titles.</item>
    /// </list>
    /// </summary>
    public partial class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        public readonly NetworkVariable<GamePhase> Phase = new NetworkVariable<GamePhase>(GamePhase.Lobby);
        public readonly NetworkVariable<double> PhaseEnd = new NetworkVariable<double>(0);
        public readonly NetworkVariable<int> Round = new NetworkVariable<int>(0);
        /// <summary>Level of the bots added (0 easy, 1 normal, 2 hard), set by the host.</summary>
        public readonly NetworkVariable<byte> BotLevel = new NetworkVariable<byte>(1);
        /// <summary>Game mode chosen by the host in the lobby.</summary>
        public readonly NetworkVariable<GameMode> Mode = new NetworkVariable<GameMode>(GameMode.Classic);
        /// <summary>Infection mode: when every bomb explodes (0 = fuse not lit yet).</summary>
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

            if (LobbyMemory.Any)
            {
                Mode.Value = LobbyMemory.Mode;
                BotLevel.Value = LobbyMemory.BotLevel;
            }
            foreach (var id in NetworkManager.ConnectedClientsIds) ServerSpawnPlayer(id);
            foreach (var bot in LobbyMemory.Bots) ServerSpawnBot(bot.name, bot.slot, bot.level, bot.skin, bot.variant);
            foreach (var g in LobbyMemory.Guests) ServerSpawnGuest(g.seat, g.slot, g.skin, g.variant);
            LobbyMemory.Clear();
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

        // ================================================================ Players

        void ServerSpawnPlayer(ulong clientId)
        {
            if (!IsServer || (PlayerState.ById.TryGetValue(clientId, out var known) && known != null)) return;
            if (NetworkManager.ConnectedClients.TryGetValue(clientId, out var cc) && cc.PlayerObject != null) return;
            int slot = LobbyMemory.SlotOf(clientId);
            if (slot < 0) slot = FreeSlot();
            Vector2 pos = ArenaMap.Instance.SpawnPosition(slot);
            var go = Instantiate(GameDatabase.I.playerPrefab, pos, Quaternion.identity);
            var state = go.GetComponent<PlayerState>();
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            // NetworkVariables written once the object is spawned (otherwise Netcode warns)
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
            var used = new HashSet<string>(Players.Select(p => p.Name));
            var free = BotNames.Where(n => !used.Contains(n + " (bot)")).ToList();
            string name = (free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : "Matelot") + " (bot)";
            ServerSpawnBot(name, FreeSlot(), BotLevel.Value);
            AnnounceRpc($"{name} monte à bord ({BotBrain.LevelNames[BotLevel.Value]}).");
        }

        /// <param name="skin">-1: at random, like <paramref name="variant"/>.</param>
        void ServerSpawnBot(string name, int slot, byte level, int skin = -1, int variant = -1)
        {
            var go = Instantiate(GameDatabase.I.playerPrefab, ArenaMap.Instance.SpawnPosition(slot), Quaternion.identity);
            var brain = go.AddComponent<BotBrain>();
            brain.Level = level;
            PlayerState.PendingBotId = ++_nextBotId;
            PlayerState.PendingBotName = name;
            var state = go.GetComponent<PlayerState>();
            try { go.GetComponent<NetworkObject>().Spawn(true); }
            finally { PlayerState.PendingBotId = 0; PlayerState.PendingBotName = null; }
            state.Slot.Value = slot;
            state.Score.Value = C.startScore;
            state.Hearts.Value = C.startHearts;
            state.BotLevel.Value = level;
            if (skin >= 0) state.Skin.Value = skin;
            if (variant >= 0) state.Variant.Value = variant;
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

        // ================================================================ Guests of a local game (see Couch)

        /// <summary>Player 2, 3 or 4 sits down (<paramref name="seat"/> 1 to 3). False if there is no room left.</summary>
        public bool ServerAddGuest(int seat)
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby) return false;
            // people come before bots
            if (Players.Count() >= C.maxPlayers) ServerRemoveBot();
            if (Players.Count() >= C.maxPlayers) { AnnounceRpc("Salon complet."); return false; }
            // a character nobody has yet
            var used = new HashSet<int>(Players.Where(p => !p.IsBot).Select(p => p.Skin.Value));
            int count = GameDatabase.I.skins.Length, skin = seat % count;
            for (int i = 0; i < count && used.Contains(skin); i++) skin = (skin + 1) % count;
            ServerSpawnGuest(seat, FreeSlot(), skin, 0);
            return true;
        }

        void ServerSpawnGuest(int seat, int slot, int skin, int variant)
        {
            var go = Instantiate(GameDatabase.I.playerPrefab, ArenaMap.Instance.SpawnPosition(slot), Quaternion.identity);
            PlayerState.PendingBotId = Couch.GuestId(seat);
            PlayerState.PendingBotName = "Joueur " + (seat + 1);
            var state = go.GetComponent<PlayerState>();
            try { go.GetComponent<NetworkObject>().Spawn(true); }
            finally { PlayerState.PendingBotId = 0; PlayerState.PendingBotName = null; }
            state.Slot.Value = slot;
            state.Score.Value = C.startScore;
            state.Hearts.Value = C.startHearts;
            state.Skin.Value = skin;
            state.Variant.Value = variant;
        }

        public bool ServerRemoveGuest(int seat)
        {
            if (!IsServer || Phase.Value != GamePhase.Lobby || !PlayerState.ById.TryGetValue(Couch.GuestId(seat), out var guest) || guest == null) return false;
            Bomb.Instance?.ServerOnPlayerLeft(guest.PlayerId);
            _build?.ServerOnPlayerLeft(guest.PlayerId);
            AnnounceRpc($"{guest.Name} quitte le navire.");
            guest.NetworkObject.Despawn(true);
            return true;
        }

        /// <summary>Next bot level (applied to the bots already there too).</summary>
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
            // NGO destroys the player object; check there are still enough players (bots included)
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
            if (!IsServer || Phase.Value != GamePhase.Lobby || (NetBootstrap.I != null && NetBootstrap.I.ChangingMap)) return;
            if (Couch.Missing != null)
            {
                AnnounceRpc($"{Couch.Missing.Player?.Name ?? "Joueur 1"} doit appuyer sur Espace ou A.");
                return;
            }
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

            // first holder: at random, avoiding the last victim if possible
            var pool = ContactRules.HolderCandidates(players.Select(p => p.PlayerId).ToList(), _lastVictim, C.excludeLastVictim);
            var holder = PlayerState.ById[pool[UnityEngine.Random.Range(0, pool.Count)]];
            if (IsInfection)
            {
                Bomb.Instance.ServerHide();
                holder.Infected.Value = true; // patient zero
            }
            else Bomb.Instance.ServerPrepare(holder.PlayerId);
            // grouped start (same spawn point): the others get time to scatter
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
            // Explosion phase first: a score at 0 waits for the end of the cinematic
            SetPhase(GamePhase.Explosion, C.explosionCinematic);
            if (PlayerState.ById.TryGetValue(victim, out var v) && v != null)
            {
                v.Dead.Value = true;
                v.Stats.bombDeaths++;
                v.ServerAddScore(-C.bombDeathPenalty);
                Coin.ServerDropFrom(v, pos);
            }
            // blast: whoever stood next to the holder pays too
            if (C.explosionSplashPenalty > 0)
            {
                var hit = new List<string>();
                foreach (var p in Players.ToList())
                {
                    if (p.PlayerId == victim || p.Dead.Value) continue;
                    if (!BlastRules.Splashed(Vector2.Distance(p.BodyCenter, pos), C.explosionRadius, C.explosionSplashPenalty)) continue;
                    p.ServerAddScore(-C.explosionSplashPenalty);
                    hit.Add(p.Name);
                }
                if (hit.Count > 0) AnnounceRpc($"Pris dans le souffle (-{C.explosionSplashPenalty}) : {string.Join(", ", hit)}");
            }
            Coin.ServerRoundEnd(); // survivors cash in their coins
        }

        /// <summary>Called on every score change: the game ends as soon as a player reaches 0.</summary>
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
                        bool over = _gameOverPending || ScoreRules.IsGameOver(Players.Select(p => p.Score.Value));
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

        // ================================================================ Effects (every peer)

        [Rpc(SendTo.ClientsAndHost)]
        void RoundStartRpc(ulong holder, int round)
        {
            PlayerState.ById.TryGetValue(holder, out var h);
            HudUI.Banner($"MANCHE {round}", Color.white, 1.4f, 0.9f);
            Prop.ResetAll();
            if (h != null)
            {
                if (IsInfection) HudUI.Feed(h.IsYou ? "C'est TOI le patient zéro : contamine tout le monde !" : $"{h.Name} est le patient zéro : fuyez !", h.Color);
                else HudUI.Feed(h.IsYou ? "C'est TOI qui as la bombe !" : $"{h.Name} a la bombe !", h.Color);
            }
            AudioFx.Play(GameDatabase.I.sfx.whoosh, 0.8f);
        }

        /// <summary>The room is moving: every screen goes dark until its player is on the new map.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        public void MapChangingRpc(byte map)
        {
            LoadingCurtain.Close("Cap sur " + NetBootstrap.Maps[Mathf.Min(map, NetBootstrap.Maps.Length - 1)].name, "Tout le salon suit, le code ne change pas");
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void MapChangeFailedRpc()
        {
            LoadingCurtain.Open();
            HudUI.Feed("Changement de carte impossible, réessaie.", Color.white);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void AnnounceRpc(string message)
        {
            HudUI.Feed(message, Color.white);
        }
    }
}
