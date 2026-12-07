using UnityEngine;

namespace PirateBomb
{
    /// <summary>Build phase: pick an item from the crate, then place it where players pass.</summary>
    public partial class BotBrain
    {
        void Update()
        {
            if (_me == null || !_me.IsSpawned || !_me.IsServer) return;
            var gm = GameManager.Instance;
            var bm = BuildManager.Instance;
            if (gm == null || bm == null) return;
            var phase = gm.Phase.Value;
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                OnPhase(phase);
            }
            if (phase == GamePhase.Pick) UpdatePick(bm);
            else if (phase == GamePhase.Place) UpdatePlace(gm, bm);
        }

        void OnPhase(GamePhase phase)
        {
            _charging = false;
            _path.Clear();
            _goal = -1;
            var arena = ArenaMap.Instance;
            if (phase == GamePhase.Pick)
            {
                _pickSlot = -1;
                _actAt = Time.time + Random.Range(1.2f, 3.8f) / S.build;
                _cursor = arena != null ? arena.Center + new Vector2(Random.Range(-6f, 6f), Random.Range(-4f, 2f)) : Vector2.zero;
            }
            else if (phase == GamePhase.Place)
            {
                _placeChosen = false;
                _actAt = Time.time + Random.Range(2.5f, 7f) / S.build;
            }
        }

        bool MoveCursor(Vector2 target, float speedMult = 1f)
        {
            _cursor = Vector2.MoveTowards(_cursor, target, C.cursorSpeed * 0.75f * speedMult * S.build * Time.deltaTime);
            if ((_me.Cursor.Value - _cursor).sqrMagnitude > 0.0004f) _me.Cursor.Value = _cursor;
            return (_cursor - target).sqrMagnitude < 0.01f;
        }

        void UpdatePick(BuildManager bm)
        {
            if (_me.HeldItem.Value >= 0 || bm.CrateItems.Count == 0) return;
            if (_pickSlot < 0 || _pickSlot >= bm.CrateTaker.Count || bm.CrateTaker[_pickSlot] != BuildManager.Free) _pickSlot = ChooseSlot(bm);
            if (_pickSlot < 0) return;
            bool reached = MoveCursor(bm.SlotPosition(_pickSlot));
            if (reached && Time.time >= _actAt && !bm.ServerPick(_me, _pickSlot)) _pickSlot = -1;
        }

