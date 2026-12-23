using Unity.Netcode;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Hitstop and slow motion, purely local (network time is not affected).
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
        bool _frozen;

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

        /// <summary>Stops the simulation for the pause of a local game (see <see cref="Couch.Freeze"/>).</summary>
        public static void Freeze(bool on)
        {
            if (!on && _instance == null) return;
            Instance._frozen = on;
            if (on) Time.timeScale = 0f;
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
            _instance._frozen = false;
            Time.timeScale = 1f;
        }

        void Update()
        {
            if (_frozen) { Time.timeScale = 0f; return; }
            float now = Time.unscaledTime;
            float target = 1f;
            if (now < _slowUntil) target = _slowScale;
            if (now < _stopUntil) target = 0.03f;
            // hitstop: snaps back; slow motion: eases back
            bool stopping = now < _stopUntil;
            if (stopping || target < Time.timeScale || _wasStopping) Time.timeScale = target;
            else Time.timeScale = Mathf.MoveTowards(Time.timeScale, target, Time.unscaledDeltaTime * 3f);
            _wasStopping = stopping;
        }
    }
}