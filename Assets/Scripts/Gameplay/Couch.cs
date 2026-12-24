using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PanicOnBoard
{
    /// <summary>
    /// Local game: up to four players on this screen, each with his own device (the keyboard and mouse, or one gamepad). Pressing Space or A
    /// on a free device takes a seat, so everyone chooses what he plays with, player 1 included. Player 1 is the player of the profile; the
    /// others are guests: players owned by the host, like the bots, but driven by a device.
    /// Lives next to the network: it exists only while the room is a <see cref="LocalService"/> one.
    /// </summary>
    public class Couch : MonoBehaviour
    {
        public const int MaxSeats = 4;

        public sealed class Seat
        {
            /// <summary>0: player 1.</summary>
            public int index;
            /// <summary>Keyboard (with the mouse) or gamepad; null: nobody has pressed anything yet, or he gave it back.</summary>
            public InputDevice device;

            public bool Ready => device != null && device.added;
            public bool OnGamepad => device is Gamepad;
            public PlayerState Player => index == 0 ? PlayerState.Local : PlayerState.ById.TryGetValue(GuestId(index), out var p) ? p : null;
        }

        /// <summary>This room is a local game.</summary>
        public static bool Active { get; private set; }

        static readonly Seat[] _seats = new Seat[MaxSeats];
        static int _ignoreUntil;

        public static ulong GuestId(int seat) => PlayerState.GuestIdBase + (ulong)seat;

        /// <summary>The seat of this index, null if nobody has it.</summary>
        public static Seat At(int index) => _seats[index];

        public static Seat SeatOf(PlayerState p)
        {
            foreach (var s in _seats) if (s != null && p != null && s.Player == p) return s;
            return null;
        }

        /// <summary>A seat without its device: at the start, given back, or a gamepad that was unplugged. Null if everyone has his.</summary>
        public static Seat Missing
        {
            get
            {
                if (!Active) return null;
                foreach (var s in _seats) if (s != null && !s.Ready) return s;
                return null;
            }
        }

        public static bool KeyboardTaken => Holder(Keyboard.current) != null;

        /// <summary>What the prompts show: the devices in the players' hands.</summary>
        public static PromptBar.Icons Icons
        {
            get
            {
                bool keyboard = false, pad = false;
                foreach (var s in _seats)
                {
                    if (s == null || !s.Ready) continue;
                    if (s.OnGamepad) pad = true; else keyboard = true;
                }
                return keyboard && !pad ? PromptBar.Icons.Keyboard : pad && !keyboard ? PromptBar.Icons.Gamepad : PromptBar.Icons.Both;
            }
        }

        // ---------------------------------------------------------------- Start and end

        /// <param name="first">The gamepad that chose "Partie locale": its player keeps it. Null (mouse, keyboard): the first to press is player 1.</param>
        public static void Begin(Gamepad first)
        {
            End();
            Active = true;
            _seats[0] = new Seat { index = 0, device = first };
        }

        public static void End()
        {
            Active = false;
            for (int i = 0; i < MaxSeats; i++) _seats[i] = null;
            Freeze(false);
            _frozenTime = 0;
        }

        // ---------------------------------------------------------------- Seats

        static Seat Holder(InputDevice device)
        {
            if (device == null) return null;
            foreach (var s in _seats) if (s != null && s.device == device) return s;
            return null;
        }

        void Update()
        {
            if (!Active) return;
            var gm = GameManager.Instance;
            var net = NetBootstrap.I;
            if (gm != null && gm.IsSpawned && net != null && !net.ChangingMap && Time.frameCount > _ignoreUntil)
            {
                foreach (var pad in Gamepad.all)
                    if (PadStyle.Confirm(pad).wasPressedThisFrame && Holder(pad) == null) Board(pad, gm);
                var k = Keyboard.current;
                if (k != null && k.spaceKey.wasPressedThisFrame && Holder(k) == null) Board(k, gm);
            }
            // Every frame: players are remade with each map, and Unity forgets a gamepad that is unplugged
            foreach (var s in _seats)
            {
                var p = s?.Player;
                if (p != null && p.Controller != null) p.Controller.Input?.Use(s.Ready ? s.device : null);
            }
        }

        /// <summary>Somebody presses on a free device: he takes the seat that waits for one, else a new seat (in the lobby only).</summary>
        static void Board(InputDevice device, GameManager gm)
        {
            var seat = Missing;
            if (seat == null)
            {
                if (gm.Phase.Value != GamePhase.Lobby || PlayerController.UiBlocksInput) return;
                int free = System.Array.IndexOf(_seats, null);
                if (free < 0 || !gm.ServerAddGuest(free)) return;
                seat = _seats[free] = new Seat { index = free };
            }
            seat.device = device;
            var p = seat.Player;
            AudioFx.Play(GameDatabase.I.sfx.pick, 1f);
            if (p == null) return;
            HudUI.Feed(Loc.T("couch.device", p.Name, DeviceName(seat)), p.Color);
            Fx.Burst(p.BodyCenter, p.Color, 16, 6f);
        }

        /// <summary>The player gives his device back: the next one to press Space or A, on any free device, takes his seat.</summary>
        public static void Release(Seat seat)
        {
            if (seat == null) return;
            seat.device = null;
            // the press that chose this in the menu must not take the seat again
            _ignoreUntil = Time.frameCount + 1;
        }

        /// <summary>A guest leaves (lobby only).</summary>
        public static void Leave(Seat seat)
        {
            if (seat == null || seat.index == 0 || GameManager.Instance == null) return;
            if (!GameManager.Instance.ServerRemoveGuest(seat.index)) return;
            _seats[seat.index] = null;
            _ignoreUntil = Time.frameCount + 1;
        }

        public static string DeviceName(Seat seat) => seat.OnGamepad ? Loc.T("couch.gamepad") : Loc.T("couch.keyboard");

        // ---------------------------------------------------------------- Pause

        // Only one machine plays, so a pause can stop the game: physics (TimeFx) and the clock of the fuse and the phases.
        static bool _frozen;
        static double _frozenAt, _frozenTime;

        public static bool Frozen => _frozen;

        public static void Freeze(bool on)
        {
            if (on == _frozen || (on && !Active)) return;
            if (on) _frozenAt = PlayerState.NetworkNow;
            else _frozenTime += PlayerState.NetworkNow - _frozenAt;
            _frozen = on;
            TimeFx.Freeze(on);
        }

        /// <summary>The network's time without the pauses (outside a local game: the network's time).</summary>
        public static double GameTime(double network) => (_frozen ? _frozenAt : network) - _frozenTime;
    }
}
