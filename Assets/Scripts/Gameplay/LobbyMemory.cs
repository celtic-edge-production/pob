using System.Collections.Generic;

namespace PanicOnBoard
{
    /// <summary>
    /// Host only: what a room keeps when it moves to another map (mode, bots and local guests with their looks, everyone's colour), since the
    /// GameManager and the players are remade with the scene.
    /// </summary>
    public static class LobbyMemory
    {
        public struct Bot
        {
            public string name;
            public int skin, variant, slot;
            public byte level;
        }

        public struct Guest { public int seat, slot, skin, variant; }

        public static bool Any { get; private set; }
        public static GameMode Mode { get; private set; }
        public static byte BotLevel { get; private set; }
        public static readonly List<Bot> Bots = new List<Bot>();
        public static readonly List<Guest> Guests = new List<Guest>();
        static readonly Dictionary<ulong, int> Slots = new Dictionary<ulong, int>();

        public static void Keep(GameManager gm)
        {
            Clear();
            Any = true;
            Mode = gm.Mode.Value;
            BotLevel = gm.BotLevel.Value;
            foreach (var p in gm.Players)
            {
                if (p.IsBot) Bots.Add(new Bot { name = p.Name, skin = p.Skin.Value, variant = p.Variant.Value, slot = p.Slot.Value, level = p.BotLevel.Value });
                else if (p.IsGuest) Guests.Add(new Guest { seat = (int)(p.PlayerId - PlayerState.GuestIdBase), slot = p.Slot.Value, skin = p.Skin.Value, variant = p.Variant.Value });
                else Slots[p.PlayerId] = p.Slot.Value;
            }
            // same order as they came
            Bots.Sort((a, b) => a.slot.CompareTo(b.slot));
        }

        /// <summary>The place (so the colour) this player had; -1: none.</summary>
        public static int SlotOf(ulong clientId) => Slots.TryGetValue(clientId, out int slot) ? slot : -1;

        public static void Clear()
        {
            Any = false;
            Bots.Clear();
            Guests.Clear();
            Slots.Clear();
        }
    }
}
