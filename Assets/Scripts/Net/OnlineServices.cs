using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PirateBomb
{
    /// <summary>A way to connect (direct IP, Unity Relay, Steam...).</summary>
    public interface IOnlineService
    {
        string DisplayName { get; }
        bool IsAvailable { get; }
        string UnavailableReason { get; }
        /// <summary>Code / address to give to the other players.</summary>
        string JoinInfo { get; }
        Task HostAsync();
        Task JoinAsync(string target);
        void Leave();
    }

    /// <summary>
    /// Local game: everyone in front of this screen (<see cref="Couch"/>). The game still runs on Netcode, with a transport that opens no
    /// connection at all: no Internet, no port, no firewall question, and nobody can join from elsewhere.
    /// </summary>
    public class LocalService : IOnlineService
    {
        public string DisplayName => "Partie locale";
        public bool IsAvailable => true;
        public string UnavailableReason => "";
        public string JoinInfo => null;

        public Task HostAsync()
        {
            var b = NetBootstrap.I;
            if (!b.TryGetComponent(out SinglePlayerTransport transport)) transport = b.gameObject.AddComponent<SinglePlayerTransport>();
            b.UseTransport(transport);
            Couch.Begin(MenuFocus.UsingGamepad ? Gamepad.current : null);
            if (!b.Net.StartHost()) throw new Exception("Impossible de démarrer la partie locale : voir la console.");
            return Task.CompletedTask;
        }

        public Task JoinAsync(string target) => throw new Exception("Une partie locale ne se rejoint pas.");

        public void Leave() { }
    }

    /// <summary>Connexion IP directe (LAN, tests locaux, Multiplayer Play Mode).</summary>
    public class DirectIpService : IOnlineService
    {
        public const ushort DefaultPort = 7777;
        public string DisplayName => "LAN / IP";
        public bool IsAvailable => true;
        public string UnavailableReason => "";
        public string JoinInfo { get; private set; }

        public Task HostAsync()
        {
            var b = NetBootstrap.I;
            b.UseTransport(b.Utp);
            b.Utp.SetConnectionData("127.0.0.1", DefaultPort, "0.0.0.0");
            if (!b.Net.StartHost()) throw new Exception("Impossible de démarrer l'hôte : voir la console (port " + DefaultPort + " occupé, ou Burst à recharger en redémarrant Unity).");
            JoinInfo = LocalIPv4() + ":" + DefaultPort;
            return Task.CompletedTask;
        }

        public Task JoinAsync(string target)
        {
            var b = NetBootstrap.I;
            string ip = string.IsNullOrWhiteSpace(target) ? "127.0.0.1" : target.Trim();
            ushort port = DefaultPort;
            int colon = ip.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(ip.Substring(colon + 1), out ushort p)) { port = p; ip = ip.Substring(0, colon); }
            if (ip == "localhost") ip = "127.0.0.1";
            b.UseTransport(b.Utp);
            b.Utp.SetConnectionData(ip, port);
            if (!b.Net.StartClient()) throw new Exception("Impossible de lancer le client.");
            JoinInfo = ip + ":" + port;
            return Task.CompletedTask;
        }

        public void Leave() { }

        public static string LocalIPv4()
        {
            try
            {
                foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch (Exception) { /* no network: fall back to localhost */ }
            return "127.0.0.1";
        }
    }
}
