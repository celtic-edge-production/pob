using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
#if PB_STEAM
using Steamworks;
#endif

namespace PirateBomb
{
    /// <summary>
    /// Starts the Steam API once for the whole game, runs its callbacks, and joins the lobby of a
    /// Steam invite: one accepted while the game runs, or the one the game was launched with
    /// ("+connect_lobby id" on the command line). Added to the NetBootstrap object at start-up.
    /// In the editor, steam_appid.txt (at the project root) must name the app (480 = Spacewar in dev).
    /// </summary>
    public class SteamBootstrap : MonoBehaviour
    {
        public static bool Initialized { get; private set; }

        /// <summary>Why Steam is not available, for the menu (null when it is).</summary>
        public static string Error { get; private set; }

        const string ConnectLobbyArgument = "+connect_lobby";

        /// <summary>The lobby id passed by Steam on the command line, if the game was launched from an invite.</summary>
        public static bool TryGetLaunchLobby(string[] args, out ulong lobbyId)
        {
            lobbyId = 0;
            if (args == null) return false;
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == ConnectLobbyArgument && ulong.TryParse(args[i + 1], out lobbyId) && lobbyId != 0)
                    return true;
            return false;
        }

#if PB_STEAM
        Callback<GameLobbyJoinRequested_t> _joinRequested;

        void Awake()
        {
            if (Initialized) return;
            try
            {
                if (!SteamAPI.Init())
                {
                    Error = Application.isEditor
                        ? "Steam non lancé, ou steam_appid.txt absent à la racine du projet."
                        : "Lance le jeu depuis Steam.";
                    return;
                }
            }
            catch (DllNotFoundException e)
            {
                Error = "Bibliothèque Steam introuvable.";
                Debug.LogWarning("[PirateBomb] Steam : " + e.Message);
                return;
            }

            Initialized = true;
            Error = null;
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);

            if (TryGetLaunchLobby(Environment.GetCommandLineArgs(), out ulong lobbyId))
                StartCoroutine(JoinWhenMenuIsReady(lobbyId));
        }

        void Update()
        {
            if (Initialized) SteamAPI.RunCallbacks();
        }

        void OnDestroy()
        {
            if (!Initialized) return;
            _joinRequested?.Dispose();
            SteamAPI.Shutdown();
            Initialized = false;
        }

        // Invite accepted from the Steam friends list while the game runs.
        void OnJoinRequested(GameLobbyJoinRequested_t invite)
        {
            var b = NetBootstrap.I;
            if (b != null) b.JoinFromExternal(b.Steam, invite.m_steamIDLobby.m_SteamID.ToString());
        }

        // Launched from an invite: wait for the menu (the network bootstrap is then set up), then join.
        IEnumerator JoinWhenMenuIsReady(ulong lobbyId)
        {
            while (SceneManager.GetActiveScene().name != NetBootstrap.MenuScene) yield return null;
            yield return null;
            var b = NetBootstrap.I;
            if (b != null) b.JoinFromExternal(b.Steam, lobbyId.ToString());
        }
#endif
    }
}
