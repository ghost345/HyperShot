using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace HyperShot
{
    /// <summary>
    /// Optional online recognition with Google Cloud Vision (DOCUMENT_TEXT_DETECTION), which also reads handwriting.
    /// Chosen only in Settings → Recognition (OcrEngines=google) with the user's own API key; the selected area is
    /// sent to Google. The result has word boxes, so it is shown over the screenshot like the offline engines.
    /// </summary>
    internal static class OnlineOcr
    {
        public const string Mode = "google";
        private const string Endpoint = "https://vision.googleapis.com/v1/images:annotate?key=";

        public static Task<OcrDoc> RecognizeAsync(Bitmap source, string apiKey, string languageTag)
        {
            byte[] image = Encode(source);
            string lang = languageTag;
            return Task.Run(new Func<OcrDoc>(delegate { return Recognize(image, apiKey, lang); }));
        }

        private static byte[] Encode(Bitmap source)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                source.Save(ms, ImageFormat.Png);
                if (ms.Length < 6 * 1024 * 1024) return ms.ToArray();
            }
            // the request limit is ~10 MB of JSON: big areas go as JPEG
            using (MemoryStream ms = new MemoryStream())
            {
                ImageCodecInfo codec = null;
                foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                    if (c.FormatID == ImageFormat.Jpeg.Guid) codec = c;
                using (EncoderParameters ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    source.Save(ms, codec, ep);
                }
                return ms.ToArray();
            }
        }

        private static OcrDoc Recognize(byte[] image, string apiKey, string languageTag)
        {
            StringBuilder body = new StringBuilder();
            body.Append("{\"requests\":[{\"image\":{\"content\":\"").Append(Convert.ToBase64String(image)).Append("\"},");
            body.Append("\"features\":[{\"type\":\"DOCUMENT_TEXT_DETECTION\"}]");
            string hint = LanguageHint(languageTag);
            if (hint != null) body.Append(",\"imageContext\":{\"languageHints\":[\"").Append(hint).Append("\"]}");
            body.Append("}]}");

            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2 on .NET 4.5
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Endpoint + Uri.EscapeDataString(apiKey));
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            byte[] data = Encoding.UTF8.GetBytes(body.ToString());
            req.ContentLength = data.Length;
            using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);

            string json;
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    json = r.ReadToEnd();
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
                            if (err != null) msg = err;
                        }
                    }
                    catch (Exception) { }
                }
                throw new Exception(msg);
            }
            return Parse(json);
        }

        private static string LanguageHint(string tag)
        {
            if (string.IsNullOrEmpty(tag) || tag.Equals("auto", StringComparison.OrdinalIgnoreCase)) return null;
            int dash = tag.IndexOf('-');
            return (dash > 0 ? tag.Substring(0, dash) : tag).ToLowerInvariant();
        }

        private static string ErrorMessage(string json)
        {
            try
            {
                IDictionary root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary;
                IDictionary err = root == null ? null : root["error"] as IDictionary;
                return err == null ? null : err["message"] as string;
            }
            catch (Exception) { return null; }
        }

        // ------------------------------------------------------------------ response → OcrDoc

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

        private static float Num(object o)
        {
            if (o == null) return 0;
            return Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static RectangleF BoxOf(object poly)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (object v in List(Get(poly, "vertices")))
            {
                float x = Num(Get(v, "x")), y = Num(Get(v, "y"));
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y);
                x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
            }
            return x0 > x1 ? RectangleF.Empty : RectangleF.FromLTRB(x0, y0, x1, y1);
        }

        internal static OcrDoc Parse(string json)
        {
            object root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            object first = null;
            foreach (object r in List(Get(root, "responses"))) { first = r; break; }
            object error = Get(first, "error");
            if (error != null) throw new Exception(Get(error, "message") as string ?? "Google Cloud Vision error");

            OcrDoc doc = new OcrDoc();
            doc.Engines = "Google Cloud Vision";
            object full = Get(first, "fullTextAnnotation");
            bool firstPara = true;
            foreach (object pg in List(Get(full, "pages")))
                foreach (object block in List(Get(pg, "blocks")))
                    foreach (object para in List(Get(block, "paragraphs")))
                    {
                        OcrTextLine line = null;
                        bool paraStart = true;
                        bool spaceNext = false;
                        foreach (object word in List(Get(para, "words")))
                        {
                            StringBuilder text = new StringBuilder();
                            string brk = null;
                            foreach (object sym in List(Get(word, "symbols")))
                            {
                                text.Append(Get(sym, "text") as string);
                                brk = Get(Get(Get(sym, "property"), "detectedBreak"), "type") as string;
                            }
                            if (text.Length == 0) continue;
                            if (line == null)
                            {
                                line = new OcrTextLine();
                                line.ParagraphBefore = paraStart && !firstPara;
                                paraStart = false;
                                firstPara = false;
                                spaceNext = false;
                            }
                            OcrSpan span = new OcrSpan();
                            if (brk == "HYPHEN") text.Append('-');
                            span.Text = text.ToString();
                            span.Box = BoxOf(Get(word, "boundingBox"));
                            span.SpaceBefore = line.Spans.Count > 0 && spaceNext;
                            line.Spans.Add(span);
                            spaceNext = brk == "SPACE" || brk == "SURE_SPACE";
                            if (brk == "LINE_BREAK" || brk == "EOL_SURE_SPACE" || brk == "HYPHEN")
                            {
                                Finish(doc, line);
                                line = null;
                            }
                        }
                        if (line != null) Finish(doc, line);
                    }
            return doc;
        }

        private static void Finish(OcrDoc doc, OcrTextLine line)
        {
            if (line.Spans.Count == 0) return;
            RectangleF box = line.Spans[0].Box;
            List<float> hs = new List<float>();
            foreach (OcrSpan s in line.Spans)
            {
                box = RectangleF.Union(box, s.Box);
                hs.Add(s.Box.Height);
            }
            hs.Sort();
            line.Box = box;
            line.Height = Math.Max(4f, hs[hs.Count / 2]);
            doc.Lines.Add(line);
        }
    }
}
