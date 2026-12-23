using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>One frame of commands: read from keyboard / gamepad for a human, produced by <see cref="BotBrain"/> for a bot.</summary>
    public struct ControlIntent
    {
        public Vector2 move;
        public bool jumpPressed, jumpHeld, dashPressed, punchPressed, throwPressed, throwHeld, tauntPressed, dancePressed;
        /// <summary>Aim direction given by the bot; otherwise mouse / right stick / walk direction.</summary>
        public bool hasAim;
        public Vector2 aim;
    }
}
