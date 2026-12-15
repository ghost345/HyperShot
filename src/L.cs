namespace HyperShot
{
    /// <summary>Interface language. Every visible string is written as L.T("English", "Русский").</summary>
    internal static class L
    {
        /// <summary>true = Russian interface (UiLanguage=ru), false = English (default).</summary>
        public static bool Ru;

        public static string T(string en, string ru)
        {
            return Ru ? ru : en;
        }
    }
}
