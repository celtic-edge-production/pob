namespace PirateBomb
{
    /// <summary>
    /// What is written on the sail during the credits. THIS IS THE FILE TO EDIT to change a name: nothing else depends on it.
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
            new Card { at = 4.17f, title = "Conception et code", names = new[] { "Enzo Garnier", "PharaEthan", "Jovan" } },
            new Card { at = 7.25f, title = "Graphismes", names = new[] { "Pixel Frog" }, note = "Pirate Bomb et Treasure Hunters" },
            new Card { at = 10.3f, title = "Icônes des touches", names = new[] { "Kenney" }, note = "Police : The Pixelify Sans Project Authors" },
            new Card { at = 13.7f, title = "Musiques et sons", names = new[] { "Enzo Garnier" }, note = "d'après des chants de marins" },
            new Card { at = 17.2f, names = new[] { "Merci d'avoir joué !" }, size = 83 },
        };

        /// <summary>The signs of the licences: what is written on them, and their file in Resources/Licences.</summary>
        public static readonly (string sign, string file)[] Licences = { ("Images", "images"), ("Police", "police"), ("Steam", "steam") };
    }
}
