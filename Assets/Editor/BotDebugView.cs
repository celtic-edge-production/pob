using UnityEditor;
using UnityEngine;

namespace PanicOnBoard.EditorTools
{
    /// <summary>
    /// Debug view of the bots, drawn as gizmos in Play mode (Scene view, and Game view with its Gizmos button on).
    /// Shows the navigation graph (nodes tinted by danger, edges by kind of move, penalized edges in red) and, for
    /// every bot, its path, the edge it is following, its goal, its mode and its last events (stuck, detour...).
    /// Editor only and read only: it changes nothing in the game. Menu Panic on Board > Debug bots.
    /// </summary>
    static class BotDebugView
    {
        const string Root = "Panic on Board/Debug bots/";
        const string PathsKey = "PB.BotDebug.Paths", NodesKey = "PB.BotDebug.Nodes", EdgesKey = "PB.BotDebug.Edges", LogKey = "PB.BotDebug.Log";

        static bool Paths => EditorPrefs.GetBool(PathsKey, false);
        static bool Nodes => EditorPrefs.GetBool(NodesKey, false);
        static bool Edges => EditorPrefs.GetBool(EdgesKey, false);

        [MenuItem(Root + "Chemins et état des bots")] static void TogglePaths() => Toggle(PathsKey);
        [MenuItem(Root + "Chemins et état des bots", true)] static bool CheckPaths() => Check(PathsKey, Root + "Chemins et état des bots");
        [MenuItem(Root + "Graphe : cases où l'on tient debout")] static void ToggleNodes() => Toggle(NodesKey);
        [MenuItem(Root + "Graphe : cases où l'on tient debout", true)] static bool CheckNodes() => Check(NodesKey, Root + "Graphe : cases où l'on tient debout");
        [MenuItem(Root + "Graphe : tous les mouvements (lourd)")] static void ToggleEdges() => Toggle(EdgesKey);
        [MenuItem(Root + "Graphe : tous les mouvements (lourd)", true)] static bool CheckEdges() => Check(EdgesKey, Root + "Graphe : tous les mouvements (lourd)");
        [MenuItem(Root + "Événements dans la console")] static void ToggleLog() { Toggle(LogKey); BotBrain.BotDebugLog = EditorPrefs.GetBool(LogKey, false); }
        [MenuItem(Root + "Événements dans la console", true)] static bool CheckLog() { BotBrain.BotDebugLog = EditorPrefs.GetBool(LogKey, false); return Check(LogKey, Root + "Événements dans la console"); }

        [InitializeOnLoadMethod]
        static void Init() => BotBrain.BotDebugLog = EditorPrefs.GetBool(LogKey, false);

        static void Toggle(string key)
        {
            EditorPrefs.SetBool(key, !EditorPrefs.GetBool(key, false));
            SceneView.RepaintAll();
        }

        static bool Check(string key, string path)
        {
            Menu.SetChecked(path, EditorPrefs.GetBool(key, false));
            return true;
        }

        /// <summary>Colour of each kind of move (legend in the class summary of BotNav).</summary>
        public static Color KindColor(BotNav.Move m)
        {
            switch (m)
            {
                case BotNav.Move.Walk: return new Color(0.8f, 0.8f, 0.8f);
                case BotNav.Move.Fall: return new Color(0.35f, 0.6f, 1f);
                case BotNav.Move.Drop: return new Color(0.3f, 1f, 1f);
                case BotNav.Move.Jump: return new Color(1f, 0.9f, 0.2f);
                case BotNav.Move.DoubleJump: return new Color(1f, 0.55f, 0.1f);
                default: return new Color(1f, 0.3f, 1f); // WallClimb
            }
        }

        static Vector3 At(int node, float lift = 0.15f) => (Vector3)(BotNav.FeetOf(node) + new Vector2(0f, lift));

