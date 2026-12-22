using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PirateBomb
{
    /// <summary>
    /// The build phase on this screen: the cursor and keys of the local player (of each one, in a local game) (pick, rotate, place), the crate board,
    /// every player's cursor and ghost item, and the previews. Runs on every peer; the server only gets the
    /// requests (<see cref="BuildManager.PickRpc"/>, <see cref="BuildManager.PlaceRpc"/>). Added by <see cref="BuildManager"/>.
    /// </summary>
    [RequireComponent(typeof(BuildManager))]
    public class BuildView : MonoBehaviour
    {
        static GameConfig C => GameDatabase.Config;
        static GameDatabase Db => GameDatabase.I;

        BuildManager _build;
        BuildPreview _preview;
        readonly List<SpriteRenderer> _slotIcons = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> _slotFrames = new List<SpriteRenderer>();
        readonly Dictionary<ulong, SpriteRenderer> _cursors = new Dictionary<ulong, SpriteRenderer>();
        readonly Dictionary<ulong, SpriteRenderer> _ghosts = new Dictionary<ulong, SpriteRenderer>();
        SpriteRenderer _board;
        /// <summary>What a player of this machine is doing: his cursor, and how he turned his item.</summary>
        class Hand
        {
            public Vector2 cursor;
            public int rot, item = -1;
        }

        readonly Dictionary<ulong, Hand> _hands = new Dictionary<ulong, Hand>();
        readonly List<int> _hovered = new List<int>();

        public IEnumerable<Vector2> LocalCursors
        {
            get { foreach (var h in _hands.Values) yield return h.cursor; }
        }

        void Awake()
        {
            _build = GetComponent<BuildManager>();
            _preview = new BuildPreview(transform);
        }

        public static SpriteRenderer MakeSprite(Transform parent, string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        SpriteRenderer MakeSprite(string name, Sprite sprite, int order) => MakeSprite(transform, name, sprite, order);

        void Update()
        {
            if (!_build.IsSpawned) return;
            var phase = BuildManager.Phase;
            bool build = phase == GamePhase.Pick || phase == GamePhase.Place;
            if (!build)
            {
                if (_board != null) Clear();
                _hands.Clear();
                return;
            }
            if (!PlayerController.UiBlocksInput)
                foreach (var p in PlayerState.Simulated)
                    if (p != null && p.IsHere && p.Controller.Input != null) HandleLocalInput(p, phase);
            DrawBoard(phase);
            _preview.BeginFrame();
            DrawCursorsAndGhosts(phase);
            if (phase == GamePhase.Place)
                foreach (var pl in Placeable.All)
                    if (pl != null && pl.Item != null) _preview.Draw(pl.Item, pl.Center, pl.Rot.Value, 0.22f);
            _preview.EndFrame();
        }

        /// <summary>Removes everything drawn (end of the build phase, despawn).</summary>
        public void Clear()
        {
            if (_board) Destroy(_board.gameObject);
            _board = null;
            foreach (var s in _slotIcons) if (s) Destroy(s.gameObject);
            foreach (var s in _slotFrames) if (s) Destroy(s.gameObject);
            foreach (var s in _cursors.Values) if (s) Destroy(s.gameObject);
            foreach (var s in _ghosts.Values) if (s) Destroy(s.gameObject);
            _slotIcons.Clear(); _slotFrames.Clear(); _cursors.Clear(); _ghosts.Clear();
            _preview.Clear();
        }

        // ================================================================ Local input

        void HandleLocalInput(PlayerState local, GamePhase phase)
        {
            var input = local.Controller.Input;
            var arena = ArenaMap.Instance;
            if (!_hands.TryGetValue(local.PlayerId, out var hand))
            {
                // side by side when several players share the screen
                float x = Couch.Active ? (local.Slot.Value % 4 - 1.5f) * 2.6f : (local.Slot.Value % 2 == 0 ? -1 : 1) * 3f;
                _hands[local.PlayerId] = hand = new Hand { cursor = arena.Center + new Vector2(x, -2f) };
            }
            if (input.MouseActive) hand.cursor = input.MouseWorld(CameraRig.Cam);
            else hand.cursor += input.Move.ReadValue<Vector2>() * C.cursorSpeed * Time.unscaledDeltaTime;
            Vector2 min = arena.origin + Vector2.one * 0.5f, max = arena.origin + arena.Size - Vector2.one * 0.5f;
            hand.cursor = new Vector2(Mathf.Clamp(hand.cursor.x, min.x, max.x), Mathf.Clamp(hand.cursor.y, min.y, max.y));
            if ((local.Cursor.Value - hand.cursor).sqrMagnitude > 0.0004f) local.Cursor.Value = hand.cursor;

            var item = Db.Item(local.HeldItem.Value);
            if (local.HeldItem.Value != hand.item)
            {
                // new item: rotation back to zero
                hand.item = local.HeldItem.Value;
                hand.rot = 0;
                local.CursorRot.Value = 0;
            }
            if (phase == GamePhase.Place && item != null && input.Rotate.WasPressedThisFrame() && item.rotation != RotationMode.None)
            {
                hand.rot = (hand.rot + 1) % item.RotationCount;
                local.CursorRot.Value = (byte)hand.rot;
                AudioFx.Play(Db.sfx.uiHover, 0.8f);
            }

            if (!input.Confirm.WasPressedThisFrame()) return;
            if (phase == GamePhase.Pick && local.HeldItem.Value < 0)
            {
                int slot = HoveredSlot(hand.cursor);
                if (slot >= 0 && _build.CrateTaker[slot] == BuildManager.Free) _build.PickRpc(local.PlayerId, slot);
                else AudioFx.Play(Db.sfx.denied, 0.5f);
            }
            else if (phase == GamePhase.Place && item != null && !local.HasPlaced.Value)
            {
                var cell = PlacementRules.AnchorFor(item, hand.cursor, hand.rot);
                if (PlacementRules.CanPlace(item, cell, hand.rot)) _build.PlaceRpc(local.PlayerId, cell.x, cell.y, (byte)hand.rot, hand.cursor);
                else { AudioFx.Play(Db.sfx.denied, 0.7f); CameraRig.Shake(0.1f); }
            }
        }

        int HoveredSlot(Vector2 cursor)
        {
            for (int i = 0; i < _build.CrateItems.Count; i++)
                if (Vector2.Distance(cursor, _build.SlotPosition(i)) < 1.05f) return i;
            return -1;
        }

        // ================================================================ Crate board

        void DrawBoard(GamePhase phase)
        {
            var arena = ArenaMap.Instance;
            int n = _build.CrateItems.Count;
            bool show = phase == GamePhase.Pick && n > 0;
            if (_board == null) _board = MakeSprite("crate-board", Db.white, 200);
            _board.enabled = show;
            if (show)
            {
                _board.transform.position = arena.Center + new Vector2(0, 0.6f);
                _board.transform.localScale = new Vector3(n * BuildManager.SlotSpacing + 1.2f, 3.6f, 1) * 8f; // white sprite of 8 px
                _board.color = new Color(0.06f, 0.05f, 0.09f, 0.88f);
                HudUI.WorldLabel("crate-title", arena.Center + new Vector2(0, 2.7f), "CHOISIS UN OBJET", Color.white, 1.3f);
            }
            while (_slotIcons.Count < n)
            {
                _slotFrames.Add(MakeSprite("slot-frame", Db.panelOutline, 201));
                _slotIcons.Add(MakeSprite("slot-icon", null, 202));
            }
            _hovered.Clear();
            foreach (var h in _hands)
            {
                // on a shared screen, only those who still have to choose
                if (Couch.Active && PlayerState.ById.TryGetValue(h.Key, out var hp) && hp.HeldItem.Value >= 0) continue;
                int slot = HoveredSlot(h.Value.cursor);
                if (slot >= 0 && !_hovered.Contains(slot)) _hovered.Add(slot);
            }
            for (int i = 0; i < _slotIcons.Count; i++)
            {
                bool on = show && i < n;
                _slotIcons[i].enabled = on;
                _slotFrames[i].enabled = on;
                if (!on) continue;
                var item = Db.Item(_build.CrateItems[i]);
                Vector2 pos = _build.SlotPosition(i);
                ulong taker = _build.CrateTaker[i];
                bool taken = taker != BuildManager.Free;
                int hovered = _hovered.IndexOf(i);
                float pop = (!taken && hovered >= 0) ? 1.15f + 0.05f * Mathf.Sin(Time.time * 10f) : 1f;
                var icon = _slotIcons[i];
                icon.sprite = item.icon;
                icon.transform.position = pos + Vector2.up * (taken ? 0f : 0.08f * Mathf.Sin(Time.time * 3f + i));
                float fit = item.icon != null ? 1.5f / Mathf.Max(item.icon.bounds.size.x, item.icon.bounds.size.y) : 1f;
                icon.transform.localScale = Vector3.one * Mathf.Min(fit, 1.6f) * pop;
                icon.color = taken ? new Color(1, 1, 1, 0.3f) : Color.white;
                var frame = _slotFrames[i];
                frame.transform.position = pos;
                frame.transform.localScale = Vector3.one * (2f / 0.375f) * pop; // 24 px sprite = 0.375 u
                Color fc = CategoryColor(item.category);
                if (taken && PlayerState.ById.TryGetValue(taker, out var tp)) fc = tp.Color;
                frame.color = fc;
                HudUI.WorldLabel(("slot", i), pos + Vector2.down * 1.25f, taken && PlayerState.ById.TryGetValue(taker, out var t2) ? t2.Name : item.displayName, taken ? fc : Color.white, 0.75f);
                if (hovered >= 0 && !taken) HudUI.WorldLabel(("slot-desc", hovered), arena.Center + new Vector2(0, -1.75f - 0.55f * hovered), item.description, new Color(1f, 0.9f, 0.7f), 0.7f);
            }
        }

        public static Color CategoryColor(ItemCategory c)
        {
            switch (c)
            {
                case ItemCategory.Trap: return new Color(1f, 0.4f, 0.35f);
                case ItemCategory.Bonus: return new Color(0.45f, 0.9f, 0.5f);
                case ItemCategory.Tool: return new Color(1f, 0.8f, 0.3f);
                default: return new Color(0.75f, 0.65f, 0.55f);
            }
        }

        // ================================================================ Cursors and ghosts

        void DrawCursorsAndGhosts(GamePhase phase)
        {
            var seen = new HashSet<ulong>();
            foreach (var p in PlayerState.ById.Values)
            {
                if (p == null || !p.IsSpawned) continue;
                ulong id = p.PlayerId;
                seen.Add(id);
                _hands.TryGetValue(id, out var hand);
                Vector2 pos = DrawCursor(p, hand, phase);
                DrawGhost(p, hand, pos, phase);
            }
            foreach (var id in _cursors.Keys.ToList())
            {
                if (seen.Contains(id)) continue;
                if (_cursors[id]) Destroy(_cursors[id].gameObject);
                if (_ghosts.TryGetValue(id, out var g) && g) Destroy(g.gameObject);
                _cursors.Remove(id);
                _ghosts.Remove(id);
            }
        }

        /// <summary>A player's cursor with his name. Returns where it is drawn.</summary>
        Vector2 DrawCursor(PlayerState p, Hand hand, GamePhase phase)
        {
            ulong id = p.PlayerId;
            bool isLocal = hand != null;
            Vector2 target = isLocal ? hand.cursor : p.Cursor.Value;
            if (!_cursors.TryGetValue(id, out var cur) || cur == null)
            {
                cur = MakeSprite("cursor", Db.cursor, 260);
                cur.transform.position = target;
                _cursors[id] = cur;
            }
            bool done = phase == GamePhase.Place && (p.HasPlaced.Value || p.HeldItem.Value < 0);
            cur.enabled = !done && !(phase == GamePhase.Pick && p.HeldItem.Value >= 0 && (!isLocal || Couch.Active));
            cur.color = p.Color;
            cur.sortingOrder = isLocal ? 270 : 260;
            Vector3 pos = isLocal ? (Vector3)target : Vector3.Lerp(cur.transform.position, target, 1f - Mathf.Exp(-18f * Time.deltaTime));
            cur.transform.position = pos;
            cur.transform.localScale = Vector3.one * (isLocal ? 1.15f : 1f);
            if (cur.enabled) HudUI.WorldLabel(("cur", id), (Vector2)pos + new Vector2(0.45f, -0.55f), p.Name, p.Color, 0.6f);
            return pos;
        }

        /// <summary>Ghost of the item a player holds, red where it cannot go, with its preview.</summary>
        void DrawGhost(PlayerState p, Hand hand, Vector2 pos, GamePhase phase)
        {
            ulong id = p.PlayerId;
            bool isLocal = hand != null;
            if (!_ghosts.TryGetValue(id, out var ghost) || ghost == null)
            {
                ghost = MakeSprite("ghost", null, 150);
                _ghosts[id] = ghost;
            }
            var item = Db.Item(p.HeldItem.Value);
            bool showGhost = phase == GamePhase.Place && item != null && !p.HasPlaced.Value;
            ghost.enabled = showGhost;
            if (!showGhost) return;
            int rot = isLocal ? hand.rot : p.CursorRot.Value;
            var cell = PlacementRules.AnchorFor(item, pos, rot);
            var fp = item.Footprint(rot);
            var arena = ArenaMap.Instance;
            Vector2 center = item.isTool ? arena.CellCenter(arena.WorldToCell(pos)) : BuildGrid.FootprintCenter(cell, fp);
            bool ok = PlacementRules.CanPlace(item, cell, rot);
            ghost.sprite = item.icon;
            ghost.transform.position = center;
            ghost.transform.localScale = Vector3.one * (item.isTool ? 1f : item.scale);
            ghost.transform.rotation = item.RotatesTransform ? Quaternion.Euler(0, 0, item.Angle(rot)) : Quaternion.identity;
            ghost.flipX = false;
            ghost.flipY = Placeable.UpsideDownFix(item, rot);
            if (item.rotation == RotationMode.Four && !item.rotateVisual)
                HudUI.WorldLabel(("axis", id), center + Vector2.up * (0.3f + 0.5f * item.scale), (rot & 1) == 0 ? "<  >" : "^  v", p.Color, 0.8f);
            float a = isLocal ? 0.75f : 0.4f;
            ghost.color = ok ? new Color(1f, 1f, 1f, a) : new Color(1f, 0.3f, 0.3f, a * 0.8f);
            _preview.Draw(item, center, rot, isLocal ? 0.9f : 0.4f);
        }
    }
}
