using Unity.Netcode;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// Hitstop et ralenti, purement locaux (le temps réseau n'est pas affecté).
    /// Time.timeScale slows the whole machine: on a host, that is the simulation everyone plays on
    /// (bomb physics, bots, server checks). So a host with remote players never freezes time for a
    /// hitstop, which happens mid-round; the camera shake and punch called alongside still play.
    /// The slow motion is kept: it only follows an explosion, when the round is already over.
    /// </summary>
    public class TimeFx : MonoBehaviour
    {
        static TimeFx _instance;
        float _stopUntil;
        float _slowUntil;
        float _slowScale = 1f;
        bool _wasStopping;

        static TimeFx Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[TimeFx]");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<TimeFx>();
                }
                return _instance;
            }
        }

        public static void Hitstop(float duration)
        {
            if (SimulatesForOthers) return;
            var i = Instance;
            i._stopUntil = Mathf.Max(i._stopUntil, Time.unscaledTime + duration);
        }

        public static void SlowMo(float scale, float duration)
        {
            var i = Instance;
            i._slowScale = scale;
            i._slowUntil = Time.unscaledTime + duration;
        }

        /// <summary>This machine is the host and other players' game runs on it.</summary>
        static bool SimulatesForOthers
        {
            get
            {
                var nm = NetworkManager.Singleton;
                return nm != null && nm.IsListening && nm.IsServer && nm.ConnectedClientsIds.Count > 1;
            }
        }

        public static void ResetTime()
        {
            if (_instance == null) return;
            _instance._stopUntil = 0;
            _instance._slowUntil = 0;
            Time.timeScale = 1f;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float target = 1f;
            if (now < _slowUntil) target = _slowScale;
            if (now < _stopUntil) target = 0.03f;
            // hitstop : retour sec ; ralenti : retour progressif
            bool stopping = now < _stopUntil;
            if (stopping || target < Time.timeScale || _wasStopping) Time.timeScale = target;
            else Time.timeScale = Mathf.MoveTowards(Time.timeScale, target, Time.unscaledDeltaTime * 3f);
            _wasStopping = stopping;
        }
    }
}