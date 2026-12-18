using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace HyperShot
{
    internal sealed class OWord
    {
        public string Text;
        public double L, T, R, B;
        public int Eng;

        public OWord(string text, double l, double t, double r, double b, int eng)
        {
            Text = text; L = l; T = t; R = r; B = b; Eng = eng;
        }
    }

    internal sealed class OLine
    {
        public readonly List<OWord> Words = new List<OWord>();
        public double L = double.MaxValue, T = double.MaxValue, R = double.MinValue, B = double.MinValue;
        public int Eng;

        public void Add(OWord w)
        {
            Words.Add(w);
            L = Math.Min(L, w.L); T = Math.Min(T, w.T);
            R = Math.Max(R, w.R); B = Math.Max(B, w.B);
        }
    }

    /// <summary>
    /// Combines the output of several single-language OCR engines (e.g. ru + en) word by word.
    /// The Windows engine reports no confidence, so each variant is judged by how "broken" it looks:
    /// mixed Cyrillic/Latin inside one word, digits inside words (d11, Comp1eted, 0CR, pe3ynbTaTa),
    /// stray symbols, odd casing. Variants that only differ by look-alike letters (Все / Bce) are decided
    /// by the script of the surrounding words.
    /// </summary>
    internal static class OcrFusion
    {
        private sealed class Group
        {
            public readonly List<OLine> Lines = new List<OLine>();
            public double L = double.MaxValue, T = double.MaxValue, R = double.MinValue, B = double.MinValue;
            public double H;

            public void Add(OLine l)
            {
                Lines.Add(l);
                L = Math.Min(L, l.L); T = Math.Min(T, l.T);
                R = Math.Max(R, l.R); B = Math.Max(B, l.B);
            }
        }

        private sealed class Candidate
        {
            public int Eng;
            public List<OWord> Words;
            public string Text;
            public double Score;   // lower is better
            public double L, R, T, B;
        }

        private sealed class Cluster
        {
            public readonly List<OWord> Words = new List<OWord>();
            public double L, R;
            public List<Candidate> Candidates;
            public Candidate Chosen;
            public bool Ambiguous;
        }

        /// <param name="cyrillicEngine">per engine: true if its language is written in Cyrillic (ru, uk, be, bg, sr...)</param>
        public static OcrDoc Combine(List<List<OLine>> perEngine, bool[] cyrillicEngine)
        {
            return Combine(perEngine, cyrillicEngine, null);
        }

        /// <param name="family">per engine: which model it is (runs of one model at other scales share a family);
        /// agreement between different families counts as a vote</param>
        public static OcrDoc Combine(List<List<OLine>> perEngine, bool[] cyrillicEngine, int[] family)
        {
            // Look-alike letters inside one word are unified first: "Windоws" (Cyrillic о) → "Windows",
            // "пpивет" (Latin p) → "привет".
            for (int e = 0; e < perEngine.Count; e++)
                foreach (OLine l in perEngine[e])
                {
                    l.Eng = e;   // engine number = position in the list, whatever the caller set
                    foreach (OWord w in l.Words)
                    {
                        w.Eng = e;
                        w.Text = NormalizeScript(w.Text);
                    }
                }

            List<Group> groups = BuildGroups(perEngine);
            int globalCyr = 0, globalLat = 0;
            List<List<Cluster>> all = new List<List<Cluster>>();

            foreach (Group g in groups)
            {
                g.H = MedianHeight(g);
                List<Cluster> clusters = BuildClusters(g);
                foreach (Cluster c in clusters)
                {
                    Decide(c, g.H, cyrillicEngine, family);
                    if (!c.Ambiguous) VoteScript(c.Chosen.Text, ref globalCyr, ref globalLat);
                }
                all.Add(clusters);
            }

            // Look-alike variants (Все / Bce, МАХ / MAX): follow the nearest real word, then the line, then the text.
            for (int gi = 0; gi < groups.Count; gi++)
            {
                List<Cluster> clusters = all[gi];
                int lineCyr = 0, lineLat = 0;
                foreach (Cluster c in clusters)
                    if (!c.Ambiguous) VoteScript(c.Chosen.Text, ref lineCyr, ref lineLat);
                for (int k = 0; k < clusters.Count; k++)
                {
                    Cluster c = clusters[k];
                    if (!c.Ambiguous) continue;
                    // The nearest real words on each side decide; if they disagree, the closer one wins.
                    int want = 0; // +1 Cyrillic, -1 Latin
                    int left = -1, right = -1;
                    for (int j = k - 1; j >= 0; j--) if (!clusters[j].Ambiguous && ScriptOf(clusters[j].Chosen.Text) != 0) { left = j; break; }
                    for (int j = k + 1; j < clusters.Count; j++) if (!clusters[j].Ambiguous && ScriptOf(clusters[j].Chosen.Text) != 0) { right = j; break; }
                    int ls = left >= 0 ? ScriptOf(clusters[left].Chosen.Text) : 0;
                    int rs = right >= 0 ? ScriptOf(clusters[right].Chosen.Text) : 0;
                    if (ls != 0 && (rs == 0 || rs == ls)) want = ls;
                    else if (rs != 0 && ls == 0) want = rs;
                    else if (ls != 0 && rs != 0)
                        want = (c.L - clusters[left].R) <= (clusters[right].L - c.R) ? ls : rs;
                    if (want == 0 && lineCyr != lineLat) want = lineCyr > lineLat ? 1 : -1;
                    if (want == 0 && globalCyr != globalLat) want = globalCyr > globalLat ? 1 : -1;
                    Candidate pick = null;
                    if (want != 0)
                        foreach (Candidate cand in c.Candidates)
                            if (ScriptOf(cand.Text) == want) { pick = cand; break; }
                    c.Chosen = pick ?? c.Candidates[0];
                }
            }

            // Positioned lines in reading order, blank line where the gap suggests a new paragraph.
            OcrDoc doc = new OcrDoc();
            Group prev = null;
            for (int gi = 0; gi < groups.Count; gi++)
            {
                Group g = groups[gi];
                OcrTextLine line = new OcrTextLine();
                Candidate pc = null;
                float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
                foreach (Cluster c in all[gi])
                {
                    Candidate cur = c.Chosen;
                    if (cur == null || string.IsNullOrEmpty(cur.Text)) continue;
                    OcrSpan span = new OcrSpan();
                    span.Text = FixDigits(cur.Text);
                    span.Box = RectangleF.FromLTRB((float)cur.L, (float)cur.T, (float)cur.R, (float)cur.B);
                    span.SpaceBefore = pc != null && NeedSpace(pc.Text, pc.R, cur.Text, cur.L, g.H);
                    line.Spans.Add(span);
                    l = Math.Min(l, span.Box.Left); t = Math.Min(t, span.Box.Top);
                    r = Math.Max(r, span.Box.Right); b = Math.Max(b, span.Box.Bottom);
                    pc = cur;
                }
                if (line.Spans.Count == 0) continue;
                line.Box = RectangleF.FromLTRB(l, t, r, b);
                line.Height = (float)g.H;
                if (prev != null)
                {
                    double gap = g.T - prev.B;
                    double lineH = Math.Max(g.H, prev.H);
                    line.ParagraphBefore = gap > lineH * 0.9;
                }
                // safety net: a word that sits on top of a word already placed in another line is a duplicate
                for (int si = line.Spans.Count - 1; si >= 0; si--)
                    if (OverlapsPlaced(doc, line.Spans[si].Box)) line.Spans.RemoveAt(si);
                if (line.Spans.Count == 0) continue;
                if (line.Spans.Count > 0) line.Spans[0].SpaceBefore = false;

                doc.Lines.Add(line);
                prev = g;
            }
            return doc;
        }

        private static bool OverlapsPlaced(OcrDoc doc, RectangleF box)
        {
            float area = box.Width * box.Height;
            if (area <= 0) return false;
            foreach (OcrTextLine other in doc.Lines)
            {
                if (!other.Box.IntersectsWith(box)) continue;
                foreach (OcrSpan sp in other.Spans)
                {
                    RectangleF x = RectangleF.Intersect(sp.Box, box);
                    if (x.Width <= 0 || x.Height <= 0) continue;
                    float small = Math.Min(area, sp.Box.Width * sp.Box.Height);
                    if (x.Width * x.Height > small * 0.5f) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ grouping

        private static List<Group> BuildGroups(List<List<OLine>> perEngine)
        {
            List<Group> groups = new List<Group>();
            for (int e = 0; e < perEngine.Count; e++)
            {
                foreach (OLine line in perEngine[e])
                {
                    if (line.Words.Count == 0) continue;
                    // Same visual row = same output line. Windows sometimes returns pieces of one row
                    // ("Add-WindowsCapability", "-Online", "-Name") as separate lines in odd order.
                    Group best = null;
                    double bestOv = 0;
                    foreach (Group g in groups)
                    {
                        double minH = Math.Max(1e-6, Math.Min(line.B - line.T, g.B - g.T));
                        double maxH = Math.Max(line.B - line.T, g.B - g.T);
                        double vov = Overlap(line.T, line.B, g.T, g.B) / minH;
                        double hov = Overlap(line.L, line.R, g.L, g.R);
                        double hgap = Math.Max(line.L - g.R, g.L - line.R);
                        bool near = hov > 0 || hgap < Math.Min(maxH, minH * 3.0) * 3.0;
                        if (vov > 0.5 && near && vov > bestOv) { best = g; bestOv = vov; }
                    }
                    if (best != null) { best.Add(line); continue; }
                    Group ng = new Group();
                    ng.Add(line);
                    if (e == 0) groups.Add(ng);
                    else
                    {
                        // a line only the secondary engine saw: put it before the first line that starts below it
                        int at = groups.Count;
                        for (int i = 0; i < groups.Count; i++)
                            if (groups[i].T > ng.T && Overlap(groups[i].L, groups[i].R, ng.L, ng.R) > 0) { at = i; break; }
                        groups.Insert(at, ng);
                    }
                }
            }
            // A group grows as lines join it, so after the first pass two groups can end up covering the same row
            // (e.g. PaddleOCR missed the middle of a line, and the Windows line spanning both pieces joined only
            // the first one). Merge such groups until nothing changes, or their words would appear twice.
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = 0; i < groups.Count && !merged; i++)
                    for (int j = i + 1; j < groups.Count && !merged; j++)
                    {
                        if (!SameRow(groups[i].T, groups[i].B, groups[i].L, groups[i].R, groups[j].T, groups[j].B, groups[j].L, groups[j].R)) continue;
                        foreach (OLine l in groups[j].Lines) groups[i].Add(l);
                        groups.RemoveAt(j);
                        merged = true;
                    }
            }
            return groups;
        }

        private static bool SameRow(double t1, double b1, double l1, double r1, double t2, double b2, double l2, double r2)
        {
            double minH = Math.Max(1e-6, Math.Min(b1 - t1, b2 - t2));
            double maxH = Math.Max(b1 - t1, b2 - t2);
            double vov = Overlap(t1, b1, t2, b2) / minH;
            double hov = Overlap(l1, r1, l2, r2);
            double hgap = Math.Max(l1 - r2, l2 - r1);
            return vov > 0.5 && (hov > 0 || hgap < Math.Min(maxH, minH * 3.0) * 3.0);
        }

        private static List<Cluster> BuildClusters(Group g)
        {
            List<OWord> words = new List<OWord>();
            foreach (OLine l in g.Lines) words.AddRange(l.Words);
            words.Sort(delegate(OWord a, OWord b) { return a.L.CompareTo(b.L); });

            List<Cluster> clusters = new List<Cluster>();
            Cluster cur = null;
            foreach (OWord w in words)
            {
                double tol = Math.Min(w.R - w.L, g.H) * 0.15;
                if (cur != null && w.L < cur.R - tol)
                {
                    cur.Words.Add(w);
                    cur.R = Math.Max(cur.R, w.R);
                }
                else
                {
                    cur = new Cluster();
                    cur.Words.Add(w);
                    cur.L = w.L;
                    cur.R = w.R;
                    clusters.Add(cur);
                }
            }
            return clusters;
        }

        private static void Decide(Cluster c, double h, bool[] cyrillicEngine, int[] family)
        {
            SortedDictionary<int, List<OWord>> byEng = new SortedDictionary<int, List<OWord>>();
            foreach (OWord w in c.Words)
            {
                List<OWord> list;
                if (!byEng.TryGetValue(w.Eng, out list)) { list = new List<OWord>(); byEng[w.Eng] = list; }
                list.Add(w);
            }
            c.Candidates = new List<Candidate>();
            foreach (KeyValuePair<int, List<OWord>> kv in byEng)
            {
                Candidate cand = new Candidate();
                cand.Eng = kv.Key;
                cand.Words = kv.Value;
                cand.Text = JoinWords(kv.Value, h);
                cand.L = double.MaxValue; cand.R = double.MinValue;
                cand.T = double.MaxValue; cand.B = double.MinValue;
                double s = 0;
                foreach (OWord w in kv.Value)
                {
                    s += Penalty(w.Text);
                    cand.L = Math.Min(cand.L, w.L);
                    cand.R = Math.Max(cand.R, w.R);
                    cand.T = Math.Min(cand.T, w.T);
                    cand.B = Math.Max(cand.B, w.B);
                }
                // A reading that skipped part of the area must not win just because it has less to get wrong.
                double missing = (c.R - c.L) - (cand.R - cand.L);
                if (h > 0 && missing > h * 0.5) s += 1.2 * (missing - h * 0.5) / h;
                cand.Score = s;
                c.Candidates.Add(cand);
            }

            // Votes: every other model (family) that read exactly the same text makes this reading more likely.
            for (int i = 0; i < c.Candidates.Count; i++)
            {
                HashSet<int> agree = new HashSet<int>();
                int fi = FamilyOf(family, c.Candidates[i].Eng);
                for (int j = 0; j < c.Candidates.Count; j++)
                {
                    if (i == j) continue;
                    int fj = FamilyOf(family, c.Candidates[j].Eng);
                    if (fj != fi && c.Candidates[j].Text == c.Candidates[i].Text) agree.Add(fj);
                }
                c.Candidates[i].Score -= 0.9 * agree.Count;
            }

            // Variants that read the same once look-alike letters are unified: shape can't tell them apart.
            if (c.Candidates.Count > 1)
            {
                string sk = Skeleton(c.Candidates[0].Text);
                bool same = true, differ = false;
                for (int i = 1; i < c.Candidates.Count; i++)
                {
                    if (Skeleton(c.Candidates[i].Text) != sk) same = false;
                    if (c.Candidates[i].Text != c.Candidates[0].Text) differ = true;
                }
                if (same && differ)
                {
                    // ...unless one of them is itself broken (mixed scripts inside a word)
                    double min = double.MaxValue, max = double.MinValue;
                    foreach (Candidate cand in c.Candidates) { min = Math.Min(min, cand.Score); max = Math.Max(max, cand.Score); }
                    if (max - min < 0.01) { c.Ambiguous = true; c.Chosen = c.Candidates[0]; return; }
                }
            }

            // Lowest penalty wins. On a tie, trust the engine whose own alphabet the word is written in
            // (the Russian model reading an English word is the weaker reader, and vice versa); then engine order.
            double minScore = double.MaxValue;
            foreach (Candidate cand in c.Candidates) minScore = Math.Min(minScore, cand.Score);
            List<Candidate> tied = new List<Candidate>();
            bool hasCyr = false, hasLat = false;
            foreach (Candidate cand in c.Candidates)
            {
                if (cand.Score > minScore + 1e-9) continue;
                tied.Add(cand);
                int sc = ScriptOf(cand.Text);
                if (sc > 0) hasCyr = true;
                if (sc < 0) hasLat = true;
            }
            if (hasCyr && hasLat)
            {
                // Equally clean readings in different alphabets ("пришли" / "npuwnu").
                // A Cyrillic model happily reads Latin text as Latin, so if it produced Cyrillic letters that have
                // no Latin twin (п, и, ш, л, д, ж...), the word really is Cyrillic: the Latin model just had no choice.
                foreach (Candidate cand in tied)
                {
                    bool engCyr = cyrillicEngine != null && cand.Eng < cyrillicEngine.Length && cyrillicEngine[cand.Eng];
                    if (engCyr && ScriptOf(cand.Text) > 0 && HasUniqueCyrillic(cand.Text)) { c.Chosen = cand; return; }
                }
                // Otherwise let the neighbouring words decide.
                c.Candidates = tied;
                c.Ambiguous = true;
                c.Chosen = tied[0];
                return;
            }

            Candidate best = null;
            bool bestNative = false;
            foreach (Candidate cand in tied)
            {
                int sc = ScriptOf(cand.Text);
                bool engCyr = cyrillicEngine != null && cand.Eng < cyrillicEngine.Length && cyrillicEngine[cand.Eng];
                bool native = sc != 0 && ((sc > 0) == engCyr);
                bool better;
                if (best == null || cand.Score < best.Score - 1e-9) better = true;
                else if (cand.Score > best.Score + 1e-9) better = false;
                else
                {
                    // OCR drops characters far more often than it invents them: prefer the fuller reading
                    int lc = CoreLength(cand.Text), lb = CoreLength(best.Text);
                    better = lc != lb ? lc > lb : (native && !bestNative);
                }
                if (better)
                {
                    best = cand;
                    bestNative = native;
                }
            }
            c.Chosen = best;
        }

        // ------------------------------------------------------------------ scoring

        private static int CoreLength(string s)
        {
            int n = 0;
            foreach (char ch in s) if (char.IsLetterOrDigit(ch)) n++;
            return n;
        }

        private static int FamilyOf(int[] family, int eng)
        {
            return family != null && eng < family.Length ? family[eng] : eng;
        }

        // Cyrillic → Latin look-alikes, including shapes the neural recogniser confuses (п/n, г/r, ь/b, т/t).
        private const string CyrTwins = "АВЕКМНОРСТХУаеорсухіІјЈѕЅкпгьт";
        private const string LatTwins = "ABEKMHOPCTXYaeopcyxiIjJsSknrbt";
        // Latin → Cyrillic: only true twins.
        private const string LatStrict = "ABEKMHOPCTXYaeopcyx";
        private const string CyrStrict = "АВЕКМНОРСТХУаеорсух";

        /// <summary>
        /// In a word that mixes alphabets, converts the look-alike letters to the alphabet that has letters
        /// without a twin: "НурегShоt" → "HyperShot" (S, h are only Latin), "пpивeт" → "привет".
        /// </summary>
        internal static string NormalizeScript(string w)
        {
            if (string.IsNullOrEmpty(w)) return w;
            char[] c = w.ToCharArray();
            int i = 0;
            bool changed = false;
            while (i < c.Length)
            {
                if (!char.IsLetter(c[i])) { i++; continue; }
                int j = i;
                while (j < c.Length && char.IsLetter(c[j])) j++;
                int cyr = 0, lat = 0, cyrOwn = 0, latOwn = 0;
                for (int k = i; k < j; k++)
                {
                    if (IsCyr(c[k])) { cyr++; if (CyrTwins.IndexOf(c[k]) < 0) cyrOwn++; }
                    else if (IsLat(c[k])) { lat++; if (LatStrict.IndexOf(c[k]) < 0) latOwn++; }
                }
                if (cyr > 0 && lat > 0)
                {
                    if (latOwn > 0 && cyrOwn == 0)
                    {
                        for (int k = i; k < j; k++) { int t = CyrTwins.IndexOf(c[k]); if (t >= 0) { c[k] = LatTwins[t]; changed = true; } }
                    }
                    else if (cyrOwn > 0 && latOwn == 0)
                    {
                        for (int k = i; k < j; k++) { int t = LatStrict.IndexOf(c[k]); if (t >= 0) { c[k] = CyrStrict[t]; changed = true; } }
                    }
                }
                i = j;
            }
            return changed ? new string(c) : w;
        }

        private static bool IsCyr(char ch) { return ch >= 'Ѐ' && ch <= 'ӿ'; }

        private static bool IsLat(char ch)
        {
            return (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= 'À' && ch <= 'ɏ' && ch != '×' && ch != '÷');
        }

        private static void CountScripts(string s, ref int cyr, ref int lat)
        {
            foreach (char ch in s)
            {
                if (IsCyr(ch)) cyr++;
                else if (IsLat(ch)) lat++;
            }
        }

        /// <summary>+1 mostly Cyrillic, -1 mostly Latin, 0 no letters / even.</summary>
        private static int ScriptOf(string s)
        {
            int c = 0, l = 0;
            CountScripts(s, ref c, ref l);
            return c > l ? 1 : (l > c ? -1 : 0);
        }

        private static void VoteScript(string s, ref int cyrWords, ref int latWords)
        {
            int sc = ScriptOf(s);
            if (sc > 0) cyrWords++;
            else if (sc < 0) latWords++;
        }

        /// <summary>How suspicious one recognised word looks (0 = clean).</summary>
        internal static double Penalty(string token)
        {
            if (string.IsNullOrEmpty(token)) return 0;
            int a = 0, b = token.Length - 1;
            while (a <= b && !char.IsLetterOrDigit(token[a])) a++;
            while (b >= a && !char.IsLetterOrDigit(token[b])) b--;
            if (a > b) return 0;
            string core = token.Substring(a, b - a + 1);

            int letters = 0;
            foreach (char ch in core)
                if (char.IsLetter(ch)) letters++;
            double p = 0;

            // 1. Cyrillic and Latin letters inside one unbroken word (DataWritep with Cyrillic "р").
            //    "OCR-пакет" or "Windows-приложение" are fine: checked per part between punctuation.
            int segCyr = 0, segLat = 0;
            for (int i = 0; i <= core.Length; i++)
            {
                if (i == core.Length || !char.IsLetterOrDigit(core[i]))
                {
                    if (segCyr > 0 && segLat > 0) p += 4.0;
                    segCyr = segLat = 0;
                    continue;
                }
                if (IsCyr(core[i])) segCyr++;
                else if (IsLat(core[i])) segLat++;
            }

            for (int i = 0; i < core.Length; i++)
            {
                char ch = core[i];
                bool prevL = i > 0 && char.IsLetter(core[i - 1]);
                bool nextL = i + 1 < core.Length && char.IsLetter(core[i + 1]);
                // 2. look-alike digits glued to letters: d11, Comp1eted, 0CR, pe3ynbTaTa
                if (letters >= 2 && "013468".IndexOf(ch) >= 0 && (prevL || nextL)) p += 1.5;
                // 3. symbols that don't belong inside a word: 0>KMAaHMe, l|ne, Ba)KHO
                if (!char.IsLetterOrDigit(ch) && "-'’._/\\:@#+&%=,()[]{}~\"*$!?;^`".IndexOf(ch) < 0) p += 1.5;
                else if ("()[]".IndexOf(ch) >= 0 && prevL && nextL) p += 1.5;
            }

            // 5. letter sequences impossible in Russian: ь/ъ at the start or after a vowel (Сараьі), Ukrainian і
            //    inside an otherwise Russian word, ы at the start
            for (int i = 0; i < core.Length; i++)
            {
                char ch = core[i];
                bool startOfWord = i == 0 || !char.IsLetter(core[i - 1]);
                char prevC = i > 0 ? char.ToLowerInvariant(core[i - 1]) : ' ';
                char lc = char.ToLowerInvariant(ch);
                if ((lc == 'ь' || lc == 'ъ') && (startOfWord || "аеёиоуыэюя".IndexOf(prevC) >= 0)) p += 1.5;
                if (lc == 'ы' && startOfWord) p += 1.0;
                if ("іїєґў".IndexOf(lc) >= 0) p += 0.75;
            }

            // 4. odd casing inside a word: pe3ynbTaTa, SDk
            for (int i = 1; i + 1 < core.Length; i++)
            {
                if (char.IsLower(core[i - 1]) && char.IsUpper(core[i]) && char.IsLower(core[i + 1]))
                {
                    // camelCase is normal in code, but not after a single short lowercase run inside a word
                    // misread from another alphabet ("ynbTaTa"); weight it lightly — real camelCase is read
                    // identically by both engines, so it cancels out.
                    p += 0.75;
                }
            }
            if (core.Length >= 3 && char.IsLower(core[core.Length - 1]) && char.IsUpper(core[core.Length - 2]) && char.IsUpper(core[core.Length - 3])
                && letters == core.Length)
                p += 0.75;
            return p;
        }

        private const string CyrLookalikes = "АВСЕНКМОРТХУаеорсухкіІјЈѕЅ";

        private static bool HasUniqueCyrillic(string s)
        {
            foreach (char ch in s)
                if (IsCyr(ch) && CyrLookalikes.IndexOf(ch) < 0) return true;
            return false;
        }

        /// <summary>Maps Cyrillic letters that look like Latin ones, so "Все" and "Bce" compare equal.</summary>
        private static string Skeleton(string s)
        {
            const string cyr = CyrLookalikes;
            const string lat = "ABCEHKMOPTXYaeopcyxkiIjJsS";
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                int i = cyr.IndexOf(ch);
                char m = i >= 0 ? lat[i] : ch;
                if (char.IsWhiteSpace(m)) continue;
                sb.Append(m);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ joining

        private static string JoinWords(List<OWord> words, double h)
        {
            words.Sort(delegate(OWord x, OWord y) { return x.L.CompareTo(y.L); });
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0 && NeedSpace(words[i - 1].Text, words[i - 1].R, words[i].Text, words[i].L, h)) sb.Append(' ');
                sb.Append(words[i].Text);
            }
            return sb.ToString();
        }

        /// <summary>Spaces from geometry: "( System.Runtime .dll )" becomes "(System.Runtime.dll)".</summary>
        private static bool NeedSpace(string left, double leftR, string right, double rightL, double h)
        {
            double gap = rightL - leftR;
            if (h <= 0) return true;
            if (gap < h * 0.10) return false;
            char lc = left[left.Length - 1];
            char rc = right[0];
            // Chinese and Japanese are written without spaces (Windows OCR returns them character by character)
            if (IsCjk(lc) || IsCjk(rc)) return false;
            bool tightRight = ").,:;!?]}%»”’".IndexOf(rc) >= 0;
            bool tightLeft = "([{«“\\/".IndexOf(lc) >= 0;
            if ((tightRight || tightLeft || rc == '.' ) && gap < h * 0.40) return false;
            return true;
        }

        /// <summary>Han, kana, CJK punctuation and full-width forms (not Hangul: Korean uses spaces).</summary>
        private static bool IsCjk(char c)
        {
            return (c >= '\u3000' && c <= '\u30FF') || (c >= '\u3400' && c <= '\u4DBF') || (c >= '\u4E00' && c <= '\u9FFF')
                || (c >= '\uF900' && c <= '\uFAFF') || (c >= '\uFF00' && c <= '\uFF60') || (c >= '\u31F0' && c <= '\u31FF');
        }

        /// <summary>
        /// Fixes digits that are obviously letters: Capabi1ity → Capability, c0de → code, 0CR → OCR, в0зможно → возможно.
        /// Only when the neighbours are letters of one alphabet, so 0.1.0, x64, i18n, Win11 stay as they are.
        /// </summary>
        internal static string FixDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            char[] c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                char ch = c[i];
                if (ch != '0' && ch != '1') continue;
                char prev = i > 0 ? c[i - 1] : ' ';
                char next = i + 1 < c.Length ? c[i + 1] : ' ';
                char next2 = i + 2 < c.Length ? c[i + 2] : ' ';
                bool pl = char.IsLetter(prev), nl = char.IsLetter(next);
                if (pl && nl)
                {
                    bool cyr = IsCyr(prev) && IsCyr(next);
                    bool lat = IsLat(prev) && IsLat(next);
                    if (!cyr && !lat) continue;
                    bool upper = char.IsUpper(prev) && char.IsUpper(next);
                    bool lower = char.IsLower(prev) && char.IsLower(next);
                    if (ch == '1' && lat && lower) c[i] = 'l';
                    else if (ch == '0' && (upper || lower))
                        c[i] = cyr ? (upper ? 'О' : 'о') : (upper ? 'O' : 'o');
                }
                else if (ch == '0' && !char.IsLetterOrDigit(prev) && IsLat(next) && char.IsUpper(next) && IsLat(next2) && char.IsUpper(next2))
                {
                    c[i] = 'O'; // 0CR, 0K at the start of an all-caps word
                }
            }
            return new string(c);
        }

        private static double Overlap(double a0, double a1, double b0, double b1)
        {
            return Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));
        }

        private static double MedianHeight(Group g)
        {
            List<double> hs = new List<double>();
            foreach (OLine l in g.Lines)
                foreach (OWord w in l.Words)
                    hs.Add(w.B - w.T);
            if (hs.Count == 0) return 0;
            hs.Sort();
            return hs[hs.Count / 2];
        }
    }
}
