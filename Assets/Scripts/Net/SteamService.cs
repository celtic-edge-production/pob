using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
#if PB_STEAM
using Netcode.Transports;
using Steamworks;
#endif

namespace PirateBomb
{
    /// <summary>
    /// Steam lobby with a room code, through Steamworks.NET and the SteamNetworkingSockets transport
    /// (Valve's relays: no port to open, nothing to pay). The host creates a lobby tagged with a short
    /// code; the others find it by that code, or join from a Steam invite. Same backend as the
    /// former PanicOnBoard, already tested there, behind the prototype's IOnlineService.
    /// Enabled when the transport package is installed (define PB_STEAM).
    /// </summary>
    public class SteamService : IOnlineService
    {
        public string DisplayName => "Steam";
        public string JoinInfo { get; private set; }

#if PB_STEAM
        const string RoomCodeKey = "RoomCode";
        const string GameKey = "game";
        const string GameValue = "piratebombparty";
        const int SteamTimeoutMs = 15000;

        // CallResults must stay referenced until Steam answers, or they are collected and never called.
        static readonly HashSet<object> PendingCalls = new HashSet<object>();

        CSteamID _lobby = CSteamID.Nil;
        SteamNetworkingSocketsTransport _transport;

        public bool IsAvailable => SteamBootstrap.Initialized;
        public string UnavailableReason => SteamBootstrap.Error ?? "Client Steam non lancé.";

        SteamNetworkingSocketsTransport Transport
        {
            get
            {
                if (_transport == null)
                {
                    var go = NetBootstrap.I.gameObject;
                    _transport = go.GetComponent<SteamNetworkingSocketsTransport>();
                    if (_transport == null) _transport = go.AddComponent<SteamNetworkingSocketsTransport>();
                }
                return _transport;
            }
        }

        public async Task HostAsync()
        {
            var b = NetBootstrap.I;
            var created = await Call<LobbyCreated_t>(
                SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, GameDatabase.Config.maxPlayers));
            if (created.m_eResult != EResult.k_EResultOK)
                throw new Exception("Création du salon Steam impossible (" + created.m_eResult + ").");

            _lobby = new CSteamID(created.m_ulSteamIDLobby);
            string code = RoomCode.Generate();
            SteamMatchmaking.SetLobbyData(_lobby, RoomCodeKey, code);
            SteamMatchmaking.SetLobbyData(_lobby, GameKey, GameValue);
            SteamMatchmaking.SetLobbyJoinable(_lobby, true);

            b.UseTransport(Transport);
            if (!b.Net.StartHost()) throw new Exception("Impossible de démarrer l'hôte Steam.");
            JoinInfo = code;
        }

        /// <param name="target">A room code typed by the player, or a lobby id from a Steam invite.</param>
        public async Task JoinAsync(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) throw new Exception("Entre un code de salon.");
            var b = NetBootstrap.I;

            CSteamID lobby = IsLobbyId(target, out ulong lobbyId)
                ? new CSteamID(lobbyId)
                : await FindLobbyByCode(RoomCode.Normalize(target));

            var entered = await Call<LobbyEnter_t>(SteamMatchmaking.JoinLobby(lobby));
            var response = (EChatRoomEnterResponse)entered.m_EChatRoomEnterResponse;
            if (response != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                throw new Exception(response == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull
                    ? "Salon complet."
                    : "Impossible de rejoindre le salon Steam (" + response + ").");

            _lobby = lobby;
            CSteamID host = SteamMatchmaking.GetLobbyOwner(lobby);
            Transport.ConnectToSteamID = host.m_SteamID;
            b.UseTransport(Transport);
            if (!b.Net.StartClient()) throw new Exception("Connexion Steam impossible.");
            JoinInfo = SteamMatchmaking.GetLobbyData(lobby, RoomCodeKey);
        }

        public void Leave()
        {
            if (_lobby.IsValid()) SteamMatchmaking.LeaveLobby(_lobby);
            _lobby = CSteamID.Nil;
            JoinInfo = null;
        }

        /// <summary>Steam's invite window, for the host or anyone in the lobby (also Shift+Tab).</summary>
        public void OpenInviteOverlay()
        {
            if (_lobby.IsValid()) SteamFriends.ActivateGameOverlayInviteDialog(_lobby);
        }

        static async Task<CSteamID> FindLobbyByCode(string code)
        {
            SteamMatchmaking.AddRequestLobbyListStringFilter(RoomCodeKey, code, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, GameValue, ELobbyComparison.k_ELobbyComparisonEqual);
            // Default search is limited to nearby regions: a friend abroad would never be found.
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            var list = await Call<LobbyMatchList_t>(SteamMatchmaking.RequestLobbyList());
            if (list.m_nLobbiesMatching == 0) throw new Exception("Aucun salon pour ce code.");
            return SteamMatchmaking.GetLobbyByIndex(0);
        }

        // A lobby id from an invite is a long number; a room code is 6 letters and digits.
        static bool IsLobbyId(string target, out ulong id)
        {
            id = 0;
            target = target.Trim();
            return target.Length > RoomCode.Length && ulong.TryParse(target, out id);
        }

        /// <summary>A Steam asynchronous call as a Task, answered on the main thread by SteamAPI.RunCallbacks.</summary>
        static async Task<T> Call<T>(SteamAPICall_t handle)
        {
            var answer = new TaskCompletionSource<T>();
            CallResult<T> callResult = null;
            callResult = CallResult<T>.Create((result, ioFailure) =>
            {
                PendingCalls.Remove(callResult);
                if (ioFailure) answer.TrySetException(new Exception("Steam ne répond pas (erreur réseau)."));
                else answer.TrySetResult(result);
            });
            PendingCalls.Add(callResult);
            callResult.Set(handle);

            var finished = await Task.WhenAny(answer.Task, Task.Delay(SteamTimeoutMs));
            if (finished != answer.Task)
            {
                PendingCalls.Remove(callResult);
                callResult.Dispose();
                throw new Exception("Steam ne répond pas.");
            }
            return await answer.Task;
        }
#else
        public bool IsAvailable => false;
        public string UnavailableReason => "Transport Steam non installé.";
        public Task HostAsync() => throw new NotSupportedException(UnavailableReason);
        public Task JoinAsync(string target) => throw new NotSupportedException(UnavailableReason);
        public void Leave() { }
        public void OpenInviteOverlay() { }
#endif
    }
}