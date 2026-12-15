using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace HyperShot
{
    /// <summary>One recognised piece of a line (a word, or a few glued words) with its place on the image.</summary>
    internal sealed class OcrSpan
    {
        public string Text;
        public RectangleF Box;      // source-image pixels
        public bool SpaceBefore;    // a space separates it from the previous span of the same line
    }

    internal sealed class OcrTextLine
    {
        public readonly List<OcrSpan> Spans = new List<OcrSpan>();
        public RectangleF Box;
        public float Height;        // median word height, px
        public bool ParagraphBefore;
    }

    /// <summary>Recognition result: positioned lines and spans, in reading order.</summary>
    internal sealed class OcrDoc
    {
        public readonly List<OcrTextLine> Lines = new List<OcrTextLine>();
        public string Engines = "";
        public bool Translated;     // made by Translator.LayOut: one span per line, the font may shrink more to fit

        private List<OcrSpan> flat;
        private List<int> lineOf;

        public List<OcrSpan> Spans
        {
            get { Flatten(); return flat; }
        }

        public int LineOfSpan(int i)
        {
            Flatten();
            return lineOf[i];
        }

        private void Flatten()
        {
            if (flat != null) return;
            flat = new List<OcrSpan>();
            lineOf = new List<int>();
            for (int li = 0; li < Lines.Count; li++)
                foreach (OcrSpan s in Lines[li].Spans)
                {
                    flat.Add(s);
                    lineOf.Add(li);
                }
        }

        public string Text
        {
            get { Flatten(); return flat.Count == 0 ? "" : GetText(0, flat.Count - 1); }
        }

        /// <summary>Text of spans from..to (inclusive, reading order) with original line and paragraph breaks.</summary>
        public string GetText(int from, int to)
        {
            Flatten();
            if (flat.Count == 0) return "";
            if (from > to) { int t = from; from = to; to = t; }
            from = Math.Max(0, from);
            to = Math.Min(flat.Count - 1, to);
            StringBuilder sb = new StringBuilder();
            int prevLine = -1;
            for (int i = from; i <= to; i++)
            {
                int li = lineOf[i];
                if (prevLine >= 0)
                {
                    if (li != prevLine)
                    {
                        sb.Append("\r\n");
                        if (Lines[li].ParagraphBefore) sb.Append("\r\n");
                    }
                    else if (flat[i].SpaceBefore) sb.Append(' ');
                }
                sb.Append(flat[i].Text);
                prevLine = li;
            }
            return sb.ToString();
        }

        /// <summary>Joins lines inside paragraphs, removing hyphenation ("распо-\r\nзнавание").</summary>
        public static string JoinLines(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string[] paragraphs = Regex.Split(s, "\r\n\\s*\r\n");
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < paragraphs.Length; i++)
            {
                string p = Regex.Replace(paragraphs[i], "(\\p{L})-\r\n(\\p{Ll})", "$1$2");
                p = Regex.Replace(p, "\\s*\r\n\\s*", " ");
                if (i > 0) sb.Append("\r\n\r\n");
                sb.Append(p.Trim());
            }
            return sb.ToString();
        }
    }
}
