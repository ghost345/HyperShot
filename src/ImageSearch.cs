using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace HyperShot
{
    /// <summary>
    /// One reverse image search engine. Settings line format:
    /// SearchEngine=Name|UploadURL|file or base64|form field|extra fields (k=v&amp;k2=v2, {w} {h} {ts} are replaced)
    /// </summary>
    internal sealed class SearchEngine
    {
        public string Name;
        public string Url;
        public bool Base64;
        public string Field;
        public string Extra = "";

        public static SearchEngine Parse(string line)
        {
            string[] p = line.Split('|');
            if (p.Length < 4) return null;
            SearchEngine e = new SearchEngine();
            e.Name = p[0].Trim();
            e.Url = p[1].Trim();
            e.Base64 = p[2].Trim().Equals("base64", StringComparison.OrdinalIgnoreCase);
            e.Field = p[3].Trim();
            if (p.Length > 4) e.Extra = p[4].Trim();
            if (e.Name.Length == 0 || e.Url.Length == 0 || e.Field.Length == 0) return null;
            return e;
        }

        public override string ToString()
        {
            return Name + "|" + Url + "|" + (Base64 ? "base64" : "file") + "|" + Field + (Extra.Length > 0 ? "|" + Extra : "");
        }

        public static List<SearchEngine> Defaults()
        {
            List<SearchEngine> list = new List<SearchEngine>();
            list.Add(Parse("Google Lens|https://lens.google.com/v3/upload?hl=ru&st={ts}|file|encoded_image|processed_image_dimensions={w},{h}"));
            list.Add(Parse("Яндекс Картинки|https://yandex.ru/images/search?rpt=imageview|file|upfile"));
            list.Add(Parse("Bing Visual Search|https://www.bing.com/images/search?view=detailv2&iss=sbiupload&FORM=SBIIDP|base64|imageBin"));
            list.Add(Parse("TinEye|https://tineye.com/search|file|image"));
            return list;
        }
    }

    /// <summary>
    /// Opens the default browser on a tiny local page that posts the screenshot to the engine's upload form,
    /// exactly as if the user had dropped the file on the site. No API keys, results open in the user's browser.
    /// </summary>
    internal static class ImageSearch
    {
        public static void Search(Bitmap source, SearchEngine engine)
        {
            string dir = Path.Combine(Path.GetTempPath(), "HyperShot");
            Directory.CreateDirectory(dir);
            CleanupOld(dir);

            byte[] png;
            int w, h;
            using (Bitmap bmp = Downscale(source, 2048))
            {
                w = bmp.Width;
                h = bmp.Height;
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    png = ms.ToArray();
                }
            }
            string b64 = Convert.ToBase64String(png);
            string ts = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds).ToString();

            string action = engine.Url.Replace("{ts}", ts);
            StringBuilder extra = new StringBuilder();
            if (!string.IsNullOrEmpty(engine.Extra))
            {
                foreach (string kv in engine.Extra.Split('&'))
                {
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = kv.Substring(0, eq);
                    string v = kv.Substring(eq + 1).Replace("{w}", w.ToString()).Replace("{h}", h.ToString()).Replace("{ts}", ts);
                    extra.Append("<input type=\"hidden\" name=\"" + Html(k) + "\" value=\"" + Html(v) + "\">\n");
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>HyperShot → " + Html(engine.Name) + "</title>\n");
            sb.Append("<style>body{background:#1e1f24;color:#e8eaf0;font:15px 'Segoe UI',sans-serif;display:flex;align-items:center;justify-content:center;height:90vh}</style></head>\n<body>\n");
            sb.Append(L.T("<div id=\"msg\">Sending the screenshot to ", "<div id=\"msg\">Отправляю снимок в ") + Html(engine.Name) + "…</div>\n");
            sb.Append("<form id=\"f\" method=\"POST\" enctype=\"multipart/form-data\" action=\"" + Html(action) + "\">\n");
            sb.Append(extra.ToString());
            if (engine.Base64)
                sb.Append("<input type=\"hidden\" name=\"" + Html(engine.Field) + "\" id=\"data\">\n");
            else
                sb.Append("<input type=\"file\" name=\"" + Html(engine.Field) + "\" id=\"file\" style=\"display:none\">\n");
            sb.Append("</form>\n<script>\nvar b64='").Append(b64).Append("';\n");
            sb.Append("try{\n");
            if (engine.Base64)
            {
                sb.Append(" document.getElementById('data').value=b64;\n");
            }
            else
            {
                sb.Append(" var bin=atob(b64),arr=new Uint8Array(bin.length);for(var i=0;i<bin.length;i++)arr[i]=bin.charCodeAt(i);\n");
                sb.Append(" var file=new File([arr],'screenshot.png',{type:'image/png'});\n");
                sb.Append(" var dt=new DataTransfer();dt.items.add(file);document.getElementById('file').files=dt.files;\n");
            }
            sb.Append(" document.getElementById('f').submit();\n");
            sb.Append(L.T("}catch(e){document.getElementById('msg').textContent='Could not send the screenshot: '+e;}\n</script>\n</body></html>", "}catch(e){document.getElementById('msg').textContent='Не удалось отправить снимок: '+e;}\n</script>\n</body></html>"));

            string path = Path.Combine(dir, "search_" + ts + ".html");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            ProcessStartInfo psi = new ProcessStartInfo(path);
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        private static Bitmap Downscale(Bitmap src, int maxSide)
        {
            int longSide = Math.Max(src.Width, src.Height);
            double k = longSide > maxSide ? (double)maxSide / longSide : 1.0;
            int w = Math.Max(1, (int)Math.Round(src.Width * k));
            int h = Math.Max(1, (int)Math.Round(src.Height * k));
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = k < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return dst;
        }

        private static void CleanupOld(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "search_*.html"))
                    if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddMinutes(-10)) File.Delete(f);
            }
            catch (Exception) { }
        }

        private static string Html(string s)
        {
            return s.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
