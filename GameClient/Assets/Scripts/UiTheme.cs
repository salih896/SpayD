using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Arayüz teması (approved #192, renkler #194): ahşap paneller, çelik düğmeler, kalın koyu dış çizgi, iki tonlu çizgi film düğmeleri.
    /// Kutular çalışma anında üretilir; simgeler ve ana menü karoları Resources/Ui altındaki PNG'lerdir.
    /// OnGUI başında GUI.skin = UiTheme.Skin atanır; özel stiller (Header, Chip, Tab...) doğrudan kullanılır.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color Cream = new Color(1f, 0.98f, 0.95f);
        public static readonly Color GoldText = new Color(1f, 0.84f, 0.38f);
        public static readonly Color Muted = new Color(0.95f, 0.90f, 0.81f);
        public static readonly Color Ink = new Color(0.19f, 0.10f, 0.05f); // her şeyin koyu dış çizgisi
        public static readonly Color Good = new Color(0.55f, 0.92f, 0.45f);
        public static readonly Color Warn = new Color(1f, 0.70f, 0.35f);

        public static GUISkin Skin { get; private set; }
        public static GUIStyle Header, Title, Small, Chip, Tab, TabOn, BtnOn, BtnGreen, BtnRed, Pill, PillBad, Parchment, Big, Center, Card, CardDone, Section, RibbonText, BtnGold, BtnUpgrade, BtnBuy;
        public static Texture2D White, Circle, BarBg, BarFill, Ribbon, Divider;
        private static Font font, latin;

        /// <summary>Yazı tipi: Latin harfli dillerde Outfit (OFL); öteki dillerde, harfleri Outfit'te olmadığı için, telefonun kendi yazı tipi.</summary>
        public static void UseFont(bool any = false)
        {
            var f = !any && latin != null && System.Array.IndexOf(LatinCodes, Lang.Code) >= 0 ? latin : font;
            if (Skin.font != f) Skin.font = f;
        }
        private static readonly string[] LatinCodes = { "tr", "en", "de", "fr", "es" };

        public static void Ensure()
        {
            if (Skin != null) { UseFont(); return; }
            latin = Resources.Load<Font>("Ui/Outfit-Bold");
            // telefonda işletim sistemi fontu bulunamayabilir (yazılar görünmez): mobilde Unity'nin yerleşik fontu
            font = Application.isMobilePlatform ? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") : Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Roboto", "Helvetica" }, 16);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!Application.isMobilePlatform) font.hideFlags = HideFlags.HideAndDontSave; // Editör yeniden yüklemede "invalid font reference" uyarısı vermesin
            White = Solid(Color.white);
            Circle = MakeCircle(48);
            BarBg = Rounded(new Color(0.30f, 0.19f, 0.11f, 0.95f), Ink, 6, 1);
            BarFill = Rounded(new Color(1f, 0.81f, 0.30f), new Color(1f, 0.92f, 0.6f), 6, 1);
            Ribbon = Bevel(Hex(0xffd95e), Hex(0xffb92e), Ink, 12);
            Divider = MakeDivider();

            Skin = ScriptableObject.CreateInstance<GUISkin>();
            Skin.hideFlags = HideFlags.HideAndDontSave;
            UseFont();
            var gold = Hex(0xffcf4d);
            var panel = Frame(Hex(0x9c6238), Hex(0x6f4321), Ink, gold, 16);
            var btn = Bevel(Hex(0x869db2), Hex(0x5f778e), Ink, 10);
            var btnHover = Bevel(Hex(0x97adc1), Hex(0x6d869e), Ink, 10);
            var btnDown = Bevel(Hex(0x5f778e), Hex(0x51687e), Ink, 10, true);
            var btnOff = Bevel(Hex(0x8b7f73), Hex(0x70655a), Ink, 10);
            var goldBtn = Bevel(Hex(0xffe574), Hex(0xffc62b), Ink, 10);
            var green = Bevel(Hex(0x4fc03a), Hex(0x2f9a22), Ink, 10);
            var greenHover = Bevel(Hex(0x5cce46), Hex(0x3aa82c), Ink, 10);
            var red = Bevel(Hex(0xff6a4e), Hex(0xe8381f), Ink, 10);
            var redHover = Bevel(Hex(0xff7c62), Hex(0xf2492f), Ink, 10);
            var orange = Bevel(Hex(0xff9a35), Hex(0xee6c0c), Ink, 10); // yükseltme düğmesi öteki düğmelerden ayrılır
            var orangeHover = Bevel(Hex(0xffa94f), Hex(0xf67b1e), Ink, 10);

            Skin.box = new GUIStyle { normal = { background = panel, textColor = Cream }, border = new RectOffset(22, 22, 22, 22), padding = new RectOffset(12, 12, 10, 10), alignment = TextAnchor.MiddleCenter, fontSize = 15, wordWrap = true };
            Skin.button = new GUIStyle
            {
                normal = { background = btn, textColor = Cream }, hover = { background = btnHover, textColor = Color.white },
                active = { background = btnDown, textColor = GoldText }, focused = { background = btn, textColor = Cream },
                onNormal = { background = goldBtn, textColor = Ink }, onHover = { background = goldBtn, textColor = Ink },
                border = new RectOffset(13, 13, 15, 13), padding = new RectOffset(10, 10, 4, 7), margin = new RectOffset(3, 3, 3, 3),
                alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold, wordWrap = true, richText = true
            };
            Skin.label = new GUIStyle { normal = { textColor = Cream }, fontSize = 15, wordWrap = true, richText = true, padding = new RectOffset(2, 2, 2, 2) };
            Skin.toggle = new GUIStyle(Skin.button);
            Skin.textField = new GUIStyle(Skin.box) { alignment = TextAnchor.MiddleLeft };
            Skin.scrollView = new GUIStyle();
            Skin.verticalScrollbar = new GUIStyle { normal = { background = Rounded(new Color(0.25f, 0.16f, 0.09f, 0.6f), new Color(0, 0, 0, 0), 6, 0) }, fixedWidth = 12, border = new RectOffset(6, 6, 6, 6) };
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
            Chip = new GUIStyle(Skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, normal = { background = Frame(Hex(0x64432a), Hex(0x48301d), Ink, new Color(0, 0, 0, 0), 12), textColor = Cream }, border = new RectOffset(16, 16, 16, 16), padding = new RectOffset(30, 10, 2, 2) };
            Tab = new GUIStyle(Skin.button) { fontSize = 16 };
            TabOn = new GUIStyle(Skin.button) { fontSize = 16, normal = { background = goldBtn, textColor = Ink }, hover = { background = goldBtn, textColor = Ink } };
            BtnOn = new GUIStyle(TabOn) { fontSize = 15 };
            BtnGold = new GUIStyle(TabOn) { fontSize = 15 };
            BtnGreen = new GUIStyle(Skin.button) { normal = { background = green, textColor = Color.white }, hover = { background = greenHover, textColor = Color.white } };
            BtnRed = new GUIStyle(Skin.button) { normal = { background = red, textColor = Color.white }, hover = { background = redHover, textColor = Color.white } };
            BtnUpgrade = new GUIStyle(Skin.button) { fontSize = 17, fontStyle = FontStyle.Bold, normal = { background = orange, textColor = Color.white }, hover = { background = orangeHover, textColor = Color.white }, active = { background = orange, textColor = new Color(1f, 0.95f, 0.8f) } };
            Pill = new GUIStyle(Skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, normal = { background = Rounded(new Color(0.12f, 0.50f, 0.22f, 0.97f), Ink, 12, 2), textColor = Color.white }, border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(10, 10, 3, 3) };
            PillBad = new GUIStyle(Pill) { normal = { background = Rounded(new Color(0.68f, 0.15f, 0.10f, 0.97f), Ink, 12, 2), textColor = new Color(1f, 0.88f, 0.75f) } };
            Parchment = new GUIStyle(Skin.box) { normal = { background = Frame(new Color(0.98f, 0.92f, 0.77f, 0.99f), new Color(0.90f, 0.80f, 0.60f, 0.99f), Ink, new Color(0.93f, 0.70f, 0.25f, 1f), 16), textColor = new Color(0.25f, 0.15f, 0.07f) }, alignment = TextAnchor.UpperCenter, fontSize = 16, padding = new RectOffset(18, 18, 16, 16) };
            // liste kartı: panelden açık, ince kenarlı; tamamlanan kart yeşil kenarlı
            Card = new GUIStyle(Skin.label) { normal = { background = Rounded(Hex(0x5a3a22), Ink, 10, 2), textColor = Cream }, border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(10, 10, 6, 6), margin = new RectOffset(2, 2, 3, 3), alignment = TextAnchor.MiddleLeft };
            CardDone = new GUIStyle(Card) { normal = { background = Rounded(new Color(0.14f, 0.42f, 0.20f), new Color(0.55f, 0.92f, 0.42f), 10, 2), textColor = Cream } };
            Section = new GUIStyle(Header) { fontSize = 16, padding = new RectOffset(4, 4, 6, 2) };
            RibbonText = new GUIStyle(Title) { fontSize = 21, normal = { textColor = Color.white } };
            BtnBuy = new GUIStyle(BtnGreen) { normal = { background = Bevel(Hex(0x9be44a), Hex(0x6cc922), Ink, 10), textColor = Color.white }, hover = { background = Bevel(Hex(0xa9ec60), Hex(0x7ad42f), Ink, 10), textColor = Color.white }, active = { background = Bevel(Hex(0x6cc922), Hex(0x5cb518), Ink, 10, true), textColor = Color.white } };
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

        // ---------- Simgeler ve karolar (Resources/Ui) ----------
        private static readonly System.Collections.Generic.Dictionary<string, Texture2D> pics = new System.Collections.Generic.Dictionary<string, Texture2D>();
        public enum Icon { Swords, Hammer, Scroll, Gear, Gem, Shield, Compass, Clock, Star, Worker }

        public static Texture2D Pic(string name)
        {
            if (!pics.TryGetValue(name, out var t) || t == null) pics[name] = t = Resources.Load<Texture2D>("Ui/" + name);
            return t;
        }

        public static Texture2D IconTex(Icon i) => Pic(IconNames[(int)i]);
        private static readonly string[] IconNames = { "swords", "hammer", "scroll", "gear", "gem", "shield", "compass", "clock", "star", "worker" }; // enum adını her karede yazıya çevirmesin
        private static readonly string[] ResNames = { "res0", "res1", "res2", "res3" };
        public static Texture2D GemIcon() => Pic("gem");
        /// <summary>0 Odun, 1 Taş, 2 Altın, 3 Demir.</summary>
        public static Texture2D ResIcon(int i) => Pic(ResNames[Mathf.Clamp(i, 0, 3)]);

        private static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        private static readonly GUIStyle[] heroCards = new GUIStyle[4];
        /// <summary>Asker kartı zemini: 0 mavi, 1 turuncu, 2 turkuaz, 3 kilitli (gri).</summary>
        public static GUIStyle HeroCard(int kind) => heroCards[kind] ??= new GUIStyle
        {
            normal = { background = Frame(Hex(new[] { 0x8fdcff, 0xffd58a, 0xa8ece0, 0x9a948b }[kind]), Hex(new[] { 0x4db6f5, 0xffab3d, 0x41b4a6, 0x6b655d }[kind]), Ink, new Color(1f, 1f, 1f, 0.35f), 14, 4) },
            border = new RectOffset(20, 20, 20, 20)
        };

        /// <summary>Beyaz (ya da stilin renginde) yazı, kalın koyu dış çizgiyle. Yazıda renk etiketi olmamalı: çizgiyi de boyar.</summary>
        public static void Outlined(Rect r, string text, GUIStyle st, float px = 1.8f)
        {
            if (Event.current.type != EventType.Repaint) return;
            var c = st.normal.textColor;
            st.normal.textColor = st.hover.textColor = Ink;
            int n = px >= 2f ? 8 : 4; // ince çizgide dört köşe yeter
            for (int i = 0; i < n; i++) { float a = (i + 0.5f) * Mathf.PI * 2f / n; GUI.Label(new Rect(r.x + Mathf.Cos(a) * px, r.y + Mathf.Sin(a) * px + px * 0.35f, r.width, r.height), text, st); }
            st.normal.textColor = st.hover.textColor = c;
            GUI.Label(r, text, st);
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

        // ---------- Çizim yardımcıları ----------
        public static void Dot(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * old.a); // belirme animasyonunda o anki saydamlığa uyar
            GUI.DrawTexture(r, Circle);
            GUI.color = old;
        }

        public static void Bar(Rect r, float f, Color c)
        {
            float rad = Mathf.Min(8f, r.height * 0.5f), ow = r.height >= 14f ? 2f : 1f;
            Round(r, Ink, rad);
            Round(new Rect(r.x + ow, r.y + ow, r.width - 2f * ow, r.height - 2f * ow), new Color(0.40f, 0.28f, 0.18f), rad - ow);
            if (f <= 0f) return;
            var fr = new Rect(r.x + ow, r.y + ow, Mathf.Max(4f, (r.width - 2f * ow) * Mathf.Clamp01(f)), r.height - 2f * ow);
            Round(fr, c, rad - ow);
            if (fr.width > 8f && fr.height > 7f) Round(new Rect(fr.x + 2f, fr.y + 1.5f, fr.width - 4f, fr.height * 0.36f), new Color(1f, 1f, 1f, 0.32f), rad * 0.5f);
        }

        /// <summary>Düz yuvarlak kutu (her ölçekte keskin; 9-dilimsiz doku uzayınca lekeleşiyordu).</summary>
        public static void Round(Rect r, Color c, float radius) => GUI.DrawTexture(r, White, ScaleMode.StretchToFill, true, 0f, new Color(c.r, c.g, c.b, c.a * GUI.color.a), 0f, radius);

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

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        private static Texture2D MakeCircle(int n)
        {
            var t = NewTex(n, n);
            float r = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r)), rim = d > r - 3f ? 0.75f : 1f;
                    t.SetPixel(x, y, new Color(rim, rim, rim, Mathf.Clamp01(r - d)));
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

        /// <summary>Panel: dikey renk geçişi, kalın koyu dış çizgi, içinde renkli çizgi; lip = altta koyu dudak (kart kalınlığı).</summary>
        private static Texture2D Frame(Color top, Color bottom, Color edge, Color inner, int radius, int lip = 0)
        {
            int n = radius * 2 + 20; // 9-dilim kenarı (radius+6) iki yanda da sığsın, ortada düz dolgu kalsın
            var t = NewTex(n, n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float outer = Depth(x + 0.5f, y + 0.5f, 0f, 0f, n, n, radius), depth = Depth(x + 0.5f, y + 0.5f, 0f, lip, n, n - lip, radius);
                    var c = Color.Lerp(bottom, top, y / (float)(n - 1));
                    if (inner.a > 0f) c = Color.Lerp(Color.Lerp(c, new Color(inner.r, inner.g, inner.b), inner.a), c, Mathf.Clamp01(depth - 5.6f)); // 3-5,6 arası renkli çizgi
                    c = Color.Lerp(edge, c, Mathf.Clamp01(depth - 2.6f));
                    c.a = Mathf.Clamp01(outer + 0.5f);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        /// <summary>Çizgi film düğmesi: kalın koyu çizgi, üst yarı açık alt yarı koyu iki düz renk, üstte parlak şerit, altta koyu dudak (basılıyken yok).</summary>
        private static Texture2D Bevel(Color top, Color bottom, Color edge, int radius, bool pressed = false)
        {
            int w = radius * 2 + 10, h = 48; // yüksek: orta dilim uzayınca renk sınırı bulanmasın
            float lip = pressed ? 0f : 3f;
            var t = NewTex(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f, outer = Depth(fx, fy, 0f, 0f, w, h, radius), body = Depth(fx, fy, 0f, lip, w, h - lip, radius);
                    var c = fy > h * 0.5f ? top : bottom;
                    if (!pressed && fy > h * 0.6f) c = Color.Lerp(c, Color.white, 0.45f * Mathf.Clamp01(5.2f - body)); // üst parlak şerit
                    c = Color.Lerp(edge, c, Mathf.Clamp01(body - 1.9f));
                    c.a = Mathf.Clamp01(outer + 0.5f);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        private static Texture2D NewTex(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };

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
