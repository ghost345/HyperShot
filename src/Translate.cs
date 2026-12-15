using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace HyperShot
{
    /// <summary>
    /// Online translation of recognised text with the user's own key: Google Cloud Translation, DeepL or Claude.
    /// Only the text is sent (no image). Chosen in Settings → Recognition; used by T in the text view.
    /// </summary>
    internal static class Translator
    {
        public static readonly string[] Providers = { "off", "google", "deepl", "claude" };

        /// <summary>Target languages offered in Settings: code, English name, Russian name.</summary>
        public static readonly string[][] Languages =
        {
            new[] { "en", "English", "Английский" }, new[] { "ru", "Russian", "Русский" },
            new[] { "uk", "Ukrainian", "Украинский" }, new[] { "de", "German", "Немецкий" },
            new[] { "fr", "French", "Французский" }, new[] { "es", "Spanish", "Испанский" },
            new[] { "it", "Italian", "Итальянский" }, new[] { "pt", "Portuguese", "Португальский" },
            new[] { "pl", "Polish", "Польский" }, new[] { "nl", "Dutch", "Нидерландский" },
            new[] { "tr", "Turkish", "Турецкий" }, new[] { "zh", "Chinese", "Китайский" },
            new[] { "ja", "Japanese", "Японский" }, new[] { "ko", "Korean", "Корейский" },
        };

        public static string ProviderName(string p)
        {
            switch ((p ?? "").ToLowerInvariant())
            {
                case "google": return "Google Translate";
                case "deepl": return "DeepL";
                case "claude": return "Claude";
                default: return L.T("Off", "Выключен");
            }
        }

        public static string LanguageName(string code)
        {
            foreach (string[] l in Languages)
                if (string.Equals(l[0], code, StringComparison.OrdinalIgnoreCase)) return L.Ru ? l[2] : l[1];
            return code;
        }

        public static bool Enabled(Settings s)
        {
            string p = (s.TranslateProvider ?? "off").ToLowerInvariant();
            return p == "google" || p == "deepl" || p == "claude";
        }

        public static string Target(Settings s)
        {
            string t = (s.TranslateTo ?? "auto").Trim();
            if (t.Length == 0 || t.Equals("auto", StringComparison.OrdinalIgnoreCase)) return L.Ru ? "ru" : "en";
            return t.ToLowerInvariant();
        }

        public static string KeyFor(Settings s, string provider)
        {
            switch ((provider ?? "").ToLowerInvariant())
            {
                case "google": return s.GoogleTranslateKey.Length > 0 ? s.GoogleTranslateKey : s.OnlineOcrKey;
                case "deepl": return s.DeepLKey;
                case "claude": return s.ClaudeKey;
            }
            return "";
        }

        /// <summary>Translates every string of <paramref name="texts"/>; the result has the same length and order.</summary>
        public static Task<string[]> TranslateAsync(Settings s, string[] texts)
        {
            string provider = (s.TranslateProvider ?? "").ToLowerInvariant();
            string key = KeyFor(s, provider) ?? "";
            string target = Target(s);
            string model = string.IsNullOrEmpty(s.ClaudeModel) ? "claude-opus-5-5" : s.ClaudeModel;
            return Task.Run(new Func<string[]>(delegate
            {
                if (key.Trim().Length == 0) throw new Exception(L.T("no API key in Settings", "нет ключа API в настройках"));
                string[] r;
                switch (provider)
                {
                    case "google": r = Google(texts, key.Trim(), target); break;
                    case "deepl": r = DeepL(texts, key.Trim(), target); break;
                    case "claude": r = Claude(texts, key.Trim(), target, model); break;
                    default: throw new Exception(L.T("translation is off in Settings", "перевод выключен в настройках"));
                }
                if (r == null || r.Length != texts.Length) throw new Exception(L.T("unexpected answer", "неожиданный ответ"));
                return r;
            }));
        }

        // ------------------------------------------------------------------ providers

        private static string[] Google(string[] texts, string key, string target)
        {
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["q"] = texts;
            body["target"] = target;
            body["format"] = "text";
            string json = Post("https://translation.googleapis.com/language/translate/v2?key=" + Uri.EscapeDataString(key), Json(body), null);
            return ParseGoogle(json);
        }

        internal static string[] ParseGoogle(string json)
        {
            List<string> r = new List<string>();
            foreach (object t in List(Get(Get(Parse(json), "data"), "translations")))
                r.Add(WebUtilityDecode(Get(t, "translatedText") as string ?? ""));
            return r.ToArray();
        }

        private static string[] DeepL(string[] texts, string key, string target)
        {
            string host = key.EndsWith(":fx", StringComparison.OrdinalIgnoreCase) ? "https://api-free.deepl.com" : "https://api.deepl.com";
            string lang = target.ToUpperInvariant();
            if (lang == "EN") lang = "EN-US";
            else if (lang == "PT") lang = "PT-BR";
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["text"] = texts;
            body["target_lang"] = lang;
            string json = Post(host + "/v2/translate", Json(body), new[] { "Authorization", "DeepL-Auth-Key " + key });
            return ParseDeepL(json);
        }

        internal static string[] ParseDeepL(string json)
        {
            List<string> r = new List<string>();
            foreach (object t in List(Get(Parse(json), "translations")))
                r.Add(Get(t, "text") as string ?? "");
            return r.ToArray();
        }

        private static string[] Claude(string[] texts, string key, string target, string model)
        {
            string lang = LanguageNameEn(target);
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["role"] = "user";
            msg["content"] = Json(texts);
            Dictionary<string, object> effort = new Dictionary<string, object>();
            effort["effort"] = "low";
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["model"] = model;
            body["max_tokens"] = 16000;
            body["system"] =
                "You translate text recognised from a screenshot into " + lang + ". The user message is a JSON array of strings " +
                "(paragraphs, in order). Reply with only a JSON array of the same length: element i is the translation of string i. " +
                "Keep numbers, URLs, code, file names and product names as they are. If a string is already in " + lang +
                " or cannot be translated, copy it unchanged. No comments, no Markdown.";
            body["messages"] = new object[] { msg };
            // effort and the server-side fallback (another model answers when this one declines) only where supported
            bool modern = Regex.IsMatch(model, "^claude-(opus-5|fable-5|sonnet-5-5|mythos-5)");
            if (!model.StartsWith("claude-haiku-4")) body["output_config"] = effort;
            List<string> headers = new List<string> { "x-api-key", key, "anthropic-version", "2023-06-01" };
            if (modern)
            {
                body["fallbacks"] = "default";
                headers.Add("anthropic-beta");
                headers.Add("server-side-fallback-2026-07-01");
            }
            string json = Post("https://api.anthropic.com/v1/messages", Json(body), headers.ToArray());
            return ParseClaude(json, texts.Length);
        }

        internal static string[] ParseClaude(string json, int count)
        {
            object root = Parse(json);
            string stop = Get(root, "stop_reason") as string;
            if (stop == "refusal") throw new Exception(L.T("Claude declined to translate this text", "Claude отказался переводить этот текст"));
            StringBuilder text = new StringBuilder();
            foreach (object block in List(Get(root, "content")))
                if (Get(block, "type") as string == "text") text.Append(Get(block, "text") as string);
            string t = text.ToString();
            int a = t.IndexOf('['), b = t.LastIndexOf(']');
            if (a < 0 || b <= a)
            {
                if (stop == "max_tokens") throw new Exception(L.T("the text is too long", "текст слишком длинный"));
                throw new Exception(L.T("unexpected answer", "неожиданный ответ"));
            }
            List<string> r = new List<string>();
            foreach (object o in List(Parse(t.Substring(a, b - a + 1)))) r.Add(o == null ? "" : o.ToString());
            if (r.Count != count) throw new Exception(L.T("unexpected answer", "неожиданный ответ"));
            return r.ToArray();
        }

        private static string LanguageNameEn(string code)
        {
            foreach (string[] l in Languages)
                if (string.Equals(l[0], code, StringComparison.OrdinalIgnoreCase)) return l[1];
            return "the language with code \"" + code + "\"";
        }

        // ------------------------------------------------------------------ HTTP / JSON

        private static string Post(string url, string body, string[] headers)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2 on .NET 4.5
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 90000;
            req.ReadWriteTimeout = 90000;
            if (headers != null)
                for (int i = 0; i + 1 < headers.Length; i += 2) req.Headers[headers[i]] = headers[i + 1];
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            try
            {
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch (WebException ex)
            {
                string msg = ex.Message;
                if (ex.Response != null)
                {
                    try
                    {
                        using (StreamReader r = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            string err = ErrorMessage(r.ReadToEnd());
                            if (!string.IsNullOrEmpty(err)) msg = err;
                        }
                    }
                    catch (Exception) { }
                }
                throw new Exception(msg);
            }
        }

        /// <summary>Error text of Google ({error:{message}}), Claude ({error:{message}}) and DeepL ({message}).</summary>
        internal static string ErrorMessage(string json)
        {
            try
            {
                object root = Parse(json);
                object err = Get(root, "error");
                string m = Get(err, "message") as string;
                if (m == null) m = err as string;
                if (m == null) m = Get(root, "message") as string;
                return m;
            }
            catch (Exception) { return null; }
        }

        private static string Json(object o)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return js.Serialize(o);
        }

        private static object Parse(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return js.DeserializeObject(json);
        }

        private static object Get(object o, string key)
        {
            IDictionary d = o as IDictionary;
            return d != null && d.Contains(key) ? d[key] : null;
        }

        private static IEnumerable List(object o)
        {
            IEnumerable e = o as IEnumerable;
            return e != null && !(o is string) ? e : new object[0];
        }

        /// <summary>Google may return HTML entities (&amp;#39;) even with format=text.</summary>
        private static string WebUtilityDecode(string s)
        {
            return s.IndexOf('&') < 0 ? s : WebUtility.HtmlDecode(s);
        }

        // ------------------------------------------------------------------ layout of the translation

        /// <summary>
        /// Builds a document with the translation laid over the original lines: each paragraph is translated as a
        /// whole and its words are spread over the paragraph's line boxes in proportion to their widths.
        /// </summary>
        public static OcrDoc LayOut(OcrDoc source, List<int[]> paragraphs, string[] translated)
        {
            OcrDoc d = new OcrDoc();
            d.Engines = source.Engines;
            d.Translated = true;
            for (int p = 0; p < paragraphs.Count; p++)
            {
                int first = paragraphs[p][0], last = paragraphs[p][1];
                string[] words = Regex.Split((translated[p] ?? "").Trim(), "\\s+");
                if (words.Length == 1 && words[0].Length == 0) words = new string[0];
                // total length of words, and the cumulative width share of each line
                float total = 0;
                for (int i = first; i <= last; i++) total += Math.Max(1f, source.Lines[i].Box.Width);
                int chars = 0;
                foreach (string w in words) chars += w.Length + 1;
                int wi = 0, used = 0;
                float acc = 0;
                for (int i = first; i <= last; i++)
                {
                    OcrTextLine src = source.Lines[i];
                    acc += Math.Max(1f, src.Box.Width);
                    int goal = i == last ? int.MaxValue : (int)Math.Round(chars * acc / total);
                    StringBuilder sb = new StringBuilder();
                    // at least one word per line while words remain, so no line is left empty in the middle
                    while (wi < words.Length && (sb.Length == 0 || used + words[wi].Length / 2 < goal))
                    {
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(words[wi]);
                        used += words[wi].Length + 1;
                        wi++;
                        if (words.Length - wi < last - i && sb.Length > 0) break;
                    }
                    OcrTextLine line = new OcrTextLine();
                    line.Box = src.Box;
                    line.Height = src.Height;
                    line.ParagraphBefore = src.ParagraphBefore;
                    if (sb.Length > 0)
                    {
                        OcrSpan sp = new OcrSpan();
                        sp.Text = sb.ToString();
                        sp.Box = src.Box;
                        line.Spans.Add(sp);
                        d.Lines.Add(line);
                    }
                }
            }
            return d;
        }

        /// <summary>Paragraphs of the document as [first line, last line] and their text with lines joined.</summary>
        public static List<int[]> Paragraphs(OcrDoc doc, List<string> texts)
        {
            List<int[]> r = new List<int[]>();
            int start = 0;
            for (int i = 1; i <= doc.Lines.Count; i++)
            {
                if (i < doc.Lines.Count && !doc.Lines[i].ParagraphBefore) continue;
                StringBuilder sb = new StringBuilder();
                for (int j = start; j < i; j++)
                {
                    if (j > start) sb.Append("\r\n");
                    for (int k = 0; k < doc.Lines[j].Spans.Count; k++)
                    {
                        if (k > 0 && doc.Lines[j].Spans[k].SpaceBefore) sb.Append(' ');
                        sb.Append(doc.Lines[j].Spans[k].Text);
                    }
                }
                r.Add(new[] { start, i - 1 });
                texts.Add(OcrDoc.JoinLines(sb.ToString()));
                start = i;
            }
            return r;
        }
    }
}
