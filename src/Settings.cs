using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>Plain key=value settings in %APPDATA%\HyperShot\settings.ini.</summary>
    internal sealed class Settings
    {
        public string UiLanguage = "en";             // en | ru
        public string Theme = "system";              // system (follow Windows) | dark | light
        public string HotkeyCapture = "PrintScreen";
        public string HotkeyText = "Ctrl+PrintScreen";
        public string HotkeyVideo = "Shift+PrintScreen";
        public string VideoFolder = "";
        public string VideoFileNamePattern = "Video_{0:yyyy-MM-dd_HH-mm-ss}";
        public int VideoFps = 30;
        public bool VideoCursor = true;
        public int VideoCountdown = 3;
        public bool VideoSystemAudio = false;        // record what the speakers play
        public bool VideoMicrophone = false;         // record the default microphone
        public string OcrLanguage = "auto";          // "auto" or a tag like "ru", "en-US"
        public bool AskWhereToSave = true;
        public string SaveFolder = "";
        public string FileNamePattern = "Screenshot_{0:yyyy-MM-dd_HH-mm-ss}";
        public bool TextModeKeepOpen = true;         // Ctrl+PrtScr: show the text over the screenshot, or only copy
        public bool OcrJoinLines = false;            // copy text with lines joined into paragraphs
        public bool OcrUpscale = true;               // enlarge small captures before OCR
        public string OnlineOcrKey = "";             // Google Cloud Vision API key (OcrEngines=google), stays on this computer
        public string OcrEngines = "auto";           // auto (PaddleOCR + Windows) | paddle | windows | google (online)
        public Color PenColor = Color.FromArgb(255, 59, 48);
        public int PenWidth = 0;
        /// <summary>Default effect of the Redact tool: blur | pixelate | bar | frosted.</summary>
        public string RedactEffect = "blur";
        /// <summary>Video bitrate in Mbit/s; 0 = automatic (from size and frame rate).</summary>
        public int VideoBitrate = 0;
        /// <summary>Online translation of recognised text: off | google | deepl | claude.</summary>
        public string TranslateProvider = "off";
        /// <summary>Target language code (en, ru, de …); auto = the interface language.</summary>
        public string TranslateTo = "auto";
        public string GoogleTranslateKey = "";       // empty = OnlineOcrKey (one Google Cloud key can serve both)
        public string DeepLKey = "";
        public string ClaudeKey = "";
        public string ClaudeModel = "claude-opus-5-5";
        public List<SearchEngine> SearchEngines = new List<SearchEngine>();

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HyperShot"); }
        }

        public static string FilePath
        {
            get { return Path.Combine(Dir, "settings.ini"); }
        }

        public string EffectiveSaveFolder
        {
            get
            {
                if (!string.IsNullOrEmpty(SaveFolder)) return SaveFolder;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HyperShot");
            }
        }

        public string EffectiveVideoFolder
        {
            get
            {
                if (!string.IsNullOrEmpty(VideoFolder)) return VideoFolder;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "HyperShot");
            }
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) { s.SearchEngines = SearchEngine.Defaults(); s.Save(); return s; }
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "theme": { string t = v.ToLowerInvariant(); s.Theme = t == "dark" || t == "light" ? t : "system"; break; }
                        case "uilanguage": s.UiLanguage = v.ToLowerInvariant().StartsWith("ru") ? "ru" : "en"; break;
                        case "hotkeycapture": s.HotkeyCapture = v; break;
                        case "hotkeytext": s.HotkeyText = v; break;
                        case "hotkeyvideo": s.HotkeyVideo = v; break;
                        case "videofolder": s.VideoFolder = Environment.ExpandEnvironmentVariables(v); break;
                        case "videofilenamepattern": if (v.Length > 0) s.VideoFileNamePattern = v; break;
                        case "videocursor": s.VideoCursor = ParseBool(v, s.VideoCursor); break;
                        case "videosystemaudio": s.VideoSystemAudio = ParseBool(v, s.VideoSystemAudio); break;
                        case "videomicrophone": s.VideoMicrophone = ParseBool(v, s.VideoMicrophone); break;
                        case "videofps":
                            int fps;
                            if (int.TryParse(v, out fps)) s.VideoFps = Math.Max(5, Math.Min(60, fps));
                            break;
                        case "videocountdown":
                            int cd;
                            if (int.TryParse(v, out cd)) s.VideoCountdown = Math.Max(0, Math.Min(10, cd));
                            break;
                        case "ocrlanguage": s.OcrLanguage = v; break;
                        case "askwheretosave": s.AskWhereToSave = ParseBool(v, s.AskWhereToSave); break;
                        case "savefolder": s.SaveFolder = Environment.ExpandEnvironmentVariables(v); break;
                        case "filenamepattern": if (v.Length > 0) s.FileNamePattern = v; break;
                        case "textmodekeepopen": s.TextModeKeepOpen = ParseBool(v, s.TextModeKeepOpen); break;
                        case "ocrjoinlines": s.OcrJoinLines = ParseBool(v, s.OcrJoinLines); break;
                        case "ocrupscale": s.OcrUpscale = ParseBool(v, s.OcrUpscale); break;
                        case "onlineocrkey": s.OnlineOcrKey = v; break;
                        case "ocrengines": s.OcrEngines = v.ToLowerInvariant(); break;
                        case "pencolor":
                            try { s.PenColor = ColorTranslator.FromHtml(v); } catch (Exception) { }
                            break;
                        case "searchengine":
                            SearchEngine se = SearchEngine.Parse(v);
                            if (se != null) s.SearchEngines.Add(se);
                            break;
                        case "redacteffect": s.RedactEffect = HyperShot.RedactShape.Parse(v).ToString().ToLowerInvariant(); break;
                        case "translateprovider": s.TranslateProvider = v.ToLowerInvariant(); break;
                        case "translateto": if (v.Length > 0) s.TranslateTo = v; break;
                        case "googletranslatekey": s.GoogleTranslateKey = v; break;
                        case "deeplkey": s.DeepLKey = v; break;
                        case "claudekey": s.ClaudeKey = v; break;
                        case "claudemodel": if (v.Length > 0) s.ClaudeModel = v; break;
                        case "videobitrate":
                            int br;
                            if (int.TryParse(v, out br)) s.VideoBitrate = Math.Max(0, Math.Min(100, br));
                            break;
                        case "penwidth":
                            int w;
                            if (int.TryParse(v, out w)) s.PenWidth = Math.Max(0, Math.Min(60, w));
                            break;
                    }
                }
            }
            catch (Exception) { }
            if (s.SearchEngines.Count == 0) s.SearchEngines = SearchEngine.Defaults();
            L.Ru = s.UiLanguage == "ru";
            HyperShot.Theme.Apply(s.Theme);
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# HyperShot settings. Changes are picked up automatically within a couple of seconds.");
                sb.AppendLine("# Interface language: en | ru");
                sb.AppendLine("UiLanguage=" + UiLanguage);
                sb.AppendLine("# Interface theme: system (follows Windows) | dark | light");
                sb.AppendLine("Theme=" + Theme);
                sb.AppendLine("# Hotkey format: PrintScreen, Ctrl+PrintScreen, Ctrl+Alt+A, Shift+Win+S, F12 ...");
                sb.AppendLine("HotkeyCapture=" + HotkeyCapture);
                sb.AppendLine("HotkeyText=" + HotkeyText);
                sb.AppendLine("# Screen video: select a region, record it to MP4 (H.264). Press the same key again to stop.");
                sb.AppendLine("HotkeyVideo=" + HotkeyVideo);
                sb.AppendLine("# Empty = Videos\\HyperShot");
                sb.AppendLine("VideoFolder=" + VideoFolder);
                sb.AppendLine("VideoFileNamePattern=" + VideoFileNamePattern);
                sb.AppendLine("# Video bitrate in Mbit/s (1..100), 0 = automatic from the size and frame rate");
                sb.AppendLine("VideoBitrate=" + VideoBitrate);
                sb.AppendLine("# Frames per second, 5..60");
                sb.AppendLine("VideoFps=" + VideoFps);
                sb.AppendLine("# Draw the mouse pointer in the video");
                sb.AppendLine("VideoCursor=" + (VideoCursor ? "true" : "false"));
                sb.AppendLine("# Seconds before recording starts, 0 = start at once");
                sb.AppendLine("VideoCountdown=" + VideoCountdown);
                sb.AppendLine("# Sound in the video: what the speakers play / the default microphone (AAC)");
                sb.AppendLine("VideoSystemAudio=" + (VideoSystemAudio ? "true" : "false"));
                sb.AppendLine("VideoMicrophone=" + (VideoMicrophone ? "true" : "false"));
                sb.AppendLine("# auto = all installed OCR languages at once, best reading chosen word by word; ru+en-US = exactly these; ru = only one");
                sb.AppendLine("OcrLanguage=" + OcrLanguage);
                sb.AppendLine("# true = Save dialog (like LightShot); false = save straight into SaveFolder");
                sb.AppendLine("AskWhereToSave=" + (AskWhereToSave ? "true" : "false"));
                sb.AppendLine("# Empty = Pictures\\HyperShot");
                sb.AppendLine("SaveFolder=" + SaveFolder);
                sb.AppendLine("# .NET format string, {0} = current date/time");
                sb.AppendLine("FileNamePattern=" + FileNamePattern);
                sb.AppendLine("# Text mode (Ctrl+PrtScr): true = show recognised text over the screenshot, false = only copy and close");
                sb.AppendLine("TextModeKeepOpen=" + (TextModeKeepOpen ? "true" : "false"));
                sb.AppendLine("# Copy text with lines joined into paragraphs");
                sb.AppendLine("OcrJoinLines=" + (OcrJoinLines ? "true" : "false"));
                sb.AppendLine("# Enlarge small captures before recognition (better for small UI text)");
                sb.AppendLine("OcrUpscale=" + (OcrUpscale ? "true" : "false"));
                sb.AppendLine("# auto = PaddleOCR + Windows OCR, best reading word by word; paddle = only PaddleOCR; windows = only Windows OCR; google = online Google Cloud Vision (see OnlineOcrKey)");
                sb.AppendLine("OcrEngines=" + OcrEngines);
                sb.AppendLine("# Online recognition (OcrEngines=google, also reads handwriting): your Google Cloud Vision API key.");
                sb.AppendLine("# The selected area is sent to Google. Without a key or network the offline engines are used.");
                sb.AppendLine("OnlineOcrKey=" + OnlineOcrKey);
                sb.AppendLine("# Online translation of recognised text (T in the text view): off | google | deepl | claude.");
                sb.AppendLine("# The text is sent to the chosen service with your own key. TranslateTo: auto (= interface language) or en, ru, de ...");
                sb.AppendLine("TranslateProvider=" + TranslateProvider);
                sb.AppendLine("TranslateTo=" + TranslateTo);
                sb.AppendLine("# Google Cloud Translation API key; empty = use OnlineOcrKey");
                sb.AppendLine("GoogleTranslateKey=" + GoogleTranslateKey);
                sb.AppendLine("DeepLKey=" + DeepLKey);
                sb.AppendLine("# Anthropic API key and model for translation with Claude");
                sb.AppendLine("ClaudeKey=" + ClaudeKey);
                sb.AppendLine("ClaudeModel=" + ClaudeModel);
                sb.AppendLine("PenColor=" + ColorTranslator.ToHtml(Color.FromArgb(PenColor.R, PenColor.G, PenColor.B)));
                sb.AppendLine("# 0 = automatic");
                sb.AppendLine("PenWidth=" + PenWidth);
                sb.AppendLine("# Hide tool (B): blur | pixelate | bar | frosted; the mouse wheel switches it while drawing");
                sb.AppendLine("RedactEffect=" + RedactEffect);
                sb.AppendLine("# Reverse image search (the screenshot is sent to the site; OCR itself stays offline).");
                sb.AppendLine("# Name|upload URL|file or base64|form field|extra fields k=v&k2=v2 ({w} {h} {ts} are replaced)");
                foreach (SearchEngine e in SearchEngines)
                    sb.AppendLine("SearchEngine=" + e.ToString());
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        private static bool ParseBool(string v, bool def)
        {
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return def;
        }

        /// <summary>Parses "Ctrl+Shift+PrintScreen" into modifier flags + virtual key.</summary>
        public static bool TryParseHotkey(string text, out uint modifiers, out Keys key)
        {
            modifiers = 0;
            key = Keys.None;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                string pl = p.ToLowerInvariant();
                if (pl.Length == 0) continue;
                if (pl == "ctrl" || pl == "control") modifiers |= Native.MOD_CONTROL;
                else if (pl == "alt") modifiers |= Native.MOD_ALT;
                else if (pl == "shift") modifiers |= Native.MOD_SHIFT;
                else if (pl == "win") modifiers |= Native.MOD_WIN;
                else
                {
                    if (pl == "prtscr" || pl == "printscreen" || pl == "prtsc" || pl == "print") { key = Keys.PrintScreen; continue; }
                    try { key = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch (Exception) { return false; }
                }
            }
            return key != Keys.None;
        }
    }
}
