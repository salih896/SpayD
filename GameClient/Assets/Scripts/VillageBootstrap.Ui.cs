using System.Collections.Generic;
using System.Text;
using UnityEngine;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Military;
using GameCore.Progression;
using GameCore.Village;

namespace GameClient
{
    public sealed partial class VillageBootstrap
    {
        private static readonly string[] TreeNames = { "Ekonomi", "Savunma", "Askerî", "Mimarlık", "Köy Gel.", "Bilim", "Element" };
        private Vector2 scrollPos;
        private int researchTree;
        private string selResearch;
        private TargetInfo[] targets;
        private int targetSeed = 1, targetsLevel = -1;
        private bool confirmNew;
        private int detailSoldier = -1;

        private bool Btn(Rect r, string text)
        {
            uiRects.Add(r);
            return GUI.Button(Pressed(r), text);
        }

        // ---------- Menü efektleri (kullanıcı isteği 27.11.2026) ----------
        private bool uiPressing; private Vector2 uiPressPos;
        private Tab animTab = (Tab)(-1); private float tabOpenTime, popupOpenTime; private int lastPopupCount;

        /// <summary>Basılı tutulan düğme biraz içe göçer (dokunma geri bildirimi).</summary>
        private Rect Pressed(Rect r)
        {
            if (!uiPressing || !r.Contains(uiPressPos)) return r;
            float dx = r.width * 0.035f, dy = r.height * 0.06f;
            return new Rect(r.x + dx, r.y + dy, r.width - 2f * dx, r.height - 2f * dy);
        }

