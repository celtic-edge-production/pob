using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Réglages réseau communs : 60 ticks/s, interpolation courte et linéaire (moins de retard visuel
    /// sur les autres joueurs et la bombe), deltas non fiables (un paquet perdu ne bloque pas les suivants).
    /// </summary>
    public static class NetTuning
    {
        public const uint TickRate = 60;
        const float MaxInterpolation = 0.05f;

        public static void Apply(NetworkTransform nt)
        {
            if (nt == null) return;
            nt.Interpolate = true;
            nt.PositionInterpolationType = NetworkTransform.InterpolationTypes.Lerp;
            nt.RotationInterpolationType = NetworkTransform.InterpolationTypes.Lerp;
            nt.PositionMaxInterpolationTime = MaxInterpolation;
            nt.RotationMaxInterpolationTime = MaxInterpolation;
            nt.UseUnreliableDeltas = true;
        }

        /// <summary>Aller-retour (s) vers un client, mesuré par le transport (0 pour l'hôte et les bots).</summary>
        public static float RttSeconds(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.NetworkConfig.NetworkTransport == null) return 0f;
            if (nm.IsServer && clientId == NetworkManager.ServerClientId) return 0f;
            try { return nm.NetworkConfig.NetworkTransport.GetCurrentRtt(clientId) / 1000f; }
            catch { return 0.1f; }
        }

        /// <summary>
        /// How far in the past <paramref name="clientId"/> sees the other players, as the server records them:
        /// the trip from the server to that client plus the interpolation. 0 for the host and the bots.
        /// </summary>
        public static float ViewLagOf(ulong clientId)
        {
            float rtt = RttSeconds(clientId);
            if (rtt <= 0f) return 0f;
            return Mathf.Clamp(rtt * 0.5f + 1f / TickRate + MaxInterpolation * 0.5f, 0f, 0.3f);
        }

        /// <summary>Server: logs each judged contact (development builds), to tune the ranges with real latency.</summary>
        public static bool LogContacts => Debug.isDebugBuild;

        /// <summary>Retard d'affichage estimé, côté client, des objets simulés par le serveur.</summary>
        public static float ClientViewLag()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || !nm.IsConnectedClient) return 0f;
            float rtt = RttSeconds(NetworkManager.ServerClientId);
            return Mathf.Clamp(rtt * 0.5f + 1f / TickRate + MaxInterpolation * 0.5f, 0f, 0.15f);
        }
    }
}