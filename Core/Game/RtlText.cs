using System;
using System.Collections.Generic;
using System.Text;

namespace GameCore.Game
{
    /// <summary>
    /// Arapça gösterim (approved #133): harf birleştirme (sunum biçimleri) ve sağdan sola görsel sıra. Biçim etiketleri (size, b, i, color)
    /// korunur; sayı ve Latin parçaları soldan sağa kalır. Arayüz metni soldan sağa çizdiği için satır önce bölünür, sonra ters çevrilir.
    /// </summary>
    public static class RtlText
    {
        // temel harf → yalın biçimin kodu ve biçim sayısı (4: yalın, son, baş, orta; 2: yalın, son; 1: yalın)
        private static readonly Dictionary<char, KeyValuePair<char, int>> Forms = BuildForms();

        private static Dictionary<char, KeyValuePair<char, int>> BuildForms()
        {
            var d = new Dictionary<char, KeyValuePair<char, int>>();
            int code = 0xFE80;
            // 0621..063A ve 0641..064A; sunum biçimleri bu sırayla ardışık
            int[] counts = { 1, 2, 2, 2, 2, 4, 2, 4, 2, 4, 4, 4, 4, 4, 2, 2, 2, 2, 4, 4, 4, 4, 4, 4, 4, 4 };
            for (int i = 0; i < counts.Length; i++) { d[(char)(0x621 + i)] = new KeyValuePair<char, int>((char)code, counts[i]); code += counts[i]; }
            int[] counts2 = { 4, 4, 4, 4, 4, 4, 4, 2, 2, 4 };
            for (int i = 0; i < counts2.Length; i++) { d[(char)(0x641 + i)] = new KeyValuePair<char, int>((char)code, counts2[i]); code += counts2[i]; }
            return d;
        }

        private struct Ch { public char C; public string Style; }

        public static bool HasArabic(string s)
        {
            foreach (char c in s) if (c >= 0x621 && c <= 0x64A) return true;
            return false;
        }

        /// <summary>Tüm satırlar görsel sıraya çevrilir (satır bölmeden).</summary>
        public static string Visual(string s) => Wrap(s, null);

        /// <summary>fits: görsel satır genişliğe sığıyor mu (null = bölme).</summary>
        public static string Wrap(string s, Func<string, bool> fits)
        {
            if (string.IsNullOrEmpty(s) || !HasArabic(s)) return s;
            var sb = new StringBuilder();
            var line = new List<Ch>();
            var open = new List<string>();
            for (int i = 0; i <= s.Length; i++)
            {
                if (i == s.Length || s[i] == '\n')
                {
                    AppendLine(sb, line, fits);
                    if (i < s.Length) sb.Append('\n');
                    line.Clear();
                    continue;
                }
                if (s[i] == '<')
                {
                    int e = s.IndexOf('>', i);
                    if (e > 0 && IsTag(s.Substring(i, e - i + 1)))
                    {
                        string tag = s.Substring(i, e - i + 1);
                        if (tag[1] == '/') { if (open.Count > 0) open.RemoveAt(open.Count - 1); } else open.Add(tag);
                        i = e;
                        continue;
                    }
                }
                line.Add(new Ch { C = s[i], Style = string.Concat(open.ToArray()) });
            }
            return sb.ToString();
        }

        private static bool IsTag(string t)
        {
            string n = t.Trim('<', '>', '/');
            int eq = n.IndexOf('=');
            if (eq >= 0) n = n.Substring(0, eq);
            return n == "b" || n == "i" || n == "size" || n == "color";
        }

        private static void AppendLine(StringBuilder sb, List<Ch> line, Func<string, bool> fits)
        {
            int start = 0;
            while (start < line.Count)
            {
                int end = line.Count;
                if (fits != null && !fits(Render(line, start, end)))
                {
                    int best = -1;
                    for (int i = start + 1; i < line.Count; i++)
                        if (line[i].C == ' ') { if (fits(Render(line, start, i))) best = i; else break; }
                    if (best > start) end = best;
                }
                sb.Append(Render(line, start, end));
                start = end;
                if (start < line.Count) { sb.Append('\n'); while (start < line.Count && line[start].C == ' ') start++; }
            }
        }

