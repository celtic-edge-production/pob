namespace PanicOnBoard
{
    /// <summary>
    /// What is written on the sail during the credits. THIS IS THE FILE TO EDIT to change a name: nothing else depends on it.
    /// A text that starts with "credits." is a key of the text tables (<see cref="Loc"/>): it changes with the language. Any other is shown as it is.
    /// The texts of the licences are in Resources/Licences (one text file per sign).
    /// </summary>
    public static class CreditsText
    {
        public class Card
        {
            /// <summary>When the card comes up, in seconds. The scene changes card on a gag: keep these times, or see <see cref="CreditsFilm"/>.</summary>
            public float at;
            /// <summary>Small line above the names, and under them (null: none).</summary>
            public string title, note;
            /// <summary>Up to three names.</summary>
            public string[] names;
            /// <summary>Size of the names (0: chosen from how many there are).</summary>
            public int size;
        }

        public static readonly Card[] Cards =
        {
            new Card { at = 0f, names = new[] { "Panic on Board!" }, note = "Celtic Edge Production", size = 85 },
            new Card { at = 4.17f, title = "credits.code", names = new[] { "Enzo Garnier", "PharaEthan", "Jovan" } },
            new Card { at = 7.25f, title = "credits.art", names = new[] { "Pixel Frog" }, note = "credits.packs" },
            new Card { at = 10.3f, title = "credits.icons", names = new[] { "Kenney" }, note = "credits.font" },
            new Card { at = 13.7f, title = "credits.music", names = new[] { "Enzo Garnier" }, note = "credits.shanties" },
            new Card { at = 17.2f, names = new[] { "credits.thanks" }, size = 83 },
        };

        /// <summary>The signs of the licences: what is written on them, and their file in Resources/Licences ("images_en" is used in English when there is one).</summary>
        public static readonly (string sign, string file)[] Licences = { ("licences.images", "images"), ("licences.font", "police"), ("Steam", "steam") };
    }
}
