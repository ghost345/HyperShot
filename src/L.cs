using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HyperShot
{
    /// <summary>
    /// Interface language. Every visible string is written as L.T("English", "Русский"); the other languages
    /// come from src/lang/&lt;code&gt;.txt (embedded as HyperShot.lang.&lt;code&gt;.txt), keyed by the English text.
    /// A string missing from a language file is shown in English.
    /// </summary>
    internal static class L
    {
        /// <summary>Interface languages: code, native name. "en" and "ru" are built in, the rest are files.</summary>
        public static readonly string[][] Languages =
        {
            new[] { "en", "English" }, new[] { "ru", "Русский" }, new[] { "uk", "Українська" },
            new[] { "de", "Deutsch" }, new[] { "fr", "Français" }, new[] { "es", "Español" },
            new[] { "it", "Italiano" }, new[] { "pt", "Português (Brasil)" }, new[] { "pl", "Polski" },
            new[] { "nl", "Nederlands" }, new[] { "tr", "Türkçe" }, new[] { "zh", "简体中文" },
            new[] { "ja", "日本語" }, new[] { "ko", "한국어" },
        };

        private static string code = "en";
        private static Dictionary<string, string> table;

        /// <summary>Current interface language code (en, ru, de…).</summary>
        public static string Code { get { return code; } }

        /// <summary>true = Russian interface.</summary>
        public static bool Ru { get { return code == "ru"; } }

        /// <summary>Normalises a UiLanguage value: a supported code, or "auto".</summary>
        public static string Normalize(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            if (v.Length == 0 || v == "auto" || v == "system") return "auto";
            foreach (string[] l in Languages)
                if (v == l[0] || v.StartsWith(l[0] + "-") || v.StartsWith(l[0] + "_")) return l[0];
            return "auto";
        }

        /// <summary>The supported language closest to the Windows display language (English if none).</summary>
        public static string SystemLanguage()
        {
            try
            {
                string n = Normalize(CultureInfo.CurrentUICulture.Name);
                if (n != "auto") return n;
            }
            catch (Exception) { }
            return "en";
        }

        /// <summary>Switches the interface to <paramref name="uiLanguage"/> (a code or "auto").</summary>
        public static void Set(string uiLanguage)
        {
            string c = Normalize(uiLanguage);
            if (c == "auto") c = SystemLanguage();
            if (c == code && (table != null || c == "en" || c == "ru")) return;
            code = c;
            table = c == "en" || c == "ru" ? null : Load(c);
        }

        public static string T(string en, string ru)
        {
            if (code == "en") return en;
            if (code == "ru") return ru;
            string v;
            if (table != null && table.TryGetValue(en, out v)) return v;
            return en;
        }

        /// <summary>
        /// Reads a language file: pairs of lines (English, then the translation), separated by blank lines;
        /// lines starting with # are comments. \n, \r and \\ are escapes.
        /// </summary>
        private static Dictionary<string, string> Load(string c)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using (Stream st = typeof(L).Assembly.GetManifestResourceStream("HyperShot.lang." + c + ".txt"))
                {
                    if (st == null) return d;
                    using (StreamReader r = new StreamReader(st, new UTF8Encoding(false)))
                    {
                        string key = null, line;
                        while ((line = r.ReadLine()) != null)
                        {
                            if (line.Length == 0) { key = null; continue; }
                            if (line.StartsWith("#")) continue;
                            if (key == null) key = Unescape(line);
                            else { d[key] = Unescape(line); key = null; }
                        }
                    }
                }
            }
            catch (Exception) { }
            return d;
        }

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n == 'r' ? '\r' : n == 't' ? '\t' : n);
                }
                else sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
