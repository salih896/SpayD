using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace GameCore.Game
{
    /// <summary>
    /// Ekrandaki Türkçe metni çevirir (approved #131). Oyun metinleri kodda parçalardan birleştiği için çeviri çizim anında, en uzun
    /// ifade önce olacak şekilde yapılır. Sözlük satırı: "türkçe::çeviri"; söz dizimi değişen kalıplar "~regex::çeviri {1}".
    /// Yeni dil: yeni sözlük dosyası. Kayıt ve oyun kuralları Türkçe metne hiç bağlı değildir.
    /// </summary>
    public sealed class Translator
    {
        private const char Open = '\u0001', Close = '\u0002'; // çevrilmiş parça: ikinci kez çevrilmez
        private readonly Dictionary<string, string> phrases = new Dictionary<string, string>();
        private readonly List<KeyValuePair<Regex, string>> rules = new List<KeyValuePair<Regex, string>>();
        private readonly Dictionary<char, List<string>> byFirst = new Dictionary<char, List<string>>();
        private readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        private static readonly Regex Tag = new Regex("</?(?:size|b|i|color)(?:=[^>]*)?>|\n|• ");
        private static readonly Regex Percent = new Regex(@"%(\d+(?:[.,]\d+)?)");

        public Translator(string dictionary)
        {
            foreach (var raw in dictionary.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                int tab = line.IndexOf("::", System.StringComparison.Ordinal);
                if (tab <= 0 || line[0] == '#') continue;
                string key = line.Substring(0, tab), val = line.Substring(tab + 2);
                if (key[0] == '~') rules.Add(new KeyValuePair<Regex, string>(new Regex(key.Substring(1)), val));
                else phrases[key] = val;
            }
            foreach (var k in phrases.Keys)
            {
                if (!byFirst.TryGetValue(k[0], out var l)) byFirst[k[0]] = l = new List<string>();
                l.Add(k);
            }
            foreach (var l in byFirst.Values) l.Sort((a, b) => b.Length.CompareTo(a.Length));
        }

        public string T(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (cache.TryGetValue(s, out var r)) return r;
            var sb = new StringBuilder();
            int at = 0;
            foreach (Match m in Tag.Matches(s)) // biçim etiketleri, satır sonu ve madde işareti olduğu gibi kalır
            {
                Segment(sb, s.Substring(at, m.Index - at));
                sb.Append(m.Value);
                at = m.Index + m.Length;
            }
            Segment(sb, s.Substring(at));
            if (cache.Count > 4000) cache.Clear(); // geri sayımlar yüzünden sınırsız büyümesin
            return cache[s] = sb.ToString();
        }

        private void Segment(StringBuilder sb, string s)
        {
            if (s.Length == 0) return;
            if (phrases.TryGetValue(s, out var whole)) { sb.Append(Percent.Replace(whole, "$1%")); return; } // tam cümle varsa kalıplar parçalamasın ("Bu hafta 12 savaş kazan")
            foreach (var rule in rules)
                s = rule.Key.Replace(s, m =>
                {
                    var t = new StringBuilder();
                    t.Append(Open);
                    string v = rule.Value;
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (v[i] == '{' && i + 2 < v.Length && v[i + 2] == '}') { t.Append(Close).Append(m.Groups[v[i + 1] - '0'].Value).Append(Open); i += 2; }
                        else t.Append(v[i]);
                    }
                    return t.Append(Close).ToString();
                });
            var o = new StringBuilder();
            bool done = false;
            for (int i = 0; i < s.Length;)
            {
                char c = s[i];
                if (c == Open) { done = true; i++; continue; }
                if (c == Close) { done = false; i++; continue; }
                string hit = null;
                if (!done && byFirst.TryGetValue(c, out var l) && (!char.IsLetter(c) || i == 0 || !char.IsLetter(s[i - 1])))
                    foreach (var k in l)
                        if (string.CompareOrdinal(s, i, k, 0, k.Length) == 0 && (i + k.Length >= s.Length || !char.IsLetter(k[k.Length - 1]) || !char.IsLetter(s[i + k.Length]))) { hit = k; break; }
                if (hit != null) { o.Append(phrases[hit]); i += hit.Length; }
                else { o.Append(c); i++; }
            }
            sb.Append(Percent.Replace(o.ToString(), "$1%"));
        }
    }
}