        int ChooseSlot(BuildManager bm)
        {
            int best = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < bm.CrateItems.Count; i++)
            {
                if (bm.CrateTaker[i] != BuildManager.Free) continue;
                var item = Db.Item(bm.CrateItems[i]);
                if (item == null) continue;
                float s = Random.value * 1.5f;
                switch (item.category)
                {
                    case ItemCategory.Trap: s += 2f; break;   // points are won with traps
                    case ItemCategory.Bonus: s += 0.6f; break;
                    case ItemCategory.Tool: s += 0.3f; break;
                    default: s += 0.8f; break;
                }
                if (s > bestScore) { bestScore = s; best = i; }
            }
            return best;
        }

        void UpdatePlace(GameManager gm, BuildManager bm)
        {
            if (_me.HasPlaced.Value || _me.HeldItem.Value < 0) return;
            var item = Db.Item(_me.HeldItem.Value);
            if (item == null) return;
            if (!_placeChosen)
            {
                _placeChosen = ChoosePlacement(item);
                if (!_placeChosen) return;
                if ((_me.CursorRot.Value) != _placeRot) _me.CursorRot.Value = (byte)_placeRot;
            }
            bool hurry = gm.PhaseRemaining < 2.5;
            bool reached = MoveCursor(_placeCursor, hurry ? 4f : 1f);
            if ((reached && Time.time >= _actAt) || (hurry && reached))
            {
                if (!bm.ServerPlace(_me, _placeCell.x, _placeCell.y, (byte)_placeRot, _placeCursor))
                {
                    _placeChosen = false; // the spot was just taken: look for another
                    _actAt = Time.time + 0.3f;
                }
            }
        }

        static int[] RotationsFor(ItemData item)
        {
            switch (item.rotation)
            {
                case RotationMode.Flip: return new[] { 0, 2 };
                case RotationMode.Four: return new[] { 0, 1, 2, 3 };
                case RotationMode.Eight: return new[] { 0, 1, 2, 3, 4, 5, 6, 7 };
                default: return new[] { 0 };
            }
        }

        bool ChoosePlacement(ItemData item)
        {
            var arena = ArenaMap.Instance;
            if (arena == null) return false;
            BotNav.EnsureFresh();
            float bestScore = float.MinValue;
            bool found = false;
            var rots = RotationsFor(item);
            for (int t = 0; t < 480; t++)
            {
                // tools: a scenery tile; items: a build cell (finer)
                var cell = item.isTool
                    ? new Vector2Int(Random.Range(1, arena.Width - 1), Random.Range(1, arena.Height - 1))
                    : new Vector2Int(Random.Range(BuildGrid.Sub, (arena.Width - 1) * BuildGrid.Sub), Random.Range(BuildGrid.Sub, (arena.Height - 1) * BuildGrid.Sub));
                if (item.isTool)
                {
                    Vector2 pos = arena.CellCenter(cell);
                    int size = Mathf.Max(1, item.size.x);
                    int destroyed = PlacementRules.DemolitionCells(pos, size).Count;
                    var area = PlacementRules.DemolitionArea(pos, size);
                    int traps = 0;
                    foreach (var pl in Placeable.All)
                        if (pl != null && pl.Item != null && pl.Item.category != ItemCategory.Bonus && PlacementRules.InDemolition(pl, area)) traps++;
                    if (destroyed + traps == 0) continue;
                    if (size >= 5 && destroyed + traps < 4) continue; // the big charge, not for a single crate
                    float s = destroyed * 0.6f + traps * 2.5f - Vector2.Distance(pos, arena.Center) * 0.08f + Random.value * 2f;
                    if (s > bestScore) { bestScore = s; found = true; _placeCell = cell; _placeRot = 0; _placeCursor = pos; }
                    continue;
                }
                foreach (int rot in rots)
                {
                    if (!PlacementRules.CanPlace(item, cell, rot)) continue;
                    var fp = item.Footprint(rot);
                    Vector2 center = BuildGrid.FootprintCenter(cell, fp);
                    float s = ScorePlacement(item, arena, cell, rot, center) + Random.value * 2.5f;
                    if (s > bestScore) { bestScore = s; found = true; _placeCell = cell; _placeRot = rot; _placeCursor = center; }
                }
            }
            return found;
        }

        static int Traffic(Vector2 center, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (int i in BotNav.Nodes)
                if ((BotNav.FeetOf(i) + new Vector2(0, 0.4f) - center).sqrMagnitude <= r2) n++;
            return n;
        }

        static bool SolidAt(ArenaMap arena, Vector2 p) => Physics2D.OverlapPoint(p, Layers.SolidMask) != null || arena.IsSolid(arena.WorldToCell(p));

        float ScorePlacement(ItemData item, ArenaMap arena, Vector2Int cell, int rot, Vector2 center)
        {
            Vector2 up = ItemData.Up(rot);
            float reach = item.scale * 0.5f + 0.25f;               // from the centre to just behind the item
            bool backed = SolidAt(arena, center - up * reach);       // backed against a surface (its "back" side)
            bool floor = SolidAt(arena, center + Vector2.down * reach);
            float s = 0f;
            // no trap right next to spawn points
            foreach (var sc in arena.SpawnCells)
                if (Vector2.Distance(arena.CellCenter(sc), center) < 1.8f) s -= 8f;

            switch (item.id)
            {
                case "spikes":
                    if (!backed) return -100f;
                    s += Traffic(center, 1.6f) * 2f;
                    break;
                case "saw":
                {
                    Vector2 axis = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.right;
                    Vector2 rail = center + up * Saw.BladeLocalY * item.scale;
                    float travel = C.sawTrackTravel * item.scale;
                    for (float k = -travel; k <= travel; k += 0.75f) s += Traffic(rail + axis * k, 1f);
                    break;
                }
                case "pendulum":
                    s += Traffic(center + Vector2.down * Pendulum.LengthFor(item.scale) * 0.8f, 2.2f) * 1.5f;
                    break;
                case "cannon":
                {
                    Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
                    for (int k = 1; k <= 12; k++)
                    {
                        Vector2 p = center + dir * k;
                        if (SolidAt(arena, p)) break;
                        s += Traffic(p, 0.9f) * 0.8f;
                    }
                    if (SolidAt(arena, center + dir * 0.9f)) return -100f; // cannon facing a wall
                    break;
                }
                case "keg":
                    if (!floor) return -100f;
                    s += Traffic(center, 2f) * 1.2f;
                    break;
                case "puddle":
                    // honey is inside the block: aim at a face people walk on
                    s += Traffic(center + up * 0.7f, 1.2f) * 1.1f;
                    break;
                case "coin":
                    // a coin dangerous to fetch: near traps
                    if (!floor) return -100f;
                    s += Mathf.Min(Traffic(center, 2f), 4) * 0.3f;
                    foreach (var pl in Placeable.All)
                        if (pl != null && pl.Item != null && pl.Item.category == ItemCategory.Trap && Vector2.Distance(pl.Center, center) < 2.5f) s += 1.5f;
                    break;
                case "potion_heal":
                case "spring":
                    if (!floor && rot == 0) return -100f;
                    s += Traffic(center, 2f) * 0.4f;
                    break;
                case "whale":
                {
                    Vector2 dir = Quaternion.Euler(0, 0, item.Angle(rot)) * Vector3.left;
                    s += Vector2.Dot(dir, (arena.Center - center).normalized) * 4f - Vector2.Distance(center, arena.Center) * 0.15f;
                    break;
                }
                case "fan":
                    s += Traffic(center + up * 2f, 2f) * 0.5f;
                    break;
                case "plank1":
                case "plank2":
                case "plank3":
                case "plank4":
                case "plank5":
                case "plank6":
                case "platform":
                    if (floor) s -= 3f;
                    s += Mathf.Min(Traffic(center, 3f), 6) * 0.3f;
                    break;
                default:
                    s += Mathf.Min(Traffic(center, 2.5f), 8) * 0.4f;
                    break;
            }
            return s;
        }
    }
}
