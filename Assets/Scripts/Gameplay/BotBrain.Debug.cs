using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// What the debug view of the bots reads (Editor/BotDebugView.cs): mode, target, path, the edge being
    /// followed, and the last events (stuck, detour, new plan). Read only: nothing here changes what the bot does.
    /// The events are recorded in the editor only; in a build the <see cref="Note"/> calls are removed.
    /// </summary>
    public partial class BotBrain
    {
        public struct DebugEvent
        {
            public float time;
            public string text;
        }

        public string DebugMode => _mode.ToString();
        public PlayerState DebugTarget => _target ?? _threat;
        public int DebugGoal => _goal;
        public int DebugStartNode => _startNode;
        public int DebugPathIndex => _pathIdx;
        public IReadOnlyList<BotNav.Step> DebugPath => _path;
        public int DebugEdgeFrom => _curFrom;
        public int DebugEdgeTo => _curTo;
        public bool DebugWandering => Time.time < _randomUntil;
        public PlayerState DebugMe => _me;

#if UNITY_EDITOR
        const int MaxEvents = 6;
        readonly Queue<DebugEvent> _events = new Queue<DebugEvent>();
        string _lastNote;
        float _lastNoteAt;
        public IEnumerable<DebugEvent> DebugEvents => _events;
#else
        public IEnumerable<DebugEvent> DebugEvents => System.Array.Empty<DebugEvent>();
#endif

        [Conditional("UNITY_EDITOR")]
        void Note(string text)
        {
#if UNITY_EDITOR
            if (text == _lastNote && Time.time - _lastNoteAt < 1f) return; // same thing again and again: once is enough
            _lastNote = text;
            _lastNoteAt = Time.time;
            _events.Enqueue(new DebugEvent { time = Time.time, text = text });
            while (_events.Count > MaxEvents) _events.Dequeue();
            if (BotDebugLog) UnityEngine.Debug.Log($"[PanicOnBoard] Bot {(_me != null ? _me.Name : name)} : {text}", this);
#endif
        }

        /// <summary>Editor: also write the bots' events to the console (set by the debug view's menu).</summary>
        public static bool BotDebugLog;

        static string Cell(int node) => node >= 0 && BotNav.Width > 0 ? BotNav.CellOf(node).ToString() : "-";
    }
}
