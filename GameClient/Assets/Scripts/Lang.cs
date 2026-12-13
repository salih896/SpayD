using System.Text.RegularExpressions;
using System.Collections.Generic;
using GameCore.Game;
using UnityEngine;

namespace GameClient
{
    /// <summary>Dil ayarı (approved #131): ilk açılışta telefonun dili; Ayarlar'dan değişir. Türkçe asıl metindir.</summary>
    public static class Lang
    {
        private const string Key = "lang";
        public static readonly string[] Codes = { "tr", "en", "de", "fr", "es", "ru", "uk", "ar", "zh", "ja" };
        public static readonly string[] Names = { "Türkçe", "English", "Deutsch", "Français", "Español", "Русский", "Українська", "العربية", "简体中文", "日本語" };
        private static Translator tr;
        private static string code;

        public static string Code
        {
            get
            {
                if (code == null) Set(PlayerPrefs.GetString(Key, SystemDefault()), false);
                return code;
            }
        }

        private static string SystemDefault()
        {
            switch (Application.systemLanguage)
            {
                case SystemLanguage.Turkish: return "tr";
                case SystemLanguage.German: return "de";
                case SystemLanguage.French: return "fr";
                case SystemLanguage.Spanish: return "es";
                case SystemLanguage.Russian: return "ru";
                case SystemLanguage.Ukrainian: return "uk";
                case SystemLanguage.Arabic: return "ar";
                case SystemLanguage.Chinese:
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional: return "zh";
                case SystemLanguage.Japanese: return "ja";
                default: return "en";
            }
        }

        public static string Name => Names[System.Math.Max(0, System.Array.IndexOf(Codes, Code))];

        /// <summary>Oyuncu dili kendisi seçti mi (ilk açılışta seçim ekranı gelir).</summary>
        public static bool Chosen => PlayerPrefs.HasKey(Key);

        public static void Choose(string c) => Set(c, true);

        /// <summary>Kayıtlı ayar silinince (hesap silme) yeniden okunur.</summary>
        public static void Reset() { code = null; }

        private static void Set(string c, bool save)
        {
            if (System.Array.IndexOf(Codes, c) < 0) c = "tr";
            var dict = c == "tr" ? null : Resources.Load<TextAsset>("Lang/" + c);
            tr = dict != null ? new Translator(dict.text) : null;
            code = tr != null ? c : "tr";
            shown.Clear();
            if (save) { PlayerPrefs.SetString(Key, code); PlayerPrefs.Save(); }
        }

        private static string T(string s) { var c = Code; return tr == null ? s : tr.T(s); }

        private static readonly Dictionary<(string, int, GUIStyle), string> shown = new Dictionary<(string, int, GUIStyle), string>();

        /// <summary>Çizilecek metin: çeviri; Arapçada ayrıca harf birleştirme, sağdan sola sıra ve genişliğe göre satır bölme. width 0 = bölme.</summary>
        public static string Show(string s, float width = 0f, GUIStyle st = null)
        {
            s = T(s);
            if (string.IsNullOrEmpty(s) || !RtlText.HasArabic(s)) return s;
            bool wrap = width > 1f && st != null && st.wordWrap;
            var key = (s, wrap ? (int)width : 0, wrap ? st : null);
            if (shown.TryGetValue(key, out var v)) return v;
            if (shown.Count > 1500) shown.Clear();
            return shown[key] = NoKern(wrap ? RtlText.Wrap(s, l => st.CalcSize(new UnityEngine.GUIContent(NoKern(l))).x <= width) : RtlText.Visual(s));
        }

        // Unity fontun sağdan sola aralık tablosunu soldan sağa uygular ("ر" kayar): araya sıfır genişlikli U+2060 girince tablo devreye girmez; yalnız د ذ ر ز و sonrasına (kalın yazıda her U+2060 harf arası açar)
        private static string NoKern(string s) => Regex.Replace(s, "(?<=[\uFEA9-\uFEB0\uFEED\uFEEE])(?=[\uFE80-\uFEFC])", "\u2060");
    }

    // Aşağıdakiler UnityEngine adlarını bu ad alanında gölgeler: tüm çizim çağrıları kendiliğinden çevrilir, çağrı yerleri değişmez.
    internal sealed class GUIContent : UnityEngine.GUIContent { public GUIContent(string s) : base(Lang.Show(s)) { } }

