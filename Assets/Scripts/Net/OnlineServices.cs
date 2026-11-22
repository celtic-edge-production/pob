using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>Abstraction d'un moyen de connexion (IP directe, Unity Relay, Steam...).</summary>
    public interface IOnlineService
    {
        string DisplayName { get; }
        bool IsAvailable { get; }
        string UnavailableReason { get; }
        /// <summary>Code / adresse à communiquer aux autres joueurs.</summary>
        string JoinInfo { get; }
        Task HostAsync();
        Task JoinAsync(string target);
        void Leave();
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
            catch (Exception) { /* pas de réseau : on retombe sur localhost */ }
            return "127.0.0.1";
        }
    }
}