        private void TrackPress()
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown) { uiPressing = true; uiPressPos = e.mousePosition; }
            else if (e.type == EventType.MouseUp) uiPressing = false;
        }

        /// <summary>Pencere açılışı (12.12.2026): 0,3 sn içinde alttan hafif yükselip yaylanarak büyür (az taşar, yerine oturur) ve belirir.</summary>
        private void PopIn(float openTime, float w, float h, Matrix4x4 baseM)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - openTime) / 0.3f);
            if (k >= 1f) return;
            float sc = 0.86f + 0.14f * EaseOutBack(k);
            float rise = (1f - (1f - k) * (1f - k)) - 1f; // -1 → 0
            var c = new Vector3(w * 0.5f, h * 0.5f, 0f);
            GUI.matrix = baseM * Matrix4x4.TRS(c + new Vector3(0f, -rise * 26f, 0f), Quaternion.identity, Vector3.one) * Matrix4x4.Scale(new Vector3(sc, sc, 1f)) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k / 0.45f));
        }

        /// <summary>Açılıştan "delay" sn sonra başlayan 0-1 ilerleme (başlık ve kapat düğmesi sırayla gelsin).</summary>
        private float Since(float openTime, float delay, float dur) => Mathf.Clamp01((Time.unscaledTime - openTime - delay) / dur);

        /// <summary>Seçili durumu altın renkle gösteren düğme.</summary>
        private bool SelBtn(Rect r, string text, bool on)
        {
            uiRects.Add(r);
            return GUI.Button(Pressed(r), text, on ? UiTheme.BtnOn : GUI.skin.button);
        }

        /// <summary>
        /// Büyük yuvarlak ana ekran düğmesi (yeni tasarım 28.11.2026): gölge, altın halka, renkli daire, üstte parlama,
        /// ortada kodla çizilmiş simge, altta koyu etiket şeridi; badge = kırmızı ünlem (hafifçe atar).
        /// </summary>
        private bool RoundBtn(Rect r, string label, Color c, bool badge = false, UiTheme.Icon? icon = null)
        {
            uiRects.Add(r);
            var hit = r;
            r = Pressed(r);
            if (badge) { float pulse = 1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.03f; r = new Rect(r.center.x - r.width * pulse * 0.5f, r.center.y - r.height * pulse * 0.5f, r.width * pulse, r.height * pulse); }
            UiTheme.Dot(new Rect(r.x - 2, r.y + 3, r.width + 4, r.height + 4), new Color(0f, 0f, 0f, 0.45f));            // gölge
            UiTheme.Dot(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), new Color(0.98f, 0.80f, 0.40f));           // altın halka
            UiTheme.Dot(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), new Color(0.25f, 0.15f, 0.06f));           // koyu ara
            UiTheme.Dot(r, c);
            UiTheme.Dot(new Rect(r.x + r.width * 0.16f, r.y + r.height * 0.06f, r.width * 0.68f, r.height * 0.42f), new Color(1f, 1f, 1f, 0.2f)); // parlama
            if (icon.HasValue)
            {
                float isz = r.width * 0.56f;
                GUI.DrawTexture(new Rect(r.center.x - isz * 0.5f, r.y + r.height * 0.12f, isz, isz), UiTheme.IconTex(icon.Value), ScaleMode.ScaleToFit, true);
                var lst = new GUIStyle(UiTheme.Pill) { fontSize = Mathf.Clamp((int)(r.width * 0.15f), 11, 17), normal = { textColor = Color.white, background = UiTheme.Chip.normal.background }, border = UiTheme.Chip.border, padding = new RectOffset(8, 8, 1, 2), wordWrap = false };
                float lw = Mathf.Max(r.width * 0.86f, lst.CalcSize(new GUIContent(label)).x + 12f);
                GUI.Label(new Rect(r.center.x - lw * 0.5f, r.yMax - r.height * 0.24f, lw, Mathf.Max(20f, r.height * 0.28f)), label, lst);
            }
            else
            {
                var st = new GUIStyle(UiTheme.Header) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Clamp((int)(r.width * 0.2f), 12, 22), normal = { textColor = Color.white } };
                GUI.Label(new Rect(r.x + 1, r.y + 2, r.width, r.height), "<color=#00000088>" + label + "</color>", st);
                GUI.Label(r, label, st);
            }
            if (badge) { UiTheme.Dot(new Rect(r.xMax - 22, r.y - 4, 26, 26), new Color(0.95f, 0.2f, 0.15f)); GUI.Label(new Rect(r.xMax - 22, r.y - 5, 26, 26), "<b>!</b>", UiTheme.Center); }
            // Tıklamayı doğrudan olaydan oku; basıldığı anda tetiklenir (mobil hissi)
            var e = Event.current;
            if (e.type == EventType.MouseDown && hit.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        /// <summary>Basıldığı anda tetiklenen düğme (GUI.Button bazı durumlarda bırakma olayını kaçırıyor; RoundBtn ile aynı yöntem).</summary>
        private bool PressBtn(Rect r, string text, GUIStyle style)
        {
            uiRects.Add(r);
            GUI.Label(Pressed(r), text, style);
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        /// <summary>Telefonda listeyi parmakla sürükleyerek kaydır (IMGUI kaydırma çubuğu dokunmatikte çok ince). Sürükleme basılı düğmeyi iptal eder.</summary>
        private bool dragScrolling;

        private void DragScroll(Rect area, ref Vector2 pos)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown || e.type == EventType.MouseUp) dragScrolling = false;
            if (e.type != EventType.MouseDrag || !area.Contains(e.mousePosition)) return;
            // parmak birkaç piksel titrese de dokunuş tıklama sayılır (yoksa telefonda "Ödülü al" gibi düğmeler hiç tetiklenmiyordu)
            if (!dragScrolling && (e.mousePosition - uiPressPos).sqrMagnitude < 12f * 12f) return;
            dragScrolling = true;
            pos.y = Mathf.Max(0f, pos.y - e.delta.y); // üst sınırı BeginScrollView kırpar
            GUIUtility.hotControl = 0;
            e.Use();
        }

        private void Panel(Rect r, string title = null)
        {
            uiRects.Add(r);
            GUI.Box(r, "");
            if (title != null) GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 26), title, UiTheme.Header);
        }

        private static Rect ModalRect(float w, float h) => new Rect(Mathf.Max(8f, w * 0.5f - 480f), 70f, Mathf.Min(w - 16f, 960f), h - 84f);

        private static GUIStyle ribbonStyle;

        /// <summary>Menü arkasındaki yüzler (approved #129): her menünün iki askeri, savaştaki modeli ve saldırı anındaki pozuyla.</summary>
        private static readonly Dictionary<Tab, SoldierType[]> MenuFaces = new Dictionary<Tab, SoldierType[]>
        {
            { Tab.Barracks, new[] { SoldierType.Swordsman, SoldierType.Giant } }, { Tab.Research, new[] { SoldierType.Mage, SoldierType.Healer } },
            { Tab.Quests, new[] { SoldierType.Archer, SoldierType.Goblin } }, { Tab.Guild, new[] { SoldierType.Spearman, SoldierType.Shieldbearer } },
            { Tab.Shop, new[] { SoldierType.Goblin, SoldierType.Mage } }, { Tab.Attack, new[] { SoldierType.Giant, SoldierType.Swordsman } },
            { Tab.TestArmy, new[] { SoldierType.Assassin, SoldierType.Spearman } }, { Tab.Menu, new[] { SoldierType.Bomber, SoldierType.Crossbowman } }, { Tab.Live, new[] { SoldierType.Fairy, SoldierType.Cavalry } }
        };

        private void DrawMenuFaces(Rect r, bool inside)
        {
            if (!MenuFaces.TryGetValue(tab, out var types)) return;
            float side = r.x; // pencerenin yanındaki boşluk (telefonda geniş)
            var old = GUI.color;
            for (int k = 0; k < 2; k++)
            {
                var tex = PreviewIcons.BattleFace(types[k], g.SoldierLevel(types[k]), g.SoldierAtkElement(types[k]));
                if (tex == null) continue;
                var uv = k == 0 ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f); // sağdaki aynalı: içe bakar
                if (!inside && side >= 100f) // yanda yer var: canlı renkli büyük yüz
                {
                    float s = Mathf.Min(side * 1.25f, 340f);
                    var fr = new Rect(k == 0 ? side * 0.5f - s * 0.5f : r.xMax + side * 0.5f - s * 0.5f, r.yMax - s, s, s);
                    GUI.color = new Color(1f, 1f, 1f, old.a);
                    GUI.DrawTextureWithTexCoords(fr, tex, uv, true);
                }
                float ps = Mathf.Min(r.height * 0.82f, r.width * 0.46f);
                GUI.color = new Color(1f, 1f, 1f, old.a * 0.4f); // pencere içinde soluk: yazılar okunur kalsın
                if (inside) GUI.DrawTextureWithTexCoords(new Rect(k == 0 ? r.x + 8f : r.xMax - ps - 8f, r.yMax - ps - 6f, ps, ps), tex, uv, true);
            }
            GUI.color = old;
        }

        /// <summary>Ortada pencere (yeni tasarım): karartılmış arka plan, çift çerçeveli panel, üstte kurdele başlık, sağ üstte yuvarlak kapat.</summary>
        private void Modal(Rect r, string title)
        {
            uiRects.Add(new Rect(0, 0, 10000, 10000));
            // açılışta ölçek/kayma kenarda boşluk bırakmasın; karartma da yavaşça gelsin
            GUI.DrawTexture(new Rect(-5000, -5000, 20000, 20000), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0.02f, 0.01f, 0f, 0.5f * GUI.color.a), 0f, 0f);
            DrawMenuFaces(r, false); // yanlarda, kutunun arkasında
            GUI.Box(r, "");
            DrawMenuFaces(r, true);  // kutunun içinde soluk
            if (ribbonStyle == null) ribbonStyle = new GUIStyle(UiTheme.RibbonText) { normal = { background = UiTheme.Ribbon, textColor = new Color(0.27f, 0.15f, 0.05f) }, border = new RectOffset(24, 24, 10, 10), padding = new RectOffset(30, 30, 0, 3), alignment = TextAnchor.MiddleCenter, fontSize = 19 };
            float tw = Mathf.Clamp(ribbonStyle.CalcSize(new GUIContent(title)).x + 40f, 260f, r.width - 140f);
            // kurdele yukarıdan düşer, kapat düğmesi ardından "pop" ile gelir (12.12.2026)
            float rk = Since(tabOpenTime, 0.06f, 0.28f), drop = (1f - EaseOutBack(rk)) * -34f;
            var c0 = GUI.color;
            GUI.color = new Color(c0.r, c0.g, c0.b, c0.a * Mathf.Clamp01(rk * 3f));
            GUI.Label(new Rect(r.center.x - tw * 0.5f, r.y - 24f + drop, tw, 46f), title, ribbonStyle);
            GUI.color = c0;
            var cr = new Rect(r.xMax - 34f, r.y - 18f, 46f, 46f);
            uiRects.Add(cr);
            float pk = EaseOutBack(Since(tabOpenTime, 0.14f, 0.24f));
            var cp = Pressed(cr);
            cp = new Rect(cp.center.x - cp.width * pk * 0.5f, cp.center.y - cp.height * pk * 0.5f, cp.width * pk, cp.height * pk);
            UiTheme.Dot(new Rect(cp.x - 1, cp.y + 3, cp.width + 2, cp.height + 2), new Color(0f, 0f, 0f, 0.45f));
            UiTheme.Dot(new Rect(cp.x - 3, cp.y - 3, cp.width + 6, cp.height + 6), new Color(0.98f, 0.80f, 0.40f));
            UiTheme.Dot(cp, new Color(0.80f, 0.22f, 0.16f));
            UiTheme.Dot(new Rect(cp.x + cp.width * 0.2f, cp.y + cp.height * 0.08f, cp.width * 0.6f, cp.height * 0.4f), new Color(1f, 1f, 1f, 0.22f));
            GUI.Label(cp, "<b>X</b>", new GUIStyle(UiTheme.Center) { fontSize = 20, normal = { textColor = Color.white } });
            var e = Event.current;
            if (e.type == EventType.MouseDown && cr.Contains(e.mousePosition)) { e.Use(); tab = Tab.Village; selCell = new GridPos(-1, -1); dirty = true; }
        }

        private void OnGUI()
        {
            if (!started) return; // oynarken kod derlendi (editör): arayüz çizilmez, kayıt korunur
            var raw = Event.current.rawType;
            DrawGui();
            DrawNotice();
            if (raw == EventType.MouseDown && Event.current.type == EventType.Used) Sfx.Play(Sfx.Id.Click, 0.6f);
        }

        private static GUIStyle noticeStyle;

        /// <summary>Hızlı geliştirme sonrası: görünüm yenilenir, kaydedilir, sonuç yazılır.</summary>
        private void Dev(string msg) { dirty = true; view = g.MakeDefense(); LastSave(); Toast(msg); }

        /// <summary>Ekranın ortasında, her şeyin üstünde bildirim; dokunmayı engellemez, 3 sn sonra söner.</summary>
        private void DrawNotice()
        {
            if (Event.current.type != EventType.Repaint || Time.unscaledTime > noticeUntil || g == null) return;
            UiTheme.Ensure();
            var sa = Screen.safeArea;
            float sc = Mathf.Clamp(Mathf.Min(sa.height / 640f, sa.width / 1136f), 0.5f, 4f);
            var prevM = GUI.matrix; var prevC = GUI.color;
            GUI.matrix = Matrix4x4.TRS(new Vector3(sa.x, Screen.height - sa.yMax, 0f), Quaternion.identity, new Vector3(sc, sc, 1f));
            float w = sa.width / sc, h = sa.height / sc;
            if (noticeStyle == null) noticeStyle = new GUIStyle(UiTheme.Skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true, fontSize = 20, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            float left = noticeUntil - Time.unscaledTime, a = Mathf.Clamp01(left / 0.4f), pop = Mathf.Clamp01((3.2f - left) / 0.15f);
            float bw = Mathf.Min(620f, w - 40f), bh = Mathf.Max(70f, noticeStyle.CalcHeight(new GUIContent(noticeText), bw - 40f) + 34f) * (0.85f + 0.15f * pop);
            var r = new Rect((w - bw) * 0.5f, h * 0.42f - bh * 0.5f, bw, bh);
            GUI.color = new Color(1f, 1f, 1f, a);
            RD(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(1f, 0.62f, 0.25f, 0.95f * a), 0f, 18f);
            RD(r, new Color(0.30f, 0.08f, 0.05f, 0.94f * a), 0f, 16f);
            GUI.Label(new Rect(r.x + 20, r.y + 10, r.width - 40, r.height - 20), noticeText, noticeStyle);
            GUI.matrix = prevM; GUI.color = prevC;
        }

        private void DrawGui()
        {
            DrawGuiCore();
            if (scrollFx.Count > 0) DrawScrollFx(); // parşömen animasyonu her pencerenin üstünde
        }

        private void DrawGuiCore()
        {
            if (g == null || view == null) return;
            UiTheme.Ensure();
            GUI.skin = UiTheme.Skin;
            // Telefon uyumu: arayüz güvenli alana (çentik dışı) çizilir; mantıksal tuval en az 1136x640 olacak şekilde ölçeklenir
            var sa = Screen.safeArea;
            uiScale = Mathf.Clamp(Mathf.Min(sa.height / 640f, sa.width / 1136f), 0.5f, 4f);
            uiOffset = new Vector2(sa.x, Screen.height - sa.yMax);
            GUI.matrix = Matrix4x4.TRS(new Vector3(uiOffset.x, uiOffset.y, 0f), Quaternion.identity, new Vector3(uiScale, uiScale, 1f));
            uiRects.Clear();
            float w = sa.width / uiScale, h = sa.height / uiScale;
            var baseM = GUI.matrix;
            TrackPress();
            if (Locked) { DrawLock(w, h); return; } // çevrim içi modda bağlantı yok: oyun kilitli (approved #151)
            if (popups.Count != lastPopupCount) { if (popups.Count > lastPopupCount) popupOpenTime = Time.unscaledTime; lastPopupCount = popups.Count; }
            if (tab != animTab) { animTab = tab; tabOpenTime = Time.unscaledTime; }

            if (showLang || (showTitle && !Lang.Chosen)) { DrawLanguagePicker(w, h); return; }
            if (showTitle) { DrawTitle(w, h); return; }
            DrawSkyTint(); DrawElementTags();
            if (popups.Count > 0 && tab != Tab.Menu) { DrawHud(w, h, false); PopIn(popupOpenTime, w, h, baseM); DrawPopup(w, h); GUI.matrix = baseM; GUI.color = Color.white; return; }
            if (sim != null) { DrawHud(w, h, true); DrawBattleGui(w, h); return; }
            if (speedJob != null && !g.Jobs.Contains(speedJob)) speedJob = null; // iş bitti (asker işinin yeri yok: JobAt ile bakılınca pencere hemen kapanıyordu)
            if (tab == Tab.Village) { DrawJobTimers(w, h); DrawCollectBubbles(); }
            DrawHud(w, h, false);
            if (speedJob != null) { DrawSpeedPicker(w, h); return; }
            if (LayoutMode && tab == Tab.Village) { DrawLayoutMode(w, h); return; }
            if (tab != Tab.Village) PopIn(tabOpenTime, w, h, baseM);
            switch (tab)
            {
                case Tab.Village: DrawVillage(w, h); break;
                case Tab.Barracks: DrawBarracks(w, h); break;
                case Tab.Research: DrawResearch(w, h); break;
                case Tab.Quests: DrawQuests(w, h); break;
                case Tab.Guild: DrawGuild(w, h); break;
                case Tab.Shop: DrawShop(w, h); break;
                case Tab.Attack: DrawAttack(w, h); break;
                case Tab.Live: DrawLive(w, h); break;
                case Tab.TestArmy: DrawTestArmy(w, h); break;
                default: DrawMenu(w, h); break;
            }
            GUI.matrix = baseM; GUI.color = Color.white;
        }

        // ---------- Ortak ----------
        private static Color ResColor(ResourceType t)
        {
            switch (t)
            {
                case ResourceType.Wood: return new Color(0.78f, 0.50f, 0.25f);
                case ResourceType.Stone: return new Color(0.72f, 0.74f, 0.78f);
                case ResourceType.Gold: return new Color(1f, 0.82f, 0.25f);
                default: return new Color(0.50f, 0.60f, 0.75f);
            }
        }

        /// <summary>Ana ekran üst bilgisi: sol üst seviye/XP, orta işçi + ordu, sağ üst kaynak çubukları (dolu oranı).</summary>
        private void DrawHud(float w, float h, bool battle)
        {
            // seviye
            var lr = new Rect(8, 8, 214, 52);
            uiRects.Add(lr);
            GUI.Label(lr, "", UiTheme.Chip);
            UiTheme.Dot(new Rect(10, 6, 56, 56), new Color(0.15f, 0.35f, 0.75f));
            UiTheme.Dot(new Rect(14, 10, 48, 48), new Color(0.35f, 0.6f, 1f));
            GUI.Label(new Rect(10, 6, 56, 56), g.Level.ToString(), UiTheme.Title);
            bool max = g.Level >= ProgressionRules.MaxLevel;
            float need = max ? 1 : ProgressionRules.XpToNextLevel(g.Level);
            GUI.Label(new Rect(72, 10, 150, 20), max ? "Seviye MAKS" : "XP " + g.XpIntoLevel + " / " + (int)need, UiTheme.Small);
            UiTheme.Bar(new Rect(72, 32, 140, 16), max ? 1f : g.XpIntoLevel / need, new Color(0.45f, 0.8f, 1f));
            if (battle) return;
            if (tab == Tab.Village && !LayoutMode && popups.Count == 0) DrawDiamondChip(w); // pencerelerin kapat düğmesini örtmesin

            // işçi + ordu (seviyenin altında, küçük)
            var br = new Rect(8, 64, 104, 28);
            GUI.Label(br, "<size=13>İşçi " + g.FreeBuilders + "/" + g.Builders + "</size>", UiTheme.Chip);
            UiTheme.Dot(new Rect(br.x + 5, br.y + 5, 18, 18), new Color(0.45f, 0.78f, 0.4f));
            var ar = new Rect(116, 64, 106, 28);
            GUI.Label(ar, Fit("Ordu " + g.ArmySize + "/" + g.ArmyCapacity, 13, ar.width, UiTheme.Chip), UiTheme.Chip);
            UiTheme.Dot(new Rect(ar.x + 5, ar.y + 5, 18, 18), new Color(0.88f, 0.3f, 0.25f));
            uiRects.Add(br); uiRects.Add(ar);

            // kaynaklar: sağ üstte küçük yatay şerit, her birinin simgesi var
            var res = ResourceRules.Unlocked(g.Config, g.Level);
            float cw = 138f, x = w - 8f - cw * res.Count;
            foreach (var t in res)
            {
                int have = g.Wallet.Get(t), cap = g.CapacityOf(t);
                var rr = new Rect(x, 8f, cw - 6f, 34f);
                uiRects.Add(rr);
                GUI.Label(rr, "", UiTheme.Chip);
                GUI.DrawTexture(new Rect(rr.x + 3f, rr.y + 3f, 28f, 28f), UiTheme.ResIcon((int)t));
                GUI.Label(new Rect(rr.x + 34f, rr.y + 1f, rr.width - 38f, 18f), "<size=13><b>" + Short(have) + "</b><color=#c8d4e8>/" + Short(cap) + "</color></size>", UiTheme.Small);
                UiTheme.Bar(new Rect(rr.x + 34f, rr.y + 21f, rr.width - 42f, 8f), cap > 0 ? (float)have / cap : 0f, ResColor(t));
                x += cw;
            }
        }

        private static string Short(int v) => v >= 100000 ? (v / 1000) + Kilo : v >= 10000 ? (v / 1000f).ToString("0.0") + Kilo : v.ToString();

        private static string Kilo => Lang.Code == "tr" ? "b" : "K";

        /// <summary>Tek satır genişliğe sığana kadar yazıyı küçültür (uzun çeviriler).</summary>
        private static string Fit(string s, int size, float width, GUIStyle st)
        {
            string t;
            do t = "<size=" + size + ">" + s + "</size>"; while (size-- > 9 && st.CalcSize(new GUIContent(t)).x > width);
            return t;
        }

        private bool HasClaimable()
        {
            if (g.Shop.LoginReady(DayIndex)) return true;
            foreach (var q in g.Quests.Visible(g.Level)) if (g.Quests.IsComplete(q)) return true;
            return false;
        }

        private void DrawPopup(float w, float h)
        {
            var lines = popups[0].Split(new[] { '\n' }, 2);
            var dark = new GUIStyle(UiTheme.Big) { normal = { textColor = new Color(0.25f, 0.15f, 0.07f) } };
            float bodyH = lines.Length > 1 ? dark.CalcHeight(new GUIContent(lines[1]), 456f) : 0f;
            float bh = Mathf.Clamp(130f + bodyH, 200f, h - 20f);
            var box = new Rect(w * 0.5f - 250f, (h - bh) * 0.5f, 500f, bh);
            uiRects.Add(new Rect(0, 0, w, h));
            GUI.DrawTexture(new Rect(0, 0, w, h), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.55f), 0f, 0f);
            GUI.Box(box, "", UiTheme.Parchment);
            var head = new GUIStyle(UiTheme.Title) { normal = { textColor = new Color(0.55f, 0.30f, 0.08f) } };
            GUI.Label(new Rect(box.x + 16, box.y + 16, box.width - 32, 32), lines[0], head);
            if (lines.Length > 1) GUI.Label(new Rect(box.x + 22, box.y + 58, box.width - 44, box.height - 120), lines[1], dark);
            if (GUI.Button(new Rect(box.x + box.width * 0.5f - 80, box.y + box.height - 56, 160, 42), popups.Count > 1 ? "Tamam (" + (popups.Count - 1) + " daha)" : "Tamam", UiTheme.BtnGreen)) popups.RemoveAt(0);
        }

        // ---------- Rehber (approved #140) ----------
        /// <summary>Rehber açıksa hedef düğmenin arkasında yanıp sönen altın hale çizer (düğmelerden önce çağrılır).</summary>
        private bool DrawGuideHalo(float w, float h)
        {
            if (Tutorial.Advance(g)) { Sfx.Play(Sfx.Id.Reward, 0.7f); LastSave(); }
            if (!Tutorial.Active(g)) return false;
            Rect t;
            switch (Tutorial.Target(g))
            {
                case TutorialTarget.Layout: t = new Rect(w - 132, h - 136, 116, 116); break;
                case TutorialTarget.Attack: t = new Rect(16, h - 136, 116, 116); break;
                case TutorialTarget.Quests: t = new Rect(w - 106, h - 226, 74, 74); break;
                default: return true;
            }
            float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f), grow = 10f + 8f * p;
            UiTheme.Dot(new Rect(t.x - grow, t.y - grow, t.width + 2 * grow, t.height + 2 * grow), new Color(1f, 0.85f, 0.25f, 0.35f + 0.4f * p));
            return true;
        }

        /// <summary>Alt ortada rehber adımı ve "Rehberi geç".</summary>
        private void DrawGuideBox(float w, float h)
        {
            float bw = Mathf.Min(520f, w - 2 * 250f);
            if (bw < 280f) return; // dar ekran: yalnız hale kalır
            var body = new GUIStyle(UiTheme.Small) { wordWrap = true, richText = true, fontSize = 14, normal = { textColor = new Color(0.25f, 0.15f, 0.07f) } };
            string text = Tutorial.Text(g);
            float th = body.CalcHeight(new GUIContent(text), bw - 32f);
            var r = new Rect((w - bw) * 0.5f, h - th - 64f, bw, th + 52f);
            uiRects.Add(r);
            GUI.Box(r, "", UiTheme.Parchment);
            GUI.Label(new Rect(r.x + 16, r.y + 8, bw - 32, 18), "<size=12><b>REHBER " + (g.TutorialStep + 1) + "/" + Tutorial.Done + "</b></size>", body);
            GUI.Label(new Rect(r.x + 16, r.y + 26, bw - 32, th), text, body);
            if (GUI.Button(new Rect(r.xMax - 110, r.y + 4, 100, 22), "<size=11>Rehberi geç</size>")) { Tutorial.Skip(g); LastSave(); }
        }

        // ---------- Köy (ana ekran) ----------
        private void DrawVillage(float w, float h)
        {
            DrawFloatTexts(w, h); // üretim yazıları, seviye duyurusu
            bool guide = DrawGuideHalo(w, h);
            // sol alt: SALDIR
            if (RoundBtn(new Rect(16, h - 136, 116, 116), "SALDIR", new Color(0.85f, 0.25f, 0.15f), false, UiTheme.Icon.Swords)) { tab = Tab.Attack; tool = Tool.Select; selCell = new GridPos(-1, -1); }
            // sağ alt: KÖY DÜZENİ (yapı kurmanın tek yolu) + Görev + Ayar
            if (RoundBtn(new Rect(w - 132, h - 136, 116, 116), "KÖY DÜZENİ", new Color(0.95f, 0.62f, 0.12f), false, UiTheme.Icon.Hammer)) EnterLayout();
            if (RoundBtn(new Rect(w - 106, h - 226, 74, 74), "Görev", new Color(0.30f, 0.60f, 0.28f), HasClaimable(), UiTheme.Icon.Scroll)) { tab = Tab.Quests; scrollPos = Vector2.zero; }
            if (RoundBtn(new Rect(w - 106, h - 316, 74, 74), "Lonca", new Color(0.45f, 0.30f, 0.70f), false, UiTheme.Icon.Swords)) { tab = Tab.Guild; scrollPos = Vector2.zero; }
            if (RoundBtn(new Rect(w - 106, h - 406, 74, 74), "Mağaza", new Color(0.10f, 0.25f, 0.50f), g.Shop.FreeSpin(DayIndex), UiTheme.Icon.Gem)) OpenShop();
            if (RoundBtn(new Rect(w - 106, h - 496, 74, 74), "Macera", new Color(0.80f, 0.42f, 0.12f), LiveBadge(), UiTheme.Icon.Scroll)) OpenLive(0);
            var wp = new Rect(8, g.LastRaid != null ? 134 : 98, 214, 30); uiRects.Add(wp);
            if (GUI.Button(wp, Fit(WeatherNames[(int)Calendar.WeatherOf(DayIndex)] + (EventName(DayIndex).Length > 0 ? " | " + EventName(DayIndex) : ""), 13, 196, UiTheme.Pill), UiTheme.Pill)) OpenLive(0);
            if (RoundBtn(new Rect(w - 222, h - 92, 74, 74), "Ayarlar", new Color(0.36f, 0.40f, 0.50f), false, UiTheme.Icon.Gear)) tab = Tab.Menu;

            int unc = g.Uncollected[0] + g.Uncollected[1] + g.Uncollected[2] + g.Uncollected[3];
            if (unc > 0 && Btn(new Rect(16, h - 230, 200, 40), "Topla (" + unc + ")")) CollectAll(); // approved #155
            if (g.DamagedTowerCount() > 0)
            {
                string e;
                if (Btn(new Rect(16, h - 182, 200, 40), "Kuleleri onar (" + g.DamagedTowerCount() + ")")) { if (g.TryRepairAll(out e)) { Sync("repairall"); Toast("Kuleler onarıldı"); dirty = true; } else Notice(e); }
            }
            TrackSelAnim();
            if (tool == Tool.Select && layout.InBounds(selCell)) DrawSelectPanel(w, h, selCell, false);
            else
            {
                // kapanış animasyonu yalnızca çizilir, dokunuş almaz
                if (Event.current.type == EventType.Repaint && layout.InBounds(selCloseCell) && Time.unscaledTime - selCloseAt < SelCloseDur) DrawSelectPanel(w, h, selCloseCell, true);
                if (guide) DrawGuideBox(w, h);
                else if (decorTool >= 0) DrawDecorBar(w, h);
                else if (!Tutorial.Active(g)) DrawNextStep(w, h);
            }
            if (!dailyOpened && !Tutorial.Active(g)) { dailyOpened = true; Notify.AskOnce(); if (g.Shop.LoginReady(DayIndex)) { tab = Tab.Quests; scrollPos = Vector2.zero; } } // günün ilk açılışında giriş takvimi


            // son baskın (sol, işçi/ordunun altında)
            if (g.LastRaid != null)
            {
                var rr = g.LastRaid;
                var r = new Rect(8, 98, 214, 32);
                GUI.Label(r, "<size=12>Son baskın: %" + rr.Result.OverallDamagePct + " " + (rr.Result.Victory ? "kaybettin" : "savundun") + "</size>", rr.Result.Victory ? UiTheme.PillBad : UiTheme.Pill);
                uiRects.Add(r);
                if (Btn(new Rect(226, 98, 64, 32), "<size=12>İzle</size>")) StartDefenseWatch(); // baskıncıyı şimdiki köyüne karşı izle
            }
            DrawStatusLine(w, h);
        }

        /// <summary>Üretim binasının üstünde biriken kaynak; dokununca hepsi toplanır (approved #155).</summary>
        private void DrawCollectBubbles()
        {
            if (cam == null || LayoutMode) return;
            foreach (var kv in g.Buildings)
            {
                var res = GameRules.ProducedBy(kv.Value.Type);
                if (!res.HasValue) continue;
                int u = g.Uncollected[(int)res.Value];
                if (u <= 0 || g.JobAt(kv.Key) != null) continue;
                var sp = cam.WorldToScreenPoint(new Vector3(kv.Key.X, 1.55f, kv.Key.Y));
                if (sp.z < 0f) continue;
                var gp = ScreenToGui(sp);
                bool full = u >= g.UncollectedCap(res.Value);
                var r = new Rect(gp.x - 46f, gp.y - 16f, 92f, 32f);
                uiRects.Add(r);
                if (GUI.Button(r, "<size=13><b>" + (full ? "DOLU " : "+") + u + "</b></size>", full ? UiTheme.BtnGold : UiTheme.BtnGreen)) CollectAll();
            }
        }

        private void CollectAll()
        {
            if (!g.TryCollect(out var got, out var err)) { Toast(err); return; }
            Sync("collect");
            string s = "";
            if (got.Wood > 0) s += " +" + got.Wood + " odun";
            if (got.Stone > 0) s += " +" + got.Stone + " taş";
            if (got.Gold > 0) s += " +" + got.Gold + " altın";
            if (got.Iron > 0) s += " +" + got.Iron + " demir";
            int left = g.Uncollected[0] + g.Uncollected[1] + g.Uncollected[2] + g.Uncollected[3];
            Toast("Toplandı:" + s + (left > 0 ? "  (depo doldu, " + left + " binada kaldı)" : ""));
            Sfx.Play(Sfx.Id.Reward, 0.5f);
            dirty = true; LastSave();
        }

        /// <summary>Yükseltilen yapıların üstünde kalan süre (dünya → ekran).</summary>
        private void DrawJobTimers(float w, float h)
        {
            if (cam == null) return;
            foreach (var j in g.Jobs)
            {
                if (j.Kind == JobKind.Soldier) continue;
                var wp = new Vector3(j.Pos.X, j.Kind == JobKind.Road ? 0.6f : 1.55f, j.Pos.Y);
                var sp = cam.WorldToScreenPoint(wp);
                if (sp.z < 0f) continue;
                var gp = ScreenToGui(sp);
                var box = new Rect(gp.x - 88f, gp.y - 14f, 140f, 26f);
                DrawJobBox(box, j, 12);
                // Hızlandır: kutunun yanında; alttaki/sağdaki düğmelerin ve panelin üstüne gelirse çizilmez (dokunuşu çalmasın)
                var sb = new Rect(box.xMax + 6f, box.y - 3f, 44f, 32f);
                bool free = speedJob == null && !LayoutMode && g.IsRunning(j) && sb.y > 100f && sb.yMax < h - (selCell.X >= 0 ? selPanelH + 24f : 150f) && sb.xMax < w - 130f && (sb.x > 330f || sb.y > 140f);
                if (!free) continue;
                uiRects.Add(sb);
                if (GUI.Button(sb, "<size=14><b>>></b></size>", UiTheme.BtnGreen)) OpenSpeed(j);
            }
        }

        /// <summary>Durum: yalnızca bildirim veya savunma geçersizken görünür (ana ekran sade kalsın).</summary>
        private void DrawStatusLine(float w, float h)
        {
            bool showToast = Time.time < toastUntil;
            if (!showToast && valid) return;
            string msg = showToast ? toast : validationError + "  — KÖY DÜZENİ'nden düzelt";
            float tw = Mathf.Min(w - 520f, 620f);
            if (tw < 300f) tw = w - 20f;
            var rs = new Rect((w - tw) * 0.5f, 52f, tw, 34);
            GUI.Label(rs, msg, showToast || valid ? UiTheme.Pill : UiTheme.PillBad);
            uiRects.Add(rs);
        }

        /// <summary>Saldırı hızı: iki vuruş arası saniye ve saniyedeki vuruş (10 tick = 1 sn).</summary>
        private static string AtkSpeed(int intervalTicks)
        {
            int it = System.Math.Max(1, intervalTicks);
            float sec = RealSeconds(it); // ekrandaki gerçek süre (savaş %40 yavaş)
            return "Saldırı " + sec.ToString("0.0") + " sn (" + (1f / sec).ToString("0.#") + "/sn)";
        }


        // ---------- Seçili yapı kartı (yeni tasarım, kullanıcı isteği 12.12.2026: "menü ve menü animasyonlarını geliştir görsel olarak güzel ve kolay anlaşılır olsun") ----------
        private struct Stat { public string Name, Val; public Stat(string n, string v) { Name = n; Val = v; } }

        /// <summary>Binanın verilen seviyedeki özellikleri; şimdiki ve sonraki seviye aynı sırayla döner (kartlar yan yana karşılaştırılır).</summary>
        private List<Stat> BuildingStatList(BuildingSpec b, int lv)
        {
            var d = ContentCatalog.Building(b.Type);
            var s = new List<Stat> { new Stat("Can", CombatMods.Apply(ContentCatalog.Scaled(d.Hp, lv), g.Research.Mods().BuildingHp).ToString()) };
            var prod = GameRules.ProducedBy(b.Type);
            if (prod.HasValue) s.Add(new Stat("Üretim", (int)((long)GameRules.BasePerHour(prod.Value) * ContentCatalog.ScalePct(lv) / 100) + " " + ResName(prod.Value) + "/sa"));
            if (d.IsDepot) s.Add(new Stat("Depo", "+" + GameRules.DepotCapacity(d.Stores, lv) + " " + ResName(d.Stores)));
            int others = g.BarracksLevelSum() - b.Level;
            if (b.Type == BuildingType.Barracks) s.Add(new Stat("Ordu yeri", "+" + (GameRules.ArmyCapacity(others + lv, g.Level) - GameRules.ArmyCapacity(others, g.Level))));
            if (b.Type == BuildingType.University) s.Add(new Stat("Araştırma", "Sv " + lv + "'e kadar"));
            if (b.Type == BuildingType.VillagerHouse)
            {
                s.Add(new Stat("Köylü", "+1"));
                s.Add(new Stat("İnşaat hızı", "+%" + (System.Math.Min(500, g.BuildSpeedPermille + 15 * (lv - b.Level)) / 10f).ToString("0.#")));
            }
            return s;
        }

        /// <summary>Kulenin (ya da duvarın) özellikleri; sonraki seviye için kopyası verilir.</summary>
        private List<Stat> TowerStatList(TowerSpec t)
        {
            var d = ContentCatalog.TowerFor(t.Type, t.Element, t.Science);
            var m = g.Research.Mods();
            bool wall = t.Type == TowerType.Wall;
            int hp = CombatMods.Apply(ContentCatalog.Scaled(d.Hp, t.Level) * (wall ? t.WallHpPct : 100) / 100, m.TowerHp);
            if (wall) return new List<Stat> { new Stat("Can", hp.ToString()), new Stat("Zırh", "%" + t.WallArmorPct) };
            int atk = CombatMods.Apply(ContentCatalog.Scaled(d.Attack, t.Level), m.TowerDamage) * t.DamagePct / 100;
            float sec = RealSeconds(System.Math.Max(1, d.IntervalTicks * (t.Element == TowerElement.Fire ? 100 : t.IntervalPct) / 100));
            return new List<Stat>
            {
                new Stat("Saldırı arası", sec.ToString("0.0") + " sn"), new Stat("Hasar", d.OneShotKill ? "tek atış" : atk.ToString()),
                new Stat("Menzil", (d.RangeMilli * t.RangePct / 100000f).ToString("0.0")), new Stat("Can", hp.ToString())
            };
        }

        private static string BuildingRole(BuildingType t)
        {
            var d = ContentCatalog.Building(t);
            var prod = GameRules.ProducedBy(t);
            if (prod.HasValue) return ResName(prod.Value) + " üretir, toplayınca depoya geçer";
            if (d.IsDepot) return ResName(d.Stores) + " saklar";
            switch (t)
            {
                case BuildingType.Barracks: return "Asker eğitir, ordu yeri verir";
                case BuildingType.University: return "Akademi: araştırma yapılır";
                case BuildingType.VillagerHouse: return "Köylü (işçi) verir, inşaatı hızlandırır";
                default: return null;
            }
        }

        private static GUIStyle stName, stVal;
        private const float StatH = 40f, StatGap = 6f, SelCloseDur = 0.16f;

        /// <summary>Özellik kartları (2 sütun): ad üstte, değer altta; yükseltince değişen değer "→ yeni" yeşil ve kart kenarı yeşil.</summary>
        private float DrawStatGrid(float x, float y, float iw, List<Stat> cur, List<Stat> next)
        {
            if (stName == null)
            {
                stName = new GUIStyle(UiTheme.Skin.label) { fontSize = 11, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = UiTheme.Muted } };
                stVal = new GUIStyle(UiTheme.Skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
            }
            float cw = (iw - StatGap) / 2f;
            for (int i = 0; i < cur.Count; i++)
            {
                var c = new Rect(x + (i % 2) * (cw + StatGap), y + (i / 2) * (StatH + StatGap), cw, StatH);
                bool up = next != null && i < next.Count && next[i].Val != cur[i].Val;
                RD(c, new Color(0.05f, 0.08f, 0.15f, 0.80f), 0f, 8f);
                RD(new Rect(c.x + 3f, c.y + 6f, 3f, c.height - 12f), up ? new Color(0.45f, 0.95f, 0.45f) : new Color(0.95f, 0.75f, 0.30f), 0f, 1.5f);
                GUI.Label(new Rect(c.x + 11f, c.y + 2f, c.width - 14f, 16f), cur[i].Name, stName);
                string v = cur[i].Val + (up ? "  <color=#9aa6bb>→</color>  <color=#7dff8a>" + next[i].Val + "</color>" : "");
                stVal.fontSize = 15; // sığmazsa küçült (taşma/kesilme olmasın)
                while (stVal.fontSize > 10 && stVal.CalcSize(new GUIContent(v)).x > c.width - 14f) stVal.fontSize--;
                GUI.Label(new Rect(c.x + 11f, c.y + 16f, c.width - 14f, 22f), v, stVal);
            }
            return y + ((cur.Count + 1) / 2) * (StatH + StatGap);
        }

        private static float GridH(int n) => ((n + 1) / 2) * (StatH + StatGap);

        /// <summary>Kart başlığı: altın halkalı seviye rozeti, ad, ne işe yaradığı; sonraki seviye varsa yeşil açıklama.</summary>
        private void DrawCardHeader(Rect r, string name, int level, string sub, int nextLv, float rightPad)
        {
            var hr = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 42f);
            RD(hr, new Color(0.04f, 0.06f, 0.12f, 0.55f), 0f, 10f);
            var br = new Rect(hr.x + 4f, hr.y - 1f, 44f, 44f);
            UiTheme.Dot(new Rect(br.x - 2f, br.y - 2f, br.width + 4f, br.height + 4f), new Color(0.98f, 0.80f, 0.40f));
            UiTheme.Dot(br, new Color(0.16f, 0.32f, 0.66f));
            UiTheme.Dot(new Rect(br.x + 8f, br.y + 3f, br.width - 16f, br.height * 0.4f), new Color(1f, 1f, 1f, 0.18f));
            GUI.Label(new Rect(br.x, br.y + 2f, br.width, 14f), "<size=9><b>SV</b></size>", UiTheme.Center);
            GUI.Label(new Rect(br.x, br.y + 12f, br.width, 28f), "<size=19><b>" + level + "</b></size>", UiTheme.Center);
            float tx = br.xMax + 10f, tw = hr.xMax - tx - rightPad;
            GUI.Label(new Rect(tx, hr.y, tw, 24f), name, UiTheme.Header);
            string s = sub ?? "";
            if (nextLv > level) s += (s.Length > 0 ? "   " : "") + "<color=#7dff8a>yeşil = Sv " + nextLv + "</color>";
            if (s.Length > 0) GUI.Label(new Rect(tx, hr.y + 22f, tw, 18f), "<size=12><color=#c8d4e8>" + s + "</color></size>", stName ?? UiTheme.Small);
        }

        /// <summary>Yükseltme süresi: büyük ve okunaklı; engel varsa altında turuncu.</summary>
        private void DrawUpgradeTime(Rect r, int seconds, string block)
        {
            GUI.Label(new Rect(r.x, r.y + 2f, r.width, 18f), "<size=12><color=#c8d4e8>Yükseltme süresi</color></size>");
            GUI.Label(new Rect(r.x, r.y + 18f, r.width, 24f), "<size=" + (block != null ? 16 : 19) + "><b>" + Dur(seconds) + "</b></size>");
            if (block != null) GUI.Label(new Rect(r.x, r.y + 38f, r.width, 34f), "<size=12><color=#ffb070>" + block + "</color></size>");
        }

        // açılış/kapanış animasyonu: dokunulunca kart alttan yaylanarak gelir, kapanınca aşağı kayıp söner
        private GridPos selAnimCell = new GridPos(-1, -1), selCloseCell = new GridPos(-1, -1);
        private float selOpenAt = -10f, selCloseAt = -10f, selPanelH = 226f;

        private void TrackSelAnim()
        {
            var cur = tool == Tool.Select && layout.InBounds(selCell) ? selCell : new GridPos(-1, -1);
            if (cur.X == selAnimCell.X && cur.Y == selAnimCell.Y) return;
            if (cur.X < 0 && layout.InBounds(selAnimCell)) { selCloseCell = selAnimCell; selCloseAt = Time.unscaledTime; }
            if (cur.X >= 0) { selOpenAt = Time.unscaledTime; towerTab = 0; }
            selAnimCell = cur;
        }

        private static float EaseOutBack(float k) { const float c1 = 1.70158f, c3 = c1 + 1f; float t = k - 1f; return 1f + c3 * t * t * t + c1 * t * t; }

        private void DrawSelectPanel(float w, float h, GridPos p, bool closing)
        {
            var m0 = GUI.matrix; var c0 = GUI.color;
            float off, a;
            if (closing) { float k = Mathf.Clamp01((Time.unscaledTime - selCloseAt) / SelCloseDur); off = k * k * 80f; a = 1f - k; }
            else { float k = Mathf.Clamp01((Time.unscaledTime - selOpenAt) / 0.32f); off = (1f - EaseOutBack(k)) * 90f; a = Mathf.Clamp01(k * 4f); }
            if (off != 0f) GUI.matrix = m0 * Matrix4x4.Translate(new Vector3(0f, off, 0f));
            GUI.color = new Color(c0.r, c0.g, c0.b, c0.a * a);
            DrawSelectBody(w, h, p);
            GUI.matrix = m0; GUI.color = c0;
        }

        private void DrawSelectBody(float w, float h, GridPos p)
        {
            const float pw = 480f;
            g.Buildings.TryGetValue(p, out var b);
            TowerSpec t = null;
            bool isTower = b == null && g.Towers.TryGetValue(p, out t);
            // sonraki seviye (yükseltme sürerken ya da en üstteyken yok)
            List<Stat> cur = null, next = null;
            int nextLv = 0;
            if (b != null)
            {
                cur = BuildingStatList(b, b.Level);
                if (g.JobAt(p) == null) nextLv = g.PreviewUpgrade(JobKind.Building, p, SoldierType.Swordsman).TargetLevel;
                if (nextLv > b.Level) next = BuildingStatList(b, nextLv);
            }
            else if (isTower)
            {
                cur = TowerStatList(t);
                if (g.JobAt(p) == null) nextLv = g.PreviewUpgrade(JobKind.Tower, p, SoldierType.Swordsman).TargetLevel;
                if (nextLv > t.Level)
                {
                    var n = t.With(t.PermanentDamagePct); n.Level = nextLv; n.BranchA++; n.BranchB++; if (t.Type != TowerType.Wall) n.BranchC++; // GameState tek yükseltmesiyle aynı
                    next = TowerStatList(n);
                }
            }
            float ph = b != null ? 56f + GridH(cur.Count) + 70f
                : isTower ? 56f + GridH(cur.Count) + (t.Type == TowerType.Wall ? 0f : 24f) + 70f + 38f
                : 226f;
            selPanelH = ph;
            var r = new Rect(w * 0.5f - pw * 0.5f, h - ph - 12f, pw, ph);
            Panel(r);
            var xr = new Rect(r.xMax - 40f, r.y - 12f, 40f, 40f);
            uiRects.Add(xr);
            if (PressBtn(xr, "X", UiTheme.BtnRed)) { selCell = new GridPos(-1, -1); dirty = true; return; }
            float x = r.x + 14, y = r.y + 10, iw = r.width - 28;
            if (b != null)
            {
                DrawCardHeader(r, ContentCatalog.Building(b.Type).Name, b.Level, BuildingRole(b.Type), nextLv, 30f);
                y = DrawStatGrid(x, r.y + 56f, iw, cur, next) + 2f;
                DrawUpgradeRow(x, y, iw, JobKind.Building, p, SoldierType.Swordsman);
            }
            else if (isTower)
            {
                bool wall = t.Type == TowerType.Wall;
                string slot = wall ? "Savunma: " + ContentCatalog.ElementName(t.DefElement)
                    : "Geliştirme: " + (t.Element != TowerElement.None ? "Element " + ContentCatalog.ElementName(t.Element) : t.Science != TowerElement.None ? "Bilim " + ContentCatalog.ElementName(t.Science) : "yok");
                string[] tabs = wall ? new[] { "Savunma" } : new[] { "Element", "Bilim" };
                float tbw = 78f, tx = r.xMax - 46f - tabs.Length * (tbw + 4f);
                DrawCardHeader(r, ContentCatalog.Tower(t.Type).Name, t.Level, slot, nextLv, r.xMax - tx + 4f);
                // sekmeler: Element | Bilim (Duvar: Savunma); seçili sekmeye tekrar dokununca yükseltme görünümüne döner (kullanıcı isteği 30.11.2026)
                if (towerTab > tabs.Length) towerTab = 0;
                for (int ti = 0; ti < tabs.Length; ti++)
                {
                    var tr = new Rect(tx + ti * (tbw + 4f), r.y + 12f, tbw, 30f);
                    if (SelBtn(tr, "<size=12>" + tabs[ti] + "</size>", towerTab == ti + 1)) towerTab = towerTab == ti + 1 ? 0 : ti + 1;
                }
                y = r.y + 56f;
                if (towerTab > 0) DrawElementMenu(x, y, iw, p, wall, towerTab == 2);
                else
                {
                    y = DrawStatGrid(x, y, iw, cur, next);
                    if (!wall) { GUI.Label(new Rect(x + 2f, y - 2f, iw, 22f), "<size=12><color=#ffd560>Etki:</color> " + ContentCatalog.ElementEffect(t.Element != TowerElement.None ? t.Element : t.Science) + "</size>"); y += 24f; }
                    var tj = g.JobAt(p);
                    if (tj != null) DrawJobRow(new Rect(x + 4f, y + 8f, iw - 8f, 42f), tj, 14); else DrawTowerUpgrade(x, y, iw, p, t.Type);
                }
                // alt sıra: onar (hasarlıysa) + kule ↔ duvar (approved #119): öteki halin kendi seviyesi saklıdır
                float by = r.yMax - 36f, bx = x;
                if (g.Wears.TryGetValue(p, out var wr) && wr.PermanentDamagePct > 0)
                {
                    var rb = new Rect(bx, by, 150f, 28f);
                    uiRects.Add(rb);
                    if (GUI.Button(rb, "<size=12>Onar  (hasar %" + wr.PermanentDamagePct + (wr.IsDisabled ? ", KAPALI" : "") + ")</size>", UiTheme.BtnRed)) { if (g.TryRepair(p, out var e)) { Sync("repair " + Pos(p)); Toast("Onarıldı"); dirty = true; } else Notice(e); }
                    bx += 158f;
                }
                var cvb = new Rect(bx, by, 190f, 28f);
                uiRects.Add(cvb);
                if (GUI.Button(cvb, "<size=12>" + (wall ? "Kuleye çevir (Sv " + t.AltLevel + ")" : "Duvara çevir (Sv " + t.AltLevel + ")") + "</size>")) ConvertFromVillage(p);
            }
            else if (layout.Get(p) == CellKind.Road)
            {
                var rt = layout.GetRoadTier(p);
                string tierName = RoadRules.Name(rt) + "   <size=12>yavaşlatma %" + RoadRules.SlowPct(rt) + ", tuzak hasarı %" + RoadRules.TrapBonusPct(rt) + "</size>";
                GUI.Label(new Rect(x, y, iw, 26), "Yol  <size=14>" + tierName + "</size>", UiTheme.Header); y += 30;
                bool hasTrap = g.Traps.TryGetValue(p, out var tr);
                GUI.Label(new Rect(x, y, iw, 24), (layout.IsEntrance(p) ? "GİRİŞ   " : "") + (hasTrap ? "<color=#ffd560>" + TrapName(tr) + " tuzak</color>: <size=12>" + TrapCatalog.Get(tr).Desc + "</size>" : ""));
                y += 24;
                if (hasTrap) DrawTrapSwap(x, r.yMax - 40, iw, p, tr);
                string info;
                if (RoadRules.IsMax(rt)) info = "En üst basamak (Kristal)";
                else if (!g.RoadTierResearched(RoadRules.Next(rt))) info = "Geliştirmek için Akademi > Köy Gelişimi'nde Yol Geliştirme " + RoadRules.Rank(RoadRules.Next(rt)) + " (" + RoadRules.Name(RoadRules.Next(rt)) + ") araştırması gerekli";
                else if (g.IsUpgrading(JobKind.Road, p, SoldierType.Swordsman)) info = "Geliştiriliyor";
                else { var nx = RoadRules.Next(rt); info = RoadRules.Name(nx) + " (Sv " + RoadRules.MinLevel(nx) + "): " + RoadRules.UpgradeCost(nx) + "  " + Dur(RoadRules.UpgradeSeconds(nx)); }
                var rj = g.JobAt(p);
                if (rj != null) { DrawJobRow(new Rect(x + 4f, y + 4f, iw - 8f, 42f), rj, 14); return; }
                GUI.Label(new Rect(x, y, iw - 170, 60), "<size=13>" + info + "</size>");
                var ub = new Rect(x + iw - 160, y, 160, 50);
                uiRects.Add(ub);
                string err;
                if (UpgradeButton(ub, "GELİŞTİR")) { if (g.TryUpgradeRoad(p, out err)) { Sync("road " + Pos(p)); Toast("Yol geliştirme başladı"); dirty = true; } else Notice(err); }
            }
            else GUI.Label(new Rect(x, y, iw, 48), "Boş alan — yapı kurmak için KÖY DÜZENİ'ne gir");
        }

        private int towerTab; // 0 yükseltme görünümü, 1 Element (Duvar: Savunma), 2 Bilim

        /// <summary>Yoldaki tuzağı başka tuzakla değiştir (approved #120): yeni tuzağın bedeli ödenir, tuzak hakkı değişmez.</summary>
        private void DrawTrapSwap(float x, float y, float iw, GridPos p, TrapType cur)
        {
            var list = new List<TrapType>();
            for (int k = 1; k <= TrapCatalog.Count; k++) if ((TrapType)k != cur) list.Add((TrapType)k);
            GUI.Label(new Rect(x, y - 18, iw, 18), "<size=11><color=#c8d4e8>Tuzağı değiştir:</color></size>");
            float bw = (iw - (list.Count - 1) * 4f) / list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i]; var d = TrapCatalog.Get(t);
                bool open = g.Level >= d.UnlockLevel;
                var b = new Rect(x + i * (bw + 4f), y, bw, 32);
                uiRects.Add(b);
                if (!GUI.Button(b, "<size=11>" + (open ? d.Name : d.Name + "\nSv" + d.UnlockLevel) + "</size>", open ? UiTheme.BtnGreen : GUI.skin.button)) continue;
                if (!open) { Notice(d.Name + " tuzağı Sv " + d.UnlockLevel + "'te açılır: " + d.Desc); continue; }
                if (g.TryToggleTrap(p, t, out var err)) { Sync("trap " + Pos(p) + " " + (int)t); Toast(d.Name + " tuzağı kondu: " + d.Desc); dirty = true; } else Notice(err);
            }
        }

        private static GUIStyle costTitle, costNum;

        /// <summary>
        /// Yükseltme düğmesi + üstünde gereken malzeme (simge + miktar; yetmeyen kırmızı). Malzeme satırı düğmeye sığmazsa
        /// yazı ve simgeler birlikte küçülür; yazı kayması/taşması olmaz (kullanıcı isteği 30.11.2026).
        /// </summary>
        private bool CostButton(Rect rb, int targetLevel, ResourceCost cost, bool enabled, string block = null)
        {
            if (costTitle == null)
            {
                costTitle = new GUIStyle(UiTheme.Skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
                costNum = new GUIStyle(UiTheme.Skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0) };
            }
            bool clicked;
            if (enabled) clicked = UpgradeButton(rb, "");
            else
            {
                var pc = GUI.color; GUI.color = new Color(0.65f, 0.65f, 0.65f, 1f);
                if (GUI.Button(rb, GUIContent.none)) Notice(block ?? "Şu an yükseltilemez"); // engelliyken de dokununca nedeni söyle
                GUI.color = pc; clicked = false;
            }
            var c = GUI.color;
            if (!enabled) GUI.color = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(rb.x + 4f, rb.y + 3f, rb.width - 8f, 22f), "YÜKSELT  →  Sv " + targetLevel, costTitle);
            int[] amt = { cost.Wood, cost.Stone, cost.Gold, cost.Iron };
            var res = new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Gold, ResourceType.Iron };
            const float baseIcon = 18f, gap = 3f, spacing = 10f;
            costNum.fontSize = 14;
            float total = 0f; int n = 0;
            for (int i = 0; i < 4; i++) if (amt[i] > 0) { total += baseIcon + gap + costNum.CalcSize(new GUIContent(Compact(amt[i]))).x + spacing; n++; }
            if (n == 0) { GUI.Label(new Rect(rb.x, rb.y + 26f, rb.width, 24f), "ücretsiz", costTitle); GUI.color = c; return clicked; }
            total -= spacing;
            float k = Mathf.Min(1f, (rb.width - 14f) / total); // sığmazsa küçült
            costNum.fontSize = Mathf.Max(9, Mathf.FloorToInt(14 * k));
            float icon = baseIcon * k, xx = rb.x + (rb.width - total * k) * 0.5f, cy = rb.y + 38f;
            for (int i = 0; i < 4; i++)
            {
                if (amt[i] <= 0) continue;
                GUI.DrawTexture(new Rect(xx, cy - icon * 0.5f, icon, icon), UiTheme.ResIcon(i));
                xx += icon + gap * k;
                string txt = Compact(amt[i]);
                bool ok = g.Wallet.Get(res[i]) >= amt[i];
                costNum.normal.textColor = ok ? Color.white : new Color(1f, 0.55f, 0.5f);
                float tw = costNum.CalcSize(new GUIContent(txt)).x;
                GUI.Label(new Rect(xx, cy - 11f, tw + 2f, 22f), txt, costNum);
                xx += tw + spacing * k;
            }
            GUI.color = c;
            return clicked;
        }

        /// <summary>Kısa sayı: 950 · 1,2k · 12k · 1,4M (kültür verisine bağlı değil; telefonda güvenli).</summary>
        private static string Compact(int v)
        {
            if (v < 1000) return v.ToString();
            if (v < 10000) { int d = v / 100; return (d / 10) + (d % 10 != 0 ? "," + (d % 10) : "") + "k"; }
            if (v < 1000000) return (v / 1000) + "k";
            int m = v / 100000; return (m / 10) + (m % 10 != 0 ? "," + (m % 10) : "") + "M";
        }

        /// <summary>Yapı yükseltme düğmesi: turuncu, arkasında nabız gibi atan altın parıltı; diğer düğmelerden belirgin ayrılır.</summary>
        private static bool UpgradeButton(Rect rb, string label)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 4f);
            RD(new Rect(rb.x - 5f, rb.y - 5f, rb.width + 10f, rb.height + 10f), new Color(1f, 0.80f, 0.25f, 0.25f + 0.40f * pulse), 0f, 16f);
            return GUI.Button(rb, label, UiTheme.BtnUpgrade);
        }

        /// <summary>Kule yükseltmesi: saldıran kule tek düğme (hız + hasar + menzil birlikte, approved #107), Duvar iki dal (can / zırh). Her yükseltme seviye +1.</summary>
        private void DrawTowerUpgrade(float x, float y, float iw, GridPos p, TowerType type)
        {
            var info = g.PreviewUpgrade(JobKind.Tower, p, SoldierType.Swordsman);
            if (info.Block != null && info.TargetLevel == 0) { GUI.Label(new Rect(x, y, iw, 24), info.Block); return; }
            const float bw = 240f;
            float bx0 = x + iw - bw;
            DrawUpgradeTime(new Rect(x + 2f, y, bx0 - x - 10f, 60f), info.Seconds, info.Block); // kazanç kartlarda yeşil görünür
            var rb = new Rect(bx0, y + 2, bw, 56);
            uiRects.Add(rb);
            string err;
            if (CostButton(rb, info.TargetLevel, info.Cost, info.Block == null, info.Block))
            { if (g.TryStartTowerUpgrade(p, 0, out err)) { Sync("tup " + Pos(p) + " 0"); Toast("Yükseltme başladı: " + GameState.BranchName(type, 0)); } else Notice(err); }
        }

        /// <summary>Element / Bilim / Savunma sekmesi (approved #112): araştırılmış geliştirme kuleye uygulanır (90 sn + kaynak); kilitliyse gereken araştırma yazar.</summary>
        private void DrawElementMenu(float x, float y, float iw, GridPos p, bool wall, bool science)
        {
            TowerElement[] list = wall ? new[] { TowerElement.Fire, TowerElement.Ice, TowerElement.Poison }
                : science ? new[] { TowerElement.Arrow, TowerElement.Poison, TowerElement.Ballista }
                : new[] { TowerElement.Fire, TowerElement.Ice, TowerElement.Magic, TowerElement.Lightning };
            var stat = wall ? ResearchStat.TowerDefenseElement : ResearchStat.TowerAttackElement;
            ResourceCost cost;
            if (wall) g.DefElementBlock(p, list[0], out cost); else g.ElementBlock(p, list[0], out cost);
            string what = wall ? "Duvara saldıran o elementteki askerler %35 az hasar verir" : "Kule ya Element ya Bilim taşır: uygulanan öncekinin yerine geçer";
            GUI.Label(new Rect(x, y, iw, 20), "<size=12>Uygulama: " + cost + "  " + Dur(GameRules.ElementApplySeconds) + "   " + what + "</size>");
            y += 24;
            float bw = (iw - (list.Length - 1) * 5f) / list.Length;
            for (int i = 0; i < list.Length; i++)
            {
                var e = list[i];
                string block = wall ? g.DefElementBlock(p, e, out _) : g.ElementBlock(p, e, out _);
                bool locked = !g.Unlocked(stat, e);
                var rd = ResearchCatalog.FindSpecial(stat, (int)e);
                var rb = new Rect(x + i * (bw + 5), y, bw, 50);
                uiRects.Add(rb);
                string sub = locked ? "<color=#ffb070>Araştır: " + (rd != null ? ResearchCatalog.TreeName(rd.Tree) + " Sv" + rd.Level : "Akademi") + "</color>" : (wall ? "Savunma" : ElementShort(e));
                string label = "<size=13><b>" + ContentCatalog.ElementName(e) + (wall ? " Kalkanı" : "") + "</b></size>\n<size=11>" + sub + "</size>";
                if (GUI.Button(rb, label, block == null ? UiTheme.BtnGreen : GUI.skin.button))
                {
                    string err;
                    bool ok = wall ? g.TryApplyDefElement(p, e, out err) : g.TryApplyElement(p, e, out err);
                    if (ok) { Sync((wall ? "delem " : "elem ") + Pos(p) + " " + (int)e); Toast(ContentCatalog.ElementName(e) + " uygulanıyor"); towerTab = 0; } else Notice(err); // kilitliyse: "Akademi: ... araştırması gerekli"
                }
            }
        }

        private static string ElementShort(TowerElement e)
        {
            switch (e)
            {
                case TowerElement.Arrow: return "2 ok, kritik"; case TowerElement.Fire: return "Alan + yanma"; case TowerElement.Ice: return "Yavaşlatır";
                case TowerElement.Poison: return "Zehir, zayıflatır"; case TowerElement.Magic: return "Uçana +%100"; case TowerElement.Ballista: return "Tek atışta öldürür";
                default: return "2 askere sıçrar";
            }
        }

        private float DrawUpgradeRow(float x, float y, float iw, JobKind kind, GridPos p, SoldierType s)
        {
            var job = kind == JobKind.Building ? g.JobAt(p) : null;
            if (job != null) { DrawJobRow(new Rect(x + 4f, y + 8f, iw - 8f, 42f), job, 14); return y + 60; }
            var info = g.PreviewUpgrade(kind, p, s);
            if (info.Block != null && info.TargetLevel == 0) { GUI.Label(new Rect(x, y, iw, 24), info.Block); return y + 24; }
            const float bw = 240f;
            var rb = new Rect(x + iw - bw, y + 2, bw, 56);
            uiRects.Add(rb);
            string err;
            if (info.Block == "En üst seviye") { GUI.Label(rb, "<size=13>" + info.Block + "</size>", UiTheme.Pill); return y + 60; }
            DrawUpgradeTime(new Rect(x + 2f, y, iw - bw - 12f, 60f), info.Seconds, info.Block);
            if (CostButton(rb, info.TargetLevel, info.Cost, info.Block == null, info.Block)) { if (g.TryStartUpgrade(kind, p, s, out err)) { Sync("up " + (int)kind + " " + Pos(p) + " " + (int)s); Toast("Yükseltme başladı"); } else Notice(err); }
            return y + 60;
        }

        // ---------- Kışla ----------
        // ---------- Kışla asker kartları (4'lü ızgara, canlı portre, ses, komik sözler; kullanıcı isteği 29.11.2026) ----------
        private readonly float[] soldierPoke = new float[32];
        private readonly string[] soldierSay = new string[32];
        private static GUIStyle scName, scSmall, scBubble;

        /// <summary>Askeri "dürt": zıplama animasyonu + kendi sesi + baloncukta komik söz.</summary>
        private void PokeSoldier(int i)
        {
            soldierPoke[i] = Time.unscaledTime;
            soldierSay[i] = SoldierLines.Random(i);
            Sfx.PlayVoice(i);
            PreviewIcons.PlayLive((SoldierType)i, g.SoldierLevel((SoldierType)i)); // mimik + savaş hareketi
        }

        private static GUIStyle scAbility;

        private string AbilityText(SoldierType t, int lvl)
        {
            var sb = new StringBuilder();
            foreach (var ab in SoldierAbilities.Of(t))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(lvl >= ab.Level ? "<color=#9fe88a><b>" + ab.Name + "</b></color>" : "<color=#b8c4d8><b>" + ab.Name + "</b>  (Sv " + ab.Level + ")</color>");
                sb.Append("\n<size=11><color=#dfe7f5>").Append(ab.Desc).Append("</color></size>");
            }
            return sb.ToString();
        }

        /// <summary>Kartın gereken yüksekliği: üst kısım + yetenek yazıları + element düğmeleri.</summary>
        private float SoldierCardHeight(int i, float w)
        {
            if (scAbility == null) scAbility = new GUIStyle(UiTheme.Skin.label) { fontSize = 12, wordWrap = true, richText = true };
            var t = (SoldierType)i;
            float ab = scAbility.CalcHeight(new GUIContent(AbilityText(t, g.SoldierLevel(t))), w - 16f);
            return 252f + ab + (g.SoldierUnlocked(t) ? 44f : 10f);
        }

        /// <summary>Element sırası: kilidi açık bir sonraki elemente geç (Yok → Ateş → Buz → Zehir); saldırı ve savunma aynı (approved #121).</summary>
        private void CycleElement(SoldierType t)
        {
            var opts = new[] { TowerElement.None, TowerElement.Fire, TowerElement.Ice, TowerElement.Poison };
            int idx = System.Array.IndexOf(opts, g.SoldierAtkElement(t));
            for (int k = 1; k <= opts.Length; k++)
            {
                var e = opts[(idx + k) % opts.Length];
                if (!g.SoldierElementUnlocked(e)) continue;
                if (g.TrySetSoldierElement(t, e, out var err)) { Sync("selem " + (int)t + " " + (int)e); LastSave(); } else Notice(err);
                return;
            }
        }

        private void DrawSoldierCard(Rect cr, int i)
        {
            if (scName == null)
            {
                scName = new GUIStyle(UiTheme.Skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
                scSmall = new GUIStyle(UiTheme.Skin.label) { fontSize = 13, alignment = TextAnchor.UpperCenter, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = new Color(0.88f, 0.93f, 1f) } };
                scBubble = new GUIStyle(UiTheme.Skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = new Color(0.12f, 0.12f, 0.2f) }, padding = new RectOffset(8, 8, 5, 5) };
            }
            if (scAbility == null) scAbility = new GUIStyle(UiTheme.Skin.label) { fontSize = 12, wordWrap = true, richText = true };
            var t = (SoldierType)i; var d = ContentCatalog.Soldier(t);
            int lvl = g.SoldierLevel(t);
            bool locked = !g.SoldierUnlocked(t);
            RD(cr, locked ? new Color(0.15f, 0.17f, 0.22f, 0.95f) : new Color(0.17f, 0.23f, 0.36f, 0.96f), 0f, 12f);
            RD(cr, locked ? new Color(0.35f, 0.40f, 0.50f) : new Color(0.85f, 0.70f, 0.38f), 1.5f, 12f);

            // canlı yakın çekim portre: boşta hafif sallanır; dokununca zıplar ve esner
            var pa = new Rect(cr.x + 8, cr.y + 8, cr.width - 16, 112);
            RD(pa, new Color(0.30f, 0.42f, 0.62f, 0.55f), 0f, 10f);
            float since = Time.unscaledTime - soldierPoke[i];
            float k = Mathf.Clamp01(since / 0.55f);
            float jump = since < 0.55f ? Mathf.Sin(k * Mathf.PI) * 10f : 0f;
            float squash = since < 0.55f ? 1f + 0.10f * Mathf.Sin(k * Mathf.PI * 2f) : 1f;
            float bob = locked ? 0f : Mathf.Sin(Time.unscaledTime * 2.2f + i * 0.7f) * 2f;
            float sz = 112f, iw = sz * squash, ih = sz / squash;
            var ir = new Rect(pa.center.x - iw * 0.5f, pa.yMax - ih - jump + bob + 4f, iw, ih);
            var pv = PreviewIcons.LiveTexture(t) ?? PreviewIcons.Soldier(t, lvl); // dokununca canlı oynayan portre
            var oldC = GUI.color;
            GUI.BeginGroup(pa); // portre çerçeveden taşmasın
            var pe = g.SoldierAtkElement(t);
            GUI.color = locked ? new Color(1f, 1f, 1f, 0.5f) : pe != TowerElement.None ? Color.Lerp(Color.white, VillageArt.ElementColor(pe), 0.45f) : Color.white; // elemente göre renk (approved #121)
            var irl = new Rect(ir.x - pa.x, ir.y - pa.y, ir.width, ir.height);
            if (pv != null) GUI.DrawTexture(irl, pv, ScaleMode.ScaleToFit, true);
            else UiTheme.Dot(new Rect(irl.center.x - 28f, irl.center.y - 28f, 56f, 56f), new Color(0.4f, 0.45f, 0.55f));
            GUI.color = oldC;
            GUI.EndGroup();
            if (GUI.Button(pa, GUIContent.none, GUIStyle.none)) PokeSoldier(i);

            // rozetler: kapladığı yer (sol üst), adet (sağ üst)
            GUI.Label(new Rect(pa.x + 4, pa.y + 3, 70, 18), "<size=12><b><color=#cfe6ff>" + GameRules.Housing(t) + " yer</color></b></size>");
            int have = g.Inventory.Get(t);
            if (have > 0) { var cb = new Rect(pa.xMax - 46, pa.y + 4, 42, 22); RD(cb, new Color(0.85f, 0.25f, 0.15f, 0.95f), 0f, 11f); GUI.Label(cb, "<size=12><b>x" + have + "</b></size>", UiTheme.Center); }

            GUI.Label(new Rect(cr.x + 6, pa.yMax + 4, cr.width - 12, 22), d.Name, scName);
            GUI.Label(new Rect(cr.x + 6, pa.yMax + 26, cr.width - 12, 20), Fit("<color=#ffd560>" + VillageArt.RankName(lvl) + "</color>  Sv " + lvl + "   Can " + ContentCatalog.Scaled(d.Hp, lvl) + "  Hasar " + ContentCatalog.Scaled(d.Attack, lvl), 13, cr.width - 12, scSmall), scSmall);

            string err;
            float y = pa.yMax + 50;
            if (locked)
            {
                string why = ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, i) != null ? "Akademi araştırmasıyla açılır" : "Sv " + d.UnlockLevel + "'de açılır";
                GUI.Label(new Rect(cr.x + 8, y, cr.width - 16, 40), "<size=13><color=#ffb070><b>" + why + "</b></color></size>", UiTheme.Center);
                y += 40;
            }
            else
            {
                int ts = Mathf.Max(5, (int)((long)d.TrainTime * (1000 - g.Research.Total(ResearchStat.TrainTime)) / 1000));
                if (GUI.Button(new Rect(cr.x + 8, y, cr.width - 66, 44), "EĞİT\n<size=12>" + d.Cost + " | " + Dur(ts) + "</size>", UiTheme.BtnGreen))
                {
                    if (g.TryTrain(t, out err)) { Sync("train " + (int)t); AddLog(d.Name + " eğitimi sıraya alındı"); PokeSoldier(i); }
                    else Notice(err);
                }
                // x5: tek dokunuşla 5 asker (yer ya da kaynak biterse kaç tane girdiyse o kadar; 12.12.2026)
                if (GUI.Button(new Rect(cr.xMax - 54, y, 46, 44), "<b>x5</b>", UiTheme.BtnGreen))
                {
                    int n = 0; err = null;
                    while (n < 5 && g.TryTrain(t, out err)) { Sync("train " + (int)t); n++; }
                    if (n > 0) { AddLog(n + " " + d.Name + " sıraya alındı"); PokeSoldier(i); if (n < 5) Toast(n + " asker sıraya alındı"); }
                    else Notice(err);
                }
                UpgradeJob sj = null;
                foreach (var j in g.Jobs) if (j.Kind == JobKind.Soldier && j.Soldier == t) { sj = j; break; }
                if (sj != null) DrawJobRow(new Rect(cr.x + 8, y + 48, cr.width - 16, 32), sj, 12); // geliştirme geri sayımı + Hızlandır
                else
                {
                    var up = g.PreviewUpgrade(JobKind.Soldier, new GridPos(0, 0), t);
                    GUI.enabled = up.Block == null;
                    if (GUI.Button(new Rect(cr.x + 8, y + 48, cr.width - 16, 32), "<size=12>" + (up.Block == null ? "Sv " + up.TargetLevel + " yükselt | " + Dur(up.Seconds) : up.Block) + "</size>"))
                    { if (g.TryStartUpgrade(JobKind.Soldier, new GridPos(0, 0), t, out err)) { Sync("up " + (int)JobKind.Soldier + " 0 0 " + (int)t); Toast("Yükseltme başladı"); PokeSoldier(i); } else Notice(err); }
                    GUI.enabled = true;
                }
                y += 84;
            }

            // yetenekler (açılır pencere yok: hepsi kartın altında yazılı)
            string abText = AbilityText(t, lvl);
            float abH = scAbility.CalcHeight(new GUIContent(abText), cr.width - 16f);
            RD(new Rect(cr.x + 6, y, cr.width - 12, abH + 8), new Color(0.08f, 0.11f, 0.18f, 0.6f), 0f, 8f);
            GUI.Label(new Rect(cr.x + 8, y + 4, cr.width - 16, abH), abText, scAbility);
            y += abH + 14;

            // element seçimi: dokundukça kilidi açık bir sonraki elemente geçer
            if (!locked)
            {
                var cur = g.SoldierAtkElement(t);
                bool anyOpen = g.SoldierElementUnlocked(TowerElement.Fire) || g.SoldierElementUnlocked(TowerElement.Ice) || g.SoldierElementUnlocked(TowerElement.Poison);
                GUI.enabled = anyOpen;
                string lab = "Element: " + (cur == TowerElement.None ? (anyOpen ? "Yok" : "kilitli") : ContentCatalog.ElementName(cur));
                if (GUI.Button(new Rect(cr.x + 8, y, cr.width - 16, 30), "<size=12>" + lab + "</size>", cur != TowerElement.None ? UiTheme.BtnOn : GUI.skin.button)) CycleElement(t);
                GUI.enabled = true;
            }

            // konuşma baloncuğu: portrenin üstünde, 2,8 sn; son 0,4 sn'de söner
            if (soldierSay[i] != null && since < 2.8f)
            {
                float a = since > 2.4f ? 1f - (since - 2.4f) / 0.4f : Mathf.Clamp01(since / 0.12f);
                float bw = cr.width - 10f, bh = Mathf.Min(64f, scBubble.CalcHeight(new GUIContent(soldierSay[i]), bw) + 4f);
                var bub = new Rect(cr.x + 5f, cr.y + 6f - (1f - a) * 6f, bw, bh);
                GUI.color = new Color(1f, 1f, 1f, a);
                RD(new Rect(bub.center.x - 7f, bub.yMax - 4f, 14f, 12f), new Color(1f, 1f, 0.96f), 0f, 3f); // kuyruk
                RD(bub, new Color(1f, 1f, 0.96f), 0f, 10f);
                RD(bub, new Color(0.25f, 0.35f, 0.55f), 1.5f, 10f);
                GUI.Label(bub, soldierSay[i], scBubble);
                GUI.color = oldC;
            }
        }

        private float queueScroll, queuePopTime = -10f, armyFillShown;
        private int queueSeen;

        /// <summary>Ordu doluluk çubuğu (12.12.2026): hazır askerler dolu, eğitimdekiler açık renk; değer yumuşak ilerler, dolunca turuncu.</summary>
        private void DrawArmyBar(Rect ab)
        {
            int cap = Mathf.Max(1, g.ArmyCapacity), queued = 0;
            foreach (var it in g.Queue.Items) queued += GameRules.Housing(it.Type);
            float fr = Mathf.Clamp01((g.ArmySize - queued) / (float)cap), fq = Mathf.Clamp01(g.ArmySize / (float)cap);
            if (Event.current.type == EventType.Repaint) armyFillShown = Mathf.MoveTowards(armyFillShown, fq, Time.unscaledDeltaTime * 1.2f);
            bool full = g.ArmySize >= cap;
            RD(ab, new Color(0.06f, 0.08f, 0.13f, 0.9f), 0f, 11f);
            var col = full ? new Color(1f, 0.62f, 0.2f) : new Color(0.40f, 0.82f, 0.36f);
            if (armyFillShown > 0.001f) RD(new Rect(ab.x + 2f, ab.y + 2f, (ab.width - 4f) * armyFillShown, ab.height - 4f), new Color(col.r, col.g, col.b, 0.38f), 0f, 9f);
            float fs = Mathf.Min(fr, armyFillShown);
            if (fs > 0.001f) RD(new Rect(ab.x + 2f, ab.y + 2f, (ab.width - 4f) * fs, ab.height - 4f), col, 0f, 9f);
            float sh = Mathf.Repeat(Time.unscaledTime * 0.5f, 1.5f) - 0.25f; // dolu kısımda kayan parıltı
            if (sh > 0f && sh < fs) RD(new Rect(ab.x + 2f + (ab.width - 4f) * sh - 10f, ab.y + 4f, 20f, ab.height - 8f), new Color(1f, 1f, 1f, 0.3f), 0f, 5f);
            RD(ab, full ? new Color(1f, 0.7f, 0.3f) : new Color(0.85f, 0.70f, 0.38f), 1.5f, 11f);
            GUI.Label(ab, "<size=12><b>Ordu " + g.ArmySize + "/" + cap + " yer" + (queued > 0 ? "  <color=#d8f0d0>(" + queued + " yer eğitimde)</color>" : "") + (full ? "  <color=#ffe0b0>DOLU</color>" : "") + "</b></size>", UiTheme.Center);
        }
        private int InvCount() { int n = 0; for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) n += g.Inventory.Get((SoldierType)i); return n; }

        /// <summary>Çantayı açar ve süre kısaltılacak işi (eğitim sırası / araştırma) seçili getirir.</summary>
        private void OpenBagFor(object work) { OpenShop(); shopTab = 2; shopWork = work; shopSpeedKind = DiamondShop.KindOf(g, work); }

        private void DrawBarracks(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "KIŞLA");
            var bpos = selCell;
            if (!g.Buildings.TryGetValue(bpos, out var bsel) || bsel.Type != BuildingType.Barracks)
                foreach (var kv in g.Buildings) if (kv.Value.Type == BuildingType.Barracks) { bpos = kv.Key; bsel = kv.Value; break; }
            float top = r.y + 30;
            DrawArmyBar(new Rect(r.x + 330f, top + 1f, r.xMax - r.x - 350f, 22f));
            if (bsel != null && bsel.Type == BuildingType.Barracks)
            {
                GUI.Label(new Rect(r.x + 20, top, 300, 24), "Kışla Sv " + bsel.Level + "   <size=12>(" + g.CountBuildings(BuildingType.Barracks) + "/" + g.MaxCountOf(BuildingType.Barracks) + " kışla; 2. ve 3. Akademi araştırmasıyla)</size>", UiTheme.Header);
                DrawUpgradeRow(r.x + 20, top + 24, r.width - 40, JobKind.Building, bpos, SoldierType.Swordsman);
                top += 88;
            }
            else GUI.Label(new Rect(r.x + 20, top, 300, 22), "<color=#ffb070>Önce KÖY DÜZENİ'nden Kışla kur</color>", UiTheme.Small);
            string err;
            // eğitim sırası en üstte (kullanıcı isteği 29.11.2026): sıra no + portre + kalan süre; ilkinde ilerleme çubuğu, X = iptal
            {
                var qr = new Rect(r.x + 12, top, r.width - 24, 104);
                RD(qr, new Color(0.07f, 0.10f, 0.17f, 0.88f), 0f, 12f);
                RD(qr, new Color(0.85f, 0.70f, 0.38f), 1.5f, 12f);
                int qn = g.Queue.Items.Count;
                if (qn > queueSeen) queuePopTime = Time.unscaledTime; // yeni eklenen asker kartı zıplayarak gelir
                queueSeen = qn;
                GUI.Label(new Rect(qr.x + 12, qr.y + 4, 180, 22), "<size=14><b>EĞİTİM SIRASI</b></size>");
                GUI.Label(new Rect(qr.x + 12, qr.y + 24, 180, 22), qn == 0 ? "<size=12><color=#c8d4e8>boş — aşağıdan asker eğit</color></size>" : "<size=12><color=#c8d4e8>" + qn + " asker, toplam</color></size>");
                if (qn > 0)
                {
                    GUI.Label(new Rect(qr.x + 12, qr.y + 42, 180, 26), "<size=19><b><color=#ffd560>" + Dur(g.Queue.TotalSecondsRemaining) + "</color></b></size>");
                    var sb = new Rect(qr.x + 12, qr.yMax - 34, 96, 28);
                    if (GUI.Button(sb, "<size=12><b>Hızlandır</b></size>", UiTheme.BtnGreen)) OpenBagFor(g.Queue);
                    // 1 dk eğitim parşömeni (12.12.2026): sıranın 1 dakikalık kısmı beklemeden çıkar, artan süre normal işler
                    var tb = new Rect(sb.xMax + 6f, qr.yMax - 38, 78, 34);
                    int have1 = g.Shop.TrainSpeed[0];
                    if (ScrollBtn(tb, 1, "1 dk", have1))
                    {
                        if (have1 <= 0) { OpenShop(); shopTab = 0; shopSpeedKind = SpeedKind.Train; Notice("1 dakikalık eğitim parşömenin yok: mağazadan ya da çarktan alabilirsin"); }
                        else
                        {
                            int before = InvCount();
                            string sl = SpeedLine(0, g.Queue);
                            if (g.Shop.TryUseSpeed(g, 0, g.Queue, out err))
                            {
                                Sync(sl); dirty = true; LastSave();
                                int made = InvCount() - before;
                                PlayScrollFx(tb, new Vector2(qr.x + 240f, qr.center.y), 1, made > 0 ? "+" + made + " asker" : "-1 dk");
                                Toast(made > 0 ? made + " asker beklemeden hazır" : "Eğitim 1 dk kısaldı");
                            }
                            else Notice(err);
                        }
                    }
                }
                // sıra yana kayar (kullanıcı isteği 11.12.2026): parmakla sürükle
                float qw = 74f, qx0 = qr.x + 200f;
                var qview = new Rect(qx0, qr.y, qr.xMax - qx0 - 6f, qr.height);
                var e0 = Event.current;
                if (e0.type == EventType.MouseDrag && qview.Contains(e0.mousePosition)) { queueScroll = Mathf.Max(0f, queueScroll - e0.delta.x); e0.Use(); }
                queueScroll = Mathf.Min(queueScroll, Mathf.Max(0f, qn * (qw + 6f) - qview.width));
                GUI.BeginGroup(qview);
                float qx = -queueScroll;
                int cancelIdx = -1;
                for (int i = 0; i < qn; i++)
                {
                    var it = g.Queue.Items[i];
                    if (qx + qw < 0f) { qx += qw + 6f; continue; }
                    if (qx > qview.width) break;
                    var cr = new Rect(qx, 6, qw, qr.height - 12);
                    if (i == qn - 1 && Time.unscaledTime - queuePopTime < 0.35f)
                    {
                        float pk = EaseOutBack(Mathf.Clamp01((Time.unscaledTime - queuePopTime) / 0.35f)), sc = Mathf.Lerp(0.4f, 1f, pk);
                        cr = new Rect(cr.center.x - cr.width * sc * 0.5f, cr.center.y - cr.height * sc * 0.5f, cr.width * sc, cr.height * sc);
                    }
                    RD(cr, i == 0 ? new Color(0.20f, 0.30f, 0.20f, 0.95f) : new Color(0.17f, 0.22f, 0.33f, 0.95f), 0f, 10f);
                    var pv = PreviewIcons.Soldier(it.Type, g.SoldierLevel(it.Type));
                    if (pv != null) GUI.DrawTexture(new Rect(cr.x + 7, cr.y + 4, cr.width - 14, cr.width - 14), pv, ScaleMode.ScaleToFit);
                    var nb = new Rect(cr.x + 3, cr.y + 3, 22, 22);
                    UiTheme.Dot(nb, i == 0 ? new Color(0.45f, 0.85f, 0.4f) : new Color(0.95f, 0.75f, 0.3f));
                    GUI.Label(nb, "<size=12><b>" + (i + 1) + "</b></size>", UiTheme.Center);
                    if (i == 0) UiTheme.Bar(new Rect(cr.x + 5, cr.yMax - 26, cr.width - 10, 6), 1f - Mathf.Clamp01(it.RemainingSeconds / (float)Mathf.Max(1, ContentCatalog.Soldier(it.Type).TrainTime)), new Color(0.45f, 0.85f, 0.4f));
                    GUI.Label(new Rect(cr.x, cr.yMax - 20, cr.width, 18), "<size=12>" + Dur(it.RemainingSeconds) + "</size>", UiTheme.Center);
                    if (GUI.Button(new Rect(cr.xMax - 22, cr.y + 2, 20, 20), "<size=11>X</size>", UiTheme.BtnRed)) cancelIdx = i;
                    qx += qw + 6f;
                }
                GUI.EndGroup();
                if (cancelIdx >= 0) { if (g.TryCancelTrain(cancelIdx, out err)) { Sync("untrain " + cancelIdx); Toast("İptal edildi"); } else Notice(err); }
                top += qr.height + 8;
            }
            { var area = new Rect(r.x + 12, top, r.width - 24, r.yMax - top - 10); DragScroll(area, ref scrollPos); GUILayout.BeginArea(area); }
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            // askerler 4'lü kart ızgarası (kullanıcı isteği 29.11.2026); ayrıntı, seçilen kartın satırının altında açılır
            float gridW = r.width - 24f - 28f, cw4 = (gridW - 3f * 8f) / 4f;
            for (int row = 0; row * 4 < ContentCatalog.SoldierTypeCount; row++)
            {
                float rowH = 0f; // satırdaki en uzun kart (yetenek yazıları farklı uzunlukta)
                for (int c = 0; c < 4 && row * 4 + c < ContentCatalog.SoldierTypeCount; c++) rowH = Mathf.Max(rowH, SoldierCardHeight(row * 4 + c, cw4));
                GUILayout.BeginHorizontal();
                for (int c = 0; c < 4; c++)
                {
                    int ci = row * 4 + c;
                    var cr = GUILayoutUtility.GetRect(cw4, rowH, GUILayout.Width(cw4), GUILayout.Height(rowH));
                    if (ci < ContentCatalog.SoldierTypeCount)
                    {
                        // kartlar sırayla aşağıdan kayarak belirir (12.12.2026)
                        float ap = Since(tabOpenTime, 0.08f + ci * 0.03f, 0.3f), ea = 1f - (1f - ap) * (1f - ap);
                        var c0 = GUI.color;
                        GUI.color = new Color(c0.r, c0.g, c0.b, c0.a * ap);
                        DrawSoldierCard(new Rect(cr.x, cr.y + (1f - ea) * 36f, cr.width, cr.height), ci);
                        GUI.color = c0;
                    }
                    if (c < 3) GUILayout.Space(8);
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
            }
            GUILayout.Space(8);
            UiTheme.SectionHeaderLayout("YÜKSELTMELER (" + g.Jobs.Count + "/" + g.Builders * g.JobQueueDepth + "; " + g.Builders + " işçi" + (g.JobQueueDepth > 1 ? ", köylü başına " + g.JobQueueDepth + " iş" : "") + ")", r.width - 60f);
            for (int ji = 0; ji < g.Jobs.Count; ji++)
            {
                var j = g.Jobs[ji];
                if (ji >= g.Builders) GUILayout.Label("<size=12><color=#b0a090>(sırada)</color></size>");
                if (j.Kind == JobKind.TowerElement) { GUILayout.Label("Kule " + (j.TargetLevel >= GameState.DefElementJobOffset ? "savunma elementi: " + ContentCatalog.ElementName((TowerElement)(j.TargetLevel - GameState.DefElementJobOffset)) : "elementi: " + ContentCatalog.ElementName((TowerElement)j.TargetLevel)) + "  kalan " + Dur(j.RemainingSeconds)); continue; }
                string nm = j.Kind == JobKind.Soldier ? ContentCatalog.Soldier(j.Soldier).Name : (j.Kind == JobKind.Building && g.Buildings.TryGetValue(j.Pos, out var bs) ? ContentCatalog.Building(bs.Type).Name : (g.Towers.TryGetValue(j.Pos, out var ts2) ? ContentCatalog.Tower(ts2.Type).Name : "Yapı"));
                GUILayout.Label(nm + " → Sv " + j.TargetLevel + "  kalan " + Dur(j.RemainingSeconds));
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ---------- Araştırma ----------
        // ---------- Akademi (yeni tasarım 29.11.2026: renkli ağaç sekmeleri, araştırma kartları, canlı yuvalar, animasyonlar) ----------
        private static readonly Color[] TreeColors =
        {
            new Color(1f, 0.80f, 0.30f), new Color(0.45f, 0.65f, 1f), new Color(1f, 0.45f, 0.35f), new Color(0.92f, 0.62f, 0.30f),
            new Color(0.50f, 0.85f, 0.40f), new Color(0.72f, 0.52f, 1f), new Color(0.40f, 0.90f, 0.90f)
        };
        private int researchScrolledTree = -1;

        /// <summary>Yuvarlak dolgu/kenar çizer; renk doğrusal renk uzayı için düzeltilir (IMGUI koyu tonları iki kez karartıyordu).</summary>
        private static void RD(Rect r, Color c, float border, float radius)
        {
            c.a *= GUI.color.a; // pencere/kart belirirken zemin de yazıyla birlikte belirsin
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) c = new Color(Mathf.LinearToGammaSpace(c.r), Mathf.LinearToGammaSpace(c.g), Mathf.LinearToGammaSpace(c.b), c.a);
            GUI.DrawTexture(r, UiTheme.White, ScaleMode.StretchToFill, true, 0f, c, border, radius);
        }
        private float researchTabTime, researchStartFx = -10f;
        private Rect researchStartRect;
        private static GUIStyle rsName, rsStat, rsTag, rsBadge;

        private void DrawResearch(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "AKADEMİ");
            if (rsName == null)
            {
                rsName = new GUIStyle(UiTheme.Skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
                rsStat = new GUIStyle(UiTheme.Skin.label) { fontSize = 13, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = new Color(0.88f, 0.93f, 1f) } };
                rsTag = new GUIStyle(UiTheme.Skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, wordWrap = false };
                rsBadge = new GUIStyle(UiTheme.Center) { fontSize = 13, fontStyle = FontStyle.Bold };
            }
            var tree = (ResearchTree)researchTree;
            var accent = TreeColors[researchTree];

            // ---- ağaç sekmeleri: renkli nokta + ad + ilerleme ----
            float tabW = (r.width - 28f - (TreeNames.Length - 1) * 4f) / TreeNames.Length;
            for (int i = 0; i < TreeNames.Length; i++)
            {
                int done = 0, all = 0;
                foreach (var rd in ResearchCatalog.All) if ((int)rd.Tree == i) { all++; if (g.Research.IsDone(rd.Id)) done++; }
                var tr = new Rect(r.x + 14 + i * (tabW + 4f), r.y + 30, tabW, 46);
                if (SelBtn(tr, "<size=13>" + TreeNames[i] + "</size>\n<size=11>" + done + "/" + all + "</size>", researchTree == i))
                { researchTree = i; researchTabTime = Time.unscaledTime; researchScrolledTree = -1; }
                UiTheme.Dot(new Rect(tr.x + 7, tr.y + 7, 10, 10), TreeColors[i]);
                // ağacın ilerlemesi: sekmenin altında ince çubuk (12.12.2026)
                var pbr = new Rect(tr.x + 8, tr.yMax - 7, tr.width - 16, 4);
                RD(pbr, new Color(0f, 0f, 0f, 0.35f), 0f, 2f);
                float pf = all > 0 ? done / (float)all * Since(researchTabTime, 0f, 0.4f) : 0f;
                if (pf > 0.001f) RD(new Rect(pbr.x, pbr.y, pbr.width * pf, pbr.height), TreeColors[i], 0f, 2f);
            }

            // ---- üst bilgi: Akademi seviyesi + yükseltme, araştırma yuvaları (canlı ilerleme) ----
            float hy = r.y + 84;
            var upos = selCell;
            if (!g.Buildings.TryGetValue(upos, out var usel) || usel.Type != BuildingType.University)
                foreach (var kv in g.Buildings) if (kv.Value.Type == BuildingType.University) { upos = kv.Key; usel = kv.Value; break; }
            GUI.Label(new Rect(r.x + 16, hy, 200, 22), "Akademi Sv " + g.UniversityLevel, UiTheme.Section);
            if (usel != null && usel.Type == BuildingType.University)
            {
                var info = g.PreviewUpgrade(JobKind.Building, upos, SoldierType.Swordsman);
                var ub = new Rect(r.x + 14, hy + 24, 240, 32);
                string ue;
                var uj = g.JobAt(upos);
                if (uj != null) DrawJobRow(ub, uj, 11); else
                // kısa düğme; engel varsa nedeni ekranın ortasında (uzun yazı düğmeden taşıyordu, 01.12.2026)
                if (Btn(ub, "<size=12>" + (info.Block == null ? "Yükselt Sv " + info.TargetLevel + " | " + Dur(info.Seconds) : "<color=#ffb070>Yükseltilemez — nedeni için dokun</color>") + "</size>"))
                {
                    if (info.Block != null) Notice(info.Block);
                    else if (g.TryStartUpgrade(JobKind.Building, upos, SoldierType.Swordsman, out ue)) { Sync("up " + (int)JobKind.Building + " " + Pos(upos) + " 0"); Toast("Akademi yükseltmesi başladı"); } else Notice(ue);
                }
            }
            else GUI.Label(new Rect(r.x + 16, hy + 26, 300, 22), g.Level < ResearchState.UniversityUnlockLevel ? "<size=12>Sv5'te açılır, sonra Akademi kur</size>" : "<size=12>Önce Akademi kur</size>", UiTheme.Small);
            float sx = r.x + 270, sw = Mathf.Min(260f, (r.xMax - 16 - sx - (g.Research.Slots - 1) * 8f) / Mathf.Max(1, g.Research.Slots));
            for (int k = 0; k < g.Research.Slots; k++)
            {
                var sr = new Rect(sx + k * (sw + 8f), hy + 2, sw, 54);
                RD(sr, new Color(0.07f, 0.10f, 0.17f, 0.75f), 0f, 10f);
                RD(sr, new Color(accent.r, accent.g, accent.b, 0.5f), 1.5f, 10f);
                if (k < g.Research.Active.Count)
                {
                    var a = g.Research.Active[k];
                    var ad = ResearchCatalog.Get(a.Id);
                    float total = Mathf.Max(1, g.Research.SecondsFor(ad)), f = Mathf.Clamp01(1f - a.RemainingSeconds / total);
                    GUI.Label(new Rect(sr.x + 10, sr.y + 4, sr.width - 112, 20), ad.Name, rsName);
                    var pb = new Rect(sr.x + 10, sr.y + 28, sr.width - 20, 12);
                    UiTheme.Bar(pb, f, new Color(0.45f, 0.75f, 1f));
                    float sh = Mathf.Repeat(Time.unscaledTime * 0.6f, 1.4f) - 0.2f; // ilerleme çubuğunda kayan parıltı
                    if (sh > 0f && sh < f) RD(new Rect(pb.x + pb.width * sh - 8f, pb.y + 2, 16f, pb.height - 4), new Color(1f, 1f, 1f, 0.35f), 0f, 4f);
                    GUI.Label(new Rect(sr.x + 10, sr.y + 38, sr.width - 20, 16), "<size=11>kalan " + Dur(a.RemainingSeconds) + "</size>", rsStat);
                    var spb = new Rect(sr.xMax - 98, sr.y + 2, 90, 24);
                    if (GUI.Button(spb, "<size=11><b>Hızlandır</b></size>", UiTheme.BtnGreen)) OpenBagFor(a);
                }
                else GUI.Label(sr, "<size=13><color=#c4d0e4>Boş araştırma yuvası</color></size>", UiTheme.Center);
            }

            // ---- araştırma kartları (seviye satırları) ----
            int cols = 1;
            foreach (var rd in ResearchCatalog.All) if (rd.Tree == tree && rd.Column > cols) cols = rd.Column;
            var area = new Rect(r.x + 10, r.y + 148, r.width - 20, r.height - 272);
            const float rowH = 62f, badgeW = 56f;
            float colW = (area.width - badgeW - 24f - (cols - 1) * 6f) / cols;
            var levels = new List<int>();
            int firstOpen = -1;
            for (int lv = 1; lv <= ResearchCatalog.MaxLevel; lv++)
            {
                bool any = false, open = false;
                for (int c = 1; c <= cols; c++) { var d = ResearchCatalog.Find(tree, lv, c); if (d != null) { any = true; if (!g.Research.IsDone(d.Id)) open = true; } }
                if (!any) continue;
                if (open && firstOpen < 0) firstOpen = levels.Count;
                levels.Add(lv);
            }
            if (researchScrolledTree != researchTree) { researchScrolledTree = researchTree; researchTabTime = Time.unscaledTime; scrollPos.y = Mathf.Max(0f, (firstOpen < 0 ? 0 : firstOpen) * rowH - rowH * 0.5f); } // açık ilk seviyeye kaydır
            DragScroll(area, ref scrollPos);
            uiRects.Add(area);
            scrollPos = GUI.BeginScrollView(area, scrollPos, new Rect(0, 0, area.width - 20f, levels.Count * rowH + 8f));
            // seviye rozetlerini bağlayan dikey çizgi
            RD(new Rect(badgeW * 0.5f - 2f, rowH * 0.5f, 4f, Mathf.Max(0f, (levels.Count - 1) * rowH)), new Color(accent.r, accent.g, accent.b, 0.35f), 0f, 2f);
            float since = Time.unscaledTime - researchTabTime;
            for (int ri = 0; ri < levels.Count; ri++)
            {
                int lv = levels[ri];
                float y = ri * rowH;
                if (y + rowH < scrollPos.y - 10f || y > scrollPos.y + area.height + 10f) continue; // görünmeyen satır çizilmez
                float appear = Mathf.Clamp01((since - (ri - (firstOpen < 0 ? 0 : firstOpen)) * 0.035f) / 0.25f); // sırayla kayarak gelir
                appear = 1f - (1f - appear) * (1f - appear);
                float slide = (1f - appear) * 40f;
                bool reached = g.Level >= lv;
                var br = new Rect(badgeW * 0.5f - 20f, y + rowH * 0.5f - 20f, 40f, 40f);
                UiTheme.Dot(new Rect(br.x - 3, br.y - 3, br.width + 6, br.height + 6), reached ? accent : new Color(0.35f, 0.32f, 0.28f));
                UiTheme.Dot(br, new Color(0.10f, 0.14f, 0.23f));
                GUI.Label(br, "<size=10>Sv</size>\n" + lv, rsBadge);
                for (int c = 1; c <= cols; c++)
                {
                    var d = ResearchCatalog.Find(tree, lv, c);
                    if (d == null) continue;
                    var rc = new Rect(badgeW + 6f + (c - 1) * (colW + 6f) + slide, y + 4f, colW, rowH - 8f);
                    DrawResearchCard(rc, d, accent, appear);
                }
            }
            GUI.EndScrollView();

            DrawResearchDetail(new Rect(r.x + 10, r.yMax - 120, r.width - 20, 108), accent);
        }

        /// <summary>Araştırma kartı: durumuna göre renk (bitti yeşil, sürüyor mavi + ilerleme, açık altın nabız, kilitli soluk); dokununca seçilir.</summary>
        private void DrawResearchCard(Rect rc, ResearchDef d, Color accent, float alpha)
        {
            bool done = g.Research.IsDone(d.Id), active = g.Research.IsActive(d.Id);
            string reason = done || active ? null : g.Research.LockReason(d, g.Level, g.UniversityLevel);
            bool sel = selResearch == d.Id;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha * (reason != null ? 0.85f : 1f));
            if (sel) rc = new Rect(rc.x - 2f, rc.y - 2f, rc.width + 4f, rc.height + 4f); // seçili kart hafif büyük
            Color fill = done ? new Color(0.20f, 0.36f, 0.16f, 0.95f) : active ? new Color(0.14f, 0.26f, 0.42f, 0.95f) : reason == null ? new Color(0.22f, 0.30f, 0.47f, 0.96f) : new Color(0.16f, 0.18f, 0.24f, 0.94f);
            RD(rc, fill, 0f, 10f);
            Color edge = done ? new Color(0.55f, 0.9f, 0.42f) : active ? new Color(0.5f, 0.78f, 1f) : reason == null ? Color.Lerp(accent, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) : new Color(0.40f, 0.45f, 0.56f);
            RD(rc, edge, sel ? 3f : (reason == null && !done && !active ? 2f : 1.2f), 10f);
            if (sel) RD(new Rect(rc.x - 3, rc.y - 3, rc.width + 6, rc.height + 6), new Color(1f, 1f, 1f, 0.6f), 1.5f, 12f);
            RD(new Rect(rc.x + 6, rc.y + 8, 4, rc.height - 16), accent, 0f, 2f); // ağaç renginde şerit
            GUI.Label(new Rect(rc.x + 16, rc.y + 5, rc.width - 90, 20), d.Name, rsName);
            GUI.Label(new Rect(rc.x + 16, rc.y + 25, rc.width - 24, 18), StatText(d), rsStat);
            string tag = done ? "<color=#9fe88a>TAMAM</color>" : active ? "<color=#9fd0ff>SÜRÜYOR</color>" : reason == null ? "<color=#ffd560>AÇIK</color>" : (d.Level > g.Level ? "<color=#c4d0e4>Sv " + d.Level + "</color>" : "<color=#c4d0e4>KİLİTLİ</color>");
            GUI.Label(new Rect(rc.xMax - 80, rc.y + 5, 72, 18), tag, rsTag);
            if (active)
            {
                foreach (var a in g.Research.Active)
                    if (a.Id == d.Id)
                    {
                        float f = Mathf.Clamp01(1f - a.RemainingSeconds / (float)Mathf.Max(1, g.Research.SecondsFor(d)));
                        UiTheme.Bar(new Rect(rc.x + 16, rc.yMax - 10, rc.width - 28, 6), f, new Color(0.45f, 0.75f, 1f));
                    }
            }
            GUI.color = old;
            if (GUI.Button(rc, GUIContent.none, GUIStyle.none)) selResearch = d.Id;
        }

        /// <summary>Seçili araştırma: ad, etki, maliyet, süre, durum ve BAŞLAT; başlatınca ışık patlaması + ses.</summary>
        private void DrawResearchDetail(Rect dr, Color accent)
        {
            RD(dr, new Color(0.07f, 0.10f, 0.17f, 0.88f), 0f, 12f);
            RD(dr, new Color(accent.r, accent.g, accent.b, 0.7f), 2f, 12f);
            var sel = selResearch != null ? ResearchCatalog.Get(selResearch) : null;
            if (sel == null)
            {
                GUI.Label(new Rect(dr.x + 16, dr.y + 10, dr.width - 32, dr.height - 20), "<size=14>Bir araştırma kartına dokun.</size>\n<size=12><color=#c8d4e8>1. sütun: güçlü bonus (bir önceki seviyeyi ister). Diğer sütunlar: haklar, yeni askerler, elementler.</color></size>");
                return;
            }
            string reason = g.Research.LockReason(sel, g.Level, g.UniversityLevel);
            bool done = g.Research.IsDone(sel.Id), active = g.Research.IsActive(sel.Id);
            GUI.Label(new Rect(dr.x + 16, dr.y + 8, dr.width - 230, 24), "<size=17><b>" + sel.Name + "</b></size>  <size=12><color=#c8d4e8>Sv " + sel.Level + "</color></size>");
            GUI.Label(new Rect(dr.x + 16, dr.y + 34, dr.width - 230, 20), "<size=14><color=#ffd560>" + StatText(sel) + "</color></size>");
            string status = done ? "<color=#9fe88a>Tamamlandı</color>" : active ? "<color=#9fd0ff>Araştırılıyor</color>" : reason == null ? "<color=#9fe88a>Başlatılabilir</color>" : "<color=#ffb070>" + reason + "</color>";
            GUI.Label(new Rect(dr.x + 16, dr.y + 56, dr.width - 230, 46), "<size=12>Maliyet: " + g.Research.CostFor(sel, g.Config, g.Level) + "   Süre: " + Dur(g.Research.SecondsFor(sel)) + "\n" + status + "</size>");
            if (!done && !active && reason == null)
            {
                var sb = new Rect(dr.xMax - 200, dr.y + 22, 184, 56);
                float pulse = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 5f);
                var pr = new Rect(sb.center.x - sb.width * pulse * 0.5f, sb.center.y - sb.height * pulse * 0.5f, sb.width * pulse, sb.height * pulse);
                string err;
                if (Btn(pr, "<size=18>BAŞLAT</size>"))
                {
                    if (g.TryResearch(sel.Id, out err)) { Sync("research " + sel.Id); AddLog("Araştırma başladı: " + sel.Name); Toast("Araştırma başladı: " + sel.Name); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); researchStartFx = Time.unscaledTime; researchStartRect = dr; }
                    else Notice(err);
                }
            }
            // başlatma patlaması: kartın çevresinde genişleyip sönen ışık halkası
            float t = (Time.unscaledTime - researchStartFx) / 0.6f;
            if (t >= 0f && t < 1f)
            {
                float grow = 12f + 40f * t;
                var fr = new Rect(researchStartRect.x - grow, researchStartRect.y - grow, researchStartRect.width + grow * 2f, researchStartRect.height + grow * 2f);
                RD(fr, new Color(1f, 0.9f, 0.5f, 0.7f * (1f - t)), 4f, 16f);
            }
        }

        private static string StatText(ResearchDef d)
        {
            string v = (d.Permille / 10f).ToString("0.#") + "%";
            switch (d.Stat)
            {
                case ResearchStat.VillagerHouseSlot: return "+1 Köylü Evi hakkı";
                case ResearchStat.TowerSlot: return "+1 Kule hakkı";
                case ResearchStat.BarracksSlot: return "+1 Kışla hakkı";
                case ResearchStat.AcademySlot: return "+1 Akademi hakkı (+1 araştırma yuvası)";
                case ResearchStat.WoodSlot: return "+1 Orman hakkı";
                case ResearchStat.StoneSlot: return "+1 Taş Ocağı hakkı";
                case ResearchStat.GoldSlot: return "+1 Altın Madeni hakkı";
                case ResearchStat.IronSlot: return "+1 Demir Madeni hakkı";
                case ResearchStat.WoodDepotSlot: return "+1 Kereste Deposu hakkı";
                case ResearchStat.StoneDepotSlot: return "+1 Taş Deposu hakkı";
                case ResearchStat.GoldDepotSlot: return "+1 Banka hakkı";
                case ResearchStat.IronDepotSlot: return "+1 Demir Deposu hakkı";
                case ResearchStat.RoadSlot: return "+" + d.Permille + " yol hakkı";
                case ResearchStat.VillageSize: return "Köy alanı +1 kare (11x11'den 17x17'ye)";
                case ResearchStat.RoadTier: return "Yol geliştirme: " + RoadRules.Name(RoadRules.ByRank(d.Permille)) + " (Sv" + RoadRules.MinLevel(RoadRules.ByRank(d.Permille)) + ")";
                case ResearchStat.TrapSlot: return "+" + d.Permille + " tuzak hakkı";
                case ResearchStat.AutoRepair: return "Kuleler savunmadan sonra kendiliğinden onarılır";
                case ResearchStat.JobQueue: return "Köylü başına +1 sıralı iş";
                case ResearchStat.SoldierArmor: return "Saldıran askerlere +" + d.Permille + " zırh";
                case ResearchStat.TowerArmor: return "Kuleler %" + d.Permille + " daha az hasar alır";
                case ResearchStat.SoldierUnlock: return "Yeni asker: " + d.Name;
                case ResearchStat.TowerAttackElement: return (ContentCatalog.IsScience((TowerElement)d.Permille) ? "Kule bilim geliştirmesi: " : "Kule elementi: ") + d.Name;
                case ResearchStat.TowerDefenseElement: return "Duvar savunma elementi: " + d.Name;
                case ResearchStat.SoldierAttackElement: return "Asker saldırı elementi: " + d.Name;
                case ResearchStat.SoldierDefenseElement: return "Asker savunma elementi: " + d.Name;
                case ResearchStat.ProductionPct: return "Üretim +" + v;
                case ResearchStat.StoragePct: return "Depo +" + v;
                case ResearchStat.TowerDamage: return "Kule hasarı +" + v;
                case ResearchStat.TowerHp: return "Kule canı +" + v;
                case ResearchStat.SoldierDamage: return "Asker hasarı +" + v;
                case ResearchStat.SoldierHp: return "Asker canı +" + v;
                case ResearchStat.BuildingHp: return "Bina canı +" + v;
                case ResearchStat.UpgradeCost: return "Yükseltme maliyeti -" + v;
                case ResearchStat.BuildTime: return "Yükseltme süresi -" + v;
                case ResearchStat.TrainTime: return "Eğitim süresi -" + v;
                case ResearchStat.ResearchTime: return "Araştırma süresi -" + v;
                case ResearchStat.ResearchCost: return "Araştırma maliyeti -" + v;
                default: return "Element ustalığı: hasar +" + v;
            }
        }

        // ---------- Görevler ----------
        private readonly HashSet<string> questSeen = new HashSet<string>();
        private bool questSeenInit;
        private float questCheckAt;

        /// <summary>Yeni tamamlanan görev: ekranda duyuru + Görev düğmesi işaretli (kullanıcı isteği 28.11.2026).</summary>
        private void CheckQuestCompletions()
        {
            if (Time.time < questCheckAt || g == null) return;
            questCheckAt = Time.time + 0.5f;
            foreach (var q in g.Quests.Visible(g.Level))
            {
                if (!g.Quests.IsComplete(q) || questSeen.Contains(q.Id)) continue;
                questSeen.Add(q.Id);
                if (questSeenInit && sim == null) { Banner("Görev tamamlandı!", new Color(0.55f, 0.95f, 0.45f)); Toast("Görev tamamlandı: " + q.Name + " — ödülü Görev'den al"); }
            }
            questSeenInit = true; // açılışta zaten tamamlanmış olanlar sessizce işaretlenir
        }
        private string guildNameInput = "Köy Birliği";
        private int guildTab;
        private List<GuildListing> guildList; private int guildListDay = -1;

        /// <summary>Lonca penceresi (approved #115, #116): loncan yokken lonca listesi + kurma; varken Üyeler / Bağış / Merkez / Savaş / Mağaza.</summary>
        private void DrawGuild(float w, float h)
        {
            var r = ModalRect(w, h);
            var gu = g.MyGuild;
            Modal(r, gu == null ? "LONCA" : "LONCA — " + gu.Name);
            float x = r.x + 20, y = r.y + 34, iw = r.width - 40;
            if (gu == null) { DrawGuildBrowse(r, x, y, iw); return; }
            int lv = gu.Level, next = gu.NextLevelXp, prev = Guild.LevelXp[lv];
            GUI.Label(new Rect(x, y, iw * 0.55f, 28), "<size=19><b>Seviye " + lv + "</b></size>   <size=14>Üye " + gu.Members.Count + "/" + gu.Capacity + "   " + (gu.IsLeader ? "Lider" : "Üye") + "</size>");
            GUI.Label(new Rect(x + iw * 0.55f, y + 2, iw * 0.45f, 26), "<size=14><color=#ffd560>Lonca parası " + gu.Coins + "</color>   <color=#9fd0ff>Hazine " + gu.Treasury + "</color></size>");
            y += 28;
            UiTheme.Bar(new Rect(x, y, iw, 12), next < 0 ? 1f : Mathf.Clamp01((gu.Xp - prev) / (float)Mathf.Max(1, next - prev)), new Color(0.65f, 0.45f, 0.95f));
            GUI.Label(new Rect(x, y + 12, iw, 20), "<size=12>Lonca XP " + gu.Xp + (next < 0 ? "  (en üst seviye, 24 kişi)" : " / " + next + "  →  Sv " + (lv + 1) + ": " + Guild.CapacityOf(lv + 1) + " kişi") + "</size>");
            y += 36;
            string[] tabs = { "Üyeler", "Bağış", "Merkez", "Savaş" + (gu.WarActive ? " !" : ""), "Mağaza" };
            float tw = (iw - 4 * 6f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                var tr = new Rect(x + i * (tw + 6f), y, tw, 38);
                uiRects.Add(tr);
                if (SelBtn(tr, "<size=14>" + tabs[i] + "</size>", guildTab == i)) { guildTab = i; scrollPos = Vector2.zero; }
            }
            y += 48;
            var area = new Rect(x, y, iw, r.yMax - y - 14);
            switch (guildTab)
            {
                case 1: DrawGuildDonate(area, gu); break;
                case 2: DrawGuildHq(area, gu); break;
                case 3: DrawGuildWar(area, gu); break;
                case 4: DrawGuildShop(area, gu); break;
                default: DrawGuildMembers(area, gu); break;
            }
        }

        private void DrawGuildBrowse(Rect r, float x, float y, float iw)
        {
            if (g.Level < Guild.UnlockLevel) { GUI.Label(new Rect(x, y, iw, 30), "<color=#ffb070>Lonca Sv " + Guild.UnlockLevel + "'te açılır</color>"); return; }
            // lonca kurma
            var cr = new Rect(x, y, iw, 92);
            RD(cr, new Color(0.07f, 0.10f, 0.17f, 0.85f), 0f, 10f);
            GUI.Label(new Rect(cr.x + 12, cr.y + 6, iw - 24, 22), "<size=15><b>LONCA KUR</b></size>  <size=12><color=#c8d4e8>12 kişiyle başlar, seviye başına +2, en çok 24 kişi</color></size>");
            GUI.Label(new Rect(cr.x + 12, cr.y + 44, 110, 30), "<size=14>Lonca adı:</size>");
            var tf = new Rect(cr.x + 120, cr.y + 40, Mathf.Min(320f, iw - 360f), 36);
            uiRects.Add(tf);
            guildNameInput = GUI.TextField(tf, guildNameInput, 20);
            var cb = new Rect(tf.xMax + 14, cr.y + 36, 180, 44);
            uiRects.Add(cb);
            if (GUI.Button(cb, "LONCA KUR", UiTheme.BtnGreen))
            {
                if (g.TryCreateGuild(guildNameInput, out var err)) { Sync("gcreate " + guildNameInput); Toast(g.MyGuild.Name + " kuruldu!"); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); guildTab = 0; LastSave(); } else Notice(err);
            }
            y += 104;
            // lonca listesi
            if (guildList == null || guildListDay != DayIndex) { guildList = Guild.Browse(DayIndex, g.Level, g.Trophies); guildListDay = DayIndex; }
            GUI.Label(new Rect(x, y, iw, 24), "<size=15><b>LONCA LİSTESİ</b></size>  <size=12><color=#c8d4e8>katılmak için yer ve kupa şartı gerekir</color></size>");
            y += 28;
            { var area = new Rect(x - 4, y, iw + 8, r.yMax - y - 40); DragScroll(area, ref scrollPos); GUILayout.BeginArea(area); }
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            GuildListing join = null;
            foreach (var l in guildList)
            {
                var row = GUILayoutUtility.GetRect(iw - 24, 46, GUILayout.Height(46));
                bool full = l.Members >= l.Capacity, low = g.Trophies < l.MinTrophies;
                RD(row, new Color(0.14f, 0.18f, 0.28f, 0.88f), 0f, 8f);
                GUI.Label(new Rect(row.x + 12, row.y + 10, row.width * 0.36f, 26), "<size=15><b>" + l.Name + "</b></size>");
                GUI.Label(new Rect(row.x + row.width * 0.36f, row.y + 12, 90, 24), "<size=13>Sv " + l.Level + "</size>");
                GUI.Label(new Rect(row.x + row.width * 0.46f, row.y + 12, 110, 24), "<size=13>" + (full ? "<color=#ff9a8a>" : "") + "Üye " + l.Members + "/" + l.Capacity + (full ? "</color>" : "") + "</size>");
                GUI.Label(new Rect(row.x + row.width * 0.60f, row.y + 12, 140, 24), "<size=13>" + (low ? "<color=#ff9a8a>" : "<color=#e8c070>") + "Kupa şartı " + l.MinTrophies + "</color></size>");
                var jb = new Rect(row.xMax - 130, row.y + 5, 120, 36);
                GUI.enabled = !full && !low;
                if (GUI.Button(jb, full ? "Dolu" : low ? "Kupa az" : "KATIL", UiTheme.BtnGreen)) join = l;
                GUI.enabled = true;
                GUILayout.Space(6);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.Label(new Rect(x, r.yMax - 36, iw, 24), "<size=12><color=#9aa6bc>Çevrimiçi sunucu gelene kadar listedeki loncalar ve üyeler yapay oyunculardır.</color></size>");
            if (join != null) { int ji = guildList.IndexOf(join); if (g.TryJoinGuild(join, out var err)) { Sync("gjoin " + ji); Toast(join.Name + " loncasına katıldın!"); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); guildTab = 0; LastSave(); } else Notice(err); }
        }

        private void DrawGuildMembers(Rect area, Guild gu)
        {
            var la = new Rect(area.x - 4, area.y, area.width + 8, area.height - 104);
            DragScroll(la, ref scrollPos); GUILayout.BeginArea(la);
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            var members = new List<GuildMember>(gu.Members);
            members.Sort((a, b2) => b2.Contribution.CompareTo(a.Contribution));
            float iw = area.width;
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var row = GUILayoutUtility.GetRect(iw - 24, 32, GUILayout.Height(32));
                RD(row, m.IsPlayer ? new Color(0.30f, 0.24f, 0.10f, 0.9f) : new Color(0.14f, 0.18f, 0.28f, 0.85f), 0f, 8f);
                GUI.Label(new Rect(row.x + 10, row.y + 5, 40, 24), "<b>" + (i + 1) + ".</b>");
                GUI.Label(new Rect(row.x + 50, row.y + 5, row.width * 0.4f, 24), m.IsPlayer ? "<color=#ffd560><b>" + m.Name + "</b></color>" : m.Name);
                GUI.Label(new Rect(row.x + row.width * 0.45f, row.y + 5, 90, 24), "<size=13>Sv " + m.Level + "</size>");
                GUI.Label(new Rect(row.x + row.width * 0.58f, row.y + 5, 120, 24), "<size=13><color=#e8c070>Kupa " + m.Trophies + "</color></size>");
                GUI.Label(new Rect(row.x + row.width * 0.76f, row.y + 5, row.width * 0.24f, 24), "<size=13>Katkı " + m.Contribution + "</size>");
                GUILayout.Space(4);
            }
            for (int i = members.Count; i < gu.Capacity; i++)
            {
                var row = GUILayoutUtility.GetRect(iw - 24, 26, GUILayout.Height(26));
                RD(row, new Color(0.10f, 0.12f, 0.18f, 0.6f), 0f, 8f);
                GUI.Label(new Rect(row.x + 50, row.y + 3, row.width, 22), "<size=12><color=#7f8aa0>boş yer</color></size>");
                GUILayout.Space(4);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            var nb = new Rect(area.x, area.yMax - 96, area.width, 96);
            RD(nb, new Color(0.07f, 0.10f, 0.17f, 0.85f), 0f, 10f);
            var sbn = new StringBuilder("<size=13><b>SON OLAYLAR</b></size>\n<size=12>");
            for (int i = 0; i < gu.News.Count && i < 4; i++) sbn.Append("• ").Append(gu.News[i]).Append("\n");
            sbn.Append("</size>");
            GUI.Label(new Rect(nb.x + 10, nb.y + 6, nb.width - 20, nb.height - 10), sbn.ToString());
        }

        private void DrawGuildDonate(Rect area, Guild gu)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 46), "<size=14>Bağışın loncanın <color=#9fd0ff>hazinesine</color> gider (Merkez'deki Lonca Kulesi ve Lonca Savaşçısı bununla geliştirilir), sana <color=#ffd560>lonca parası</color> (mağaza) ve loncaya XP kazandırır.</size>");
            var res = new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Gold, ResourceType.Iron };
            float bw = (area.width - 3 * 12f) / 4f, by = area.y + 60;
            for (int i = 0; i < 4; i++)
            {
                var t = res[i];
                var br = new Rect(area.x + i * (bw + 12f), by, bw, 150);
                RD(br, new Color(0.12f, 0.16f, 0.26f, 0.9f), 0f, 10f);
                bool open = ResourceRules.IsUnlocked(g.Config, t, g.Level);
                int amt = g.DonationAmount(t);
                GUI.DrawTexture(new Rect(br.center.x - 20, br.y + 10, 40, 40), UiTheme.ResIcon(i));
                GUI.Label(new Rect(br.x, br.y + 54, br.width, 22), "<b>" + ResName(t) + "</b>", UiTheme.Center);
                GUI.Label(new Rect(br.x, br.y + 76, br.width, 20), "<size=12>" + (open ? amt + " → hazine +" + Mathf.Max(1, amt / 10) + ", para +" + Mathf.Max(1, amt / 20) : "henüz açılmadı") + "</size>", UiTheme.Center);
                var db = new Rect(br.x + 10, br.yMax - 48, br.width - 20, 40);
                uiRects.Add(db);
                GUI.enabled = open;
                if (GUI.Button(db, "BAĞIŞLA", UiTheme.BtnGreen)) { if (g.TryDonate(t, out var err)) { Sync("gdonate " + (int)t); Toast(amt + " " + ResName(t) + " bağışlandı"); Sfx.Play(Sfx.Id.Reward, 0.6f, 0.1f); } else Notice(err); }
                GUI.enabled = true;
            }
            GUI.Label(new Rect(area.x, by + 166, area.width, 40), "<size=13>Hazine: <color=#9fd0ff>" + gu.Treasury + "</color>    Lonca paran: <color=#ffd560>" + gu.Coins + "</color>    <color=#c8d4e8>(diğer üyeler de saatte hazineye katkı verir)</color></size>");
        }

        private void DrawGuildHq(Rect area, Guild gu)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 26), "<size=14>Lonca Merkezi: hazineyle geliştirilir (en çok Sv " + Guild.MaxHqLevel + ").  Hazine: <color=#9fd0ff>" + gu.Treasury + "</color></size>");
            float cw = (area.width - 16f) / 2f;
            for (int k = 0; k < 2; k++)
            {
                bool tower = k == 0;
                int lv = tower ? gu.TowerLevel : gu.ChampLevel, cost = Guild.HqUpgradeCost(lv);
                var cr = new Rect(area.x + k * (cw + 16f), area.y + 34, cw, area.height - 40);
                RD(cr, new Color(0.12f, 0.16f, 0.26f, 0.92f), 0f, 12f);
                RD(cr, new Color(0.85f, 0.70f, 0.38f), 1.5f, 12f);
                Texture pv = tower ? PreviewIcons.Tower(TowerType.Archer, TowerElement.None, Mathf.Max(1, lv * 3)) : PreviewIcons.Soldier(SoldierType.Cavalry, gu.ChampionSoldierLevel);
                if (pv != null) GUI.DrawTexture(new Rect(cr.center.x - 60, cr.y + 12, 120, 120), pv, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(cr.x, cr.y + 138, cr.width, 28), "<size=18><b>" + (tower ? "Lonca Kulesi" : "Lonca Savaşçısı") + "</b>  Sv " + lv + "</size>", UiTheme.Center);
                string eff = tower ? "Köyündeki tüm kulelere +%" + (gu.TowerBonusPermille / 10) + " hasar ve can" + (cost > 0 ? "\n<color=#c8d4e8>sonraki: +%" + ((gu.TowerBonusPermille + 20) / 10) + "</color>" : "")
                    : "Her saldırına ilk askerinle katılır: Atlı Kılıçlı Sv " + gu.ChampionSoldierLevel + (cost > 0 ? "\n<color=#c8d4e8>sonraki: Sv " + (gu.ChampionSoldierLevel + 2) + "</color>" : "");
                GUI.Label(new Rect(cr.x + 12, cr.y + 168, cr.width - 24, 44), "<size=13>" + eff + "</size>", UiTheme.Center);
                var ub = new Rect(cr.x + 20, cr.yMax - 62, cr.width - 40, 50);
                uiRects.Add(ub);
                if (cost < 0) { GUI.Label(ub, "<size=14>En üst seviye</size>", UiTheme.Pill); continue; }
                bool can = gu.Treasury >= cost;
                if (can ? UpgradeButton(ub, "YÜKSELT → Sv " + (lv + 1) + "\n<size=12>Hazine " + cost + "</size>") : GUI.Button(ub, "<size=13>YÜKSELT → Sv " + (lv + 1) + "\nHazine " + gu.Treasury + "/" + cost + "</size>"))
                {
                    if (gu.TryUpgradeHq(tower, out var err)) { Sync("ghq " + (tower ? 1 : 0)); Toast((tower ? "Lonca Kulesi" : "Lonca Savaşçısı") + " Sv " + (lv + 1)); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); dirty = true; LastSave(); } else Notice(err);
                }
            }
        }

        private void DrawGuildWar(Rect area, Guild gu)
        {
            if (!gu.WarActive)
            {
                GUI.Label(new Rect(area.x, area.y, area.width, 80), "<size=15>Lonca savaşı <b>24 saat</b> sürer. Her üyenin <b>" + Guild.WarAttacks + "</b> savaş saldırısı vardır; kazanılan yıldızlar loncanın puanına eklenir (diğer üyeler de saldırır). Rakip kalenin kuleleri, rakibin Lonca Kulesi kadar güçlüdür.\nKazanan lonca: <color=#ffd560>+" + Guild.WarWinCoins + " lonca parası</color>, loncaya +" + Guild.WarWinXp + " XP. Kaybeden: +" + Guild.WarLoseCoins + " lonca parası.</size>");
                var sb2 = new Rect(area.center.x - 130, area.y + 110, 260, 56);
                uiRects.Add(sb2);
                if (GUI.Button(sb2, "<size=18>SAVAŞ BAŞLAT</size>", UiTheme.BtnRed)) { if (g.TryStartGuildWar(out var err)) { Sync("gwar"); Toast(gu.RivalName + " loncasına savaş açıldı!"); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); LastSave(); } else Notice(err); }
                return;
            }
            GUI.Label(new Rect(area.x, area.y, area.width, 30), "<size=18><b>" + gu.Name + "</b>  vs  <b><color=#ff9a8a>" + gu.RivalName + "</color></b></size>   <size=13>kalan süre " + Dur((int)gu.WarRemaining) + "   rakip Lonca Kulesi Sv " + gu.RivalTowerLevel + "</size>");
            int our = gu.OurStars, riv = gu.RivalStars, tot = Mathf.Max(1, our + riv);
            var bar = new Rect(area.x, area.y + 40, area.width, 26);
            RD(bar, new Color(0.55f, 0.18f, 0.15f, 0.95f), 0f, 8f);
            RD(new Rect(bar.x, bar.y, bar.width * our / tot, bar.height), new Color(0.25f, 0.55f, 0.95f, 0.95f), 0f, 8f);
            GUI.Label(bar, "<b>Biz " + our + "  -  " + riv + " Rakip   (yıldız)</b>", UiTheme.Center);
            GUI.Label(new Rect(area.x, area.y + 74, area.width, 24), "<size=14>Saldırı hakkın: <b>" + gu.WarAttacksLeft + "/" + Guild.WarAttacks + "</b>   ·   " + (our >= riv ? "<color=#9fe88a>öndesiniz</color>" : "<color=#ff9a8a>gerisiniz</color>") + "</size>");
            var ab = new Rect(area.center.x - 140, area.y + 112, 280, 60);
            uiRects.Add(ab);
            string block = g.GuildWarBlock();
            GUI.enabled = block == null;
            if (GUI.Button(ab, "<size=18>SAVAŞ SALDIRISI</size>", UiTheme.BtnRed)) { tab = Tab.Village; StartGuildWarBattle(); }
            GUI.enabled = true;
            if (block != null) GUI.Label(new Rect(area.x, area.y + 180, area.width, 24), "<size=13><color=#ffb070>" + block + "</color></size>", UiTheme.Center);
        }

        private void DrawGuildShop(Rect area, Guild gu)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 26), "<size=15>Lonca paran: <color=#ffd560><b>" + gu.Coins + "</b></color>   <size=12><color=#c8d4e8>(bağış ve lonca savaşından kazanılır)</color></size></size>");
            float cw = (area.width - 3 * 12f) / 4f;
            for (int i = 0; i < GameState.GuildShopCosts.Length; i++)
            {
                var cr = new Rect(area.x + i * (cw + 12f), area.y + 36, cw, 190);
                RD(cr, new Color(0.12f, 0.16f, 0.26f, 0.92f), 0f, 12f);
                GUI.Label(new Rect(cr.x + 8, cr.y + 12, cr.width - 16, 44), "<size=16><b>" + GameState.GuildShopNames[i] + "</b></size>", UiTheme.Center);
                GUI.Label(new Rect(cr.x + 8, cr.y + 58, cr.width - 16, 50), "<size=13>" + GameState.GuildShopDescs[i] + "</size>", UiTheme.Center);
                var bb = new Rect(cr.x + 12, cr.yMax - 58, cr.width - 24, 46);
                uiRects.Add(bb);
                bool can = gu.Coins >= GameState.GuildShopCosts[i];
                GUI.enabled = can;
                if (GUI.Button(bb, "<size=15>" + GameState.GuildShopCosts[i] + " lonca parası</size>", UiTheme.BtnGreen))
                { if (g.TryBuyGuildItem(i, out var err)) { Sync("gbuy " + i); Toast(GameState.GuildShopNames[i] + " alındı"); Sfx.Play(Sfx.Id.Reward, 0.7f, 0.1f); dirty = true; LastSave(); } else Notice(err); }
                GUI.enabled = true;
            }
        }

        /// <summary>Günlük giriş ödülü (approved #138): 7 kutu; bugünkü parlar, alınanlar yeşil.</summary>
        private void DrawLogin(float rowW)
        {
            var s = g.Shop;
            bool ready = s.LoginReady(DayIndex);
            int n = DiamondShop.LoginPrizes.Length, at = s.LoginCount % n;
            if (!ready && at == 0) at = n; // 7. gün bugün alındı: hepsi dolu görünür
            UiTheme.SectionHeaderLayout("GÜNLÜK GİRİŞ ÖDÜLÜ", rowW);
            var area = GUILayoutUtility.GetRect(rowW, 92f, GUILayout.Width(rowW), GUILayout.Height(92f));
            float cw = (rowW - (n - 1) * 6f) / n;
            for (int i = 0; i < n; i++)
            {
                var cr = new Rect(area.x + i * (cw + 6f), area.y + 2f, cw, 86f);
                bool today = ready && i == at, got = i < at;
                RD(cr, got ? new Color(0.16f, 0.36f, 0.2f, 0.95f) : today ? new Color(0.55f, 0.36f, 0.1f, 0.97f) : new Color(0.17f, 0.21f, 0.3f, 0.95f), 0f, 10f);
                float glow = today ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;
                RD(cr, today ? new Color(1f, 0.85f, 0.35f, glow) : new Color(0.45f, 0.52f, 0.66f), today ? 3f : 1.5f, 10f);
                GUI.Label(new Rect(cr.x, cr.y + 3f, cw, 20f), "<size=12><b>" + (i + 1) + ". gün</b></size>", UiTheme.Center);
                GUI.Label(new Rect(cr.x + 4f, cr.y + 22f, cw - 8f, 38f), "<size=11>" + DiamondShop.PrizeName(DiamondShop.LoginPrizes[i]) + "</size>", UiTheme.Center);
                if (got) GUI.Label(new Rect(cr.x, cr.yMax - 26f, cw, 22f), "<size=12><color=#8fe07a><b>ALINDI</b></color></size>", UiTheme.Center);
                else if (today && GUI.Button(new Rect(cr.x + 8f, cr.yMax - 28f, cw - 16f, 25f), "<size=13><b>AL</b></size>", UiTheme.BtnGreen))
                {
                    if (!s.TryClaimLogin(DayIndex, out var p, out var err)) { Notice(err); continue; }
                    Sync("login");
                    AddLog("Günlük giriş ödülü: " + DiamondShop.PrizeName(p));
                    Toast("Günlük giriş ödülü: " + DiamondShop.PrizeName(p)); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); LastSave();
                }
            }
        }

        private void DrawQuests(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "GÖREVLER");
            { var area = new Rect(r.x + 14, r.y + 34, r.width - 28, r.height - 44); DragScroll(area, ref scrollPos); GUILayout.BeginArea(area); }
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            var list = new List<QuestDef>(g.Quests.Visible(g.Level));
            list.Sort((a, b2) => (g.Quests.IsComplete(b2) ? 1 : 0).CompareTo(g.Quests.IsComplete(a) ? 1 : 0)); // ödülü alınabilenler üstte
            float rowW = r.width - 28f - 26f; // kaydırma çubuğu payı
            string claimId = null;
            DrawLogin(rowW);
            for (int pass = 0; pass < 3; pass++)
            {
                UiTheme.SectionHeaderLayout(pass == 0 ? "GÜNLÜK GÖREVLER" : pass == 1 ? "HAFTALIK GÖREVLER" : "KİLOMETRE TAŞLARI", rowW);
                foreach (var q in list)
                {
                    if ((q.Kind == QuestKind.Daily ? 0 : q.Kind == QuestKind.Weekly ? 1 : 2) != pass) continue;
                    bool done = g.Quests.IsComplete(q);
                    GUILayout.BeginHorizontal(done ? UiTheme.CardDone : UiTheme.Card, GUILayout.Width(rowW), GUILayout.Height(62));
                    GUILayout.BeginVertical(GUILayout.Width(rowW - 140f));
                    string status = done ? "<color=#8fe07a><b>TAMAMLANDI</b></color>  " : "";
                    GUILayout.Label("<size=14>" + status + "<b>" + q.Name + "</b></size>   <size=12><color=#c8d4e8>Ödül: " + QuestCatalog.RewardFor(q, g.Config, g.Level) + " + " + q.Xp + " XP + " + DiamondShop.BoostName(DiamondShop.QuestBoost(q)) + "</color></size>");
                    if (Lang.Code == "ar") GUILayout.Space(5f); /* Arapça harf kuyrukları çubuğun altında kalmasın */
                    int prog = Mathf.Min(g.Quests.ProgressOf(q.Id), q.Target);
                    var barR = GUILayoutUtility.GetRect(rowW - 220f, 14f, GUILayout.Width(rowW - 220f), GUILayout.Height(14f));
                    UiTheme.Bar(barR, q.Target > 0 ? (float)prog / q.Target : 0f, done ? new Color(0.5f, 0.9f, 0.4f) : new Color(0.95f, 0.75f, 0.25f));
                    GUI.Label(new Rect(barR.xMax + 8f, barR.y - 4f, 70f, 22f), "<size=12>" + prog + "/" + q.Target + "</size>");
                    GUILayout.EndVertical();
                    GUI.enabled = done;
                    if (GUILayout.Button(done ? "ÖDÜLÜ AL" : "AL", done ? UiTheme.BtnGreen : GUI.skin.button, GUILayout.Width(118), GUILayout.Height(44))) claimId = q.Id;
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (claimId != null)
            {
                string err;
                if (g.TryClaimQuest(claimId, out var ups, out err)) { Sync("quest " + claimId); AddLevelUpPopups(ups); AddLog("Görev ödülü alındı"); Toast("Ödül alındı; parşömen Çantam sekmesinde"); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); questSeen.Remove(claimId); dirty = true; }
                else Notice(err);
            }
        }

        // ---------- Saldırı hedefleri ----------
        private void EnsureTargets()
        {
            if (targets != null && targetsLevel == g.Level) return;
            targetsLevel = g.Level;
            targets = new TargetInfo[3];
            var rng = new System.Random(targetSeed * 7 + g.Level);
            for (int d = 0; d < 3; d++)
            {
                targets[d] = TargetGenerator.Listed(g.Level, d, targetSeed * 3 + d);
                targets[d].PlayerName = OpponentNames[rng.Next(OpponentNames.Length)] + (rng.Next(2) == 0 ? "" : "_" + rng.Next(10, 99));
                targets[d].Trophies = Mathf.Max(0, g.Trophies + (d - 1) * 30 + rng.Next(-12, 13)); // kupaya yakın rakipler
            }
        }

        // shortcut: sunucu yokken rakipler yapay (bot); gerçek çok oyunculu sunucu (Aşama 7) onaylanınca gerçek oyunculardan eşleşir
        private static readonly string[] OpponentNames =
        {
            "KaraŞövalye", "DemirYumruk", "AltınOk", "SessizHançer", "KızılEjder", "BoraBey", "AyYıldız", "KuleKıran", "GeceKartalı", "TaşKalp",
            "ŞahinGöz", "ÇelikBilek", "YıldırımAli", "GölgeAvcı", "KartalYuva", "BuzKraliçe", "AteşKılıç", "KöyAğası", "DağKurdu", "ZeytinDalı"
        };

        private int attackMode, campSel;
        private static GUIStyle campWrap;

        /// <summary>Sefer: 10 bölümlük eğitim haritası (yıldızlar, kilitler) + seçili bölümün dersi, ordusu, ödülü ve BAŞLAT.</summary>
        private void DrawCampaign(Rect r)
        {
            if (campWrap == null) campWrap = new GUIStyle(UiTheme.Skin.label) { wordWrap = true, richText = true };
            float top = r.y + 84, cw = (r.width - 28f - 4 * 8f) / 5f, chh = Mathf.Min(104f, (r.height - 84f - 168f) / 3f - 8f);
            for (int i = 0; i < Campaign.Count; i++)
            {
                var lv = Campaign.Levels[i];
                bool open = g.CampaignUnlocked(i), sel = campSel == i;
                int stars = g.CampaignStars[i];
                var cr = new Rect(r.x + 14 + (i % 5) * (cw + 8f), top + (i / 5) * (chh + 8f), cw, chh);
                RD(cr, open ? (stars > 0 ? new Color(0.16f, 0.34f, 0.22f, 0.96f) : new Color(0.20f, 0.28f, 0.44f, 0.96f)) : new Color(0.14f, 0.16f, 0.21f, 0.94f), 0f, 12f);
                RD(cr, sel ? new Color(1f, 0.85f, 0.4f) : open ? new Color(0.5f, 0.62f, 0.85f) : new Color(0.32f, 0.36f, 0.45f), sel ? 3f : 1.5f, 12f);
                var nb = new Rect(cr.x + 8, cr.y + 8, 30, 30);
                UiTheme.Dot(nb, open ? new Color(0.95f, 0.75f, 0.3f) : new Color(0.4f, 0.42f, 0.48f));
                GUI.Label(nb, "<b>" + (i + 1) + "</b>", UiTheme.Center);
                GUI.Label(new Rect(cr.x + 42, cr.y + 8, cr.width - 48, 40), "<size=14><b>" + lv.Name + "</b></size>", campWrap);
                for (int s = 0; s < 3; s++) // yıldızlar (altın = kazanılmış)
                    UiTheme.Dot(new Rect(cr.x + 12 + s * 26, cr.yMax - 30, 20, 20), s < stars ? new Color(1f, 0.82f, 0.25f) : new Color(0.3f, 0.33f, 0.4f));
                if (!open) GUI.Label(new Rect(cr.xMax - 70, cr.yMax - 30, 64, 22), "<size=12><color=#c4d0e4>KİLİTLİ</color></size>");
                if (GUI.Button(cr, GUIContent.none, GUIStyle.none)) campSel = i;
            }
            // seçili bölüm ayrıntısı
            var lvs = Campaign.Levels[campSel];
            float dy = top + 3 * (chh + 8f) + 2;
            var dr = new Rect(r.x + 14, dy, r.width - 28, r.yMax - dy - 12);
            RD(dr, new Color(0.07f, 0.10f, 0.17f, 0.88f), 0f, 12f);
            RD(dr, new Color(0.85f, 0.70f, 0.38f), 2f, 12f);
            var army = new System.Text.StringBuilder();
            foreach (var kv in lvs.Army) army.Append(army.Length > 0 ? ", " : "").Append(kv.Value).Append(" ").Append(ContentCatalog.Soldier(kv.Key).Name);
            bool cleared = g.CampaignStars[campSel] > 0;
            GUI.Label(new Rect(dr.x + 16, dr.y + 10, dr.width - 230, dr.height - 20),
                "<size=18><b>" + (campSel + 1) + ". " + lvs.Name + "</b></size>  <size=13><color=#c8d4e8>Düşman köyü Sv " + lvs.EnemyLevel + "</color></size>\n" +
                "<size=14>" + lvs.Lesson + "</size>\n\n" +
                "<size=13><color=#ffd560>Ordun:</color> " + army + "  <color=#c8d4e8>(Sv " + lvs.SoldierLevel + ")</color>\n" +
                "<color=#ffd560>İlk zafer ödülü:</color> " + (cleared ? "<color=#9fe88a>alındı</color>" : lvs.Reward + " + " + lvs.Xp + " XP") + "</size>", campWrap);
            bool openSel = g.CampaignUnlocked(campSel);
            GUI.enabled = openSel;
            if (GUI.Button(new Rect(dr.xMax - 200, dr.y + dr.height * 0.5f - 30, 184, 60), openSel ? "<size=18>BAŞLAT</size>" : "<size=14>Önceki bölümü kazan</size>", UiTheme.BtnRed)) StartCampaignBattle(campSel);
            GUI.enabled = true;
        }

        private void DrawAttack(float w, float h)
        {
            EnsureTargets();
            var r = ModalRect(w, h);
            Modal(r, "SALDIR  —  Kupan: " + g.Trophies);
            int cleared = 0; foreach (var cs in g.CampaignStars) if (cs > 0) cleared++;
            string[] modes = { "OYUNCULAR", "SEFER (" + cleared + "/" + Campaign.Count + ")", "ÖZEL", "BOSSLAR (" + BossSiege.Cleared(g) + "/" + BossSiege.Count + ")" };
            for (int i = 0; i < 4; i++) if (SelBtn(new Rect(r.x + 14 + i * 172, r.y + 30, 166, 42), Fit(modes[i], 15, 154, GUI.skin.button), attackMode == i)) { if (attackMode != i) tabOpenTime = Time.unscaledTime; attackMode = i; }
            GUI.Label(new Rect(r.x + 708, r.y + 34, r.width - 718, 38), attackMode == 1 || attackMode == 3 ? "<size=12><color=#c8d4e8>Ordun harcanmaz</color></size>" : "<size=12><color=#c8d4e8>" + g.ReadySoldiers + " asker hazır (" + g.ReadyHousing + " yer)</color></size>");
            if (attackMode == 1) { DrawCampaign(r); return; }
            if (attackMode == 2) { DrawSpecial(r); return; }
            if (attackMode == 3) { DrawSieges(r); return; }
            string[] dn = { "KOLAY", "NORMAL", "ZOR" };
            var diffCol = new[] { new Color(0.2f, 0.5f, 0.15f), new Color(0.6f, 0.38f, 0.05f), new Color(0.7f, 0.15f, 0.1f) };
            float cw = (r.width - 40f) / 3f;
            float ch = Mathf.Min(r.height - 140f, 430f);
            var dark = new GUIStyle(UiTheme.Skin.label) { normal = { textColor = new Color(0.25f, 0.15f, 0.07f) }, fontSize = 13 };
            for (int d = 0; d < 3; d++)
            {
                var t = targets[d];
                var cr = new Rect(r.x + 10 + d * (cw + 10), r.y + 82, cw, ch);
                GUI.Box(cr, "", UiTheme.Parchment);
                var head = new GUIStyle(UiTheme.Title) { fontSize = 19, normal = { textColor = diffCol[d] } };
                GUI.Label(new Rect(cr.x + 8, cr.y + 6, cr.width - 16, 26), dn[d] + "  <size=13>Sv " + t.Level + "</size>", head);
                // hedef köyün 3B önizlemesi (keşif: tuzaklar görünmez)
                float pw = cr.width - 16f, ph = Mathf.Min(pw * 0.66f, ch * 0.52f);
                var pr = new Rect(cr.x + 8f, cr.y + 34f, pw, ph);
                GUI.Box(pr, "", UiTheme.Chip);
                var pv = PreviewIcons.Village(t.Seed + "_" + t.Level, t.Defense);
                if (pv != null) GUI.DrawTexture(new Rect(pr.x + 2f, pr.y + 2f, pr.width - 4f, pr.height - 4f), pv, ScaleMode.ScaleToFit, true);
                else GUI.Label(pr, "<color=#c8d4e8>Keşif yapılıyor...</color>", UiTheme.Center);
                float iy = pr.yMax + 6f;
                GUI.Label(new Rect(cr.x + 12, iy, cr.width - 24, ch - (iy - cr.y) - 52f),
                    (t.Rare != null ? "<color=#a0208a><b>NADİR: " + t.Rare + "</b></color>  " : "") + "<b>" + t.PlayerName + "</b>   <color=#8a5a10>Kupa " + t.Trophies + "</color>\n" + t.Name + "\nKule " + t.Defense.Towers.Count + "   Bina " + t.Defense.Buildings.Count + "   Giriş " + t.Defense.Layout.EntranceCount + "   Tuzak ?   Element ?" +
                    "\nYağma: " + t.Pool + "\nXP x" + ((100 + GameState.BattleXpPctPerTargetLevel * (t.Level - 1)) / 100f).ToString("0.00"), dark);
                var bb = new Rect(cr.x + 12, cr.yMax - 48, cr.width - 24, 40);
                uiRects.Add(bb);
                if (GUI.Button(Pressed(bb), "SALDIR", UiTheme.BtnRed)) { if (online) StartCoroutine(OnlineAttack(d)); else StartBattle(t); }
            }
            float by = r.y + 82 + ch + 10;
            if (Btn(new Rect(r.x + 10, by, 180, 34), "Hedefleri yenile")) { targetSeed++; targets = null; }
            GUI.Label(new Rect(r.x + 200, by - 2, r.width - 210, r.yMax - by), "<size=12><color=#c8d4e8>İpucu: askerleri kırmızı alana dokunarak (basılı tutarak) gönder. Tuzaklar keşifte görünmez. Duvarlar yer askerlerini üstüne çeker (uçanlar geçer); Ateş alan hasarı, Buz yavaşlatma, Zehir zayıflatma, Şimşek zincir vurur. Zafer için %75 (%90: 2 yıldız, %100: 3 yıldız).</color></size>");
        }

        // ---------- Test ordusu ----------
        private void DrawTestArmy(float w, float h)
        {
            var r = ModalRect(w, h);
            int cnt = TestArmyCount();
            int housing = 0;
            foreach (var kv in testArmy) housing += kv.Value * GameRules.Housing(kv.Key);
            Modal(r, "TEST ORDUSU  —  " + cnt + " asker, " + housing + " yer");
            GUI.Label(new Rect(r.x + 20, r.y + 30, r.width - 40, 22), "<size=13><color=#c8d4e8>Kendi köyüne saldırı testi: istediğin askeri seç (en çok " + TestArmyMaxSoldiers + " asker). Seviyeler senin asker seviyelerin; ordun harcanmaz, ödül yok.</color></size>");
            // askerler kaydırılabilir liste; başlat düğmesi her ekranda pencerenin altında sabit
            float by = r.yMax - 48;
            var listR = new Rect(r.x + 10, r.y + 56, r.width - 20, by - r.y - 62);
            int rows = ContentCatalog.SoldierTypeCount;
            uiRects.Add(listR);
            DragScroll(listR, ref scrollPos);
            scrollPos = GUI.BeginScrollView(listR, scrollPos, new Rect(0, 0, listR.width - 20, rows * 38f));
            var rowSt = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip, richText = true }; // uzun ad (Atlı Kılıçlı) sarılıp kaybolmasın
            float y = 0;
            for (int i = 0; i < rows; i++)
            {
                var t = (SoldierType)i; var d = ContentCatalog.Soldier(t);
                int n = testArmy.TryGetValue(t, out var v) ? v : 0;
                GUI.Label(new Rect(10, y + 6, 336, 26), "<b>" + d.Name + "</b>  <size=13>Sv " + g.SoldierLevel(t) + "  " + GameRules.Housing(t) + " yer  " + AtkSpeed(d.IntervalTicks) + (g.Level < d.UnlockLevel ? "  <color=#ffb070>(senin için Sv " + d.UnlockLevel + "'de açılır; testte serbest)</color>" : "") + "</size>", rowSt);
                float bx = 350;
                if (Btn(new Rect(bx, y, 48, 32), "-10")) n = Mathf.Max(0, n - 10);
                if (Btn(new Rect(bx + 52, y, 40, 32), "-")) n = Mathf.Max(0, n - 1);
                GUI.Label(new Rect(bx + 96, y + 4, 50, 26), n.ToString(), UiTheme.Center);
                int room = TestArmyMaxSoldiers - cnt;
                if (Btn(new Rect(bx + 150, y, 40, 32), "+") && room > 0) n += 1;
                if (Btn(new Rect(bx + 194, y, 48, 32), "<size=12>+10</size>") && room > 0) n += Mathf.Min(10, room);
                testArmy[t] = n;
                cnt = TestArmyCount();
                y += 38;
            }
            GUI.EndScrollView();
            y = by;
            if (Btn(new Rect(r.x + 20, y, 200, 38), "Kapasite kadar doldur")) FillTestArmy();
            if (Btn(new Rect(r.x + 228, y, 120, 38), "Temizle")) testArmy.Clear();
            var go = new Rect(r.x + 360, y, 240, 38);
            uiRects.Add(go);
            if (PressBtn(go, "TEST SALDIRISI", UiTheme.BtnRed)) StartTestBattle();
        }

        // ---------- Menü ----------
        private Vector2 menuScroll;

        /// <summary>Ayarlar (yeni düzen 28.11.2026): Oyun, Savunma testi, Test araçları, Hesap ve Son olaylar bölümleri; telefonda kaydırılır.</summary>
        private bool testTowerElements, showElementInfo;

        /// <summary>Ayarlar > Element bilgisi: tüm elementlerin etkileri, döngü ve direnç.</summary>
        private void DrawElementInfo(Rect r)
        {
            var sb = new StringBuilder("<size=14><b>KULE SALDIRI ELEMENTLERİ</b> (Okçu Kulesi; Akademi > Element ağacında araştır, kuleye 90 sn ile uygula)</size>\n<size=13>");
            foreach (var e in new[] { TowerElement.Arrow, TowerElement.Fire, TowerElement.Ice, TowerElement.Poison, TowerElement.Magic, TowerElement.Lightning, TowerElement.Ballista })
            {
                var rd = ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)e);
                sb.Append("• <b>").Append(ContentCatalog.ElementName(e)).Append("</b>").Append(rd != null ? " (Sv" + rd.Level + ")" : "").Append(g.ElementUnlocked(e) ? " <color=#8fe07a>açık</color>" : "").Append(": ").Append(ContentCatalog.ElementEffect(e)).Append("\n");
            }
            sb.Append("</size>\n<size=14><b>SAVUNMA VE ASKER ELEMENTLERİ</b> (Ateş, Buz, Zehir)</size>\n<size=13>");
            sb.Append("• Duvar savunma elementi: Ateş/Buz/Zehir Kalkanı (yalnızca Duvara, 90 sn ile uygulanır; Okçu Kulesi savunma elementi almaz)\n");
            sb.Append("• Asker saldırı elementi: Ateş/Buz/Zehir Silahları — asker savunma elementi: Ateş/Buz/Zehir Zırhı (kışlada asker türüne seçilir)\n");
            sb.Append("</size>\n<size=14><b>KURALLAR</b></size>\n<size=13>");
            sb.Append("• Döngü: <color=#ff9a50>Ateş</color> > <color=#8fe07a>Zehir</color> > <color=#9fe0ff>Buz</color> > <color=#ff9a50>Ateş</color>\n");
            sb.Append("• Zayıf elementle saldıran <b>%40 az</b> hasar verir (ör. zehirli asker Ateş savunmalı kuleye). Üstün olana ek hasar yok.\n");
            sb.Append("• Direnç: hedefin savunma elementi saldırı elementiyle aynıysa <b>%35 az</b> hasar (ör. Ateş Zırhlı asker Ateş kulesinden).\n");
            sb.Append("• Ok, Büyü ve Şimşek nötrdür (döngüye girmez).\n");
            sb.Append("• Ayrıca: Ateş yakar, Buz yavaşlatır ve üst üste donma hasarı verir, Zehir zamanla hasar verir ve askerin hasarını %30 düşürür.</size>");
            uiRects.Add(r);
            { var area = r; DragScroll(area, ref elemInfoScroll); GUILayout.BeginArea(area); }
            elemInfoScroll = GUILayout.BeginScrollView(elemInfoScroll); // pencereye sığmazsa kaydırılır
            var st = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
            st.normal.textColor = new Color(0.96f, 0.92f, 0.82f);
            GUILayout.Label(sb.ToString(), st, GUILayout.Width(r.width - 24));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private Vector2 elemInfoScroll;

        // ---------- Savaş arayüzü ----------
        private void DrawBattleGui(float w, float h)
        {
            DrawFloatTexts(w, h); // hasar sayıları, "YIKILDI", yıldız duyuruları
            if (siegeIndex >= 0) DrawSiegeGui(w, h);
            // yalnızca orduda olan türler (15 tür sığmaz): stokta kalan ya da sahaya inmiş
            var shown = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
            {
                var st = (SoldierType)i;
                bool used = sim.Siege == null && (sim.StockOf(st) > 0 || st == selSoldier);
                if (!used && sim.Siege == null) foreach (var s in sim.Soldiers) if (s.Type == st) { used = true; break; }
                if (used) shown.Add(st);
            }
            int n = Mathf.Max(1, shown.Count);
            float bw = Mathf.Min(120f, (w - 8f) / n - 3f);
            for (int i = 0; i < shown.Count; i++)
            {
                var t = shown[i];
                if (sim.StockOf(t) <= 0 && t != selSoldier) GUI.color = new Color(1f, 1f, 1f, 0.45f);
                var br = new Rect(4 + i * (bw + 3), 64, bw, 52);
                string nm = ContentCatalog.Soldier(t).Name;
                if (bw < 110f) nm = nm.Split(' ')[0]; // dar kartta ad sığmıyor
                if (SelBtn(br, "<size=15>      " + sim.StockOf(t) + "</size>\n<size=10>" + nm + "</size>", t == selSoldier)) selSoldier = t;
                var sp = PreviewIcons.Soldier(t, g.SoldierLevel(t)); // askerin küçük 3B görseli
                if (sp != null) GUI.DrawTexture(new Rect(br.x + 2, br.y + 2, 26, 26), sp, ScaleMode.ScaleToFit, true);
                else UiTheme.Dot(new Rect(br.x + 4, br.y + 4, 12, 12), VillageArt.TunicOf(t));
                GUI.color = Color.white;
            }
            if (!battleOver)
            {
                uiRects.Add(new Rect(4, 122, 120, 36));
                if (GUI.Button(new Rect(4, 122, 120, 36), sim.IsReplay ? "Bitir" : "Geri Çek", UiTheme.BtnRed)) { if (sim.IsReplay) { CloseBattle(); return; } if (!sim.Finished) sim.Retreat(); }
                if (Btn(new Rect(128, 122, 100, 36), "Hız " + speed + "x")) speed = speed == 1 ? 3 : (speed == 3 ? 6 : 1);
                bool anyStock = false;
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (sim.StockOf((SoldierType)i) > 0) { anyStock = true; break; }
                if (anyStock && !sim.IsReplay) { var da = new Rect(232, 122, 150, 36); uiRects.Add(da); if (GUI.Button(Pressed(da), "Hepsini Gönder", UiTheme.BtnGreen) && !sim.Finished) DeployAll(); }
            }
            int aliveSoldiers = 0;
            foreach (var s in sim.Soldiers) if (s.Alive) aliveSoldiers++;
            var rs = new Rect(6, h - 46, w - 12, 40);
            bool stockLeft = false;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount && !stockLeft; i++) stockLeft = sim.StockOf((SoldierType)i) > 0;
            string msg = Time.time < toastUntil ? toast : curTarget.Name + " (Sv " + curTarget.Level + ")  |  " + (int)RealSeconds(sim.Tick) + " sn / " + (int)RealSeconds(BattleSim.TimeLimitTicks) + "  |  Hasar %" + LiveDamagePct() + " (zafer %75)  |  Sahada " + aliveSoldiers + (battleOver || sim.IsReplay || Watching || !stockLeft ? "" : "   [kırmızı alana dokun/basılı tut]");
            if (sim.Siege == null) { GUI.Label(rs, msg, UiTheme.Pill); uiRects.Add(rs); }
            else if (Time.time < toastUntil) GUI.Label(new Rect(w * 0.5f - 220f, 92f, 440f, 34f), toast, UiTheme.Pill);
            if (battleOver && lastResult != null) DrawResult(w, h);
        }

        private void DrawResult(float w, float h)
        {
            var r = lastResult;
            float t = Time.unscaledTime - resultTime;
            // pencere: büyüyerek gelir
            float k = Mathf.Clamp01(t / 0.25f), ease = 1f - (1f - k) * (1f - k) * (1f - k);
            var baseM = GUI.matrix;
            var ctr = new Vector3(w * 0.5f, h * 0.5f, 0f);
            float sc = 0.85f + 0.15f * ease;
            GUI.matrix = baseM * Matrix4x4.TRS(ctr, Quaternion.identity, Vector3.one) * Matrix4x4.Scale(new Vector3(sc, sc, 1f)) * Matrix4x4.TRS(-ctr, Quaternion.identity, Vector3.one);
            GUI.color = new Color(1f, 1f, 1f, ease);
            var box = new Rect(w * 0.5f - 260f, h * 0.5f - 215f, 520f, 430f); bool siege = siegeIndex >= 0; int starN = siege ? siegeStars : r.Stars; bool good = siege ? sim.BossDead : r.Victory;
            uiRects.Add(box);
            GUI.Box(box, "", UiTheme.Parchment);
            var head = new GUIStyle(UiTheme.Title) { fontSize = 32, normal = { textColor = good ? new Color(0.25f, 0.55f, 0.15f) : new Color(0.7f, 0.15f, 0.1f) } };
            string title = siege ? (good ? "BOSS YENİLDİ!" : "BOSS KAZANDI") : Watching ? (r.Victory ? "KÖYÜN DÜŞTÜ" : "SAVUNMA DAYANDI") : (sim.IsReplay ? "TEKRAR: " : campaignIndex >= 0 ? "SEFER: " : testBattle ? "TEST: " : "") + (r.Victory ? "ZAFER!" : "YENİLGİ");
            if (Watching && !siege) head.normal.textColor = r.Victory ? new Color(0.7f, 0.15f, 0.1f) : new Color(0.25f, 0.55f, 0.15f); // savunanın gözünden
            GUI.Label(new Rect(box.x, box.y + 10, box.width, 42), title, head);
            // yıldızlar sırayla parlayarak yerine oturur
            for (int i = 0; i < 3; i++)
            {
                float st = t - 0.35f - i * 0.3f;
                bool won = i < starN;
                float pop = won ? (st <= 0f ? 0f : st < 0.18f ? Mathf.Lerp(0f, 1.35f, st / 0.18f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((st - 0.18f) / 0.15f))) : 1f;
                float size = 54f * (won ? pop : 0.85f);
                var c = new Vector2(box.x + box.width * 0.5f - 64f + i * 64f, box.y + 86f + (i == 1 ? -8f : 0f));
                var sr = new Rect(c.x - size * 0.5f, c.y - size * 0.5f, size, size);
                GUI.color = won ? new Color(1f, 0.82f, 0.2f, ease) : new Color(0.45f, 0.38f, 0.3f, 0.7f * ease);
                if (size > 1f) GUI.DrawTexture(sr, FxKit.Star5, ScaleMode.ScaleToFit, true);
                if (won && st > 0f && st < 0.5f)
                {
                    GUI.color = new Color(1f, 0.95f, 0.7f, (0.5f - st) * 2f * ease); // parıltı
                    float gs = size * 1.9f;
                    GUI.DrawTexture(new Rect(c.x - gs * 0.5f, c.y - gs * 0.5f, gs, gs), FxKit.Glow, ScaleMode.ScaleToFit, true);
                }
            }
            GUI.color = new Color(1f, 1f, 1f, ease);
            float y = box.y + 124f;
            int shownPct = Mathf.RoundToInt(Mathf.Lerp(0f, r.OverallDamagePct, Mathf.Clamp01((t - 0.2f) / 0.9f))); // sayarak artar
            Line(box, ref y, (siege ? "Köy hasarı: %" : "Genel hasar: %") + shownPct + (siege ? "   (köyün zarar görmedi)" : campaignIndex >= 0 ? "   (sefer: ödül ilk zaferde)" : testBattle ? "   (test: ödül yok)" : "   XP: +" + (lastOutcome != null ? lastOutcome.XpGained : r.Xp)));
            if (siege) { SiegeResultLines(box, ref y); }
            else {
            var got = lastOutcome != null ? lastOutcome.LootGained : r.Loot; float lk = Mathf.Clamp01((t - 0.5f) / 1.1f); // yağma sayarak artar
            var shown = new ResourceCost((int)(got.Wood * lk), (int)(got.Stone * lk), (int)(got.Gold * lk), (int)(got.Iron * lk));
            Line(box, ref y, "Yağma: " + (got.Wood + got.Stone + got.Gold + got.Iron > 0 ? shown.ToString() : "yok") + (lastOutcome != null && lastOutcome.BonusLootPct > 0 && r.Victory ? "   (bonus +%" + lastOutcome.BonusLootPct + ")" : ""));
            Line(box, ref y, "Ölü " + BattleResult.Total(r.LostDead) + "  Yaralı " + BattleResult.Total(r.LostInjured) + "  Feda " + BattleResult.Total(r.LostSacrificed));
            Line(box, ref y, "Dönen asker: " + BattleResult.Total(r.Returned));
            int best = 0; long total = 0;
            for (int i = 0; i < sim.DamageByType.Length; i++) { total += sim.DamageByType[i]; if (sim.DamageByType[i] > sim.DamageByType[best]) best = i; }
            if (total > 0) Line(box, ref y, "En çok hasar: " + ContentCatalog.Soldier((SoldierType)best).Name + " (%" + sim.DamageByType[best] * 100 / total + ")");
            ResultExtras(box, ref y, t);
            }
            if (lastOutcome != null && lastOutcome.LevelUps.Count > 0) Line(box, ref y, "SEVİYE ATLADIN → Sv " + g.Level);
            bool again = !testBattle, close = again && !specialKind.HasValue && !warBattle && !r.Victory && curTarget.PlayerId == null && r.OverallDamagePct >= 50;
            if (!sim.IsReplay && siegeIndex < 0 && GUI.Button(new Rect(box.xMax - 118f, box.y + 14f, 104f, 32f), "<size=13>Kodu paylaş</size>")) ShareText(BattleCode.Encode(sim));
            float bw = 138f, bx = box.center.x - (again || siege ? bw * 1.5f + 8f : bw + 4f);
            var rpR = new Rect(bx, box.yMax - 56f, bw, 42f);
            if (!introSiege && GUI.Button(Pressed(rpR), "Tekrar İzle")) { GUI.matrix = baseM; GUI.color = Color.white; StartReplay(); return; }
            var okR = new Rect(bx + bw + 8f, box.yMax - 56f, bw, 42f);
            if (GUI.Button(Pressed(okR), "Köye Dön", UiTheme.BtnGreen)) { GUI.matrix = baseM; GUI.color = Color.white; CloseBattle(); return; }
            if (again)
            {
                var agR = new Rect(okR.xMax + 8f, box.yMax - 56f, bw, 42f);
                if (GUI.Button(Pressed(agR), close ? "<size=13>Aynı köye tekrar</size>" : "Yeni Saldırı", UiTheme.BtnRed)) { if (close) { GUI.matrix = baseM; GUI.color = Color.white; SameVillage(); return; } bool sp = specialKind.HasValue; GUI.matrix = baseM; GUI.color = Color.white; CloseBattle(); if (sp) { OpenSpecial(); return; } targetSeed++; targets = null; tab = Tab.Attack; return; }
            }
            if (siege && !introSiege)
            {
                var nx = new Rect(okR.xMax + 8f, box.yMax - 56f, bw, 42f);
                if (!sim.IsReplay && GUI.Button(Pressed(nx), good ? "Sıradaki boss" : "Tekrar dene", UiTheme.BtnRed)) { int si = siegeIndex; GUI.matrix = baseM; GUI.color = Color.white; CloseBattle(); if (good) { siegeSel = -1; OpenSpecial(3); } else StartSiege(si); return; }
            }
            GUI.matrix = baseM; GUI.color = Color.white;
        }

        private static void Line(Rect box, ref float y, string text)
        {
            GUI.Label(new Rect(box.x + 24f, y, box.width - 48f, 28f), text, new GUIStyle(UiTheme.Skin.label) { normal = { textColor = new Color(0.25f, 0.15f, 0.07f) } });
            y += 28f;
        }
    }
}
