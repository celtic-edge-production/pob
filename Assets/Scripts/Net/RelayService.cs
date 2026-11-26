using System;
using System.Threading.Tasks;
using UnityEngine;
#if PB_UGS
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
#endif

namespace PirateBomb
{
    /// <summary>
    /// Salon en ligne via Unity Multiplayer Services (Relay + code de session).
    /// Nécessite de lier le projet à un projet Unity Cloud (Edit > Project Settings > Services).
    /// Fallback when Steam is not running, in the editor and in builds for now.
    /// TODO(release): editor only (#if PB_UGS && UNITY_EDITOR, and a "réservé à l'éditeur" reason in
    /// builds): the released game goes online through Steam, and Relay costs beyond its free tier.
    /// </summary>
    public class RelayService : IOnlineService
    {
        public string DisplayName => "Unity Relay";
        public string JoinInfo { get; private set; }

#if PB_UGS
        ISession _session;

        public bool IsAvailable => true;
        public string UnavailableReason => "";

        static async Task EnsureSignedIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // Profil unique par instance : indispensable pour tester plusieurs joueurs sur un même PC
                var options = new InitializationOptions();
                options.SetProfile("p" + UnityEngine.Random.Range(0, 99999999));
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        public async Task HostAsync()
        {
            await EnsureSignedIn();
            var b = NetBootstrap.I;
            b.UseTransport(b.Utp);
            var options = new SessionOptions
            {
                MaxPlayers = GameDatabase.Config.maxPlayers,
                IsPrivate = true
            }.WithRelayNetwork();
            _session = await MultiplayerService.Instance.CreateSessionAsync(options);
            JoinInfo = _session.Code;
            // Le package démarre normalement l'hôte lui-même ; filet de sécurité sinon.
            if (!b.Net.IsListening && !b.Net.StartHost()) throw new Exception("Impossible de démarrer l'hôte Relay.");
        }

        public async Task JoinAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) throw new Exception("Entre un code de salon.");
            await EnsureSignedIn();
            var b = NetBootstrap.I;
            b.UseTransport(b.Utp);
            _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            JoinInfo = _session.Code;
        }

        public void Leave()
        {
            if (_session == null) return;
            var s = _session;
            _session = null;
            try { _ = s.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("[PirateBomb] LeaveAsync : " + e.Message); }
        }
#else
        public bool IsAvailable => false;
        public string UnavailableReason => "Package com.unity.services.multiplayer manquant";
        public Task HostAsync() => throw new NotSupportedException(UnavailableReason);
        public Task JoinAsync(string code) => throw new NotSupportedException(UnavailableReason);
        public void Leave() { }
#endif
    }
}