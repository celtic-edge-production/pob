using System;
using System.Text;

namespace PanicOnBoard
{
    /// <summary>The short code players share to join a Steam lobby (no 0/O or 1/I mix-ups).</summary>
    public static class RoomCode
    {
        public const int Length = 6;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        static readonly Random Random = new Random();

        public static string Generate()
        {
            var code = new StringBuilder(Length);
            for (int i = 0; i < Length; i++) code.Append(Alphabet[Random.Next(Alphabet.Length)]);
            return code.ToString();
        }

        /// <summary>What a player typed, as stored in the lobby: no spaces, upper case.</summary>
        public static string Normalize(string typed)
        {
            return (typed ?? "").Replace(" ", "").Trim().ToUpperInvariant();
        }
    }
}