        // ------------------------------------------------------------------ graph (drawn once, with the arena)

        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected)]
        static void DrawGraph(ArenaMap arena, GizmoType type)
        {
            if (!Application.isPlaying || arena != ArenaMap.Instance || !BotNav.Ready) return;
            bool nodes = Nodes, edges = Edges, paths = Paths;
            if (!nodes && !edges && !paths) return;
            var list = BotNav.Nodes;
            for (int k = 0; k < list.Count; k++)
            {
                int i = list[k];
                if (nodes)
                {
                    float d = Mathf.Clamp01(BotNav.Danger(i) / 4f);
                    Gizmos.color = Color.Lerp(new Color(0.3f, 1f, 0.4f, 0.8f), new Color(1f, 0.2f, 0.2f, 0.95f), d);
                    Gizmos.DrawCube(At(i, 0.08f), new Vector3(0.5f, 0.12f, 0f));
                }
                var es = BotNav.EdgesOf(i);
                if (es == null) continue;
                foreach (var e in es)
                {
                    bool penalized = BotNav.IsPenalized(i, e.to);
                    if (!edges && !(paths && penalized)) continue;
                    var c = penalized ? Color.red : KindColor(e.kind);
                    if (!penalized) c.a = 0.35f;
                    Gizmos.color = c;
                    Arc(i, e.to, e.kind, penalized ? 3f : 1f);
                }
            }
        }

        /// <summary>A move from one node to another: straight for walking and falling, an arc over the apex for jumps.</summary>
        static void Arc(int from, int to, BotNav.Move kind, float width)
        {
            Vector3 a = At(from), b = At(to);
            if (kind == BotNav.Move.Walk || kind == BotNav.Move.Fall || kind == BotNav.Move.Drop)
            {
                Line(a, b, width);
                return;
            }
            float apex = Mathf.Max(a.y, b.y) + 0.9f;
            Vector3 p = a;
            for (int s = 1; s <= 8; s++)
            {
                float t = s / 8f;
                var q = new Vector3(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t) + 4f * t * (1f - t) * (apex - Mathf.Lerp(a.y, b.y, 0.5f)), 0f);
                Line(p, q, width);
                p = q;
            }
        }

        static void Line(Vector3 a, Vector3 b, float width)
        {
            if (width <= 1f) { Gizmos.DrawLine(a, b); return; }
            Handles.color = Gizmos.color;
            Handles.DrawAAPolyLine(width * 2f, a, b);
        }

        // ------------------------------------------------------------------ each bot

        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected)]
        static void DrawBot(BotBrain bot, GizmoType type)
        {
            if (!Application.isPlaying || !Paths || !BotNav.Ready || !bot.isActiveAndEnabled) return;
            var me = bot.DebugMe;
            if (me == null) return;
            Vector3 feet = me.FeetPosition;
            var path = bot.DebugPath;

            // path: steps already done faded, the edge being followed thick
            int prev = bot.DebugStartNode;
            for (int k = 0; k < path.Count; k++)
            {
                var step = path[k];
                var c = KindColor(step.kind);
                bool current = prev == bot.DebugEdgeFrom && step.node == bot.DebugEdgeTo;
                c.a = k < bot.DebugPathIndex ? 0.25f : 1f;
                Gizmos.color = c;
                if (prev >= 0) Arc(prev, step.node, step.kind, current ? 4f : 2f);
                prev = step.node;
            }
            if (bot.DebugGoal >= 0)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawWireSphere(At(bot.DebugGoal, 0.4f), 0.35f);
            }
            if (bot.DebugTarget != null)
            {
                Handles.color = new Color(1f, 0.4f, 0.4f, 0.6f);
                Handles.DrawDottedLine(feet + Vector3.up * 0.5f, (Vector3)bot.DebugTarget.FeetPosition + Vector3.up * 0.5f, 4f);
            }

            // label: name, mode, target, last events (newest first)
            var sb = new System.Text.StringBuilder();
            sb.Append(me.Name).Append(" · ").Append(bot.DebugMode);
            if (bot.DebugWandering) sb.Append(" (errance)");
            if (bot.DebugTarget != null) sb.Append(" → ").Append(bot.DebugTarget.Name);
            var events = new System.Collections.Generic.List<BotBrain.DebugEvent>(bot.DebugEvents);
            for (int k = events.Count - 1; k >= 0; k--)
                sb.Append('\n').Append((Time.time - events[k].time).ToString("0.0")).Append(" s  ").Append(events[k].text);
            Handles.Label(feet + new Vector3(-0.6f, 2.2f, 0f), sb.ToString(), Style);
        }

        static GUIStyle _style;
        static GUIStyle Style
        {
            get
            {
                if (_style != null) return _style;
                _style = new GUIStyle(EditorStyles.miniLabel) { richText = false };
                _style.normal.textColor = Color.white;
                _style.normal.background = Texture2D.grayTexture;
                _style.padding = new RectOffset(4, 4, 2, 2);
                return _style;
            }
        }
    }
}
