using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Common network settings: 60 ticks/s, short linear interpolation (less visual delay
    /// on the other players and the bomb), unreliable deltas (a lost packet does not hold up the next ones).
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

        /// <summary>Round trip (s) to a client, measured by the transport (0 for the host and the bots).</summary>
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

        /// <summary>Estimated display delay, on a client, of the objects the server simulates.</summary>
        public static float ClientViewLag()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || !nm.IsConnectedClient) return 0f;
            float rtt = RttSeconds(NetworkManager.ServerClientId);
            return Mathf.Clamp(rtt * 0.5f + 1f / TickRate + MaxInterpolation * 0.5f, 0f, 0.15f);
        }
    }
}