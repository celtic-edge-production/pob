using System;
using System.Threading.Tasks;
using UnityEngine;
#if PB_STEAM
using Netcode.Transports.Facepunch;
using Steamworks;
using Steamworks.Data;
#endif

namespace PirateBomb
{
    /// <summary>
    /// Salon Steam (amis + invitations) via le transport Facepunch de la communauté Netcode.
    /// S'active automatiquement quand le package com.community.netcode.transport.facepunch est installé.
    /// En dev, l'AppID 480 (Spacewar) fonctionne avec le client Steam ouvert.
    /// </summary>
    public class SteamService : IOnlineService
    {
        public string DisplayName => "Steam (amis)";
        public string JoinInfo { get; private set; }

#if PB_STEAM
        FacepunchTransport _transport;
        Lobby? _lobby;
        bool _callbacks;

        FacepunchTransport Transport
        {
            get
            {
                if (_transport == null)
                {
                    var go = NetBootstrap.I.gameObject;
                    _transport = go.GetComponent<FacepunchTransport>();
                    if (_transport == null) _transport = go.AddComponent<FacepunchTransport>();
                }
                if (!_callbacks)
                {
                    _callbacks = true;
                    SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
                }
                return _transport;
            }
        }

        public bool IsAvailable
        {
            get
            {
                try { return Transport != null && SteamClient.IsValid; }
                catch (Exception) { return false; }
            }
        }

        public string UnavailableReason => "Client Steam non lancé";

        public async Task HostAsync()
        {
            var t = Transport;
            Lobby? lobby = await SteamMatchmaking.CreateLobbyAsync(GameDatabase.Config.maxPlayers);
            if (!lobby.HasValue) throw new Exception("Création du lobby Steam impossible.");
            _lobby = lobby;
            lobby.Value.SetFriendsOnly();
            lobby.Value.SetJoinable(true);
            lobby.Value.SetData("game", "piratebombparty");
            NetBootstrap.I.UseTransport(t);
            if (!NetBootstrap.I.Net.StartHost()) throw new Exception("Impossible de démarrer l'hôte Steam.");
            JoinInfo = "Invite tes amis : Maj+Tab";
            SteamFriends.OpenGameInviteOverlay(lobby.Value.Id);
        }

        public async Task JoinAsync(string lobbyId)
        {
            var t = Transport;
            if (!ulong.TryParse(lobbyId, out ulong id)) throw new Exception("Identifiant de lobby invalide.");
            Lobby? lobby = await SteamMatchmaking.JoinLobbyAsync(id);
            if (!lobby.HasValue) throw new Exception("Lobby Steam introuvable.");
            _lobby = lobby;
            t.targetSteamId = lobby.Value.Owner.Id;
            NetBootstrap.I.UseTransport(t);
            if (!NetBootstrap.I.Net.StartClient()) throw new Exception("Connexion Steam impossible.");
            JoinInfo = "Steam";
        }

        void OnJoinRequested(Lobby lobby, SteamId friend)
        {
            NetBootstrap.I.JoinFromExternal(this, lobby.Id.Value.ToString());
        }

        public void Leave()
        {
            if (_lobby.HasValue) _lobby.Value.Leave();
            _lobby = null;
        }
#else
        public bool IsAvailable => false;
        public string UnavailableReason => "Transport Steam non installé";
        public Task HostAsync() => throw new NotSupportedException(UnavailableReason);
        public Task JoinAsync(string target) => throw new NotSupportedException(UnavailableReason);
        public void Leave() { }
#endif
    }
}