    internal static class GUI
    {
        public static Color color { get => UnityEngine.GUI.color; set => UnityEngine.GUI.color = value; }
        public static Matrix4x4 matrix { get => UnityEngine.GUI.matrix; set => UnityEngine.GUI.matrix = value; }
        public static bool enabled { get => UnityEngine.GUI.enabled; set => UnityEngine.GUI.enabled = value; }
        public static GUISkin skin { get => UnityEngine.GUI.skin; set => UnityEngine.GUI.skin = value; }
        public static void Label(Rect r, string s) => UnityEngine.GUI.Label(r, Lang.Show(s, r.width, skin.label));
        public static void Label(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Label(r, Lang.Show(s, r.width, st), st);
        public static void Box(Rect r, string s) => UnityEngine.GUI.Box(r, Lang.Show(s, r.width, skin.box));
        public static void Box(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Box(r, Lang.Show(s, r.width, st), st);
        public static bool Button(Rect r, string s) => Button(r, s, skin.button);
        public static bool Button(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Button(r, Fitted(Lang.Show(s, r.width, st), r, st), st);

        private static readonly Dictionary<(string, int, int, GUIStyle), string> fitted = new Dictionary<(string, int, int, GUIStyle), string>();

        /// <summary>Düğme yazısı (uzun çeviri) düğmeye sığmıyorsa sığana kadar küçülür.</summary>
        private static string Fitted(string s, Rect r, GUIStyle st)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var key = (s, (int)r.width, (int)r.height, st);
            if (fitted.TryGetValue(key, out var v)) return v;
            if (fitted.Count > 1500) fitted.Clear();
            int size = st.fontSize > 0 ? st.fontSize : 14;
            v = s;
            for (int pct = 92; pct >= 60; pct -= 8)
            {
                var c = new UnityEngine.GUIContent(v);
                if (st.CalcSize(c).x <= r.width || st.CalcHeight(c, r.width) <= r.height) break;
                int p = pct;
                v = "<size=" + size * p / 100 + ">" + Regex.Replace(s, "<size=(\\d+)>", m => "<size=" + int.Parse(m.Groups[1].Value) * p / 100 + ">") + "</size>";
            }
            return fitted[key] = v;
        }
        public static bool Button(Rect r, UnityEngine.GUIContent c, GUIStyle st) => UnityEngine.GUI.Button(r, c, st);
        public static bool Button(Rect r, UnityEngine.GUIContent c) => UnityEngine.GUI.Button(r, c);
        public static string TextField(Rect r, string s, int max) => UnityEngine.GUI.TextField(r, s, max);
        public static void DrawTexture(Rect r, Texture t) => UnityEngine.GUI.DrawTexture(r, t);
        public static void DrawTexture(Rect r, Texture t, ScaleMode m) => UnityEngine.GUI.DrawTexture(r, t, m);
        public static void DrawTexture(Rect r, Texture t, ScaleMode m, bool a) => UnityEngine.GUI.DrawTexture(r, t, m, a);
        public static void DrawTexture(Rect r, Texture t, ScaleMode m, bool a, float asp, Color c, float b, float rad) => UnityEngine.GUI.DrawTexture(r, t, m, a, asp, c, b, rad);
        public static void DrawTextureWithTexCoords(Rect r, Texture t, Rect uv, bool a) => UnityEngine.GUI.DrawTextureWithTexCoords(r, t, uv, a);
        public static void BeginGroup(Rect r) => UnityEngine.GUI.BeginGroup(r);
        public static void EndGroup() => UnityEngine.GUI.EndGroup();
        public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect v) => UnityEngine.GUI.BeginScrollView(r, p, v);
        public static void EndScrollView() => UnityEngine.GUI.EndScrollView();
    }

    internal static class GUILayout
    {
        public static void Label(string s, params GUILayoutOption[] o) => UnityEngine.GUILayout.Label(Lang.Show(s, Take(o), GUI.skin.label), o);
        public static void Label(string s, GUIStyle st, params GUILayoutOption[] o) => UnityEngine.GUILayout.Label(Lang.Show(s, Take(o), st), st, o);
        public static bool Button(string s, params GUILayoutOption[] o) => UnityEngine.GUILayout.Button(Lang.Show(s, Take(o), GUI.skin.button), o);
        public static bool Button(string s, GUIStyle st, params GUILayoutOption[] o) => UnityEngine.GUILayout.Button(Lang.Show(s, Take(o), st), st, o);
        public static string TextField(string s, int max, params GUILayoutOption[] o) => UnityEngine.GUILayout.TextField(s, max, o);
        // seçenek nesnesinin genişliği okunamıyor: Width ile üretilen nesneler genişlikleriyle hatırlanır (Arapça satır bölme)
        private static readonly Dictionary<GUILayoutOption, float> widths = new Dictionary<GUILayoutOption, float>();

        private static float Take(GUILayoutOption[] o)
        {
            foreach (var x in o) if (x != null && widths.TryGetValue(x, out var w)) return w;
            return 0f;
        }

        public static GUILayoutOption Width(float w)
        {
            var x = UnityEngine.GUILayout.Width(w);
            if (widths.Count > 400) widths.Clear();
            widths[x] = w;
            return x;
        }
        public static GUILayoutOption Height(float h) => UnityEngine.GUILayout.Height(h);
        public static void Space(float p) => UnityEngine.GUILayout.Space(p);
        public static void BeginHorizontal(params GUILayoutOption[] o) => UnityEngine.GUILayout.BeginHorizontal(o);
        public static void BeginHorizontal(GUIStyle st, params GUILayoutOption[] o) => UnityEngine.GUILayout.BeginHorizontal(st, o);
        public static void EndHorizontal() => UnityEngine.GUILayout.EndHorizontal();
        public static void BeginVertical(params GUILayoutOption[] o) => UnityEngine.GUILayout.BeginVertical(o);
        public static void EndVertical() => UnityEngine.GUILayout.EndVertical();
        public static void BeginArea(Rect r) => UnityEngine.GUILayout.BeginArea(r);
        public static void EndArea() => UnityEngine.GUILayout.EndArea();
        public static Vector2 BeginScrollView(Vector2 p, params GUILayoutOption[] o) => UnityEngine.GUILayout.BeginScrollView(p, o);
        public static void EndScrollView() => UnityEngine.GUILayout.EndScrollView();
    }
}
