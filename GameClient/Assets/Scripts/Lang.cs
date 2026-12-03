using GameCore.Game;
using UnityEngine;

namespace GameClient
{
    /// <summary>Dil ayarı (approved #131): ilk açılışta telefonun dili; Ayarlar'dan değişir. Türkçe asıl metindir.</summary>
    public static class Lang
    {
        private const string Key = "lang";
        public static readonly string[] Codes = { "tr", "en", "de", "fr" };
        public static readonly string[] Names = { "Türkçe", "English", "Deutsch", "Français" };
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
                default: return "en";
            }
        }

        public static string Name => Names[System.Math.Max(0, System.Array.IndexOf(Codes, Code))];

        public static void Next() => Set(Codes[(System.Array.IndexOf(Codes, Code) + 1) % Codes.Length], true);

        /// <summary>Kayıtlı ayar silinince (hesap silme) yeniden okunur.</summary>
        public static void Reset() { code = null; }

        private static void Set(string c, bool save)
        {
            if (System.Array.IndexOf(Codes, c) < 0) c = "tr";
            var dict = c == "tr" ? null : Resources.Load<TextAsset>("Lang/" + c);
            tr = dict != null ? new Translator(dict.text) : null;
            code = tr != null ? c : "tr";
            if (save) { PlayerPrefs.SetString(Key, code); PlayerPrefs.Save(); }
        }

        public static string T(string s) { var c = Code; return tr == null ? s : tr.T(s); }
    }

    // Aşağıdakiler UnityEngine adlarını bu ad alanında gölgeler: tüm çizim çağrıları kendiliğinden çevrilir, çağrı yerleri değişmez.
    internal sealed class GUIContent : UnityEngine.GUIContent { public GUIContent(string s) : base(Lang.T(s)) { } }

    internal static class GUI
    {
        public static Color color { get => UnityEngine.GUI.color; set => UnityEngine.GUI.color = value; }
        public static Matrix4x4 matrix { get => UnityEngine.GUI.matrix; set => UnityEngine.GUI.matrix = value; }
        public static bool enabled { get => UnityEngine.GUI.enabled; set => UnityEngine.GUI.enabled = value; }
        public static GUISkin skin { get => UnityEngine.GUI.skin; set => UnityEngine.GUI.skin = value; }
        public static void Label(Rect r, string s) => UnityEngine.GUI.Label(r, Lang.T(s));
        public static void Label(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Label(r, Lang.T(s), st);
        public static void Box(Rect r, string s) => UnityEngine.GUI.Box(r, Lang.T(s));
        public static void Box(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Box(r, Lang.T(s), st);
        public static bool Button(Rect r, string s) => UnityEngine.GUI.Button(r, Lang.T(s));
        public static bool Button(Rect r, string s, GUIStyle st) => UnityEngine.GUI.Button(r, Lang.T(s), st);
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
        public static void Label(string s, params GUILayoutOption[] o) => UnityEngine.GUILayout.Label(Lang.T(s), o);
        public static void Label(string s, GUIStyle st, params GUILayoutOption[] o) => UnityEngine.GUILayout.Label(Lang.T(s), st, o);
        public static bool Button(string s, params GUILayoutOption[] o) => UnityEngine.GUILayout.Button(Lang.T(s), o);
        public static bool Button(string s, GUIStyle st, params GUILayoutOption[] o) => UnityEngine.GUILayout.Button(Lang.T(s), st, o);
        public static string TextField(string s, int max, params GUILayoutOption[] o) => UnityEngine.GUILayout.TextField(s, max, o);
        public static GUILayoutOption Width(float w) => UnityEngine.GUILayout.Width(w);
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
