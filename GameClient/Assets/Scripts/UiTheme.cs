using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Çalışma anında üretilen arayüz teması (dış görsel dosyası yok): koyu ahşap paneller, altın kenar, yuvarlak düğmeler.
    /// OnGUI başında GUI.skin = UiTheme.Skin atanır; özel stiller (Header, Chip, Tab...) doğrudan kullanılır.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color Cream = new Color(1f, 0.98f, 0.95f);
        public static readonly Color GoldText = new Color(1f, 0.84f, 0.38f);
        public static readonly Color Muted = new Color(0.84f, 0.89f, 0.97f);
        public static readonly Color Good = new Color(0.55f, 0.92f, 0.45f);
        public static readonly Color Warn = new Color(1f, 0.70f, 0.35f);

        public static GUISkin Skin { get; private set; }
        public static GUIStyle Header, Title, Small, Chip, Tab, TabOn, BtnOn, BtnGreen, BtnRed, Pill, PillBad, Parchment, Big, Center, Card, CardDone, Section, RibbonText, BtnGold, BtnUpgrade;
        public static Texture2D White, Circle, BarBg, BarFill, Ribbon, Divider;
        private static Font font;

        /// <summary>
        /// Yeni menü tasarımı (kullanıcı isteği 28.11.2026 "menüleri düzenle ve yeni menü tasarımı yap"):
        /// koyu ceviz paneller + çift altın çerçeve, kabartmalı (alt gölgeli) düğmeler, liste kartları, kurdele başlıklar.
        /// </summary>
        public static void Ensure()
        {
            if (Skin != null) return;
            // telefonda işletim sistemi fontu bulunamayabilir (yazılar görünmez): mobilde Unity'nin yerleşik fontu
            font = Application.isMobilePlatform ? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") : Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Roboto", "Helvetica" }, 16);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!Application.isMobilePlatform) font.hideFlags = HideFlags.HideAndDontSave; // Editör yeniden yüklemede "invalid font reference" uyarısı vermesin
            White = Solid(Color.white);
            Circle = MakeCircle(48);
            BarBg = Rounded(new Color(0.06f, 0.05f, 0.04f, 0.92f), new Color(0.30f, 0.23f, 0.14f), 6, 1);
            BarFill = Rounded(new Color(0.95f, 0.75f, 0.25f), new Color(1f, 0.92f, 0.6f), 6, 1);
            Ribbon = MakeRibbon();
            Divider = MakeDivider();

            Skin = ScriptableObject.CreateInstance<GUISkin>();
            Skin.hideFlags = HideFlags.HideAndDontSave;
            Skin.font = font;
            var gold = new Color(0.90f, 0.70f, 0.32f);
            var panel = Frame(new Color(0.20f, 0.29f, 0.47f, 0.98f), new Color(0.12f, 0.18f, 0.32f, 0.98f), gold, new Color(1f, 0.86f, 0.5f, 0.55f), 14);
            var navy = new Color(0.05f, 0.10f, 0.24f); // sıradan düğmenin kenarı koyu: altın kenar yalnız seçili ve önemli düğmede kalır
            var btn = Bevel(new Color(0.29f, 0.54f, 0.88f), new Color(0.15f, 0.36f, 0.70f), navy, 10);
            var btnHover = Bevel(new Color(0.36f, 0.61f, 0.94f), new Color(0.20f, 0.42f, 0.77f), navy, 10);
            var btnDown = Bevel(new Color(0.13f, 0.31f, 0.60f), new Color(0.20f, 0.42f, 0.74f), navy, 10, true);
            var btnOff = Bevel(new Color(0.40f, 0.43f, 0.50f), new Color(0.30f, 0.33f, 0.40f), new Color(0.17f, 0.19f, 0.25f), 10);
            var goldBtn = Bevel(new Color(1f, 0.84f, 0.40f), new Color(0.95f, 0.66f, 0.18f), new Color(0.48f, 0.28f, 0.06f), 10);
            var green = Bevel(new Color(0.36f, 0.72f, 0.28f), new Color(0.18f, 0.51f, 0.16f), new Color(0.05f, 0.24f, 0.07f), 10);
            var greenHover = Bevel(new Color(0.43f, 0.79f, 0.34f), new Color(0.24f, 0.58f, 0.20f), new Color(0.05f, 0.24f, 0.07f), 10);
            var red = Bevel(new Color(0.93f, 0.35f, 0.26f), new Color(0.73f, 0.18f, 0.14f), new Color(0.34f, 0.06f, 0.05f), 10);
            var redHover = Bevel(new Color(0.98f, 0.43f, 0.33f), new Color(0.80f, 0.24f, 0.18f), new Color(0.34f, 0.06f, 0.05f), 10);
            // yapı yükseltme düğmesi: turuncu, diğer düğmelerden ayrılsın (kullanıcı isteği 30.11.2026)
            var orange = Bevel(new Color(0.98f, 0.56f, 0.14f), new Color(0.82f, 0.33f, 0.04f), new Color(0.42f, 0.15f, 0.02f), 10);
            var orangeHover = Bevel(new Color(1f, 0.64f, 0.22f), new Color(0.88f, 0.40f, 0.08f), new Color(0.42f, 0.15f, 0.02f), 10);

            Skin.box = new GUIStyle { normal = { background = panel, textColor = Cream }, border = new RectOffset(20, 20, 20, 20), padding = new RectOffset(12, 12, 10, 10), alignment = TextAnchor.MiddleCenter, fontSize = 15, font = font, wordWrap = true };
            Skin.button = new GUIStyle
            {
                normal = { background = btn, textColor = Cream }, hover = { background = btnHover, textColor = Color.white },
                active = { background = btnDown, textColor = GoldText }, focused = { background = btn, textColor = Cream },
                onNormal = { background = goldBtn, textColor = new Color(0.25f, 0.14f, 0.05f) }, onHover = { background = goldBtn, textColor = new Color(0.2f, 0.1f, 0.04f) },
                border = new RectOffset(13, 13, 15, 13), padding = new RectOffset(10, 10, 4, 7), margin = new RectOffset(3, 3, 3, 3),
                alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold, font = font, wordWrap = true, richText = true
            };
            Skin.label = new GUIStyle { normal = { textColor = Cream }, fontSize = 15, font = font, wordWrap = true, richText = true, padding = new RectOffset(2, 2, 2, 2) };
            Skin.toggle = new GUIStyle(Skin.button);
            Skin.textField = new GUIStyle(Skin.box) { alignment = TextAnchor.MiddleLeft };
            Skin.scrollView = new GUIStyle();
            Skin.verticalScrollbar = new GUIStyle { normal = { background = Rounded(new Color(0f, 0f, 0f, 0.35f), new Color(0, 0, 0, 0), 6, 0) }, fixedWidth = 12, border = new RectOffset(6, 6, 6, 6) };
            Skin.verticalScrollbarThumb = new GUIStyle { normal = { background = Rounded(gold, new Color(1f, 0.88f, 0.55f), 6, 1) }, fixedWidth = 12, border = new RectOffset(6, 6, 6, 6) };
            Skin.verticalScrollbarUpButton = new GUIStyle(); Skin.verticalScrollbarDownButton = new GUIStyle();
            Skin.horizontalScrollbar = new GUIStyle { fixedHeight = 0 }; Skin.horizontalScrollbarThumb = new GUIStyle();
            Skin.horizontalScrollbarLeftButton = new GUIStyle(); Skin.horizontalScrollbarRightButton = new GUIStyle();
            Skin.settings.cursorColor = GoldText;
            Skin.settings.selectionColor = new Color(1f, 0.8f, 0.3f, 0.4f);

            Header = new GUIStyle(Skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, normal = { textColor = GoldText }, wordWrap = false };
            Title = new GUIStyle(Skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = GoldText }, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            Big = new GUIStyle(Skin.label) { fontSize = 17, alignment = TextAnchor.UpperCenter };
            Center = new GUIStyle(Skin.label) { alignment = TextAnchor.MiddleCenter };
            Small = new GUIStyle(Skin.label) { fontSize = 15, normal = { textColor = Muted } };
            Chip = new GUIStyle(Skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, normal = { background = Frame(new Color(0.17f, 0.24f, 0.40f, 0.95f), new Color(0.10f, 0.14f, 0.26f, 0.95f), new Color(0.80f, 0.65f, 0.35f), new Color(0, 0, 0, 0), 12), textColor = Cream }, border = new RectOffset(16, 16, 16, 16), padding = new RectOffset(30, 10, 2, 2) };
            Tab = new GUIStyle(Skin.button) { fontSize = 16 };
            TabOn = new GUIStyle(Skin.button) { fontSize = 16, normal = { background = goldBtn, textColor = new Color(0.25f, 0.14f, 0.05f) }, hover = { background = goldBtn, textColor = new Color(0.2f, 0.1f, 0.04f) } };
            BtnOn = new GUIStyle(TabOn) { fontSize = 15 };
            BtnGold = new GUIStyle(TabOn) { fontSize = 15 };
            BtnGreen = new GUIStyle(Skin.button) { normal = { background = green, textColor = Color.white }, hover = { background = greenHover, textColor = Color.white } };
            BtnRed = new GUIStyle(Skin.button) { normal = { background = red, textColor = Color.white }, hover = { background = redHover, textColor = Color.white } };
            BtnUpgrade = new GUIStyle(Skin.button) { fontSize = 17, fontStyle = FontStyle.Bold, normal = { background = orange, textColor = Color.white }, hover = { background = orangeHover, textColor = Color.white }, active = { background = orange, textColor = new Color(1f, 0.95f, 0.8f) } };
            Pill = new GUIStyle(Skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, normal = { background = Rounded(new Color(0.12f, 0.36f, 0.17f, 0.95f), new Color(0.46f, 0.80f, 0.38f), 12, 1), textColor = new Color(0.86f, 1f, 0.8f) }, border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(10, 10, 3, 3) };
            PillBad = new GUIStyle(Pill) { normal = { background = Rounded(new Color(0.50f, 0.17f, 0.09f, 0.95f), new Color(1f, 0.6f, 0.3f), 12, 1), textColor = new Color(1f, 0.88f, 0.75f) } };
            Parchment = new GUIStyle(Skin.box) { normal = { background = Frame(new Color(0.98f, 0.92f, 0.77f, 0.99f), new Color(0.90f, 0.80f, 0.60f, 0.99f), new Color(0.50f, 0.32f, 0.14f), new Color(0.75f, 0.55f, 0.28f, 0.7f), 14), textColor = new Color(0.25f, 0.15f, 0.07f) }, alignment = TextAnchor.UpperCenter, fontSize = 16, padding = new RectOffset(18, 18, 16, 16) };
            // liste kartı: panelden açık, ince kenarlı; tamamlanan kart yeşil kenarlı
            Card = new GUIStyle(Skin.label) { normal = { background = Rounded(new Color(0.23f, 0.33f, 0.53f, 0.97f), new Color(0.38f, 0.52f, 0.78f), 10, 1), textColor = Cream }, border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(10, 10, 6, 6), margin = new RectOffset(2, 2, 3, 3), alignment = TextAnchor.MiddleLeft };
            CardDone = new GUIStyle(Card) { normal = { background = Rounded(new Color(0.17f, 0.42f, 0.19f, 0.97f), new Color(0.55f, 0.88f, 0.42f), 10, 2), textColor = Cream } };
            Section = new GUIStyle(Header) { fontSize = 16, padding = new RectOffset(4, 4, 6, 2) };
            RibbonText = new GUIStyle(Title) { fontSize = 20, normal = { textColor = new Color(0.27f, 0.15f, 0.05f) } };
            Skin.button.onActive.background = goldBtn;
            DisabledBtn = btnOff;
        }

        public static Texture2D DisabledBtn { get; private set; }
        private static readonly System.Collections.Generic.Dictionary<GUIStyle, GUIStyle> off = new System.Collections.Generic.Dictionary<GUIStyle, GUIStyle>();

        /// <summary>Düğme stilinin basılamaz hâli: aynı ölçü, gri zemin.</summary>
        public static GUIStyle Off(GUIStyle st)
        {
            if (off.TryGetValue(st, out var v)) return v;
            if (off.Count > 60) off.Clear(); // çizim sırasında üretilen stiller birikmesin
            var c = new Color(0.80f, 0.83f, 0.90f);
            v = new GUIStyle(st) { normal = { background = DisabledBtn, textColor = c }, hover = { background = DisabledBtn, textColor = c }, active = { background = DisabledBtn, textColor = c }, focused = { background = DisabledBtn, textColor = c } };
            return off[st] = v;
        }

        /// <summary>Bölüm başlığı: altın yazı + altında ince süslü çizgi.</summary>
        public static void SectionHeader(Rect r, string text)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 24f), text, Section);
            GUI.DrawTexture(new Rect(r.x, r.y + 25f, r.width, 6f), Divider, ScaleMode.StretchToFill, true);
        }

        /// <summary>GUILayout içinde bölüm başlığı.</summary>
        public static void SectionHeaderLayout(string text, float width)
        {
            GUILayout.Label(text, Section, GUILayout.Width(width));
            var r = GUILayoutUtility.GetRect(width, 8f, GUILayout.Width(width));
            GUI.DrawTexture(new Rect(r.x, r.y + 1f, r.width, 6f), Divider, ScaleMode.StretchToFill, true);
        }

        // ---------- Ana ekran düğme simgeleri (kodla çizilir) ----------
        private static Texture2D[] icons;
        public enum Icon { Swords = 0, Hammer = 1, Scroll = 2, Gear = 3, Gem = 4, Shield = 5, Compass = 6 }

        public static Texture2D IconTex(Icon i)
        {
            if (icons == null) icons = new[] { MakeSymbol(0), MakeSymbol(1), MakeSymbol(2), MakeSymbol(3), GemIcon(), MakeSymbol(5), MakeSymbol(6) };
            return icons[(int)i];
        }

        private static Texture2D pointer;

        /// <summary>Çark ibresi: aşağı bakan kırmızı üçgen, beyaz kenar.</summary>
        public static Texture2D WheelPointer()
        {
            if (pointer != null) return pointer;
            const int n = 64;
            pointer = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = y * 0.5f - Mathf.Abs(x + 0.5f - n * 0.5f); // kenara yatay uzaklık
                    var c = d < 5f || y > n - 6 ? Color.white : new Color(0.92f, 0.15f, 0.12f);
                    c.a = Mathf.Clamp01(d + 0.5f);
                    pointer.SetPixel(x, y, c);
                }
            pointer.Apply();
            return pointer;
        }

        private static Texture2D wheel;

        /// <summary>Çark: dilimler ödül seviyesinin renginde (0. dilimin ortası üstte, saat yönünde), altın çember.</summary>
        public static Texture2D Wheel(int[] tiers, Color[] cols)
        {
            if (wheel != null) return wheel;
            int n = tiers.Length;
            const int px = 384;
            wheel = new Texture2D(px, px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            float step = 360f / n;
            for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                {
                    float dx = x + 0.5f - px * 0.5f, dy = y + 0.5f - px * 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Repeat(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg + step * 0.5f, 360f);
                    int seg = Mathf.Min(n - 1, (int)(a / step));
                    float edge = Mathf.Min(a - seg * step, (seg + 1) * step - a) * Mathf.Deg2Rad * r; // dilim çizgisine piksel uzaklığı
                    var c = r > px * 0.5f - 12f ? new Color(0.95f, 0.75f, 0.30f) : edge < 1.6f ? new Color(0.95f, 0.85f, 0.55f) : Color.Lerp(cols[tiers[seg]] * 0.88f, cols[tiers[seg]], r / (px * 0.5f));
                    c.a = Mathf.Clamp01(px * 0.5f - r);
                    wheel.SetPixel(x, y, c);
                }
            wheel.Apply();
            return wheel;
        }

        private static Texture2D gem;

        /// <summary>Mavi elmas (kesimli yüzeyler, koyu dış hat): para birimi simgesi.</summary>
        public static Texture2D GemIcon()
        {
            if (gem != null) return gem;
            const int n = 96, ss = 3;
            gem = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color sum = Color.clear; // ss x ss örnek: kenarlar pürüzsüz
                    for (int k = 0; k < ss * ss; k++)
                    {
                        var c = GemColor((x + (k % ss + 0.5f) / ss) / n - 0.5f, (y + (k / ss + 0.5f) / ss) / n);
                        sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                    }
                    float al = sum.a;
                    gem.SetPixel(x, y, al <= 0f ? Color.clear : new Color(sum.r / al, sum.g / al, sum.b / al, al / (ss * ss)));
                }
            gem.Apply();
            return gem;
        }

        private static readonly Texture2D[] scrolls = new Texture2D[3];
        /// <summary>Parşömen renkleri: 0 yapı (turuncu), 1 eğitim (kırmızı), 2 araştırma (mavi).</summary>
        public static readonly Color[] ScrollColors = { new Color(0.98f, 0.58f, 0.16f), new Color(0.88f, 0.22f, 0.20f), new Color(0.28f, 0.55f, 1f) };

        /// <summary>Parşömen ikonu (12.12.2026): açık kâğıt, üstte/altta rulo, ortada türün renginde kum saatli mühür ve kurdele.</summary>
        public static Texture2D ScrollIcon(int kind)
        {
            kind = Mathf.Clamp(kind, 0, 2);
            if (scrolls[kind] != null) return scrolls[kind];
            const int n = 96, ss = 3;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color sum = Color.clear;
                    for (int k = 0; k < ss * ss; k++)
                    {
                        var c = ScrollColor((x + (k % ss + 0.5f) / ss) / n - 0.5f, (y + (k / ss + 0.5f) / ss) / n, ScrollColors[kind]);
                        sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                    }
                    float al = sum.a;
                    t.SetPixel(x, y, al <= 0f ? Color.clear : new Color(sum.r / al, sum.g / al, sum.b / al, al / (ss * ss)));
                }
            t.Apply();
            return scrolls[kind] = t;
        }

        private static Color ScrollColor(float u, float v, Color seal)
        {
            float a = Mathf.Abs(u);
            // mühür (üstte çizilir): halka, iç renk, parlama, kum saati
            float sx = u, sy = v - 0.47f, sr = Mathf.Sqrt(sx * sx + sy * sy);
            if (sr < 0.135f)
            {
                if (sr > 0.118f) return seal * 0.55f + new Color(0f, 0f, 0f, 0.45f);
                if (Mathf.Abs(sy) < 0.075f && Mathf.Abs(sx) <= Mathf.Abs(sy) * 0.65f + 0.008f) return new Color(1f, 0.96f, 0.85f); // kum saati
                if (Mathf.Abs(Mathf.Abs(sy) - 0.08f) < 0.012f && Mathf.Abs(sx) < 0.06f) return new Color(1f, 0.96f, 0.85f);         // kapaklar
                var c = Color.Lerp(seal, Color.white, Mathf.Clamp01(0.35f - (sx + sy) * 2.2f) * 0.5f);
                return new Color(c.r, c.g, c.b, 1f);
            }
            // kurdele kuyrukları
            if (v > 0.24f && v < 0.40f && a > 0.02f && a < 0.075f && Mathf.Abs(a - 0.045f - (0.40f - v) * 0.25f) < 0.03f) return seal * 0.8f + new Color(0f, 0f, 0f, 0.2f);
            // rulolar (üst ve alt): yuvarlak uçlu silindir, gölgeli
            foreach (float cy in new[] { 0.86f, 0.14f })
            {
                float dy = v - cy;
                if (Mathf.Abs(dy) < 0.07f && a < 0.40f)
                {
                    if (a > 0.36f) { float kd = Mathf.Abs(dy) / 0.07f; return Color.Lerp(new Color(0.55f, 0.32f, 0.16f), new Color(0.35f, 0.19f, 0.09f), kd); } // tahta uç
                    float sh = 1f - Mathf.Abs(dy) / 0.07f;
                    var rc = Color.Lerp(new Color(0.62f, 0.45f, 0.26f), new Color(0.98f, 0.90f, 0.70f), sh * sh);
                    if (Mathf.Abs(dy) > 0.06f || a > 0.345f) rc *= 0.6f;
                    return new Color(rc.r, rc.g, rc.b, 1f);
                }
            }
            // açık kâğıt
            if (a < 0.31f && v > 0.16f && v < 0.84f)
            {
                if (a > 0.29f) return new Color(0.62f, 0.45f, 0.26f);
                var pc = Color.Lerp(new Color(0.90f, 0.78f, 0.55f), new Color(0.99f, 0.93f, 0.76f), 1f - a / 0.31f);
                if (v > 0.62f && v < 0.78f && a < 0.22f && Mathf.Repeat(v * 40f, 1f) < 0.22f) pc *= 0.8f; // yazı satırları
                return new Color(pc.r, pc.g, pc.b, 1f);
            }
            return Color.clear;
        }

        /// <summary>u: -0,5..0,5 (orta 0), v: 0 alt uç..1 üst. Taç 0,62-0,88, gövde 0,06-0,62.</summary>
        private static Color GemColor(float u, float v)
        {
            float a = Mathf.Abs(u);
            float half = v >= 0.62f ? Mathf.Lerp(0.45f, 0.27f, (v - 0.62f) / 0.26f) : 0.45f * (v - 0.06f) / 0.56f;
            if (v < 0.06f || v > 0.88f || a > half) return Color.clear;
            if (half - a < 0.028f || v > 0.855f) return new Color(0.04f, 0.16f, 0.45f, 1f); // dış hat
            Color light = new Color(0.72f, 0.94f, 1f), mid = new Color(0.25f, 0.68f, 1f), blue = new Color(0.10f, 0.45f, 0.95f), deep = new Color(0.05f, 0.28f, 0.75f);
            if (v >= 0.62f)
            {
                float t = (v - 0.62f) / 0.26f;
                if (a < Mathf.Lerp(0.04f, 0.20f, t)) return light;          // üst tabla üçgeni
                return u < 0f ? mid : blue;
            }
            if (v > 0.60f) return new Color(0.85f, 0.97f, 1f);              // kuşak çizgisi
            float inner = 0.20f * (v - 0.06f) / 0.56f;                       // orta yüzey
            if (a < inner) return u < 0f ? light : mid;
            return u < 0f ? blue : deep;
        }

        /// <summary>64 px simge: beyaz dolgu + koyu dış hat (her renkli dairede okunur).</summary>
        private static Texture2D MakeSymbol(int kind)
        {
            const int n = 64;
            const float px = 1f / n;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = SymbolSdf(kind, (x + 0.5f) / n - 0.5f, (y + 0.5f) / n - 0.5f); // < 0 içeride
                    float fill = Mathf.Clamp01(0.5f - d / px);
                    float outline = Mathf.Clamp01(0.5f - (d - 3.2f * px) / px);
                    var dark = new Color(0.12f, 0.07f, 0.03f, outline * 0.85f);
                    t.SetPixel(x, y, fill > 0f ? Color.Lerp(dark, new Color(1f, 0.98f, 0.92f, 1f), fill) : dark);
                }
            t.Apply();
            return t;
        }

        // basit işaretli uzaklık fonksiyonları (negatif = şeklin içi)
        private static float BoxSdf(float u, float v, float cx, float cy, float hw, float hh, float ang)
        {
            float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
            float x = (u - cx) * cs + (v - cy) * sn, y = -(u - cx) * sn + (v - cy) * cs;
            float dx = Mathf.Abs(x) - hw, dy = Mathf.Abs(y) - hh;
            return Mathf.Min(Mathf.Max(dx, dy), 0f) + new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude;
        }

        private static float SymbolSdf(int kind, float u, float v)
        {
            switch (kind)
            {
                case 0: // çapraz kılıçlar
                {
                    float d = 9f;
                    foreach (var s in new[] { 1f, -1f })
                    {
                        float a = s * 0.785f;
                        float blade = BoxSdf(u, v, s * -0.02f, 0.04f, 0.045f, 0.28f, a);
                        float guard = BoxSdf(u, v, s * 0.13f, -0.15f, 0.11f, 0.03f, a);
                        float grip = BoxSdf(u, v, s * 0.2f, -0.22f, 0.03f, 0.08f, a);
                        d = Mathf.Min(d, Mathf.Min(blade, Mathf.Min(guard, grip)));
                    }
                    return d;
                }
                case 1: // çekiç
                    return Mathf.Min(BoxSdf(u, v, 0.04f, -0.08f, 0.045f, 0.3f, -0.6f), BoxSdf(u, v, -0.1f, 0.17f, 0.2f, 0.09f, -0.6f));
                case 2: // parşömen
                {
                    float d = Mathf.Min(BoxSdf(u, v, 0f, 0f, 0.24f, 0.25f, 0f), Mathf.Min(BoxSdf(u, v, 0f, 0.27f, 0.3f, 0.06f, 0f), BoxSdf(u, v, 0f, -0.27f, 0.3f, 0.06f, 0f)));
                    for (int k = 0; k < 3; k++) d = Mathf.Max(d, -BoxSdf(u, v, 0f, 0.1f - k * 0.1f, 0.16f, 0.018f, 0f)); // yazı satırları
                    return d;
                }
                case 5: // kalkan: üstü düz, altı sivrilen gövde + içte ince çizgi
                {
                    float hw = v > 0f ? 0.27f : 0.27f * Mathf.Sqrt(Mathf.Max(0f, 1f - v * v / 0.115f));
                    float d = Mathf.Max(Mathf.Abs(u) - hw, Mathf.Max(v - 0.3f, -0.34f - v));
                    return Mathf.Max(d, -(Mathf.Abs(d + 0.075f) - 0.016f));
                }
                case 6: // pusula: halka + eğik ibre
                {
                    float r = new Vector2(u, v).magnitude, x = u * 0.82f + v * -0.57f, y = u * 0.57f + v * 0.82f;
                    float needle = (Mathf.Abs(x) / 0.075f + Mathf.Abs(y) / 0.21f - 1f) * 0.07f;
                    return Mathf.Min(Mathf.Abs(r - 0.29f) - 0.04f, Mathf.Max(needle, -(r - 0.028f)));
                }
                default: // dişli
                {
                    float r = new Vector2(u, v).magnitude, a = Mathf.Atan2(v, u);
                    float teeth = 0.27f + 0.06f * Mathf.Clamp(Mathf.Sin(a * 8f) * 3f, -1f, 1f);
                    return Mathf.Max(r - teeth, -(r - 0.1f));
                }
            }
        }

        // ---------- Çizim yardımcıları ----------
        public static void Dot(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * old.a); // belirme animasyonunda o anki saydamlığa uyar
            GUI.DrawTexture(r, Circle);
            GUI.color = old;
        }

        public static void Bar(Rect r, float f, Color c)
        {
            GUI.DrawTexture(r, White, ScaleMode.StretchToFill, true, 0f, new Color(0.07f, 0.05f, 0.03f, 0.85f), 0f, Mathf.Min(6f, r.height * 0.5f)); // düz yuvarlak zemin (9-dilimsiz doku uzayınca lekeleşiyordu)
            if (f <= 0f) return;
            var fr = new Rect(r.x + 2, r.y + 2, Mathf.Max(4f, (r.width - 4) * Mathf.Clamp01(f)), r.height - 4);
            GUI.DrawTexture(fr, White, ScaleMode.StretchToFill, true, 0f, c, 0f, 5f);
        }

        // ---------- Kaynak simgeleri (kodla çizilir: kütük, taş, altın sikke, demir külçe) ----------
        private static Texture2D[] resIcons;

        private static Texture2D arrowDown;

        /// <summary>Kırmızı, beyaz kenarlı aşağı ok (eksik/yanlış göstergesi).</summary>
        public static Texture2D ArrowDown
        {
            get
            {
                if (arrowDown != null) return arrowDown;
                const int n = 48;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n, v = (y + 0.5f) / n; // v=0 alt (okun ucu)
                        float du = Mathf.Abs(u - 0.5f);
                        bool head = v < 0.55f && du < v * 0.85f;          // üçgen baş, uç altta
                        bool shaft = v >= 0.5f && v < 0.95f && du < 0.13f;  // gövde
                        bool headIn = v > 0.07f && v < 0.5f && du < (v - 0.06f) * 0.78f;
                        bool shaftIn = v >= 0.5f && v < 0.9f && du < 0.08f;
                        Color c = new Color(0, 0, 0, 0);
                        if (head || shaft) c = Color.white;
                        if (headIn || shaftIn) c = new Color(0.95f, 0.22f, 0.12f);
                        t.SetPixel(x, y, c);
                    }
                t.Apply();
                arrowDown = t;
                return t;
            }
        }

        /// <summary>0 Odun, 1 Taş, 2 Altın, 3 Demir.</summary>
        public static Texture2D ResIcon(int i)
        {
            if (resIcons == null) resIcons = new[] { MakeIcon(0), MakeIcon(1), MakeIcon(2), MakeIcon(3) };
            return resIcons[Mathf.Clamp(i, 0, 3)];
        }

        private static Texture2D MakeIcon(int kind)
        {
            const int n = 48;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n; // v=0 alt
                    Color c = clear;
                    switch (kind)
                    {
                        case 0: // iki kütük üst üste + kesik uçlar
                            for (int k = 0; k < 2; k++)
                            {
                                float cy = k == 0 ? 0.34f : 0.64f, cx0 = k == 0 ? 0.12f : 0.22f, cx1 = k == 0 ? 0.80f : 0.88f;
                                if (u > cx0 && u < cx1 && Mathf.Abs(v - cy) < 0.14f)
                                    c = Color.Lerp(new Color(0.45f, 0.27f, 0.12f), new Color(0.66f, 0.42f, 0.2f), 0.5f + 0.5f * Mathf.Sin(v * 60f));
                                float dx = (u - cx1) / 0.1f, dy = (v - cy) / 0.14f;
                                float d = dx * dx + dy * dy;
                                if (d < 1f) c = d < 0.35f ? new Color(0.93f, 0.78f, 0.52f) : (d < 0.6f ? new Color(0.78f, 0.6f, 0.36f) : new Color(0.55f, 0.35f, 0.16f));
                            }
                            break;
                        case 1: // yuvarlak taş, üstte parlama
                            {
                                float dx = (u - 0.5f) / 0.40f, dy = (v - 0.45f) / 0.32f;
                                float d = dx * dx + dy * dy + 0.08f * Mathf.Sin(u * 18f) * Mathf.Cos(v * 14f);
                                if (d < 1f) c = Color.Lerp(new Color(0.42f, 0.43f, 0.46f), new Color(0.78f, 0.79f, 0.80f), Mathf.Clamp01(v * 1.3f - 0.1f));
                                float hx = (u - 0.4f) / 0.14f, hy = (v - 0.62f) / 0.07f;
                                if (hx * hx + hy * hy < 1f) c = new Color(0.92f, 0.93f, 0.94f);
                            }
                            break;
                        case 2: // altın sikke
                            {
                                float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                                if (r < 0.42f) c = new Color(0.86f, 0.6f, 0.08f);
                                if (r < 0.36f) c = Color.Lerp(new Color(0.98f, 0.74f, 0.15f), new Color(1f, 0.92f, 0.45f), v);
                                if (r < 0.22f && r > 0.16f) c = new Color(0.86f, 0.62f, 0.1f);
                                if (Mathf.Abs(dx + 0.12f) < 0.05f && dy > 0.05f && dy < 0.25f) c = new Color(1f, 0.98f, 0.8f);
                            }
                            break;
                        default: // demir külçe (yamuk)
                            {
                                float half = Mathf.Lerp(0.40f, 0.28f, Mathf.InverseLerp(0.25f, 0.68f, v));
                                if (v > 0.25f && v < 0.68f && Mathf.Abs(u - 0.5f) < half)
                                    c = v > 0.58f ? new Color(0.80f, 0.85f, 0.92f) : Color.Lerp(new Color(0.36f, 0.42f, 0.52f), new Color(0.58f, 0.64f, 0.74f), (v - 0.25f) / 0.33f);
                            }
                            break;
                    }
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        // ---------- Doku üretimi ----------
        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        private static Texture2D MakeCircle(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            float r = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                    float a = Mathf.Clamp01(r - d);
                    float rim = d > r - 3f ? 0.75f : 1f;
                    t.SetPixel(x, y, new Color(rim, rim, rim, a));
                }
            t.Apply();
            return t;
        }

        /// <summary>Yuvarlak köşeli dikdörtgende dış kenara uzaklık (piksel; negatif = dışarıda).</summary>
        private static float Depth(float fx, float fy, float x0, float y0, float W, float H, float radius)
        {
            fx -= x0; fy -= y0;
            if (fx < 0f || fy < 0f || fx > W || fy > H) return -1f;
            float dx = Mathf.Max(0f, Mathf.Max(radius - fx, fx - (W - radius)));
            float dy = Mathf.Max(0f, Mathf.Max(radius - fy, fy - (H - radius)));
            if (dx > 0f && dy > 0f) return radius - Mathf.Sqrt(dx * dx + dy * dy);
            return Mathf.Min(Mathf.Min(fx, fy), Mathf.Min(W - fx, H - fy));
        }

        /// <summary>Panel: dikey renk geçişi + kalın dış kenar + koyu ara + ince açık iç çizgi (çift çerçeve).</summary>
        private static Texture2D Frame(Color top, Color bottom, Color edge, Color inner, int radius)
        {
            int n = radius * 2 + 20; // 9-dilim kenarı (radius+6) iki yanda da sığsın, ortada düz dolgu kalsın
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float depth = Depth(x + 0.5f, y + 0.5f, 0f, 0f, n, n, radius);
                    var c = Color.Lerp(bottom, top, y / (float)(n - 1));
                    if (depth < 2.4f) c = new Color(edge.r, edge.g, edge.b, c.a);
                    else if (depth < 4f) c = Color.Lerp(c, new Color(0f, 0f, 0f, c.a), 0.35f);
                    else if (depth < 5.2f && inner.a > 0f) c = Color.Lerp(c, new Color(inner.r, inner.g, inner.b, c.a), inner.a);
                    c.a *= Mathf.Clamp01(depth + 0.5f);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        /// <summary>Kabartmalı düğme: renk geçişi, üstte parlama, altta 3 px koyu gölge (basılıyken gölge yok, gövde aşağıda).</summary>
        private static Texture2D Bevel(Color top, Color bottom, Color edge, int radius, bool pressed = false)
        {
            int n = radius * 2 + 10;
            const int sh = 3;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            float bodyY = pressed ? 0f : sh; // dokuda y=0 alt: gövde gölgenin üstünde
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float body = Depth(fx, fy, 0f, bodyY, n, n - sh, radius);
                    Color c;
                    if (body > -0.5f)
                    {
                        float k = Mathf.Clamp01((fy - bodyY) / (n - sh));
                        c = Color.Lerp(bottom, top, k);
                        if (body < 1.6f) c = edge;
                        else if (k > 0.8f) c = Color.Lerp(c, Color.white, 0.18f);
                        c.a = Mathf.Clamp01(body + 0.5f);
                    }
                    else
                    {
                        float shadow = pressed ? -1f : Depth(fx, fy, 0f, 0f, n, n - sh, radius);
                        c = new Color(edge.r * 0.8f, edge.g * 0.8f, edge.b * 0.8f, Mathf.Clamp01(shadow + 0.5f)); // kalın alt kenar
                    }
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        /// <summary>Başlık kurdelesi: altın renk geçişi, uçlarında V kesik, koyu kenar (9-dilim, uçlar 22 px).</summary>
        private static Texture2D MakeRibbon()
        {
            const int w = 96, h = 44;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = (y + 0.5f) / h, fx = x + 0.5f;
                    float notch = 14f * (1f - Mathf.Abs(v - 0.5f) * 2f); // V kesiğin derinliği
                    float edgeDist = Mathf.Min(Mathf.Min(fx - notch, (w - fx) - notch), Mathf.Min(y + 0.5f, h - y - 0.5f));
                    var c = Color.Lerp(new Color(0.84f, 0.56f, 0.16f), new Color(1f, 0.86f, 0.42f), v);
                    if (edgeDist < 2.2f) c = new Color(0.45f, 0.26f, 0.08f);
                    else if (v > 0.8f) c = Color.Lerp(c, Color.white, 0.2f);
                    c.a = Mathf.Clamp01(edgeDist + 0.5f);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        /// <summary>Bölüm ayırıcı: ortası parlak, uçlara doğru sönen altın çizgi.</summary>
        private static Texture2D MakeDivider()
        {
            const int w = 128, h = 6;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, fade = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f);
                    t.SetPixel(x, y, new Color(0.95f, 0.76f, 0.38f, fade * (y == 2 || y == 3 ? 1f : 0.25f)));
                }
            t.Apply();
            return t;
        }

        /// <summary>Yuvarlak köşeli, kenarlıklı 9-dilim doku.</summary>
        private static Texture2D Rounded(Color fill, Color edge, int radius, int edgeW) => Gradient(fill, fill, edge, radius, edgeW);

        private static Texture2D Gradient(Color top, Color bottom, Color edge, int radius, int edgeW)
        {
            int n = radius * 2 + 8;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (n - radius)));
                    float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (n - radius)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float inside = Mathf.Clamp01(radius - d + 0.5f);
                    float edgeDist = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                    bool isEdge = d > radius - edgeW - 0.5f || (dx <= 0 && dy <= 0 && edgeDist < edgeW);
                    // dokuda y=0 alttadır: üst rengi yukarıya koy
                    var c = Color.Lerp(bottom, top, y / (float)(n - 1));
                    if (edgeW > 0 && isEdge) c = edge;
                    else if (edgeW > 0 && y >= n - edgeW - 3) c = Color.Lerp(c, Color.white, 0.12f); // üst parlama
                    c.a *= inside;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }
    }
}
