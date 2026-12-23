using System.Text;

namespace PanicOnBoard
{
    /// <summary>What a player's name can be. The same rules for what is typed, pasted, read from the profile and sent to the others.</summary>
    public static class NameRules
    {
        /// <summary>Longest name, in characters: it fits above a head and on a score card.</summary>
        public const int MaxLength = 16;
        /// <summary>What a FixedString32Bytes can carry over the network. An accent takes 2 bytes, an emoji 4.</summary>
        public const int MaxBytes = 29;

        /// <summary>The name without what it cannot have: line breaks, "&lt;" and "&gt;" (texts read them as formatting), too many characters.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var kept = new StringBuilder();
            int bytes = 0;
            string s = name.Trim();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsControl(c) || c == '<' || c == '>') continue;
                // an emoji is two characters: both or none
                bool pair = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
                if (!pair && char.IsSurrogate(c)) continue;
                int size = pair ? 4 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
                if (kept.Length + (pair ? 2 : 1) > MaxLength || bytes + size > MaxBytes) break;
                kept.Append(c);
                if (pair) kept.Append(s[++i]);
                bytes += size;
            }
            return kept.ToString().Trim();
        }
    }
}