        private static string Render(List<Ch> line, int from, int to)
        {
            var sh = Shape(line, from, to);
            int n = sh.Count;
            bool any = false;
            foreach (var c in sh) if (IsRtl(c.C)) { any = true; break; }
            // sayı, Latin ve diğer harfler soldan sağa; aralarındaki işaretler onlara katılır
            var ltr = new bool[n];
            for (int i = 0; i < n; i++) ltr[i] = !IsRtl(sh[i].C) && char.IsLetterOrDigit(sh[i].C);
            if (any)
            {
                var strong = (bool[])ltr.Clone();
                for (int i = 0; i < n; i++)
                {
                    if (strong[i] || IsRtl(sh[i].C)) continue;
                    int a = i - 1, b = i + 1;
                    while (a >= 0 && !strong[a] && !IsRtl(sh[a].C)) a--;
                    while (b < n && !strong[b] && !IsRtl(sh[b].C)) b++;
                    bool left = a >= 0 && strong[a], right = b < n && strong[b];
                    if (left && right && !Split(sh, a, b)) ltr[i] = true;
                    else if ("+-%".IndexOf(sh[i].C) >= 0 && ((i + 1 < n && char.IsDigit(sh[i + 1].C)) || (i > 0 && char.IsDigit(sh[i - 1].C)))) ltr[i] = true;
                }
            }
            var o = new List<Ch>();
            if (!any) o = sh;
            else
                for (int i = n - 1; i >= 0;)
                {
                    if (!ltr[i]) { o.Add(new Ch { C = Mirror(sh[i].C), Style = sh[i].Style }); i--; continue; }
                    int j = i;
                    while (j > 0 && ltr[j - 1]) j--;
                    for (int k = j; k <= i; k++) o.Add(sh[k]);
                    i = j - 1;
                }
            var sb = new StringBuilder();
            string style = "";
            foreach (var c in o)
            {
                if (c.Style != style) { Close(sb, style); sb.Append(c.Style); style = c.Style; }
                sb.Append(c.C);
            }
            Close(sb, style);
            return sb.ToString();
        }

        /// <summary>İki sayı arasındaki işaret onları ayırıyor mu: "2 | 5", "2: 23%", "2   48" ayrı okunur; "48 / 200", "1:30" bütün kalır.</summary>
        private static bool Split(List<Ch> s, int a, int b)
        {
            for (int i = a + 1; i < b; i++)
                if ("()[]،؛|—".IndexOf(s[i].C) >= 0 || (s[i].C == ' ' && i > a + 1 && " :,".IndexOf(s[i - 1].C) >= 0)) return true;
            return false;
        }

        /// <summary>Açık etiketleri ters sırayla kapatır.</summary>
        private static void Close(StringBuilder sb, string style)
        {
            for (int e = style.Length - 1; e > 0;)
            {
                int b = style.LastIndexOf('<', e);
                string n = style.Substring(b + 1, e - b - 1);
                int eq = n.IndexOf('=');
                sb.Append("</").Append(eq >= 0 ? n.Substring(0, eq) : n).Append('>');
                e = b - 1;
            }
        }

        private static bool IsRtl(char c) => (c >= 0x600 && c <= 0x6FF && !(c >= 0x660 && c <= 0x669)) || (c >= 0xFE70 && c <= 0xFEFC);

        private static char Mirror(char c)
        {
            switch (c) { case '(': return ')'; case ')': return '('; case '[': return ']'; case ']': return '['; case '<': return '>'; case '>': return '<'; case '→': return '←'; default: return c; }
        }

        private static List<Ch> Shape(List<Ch> line, int from, int to)
        {
            var src = new List<Ch>();
            for (int i = from; i < to; i++) if (!(line[i].C >= 0x64B && line[i].C <= 0x652)) src.Add(line[i]); // harekeler çizilmez
            var o = new List<Ch>();
            for (int i = 0; i < src.Count; i++)
            {
                char c = src[i].C;
                if (!Forms.TryGetValue(c, out var f)) { o.Add(src[i]); continue; }
                bool prev = i > 0 && Forms.TryGetValue(src[i - 1].C, out var pf) && pf.Value == 4;
                if (c == 0x644 && i + 1 < src.Count)
                {
                    int lig = src[i + 1].C == 0x622 ? 0xFEF5 : src[i + 1].C == 0x623 ? 0xFEF7 : src[i + 1].C == 0x625 ? 0xFEF9 : src[i + 1].C == 0x627 ? 0xFEFB : 0;
                    if (lig != 0) { o.Add(new Ch { C = (char)(lig + (prev ? 1 : 0)), Style = src[i].Style }); i++; continue; }
                }
                bool next = f.Value == 4 && i + 1 < src.Count && Forms.TryGetValue(src[i + 1].C, out var nf) && nf.Value > 1;
                if (f.Value == 1) prev = false;
                int form = prev ? (next ? 3 : 1) : (next ? 2 : 0);
                o.Add(new Ch { C = (char)(f.Key + form), Style = src[i].Style });
            }
            return o;
        }
    }
}
