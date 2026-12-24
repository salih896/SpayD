using System.Text;

namespace GameCore.Game
{
    /// <summary>
    /// Diğer oyuncuların gördüğü adda küfür ve yetkili taklidi olmaz (Apple 1.2, Google kullanıcı içeriği kuralı; approved #195). İstemci ve sunucu aynı kuralı kullanır.
    /// shortcut: kısa sabit liste; şikâyet gelirse listeye kök eklenir.
    /// </summary>
    public static class NameFilter
    {
        // içinde geçerse yeter: masum sözcüklerde bulunmayan uzun kökler
        private static readonly string[] Stems = { "orospu", "amcik", "siktir", "sikeyim", "sikerim", "yarrak", "pezevenk", "kahpe", "gavat", "ibne", "gotveren", "aminakoy", "aminako",
            "fuck", "nigger", "nigga", "faggot", "bitch", "whore", "asshole", "hitler", "schlampe", "hurensohn", "fotze", "arschloch", "putain", "salope", "connard", "encule", "hijodeputa", "maricon", "pendejo",
            "хуй", "пизд", "ебат", "ебан", "бляд", "шлюх", "گاییدن", "شرموط", "كسامك", "操你", "傻逼", "死ね", "koysavunmasi" };
        // yalnız sözcüğün tamamıysa: "Klasik", "Piçoğlu" gibi adlar geçsin
        private static readonly string[] Words = { "sik", "amk", "aq", "pic", "got", "oc", "dick", "cock", "porn", "sex", "puta", "puto", "merde", "sikis", "nazi", "cunt", "сука", "admin", "moderator" };

        public static bool Bad(string name)
        {
            foreach (var w in (name ?? "").Split(' ')) if (System.Array.IndexOf(Words, Plain(w)) >= 0) return true;
            string all = Plain(name);
            foreach (var s in Stems) if (all.Contains(s)) return true;
            return false;
        }

        /// <summary>Küçük harf, Türkçe harfler sade, sık kullanılan rakamlar harf, boşluksuz.</summary>
        private static string Plain(string s)
        {
            var b = new StringBuilder();
            foreach (char raw in (s ?? "").Replace('İ', 'i').Replace('I', 'i').ToLowerInvariant())
            {
                int k = "ıçğöşüâî013457".IndexOf(raw);
                char c = k >= 0 ? "icgosuaioieast"[k] : raw;
                if (char.IsLetterOrDigit(c)) b.Append(c);
            }
            return b.ToString();
        }
    }
}
