using System;
using System.Text;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PirateBomb
{
    /// <summary>
    /// Persistant (scène Bootstrap) : porte le NetworkManager, enregistre les prefabs réseau,
    /// gère hôte / client / départ et l'approbation des connexions.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class NetBootstrap : MonoBehaviour
    {
        public const string BootstrapScene = "Bootstrap", MenuScene = "Menu", GameScene = "Game";

        /// <summary>Cartes jouables (une scène chacune, générées par le setup).</summary>
        public static readonly (string scene, string name, string desc)[] Maps =
        {
            ("Game", "Le Navire", "L'arène classique : tout est ouvert, chacun son point de départ."),
            ("Game_Fort", "La Forteresse", "Grande carte : départ commun, salles fermées à ouvrir à la bombe de démolition."),
            ("Game_Isles", "L'Archipel", "Deux îles face à face, la moitié des joueurs sur chacune. L'eau tue ; la bombe qui y tombe revient à son propriétaire."),
        };

        public static int SelectedMap
        {
            get => Mathf.Clamp(Profile.Data.map, 0, Maps.Length - 1);
            set { Profile.Data.map = (value % Maps.Length + Maps.Length) % Maps.Length; Profile.Save(); }
        }

        public static bool IsGameScene(string scene)
        {
            foreach (var m in Maps) if (m.scene == scene) return true;
            return false;
        }

        public static NetBootstrap I { get; private set; }

        public NetworkManager Net { get; private set; }
        public UnityTransport Utp { get; private set; }
        public IOnlineService Active { get; private set; }
        public string JoinInfo => Active?.JoinInfo;
        /// <summary>Message affiché par le menu au retour (déconnexion, erreur).</summary>
        public string PendingMessage;

        public readonly DirectIpService Direct = new DirectIpService();
        public readonly RelayService Relay = new RelayService();
        public readonly SteamService Steam = new SteamService();

        const int OnlineSteam = 0, OnlineRelay = 1;

        /// <summary>
        /// The online service of the menu's room code: the player's choice (a tester without Steam uses Relay,
        /// and so must the host), else Steam when it runs, else Relay. Host and guests must use the same one.
        /// TODO(release): Relay in the editor only (see RelayService), and no choice left.
        /// </summary>
        public IOnlineService Online
        {
            get
            {
                int choice = Profile.Data.onlineService;
                if (choice == OnlineRelay && Relay.IsAvailable) return Relay;
                if (choice == OnlineSteam && Steam.IsAvailable) return Steam;
                return Steam.IsAvailable || !Relay.IsAvailable ? (IOnlineService)Steam : Relay;
            }
        }

        public void ChooseOnline(IOnlineService service)
        {
            Profile.Data.onlineService = service == Relay ? OnlineRelay : OnlineSteam;
            Profile.Save();
        }

        bool _leaving;
        static bool _prefabsRegistered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureBootstrapped()
        {
            // Play lancé depuis Menu ou Game dans l'éditeur : on repasse par Bootstrap.
            if (I == null && FindAnyObjectByType<NetBootstrap>() == null && SceneManager.GetActiveScene().name != BootstrapScene)
                SceneManager.LoadScene(BootstrapScene);
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            gameObject.AddComponent<SteamBootstrap>(); // before any online call: starts the Steam API
            Net = GetComponent<NetworkManager>();
            Utp = GetComponent<UnityTransport>();
            Configure();
        }

        void Start()
        {
            if (SceneManager.GetActiveScene().name == BootstrapScene) SceneManager.LoadScene(MenuScene);
        }

        void Configure()
        {
            var db = GameDatabase.I;
            var cfg = Net.NetworkConfig;
            cfg.PlayerPrefab = null;
            cfg.ConnectionApproval = true;
            cfg.EnableSceneManagement = true;
            cfg.TickRate = NetTuning.TickRate;
            if (cfg.NetworkTransport == null) cfg.NetworkTransport = Utp;

            if (!_prefabsRegistered)
            {
                _prefabsRegistered = true;
                Register(db.gameManagerPrefab);
                Register(db.playerPrefab);
                Register(db.bombPrefab);
                foreach (var item in db.items)
                    if (item != null) Register(item.prefab);
            }

            Net.ConnectionApprovalCallback = Approve;
            Net.OnClientDisconnectCallback += OnClientDisconnect;
            Net.OnServerStarted += OnServerStarted;
            Net.OnTransportFailure += () => Leave("Erreur de transport réseau.");
        }

        void Register(GameObject prefab)
        {
            if (prefab == null) return;
            var prefabs = Net.NetworkConfig.Prefabs;
            // déjà présent (liste générée automatiquement par Netcode ou ajout précédent) : on ne double pas
            foreach (var p in prefabs.Prefabs)
                if (p.Prefab == prefab) return;
            foreach (var list in prefabs.NetworkPrefabsLists)
            {
                if (list == null) continue;
                foreach (var p in list.PrefabList)
                    if (p.Prefab == prefab) return;
            }
            Net.AddNetworkPrefab(prefab);
        }

        public void UseTransport(NetworkTransport t) => Net.NetworkConfig.NetworkTransport = t;

        static byte[] Payload() => Encoding.UTF8.GetBytes(Application.version);

        // ---------------------------------------------------------------- Hôte / client

        public async Task<string> Host(IOnlineService service)
        {
            if (Net.IsListening) return "Déjà connecté.";
            if (!service.IsAvailable) return service.UnavailableReason;
            Active = service;
            Net.NetworkConfig.ConnectionData = Payload();
            try
            {
                await service.HostAsync();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ShutdownSilently();
                return Friendly(e);
            }
            if (!Net.IsServer) { ShutdownSilently(); return "L'hôte n'a pas démarré."; }
            Net.SceneManager.LoadScene(Maps[SelectedMap].scene, LoadSceneMode.Single);
            return null;
        }

        public async Task<string> Join(IOnlineService service, string target)
        {
            if (Net.IsListening) return "Déjà connecté.";
            if (!service.IsAvailable) return service.UnavailableReason;
            Active = service;
            Net.NetworkConfig.ConnectionData = Payload();
            try
            {
                await service.JoinAsync(target);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ShutdownSilently();
                return Friendly(e);
            }
            return null;
        }

        /// <summary>Invitation reçue hors menu (ex. Steam) : on quitte la partie en cours puis on rejoint.</summary>
        public async void JoinFromExternal(IOnlineService service, string target)
        {
            if (Net.IsListening) ShutdownSilently();
            string err = await Join(service, target);
            if (err != null) Leave(err);
        }

        static string Friendly(Exception e)
        {
            string m = e.Message ?? "Erreur inconnue";
            if (m.Contains("not found") || m.Contains("NotFound")) return "Salon introuvable (code expiré ?)";
            if (m.Contains("project") && m.Contains("link")) return "Projet non lié à Unity Cloud (Project Settings > Services).";
            return m.Length > 140 ? m.Substring(0, 140) + "..." : m;
        }

        void ShutdownSilently()
        {
            _leaving = true;
            Active?.Leave();
            Active = null;
            if (Net.IsListening) Net.Shutdown();
            _leaving = false;
        }

        /// <summary>Quitte la session et revient au menu (avec un message optionnel).</summary>
        public void Leave(string message = null)
        {
            if (_leaving) return;
            _leaving = true;
            PendingMessage = message;
            Active?.Leave();
            Active = null;
            if (Net.IsListening) Net.Shutdown();
            TimeFx.ResetTime();
            AudioFx.MusicPitch(1f);
            SceneManager.LoadScene(MenuScene);
            _leaving = false;
        }

        // ---------------------------------------------------------------- Callbacks

        void OnServerStarted()
        {
            Net.SceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
        }

        void OnLoadEventCompleted(string sceneName, LoadSceneMode mode, System.Collections.Generic.List<ulong> completed, System.Collections.Generic.List<ulong> timedOut)
        {
            if (!Net.IsServer || !IsGameScene(sceneName) || GameManager.Instance != null) return;
            var go = Instantiate(GameDatabase.I.gameManagerPrefab);
            go.GetComponent<NetworkObject>().Spawn(true);
        }

        void OnClientDisconnect(ulong clientId)
        {
            if (_leaving) return;
            // Côté client : c'est nous qui avons été déconnectés (hôte parti, refus, timeout).
            if (!Net.IsServer)
            {
                string reason = Net.DisconnectReason;
                Leave(string.IsNullOrEmpty(reason) ? "Connexion à l'hôte perdue." : reason);
            }
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            response.Pending = false;
            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }
            string version = request.Payload != null ? Encoding.UTF8.GetString(request.Payload) : "";
            if (version != Application.version)
            {
                response.Approved = false;
                response.Reason = $"Version différente (hôte {Application.version}, toi {version}).";
                return;
            }
            var gm = GameManager.Instance;
            if (gm != null && gm.Phase.Value != GamePhase.Lobby)
            {
                response.Approved = false;
                response.Reason = "Partie en cours : réessaie à la fin de la partie.";
                return;
            }
            if (Net.ConnectedClientsIds.Count + (gm != null ? gm.BotCount : 0) >= GameDatabase.Config.maxPlayers)
            {
                response.Approved = false;
                response.Reason = "Salon complet.";
                return;
            }
            response.Approved = true;
        }
    }
}