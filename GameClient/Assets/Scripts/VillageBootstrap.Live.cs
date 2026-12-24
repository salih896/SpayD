using System;
using System.Collections.Generic;
using UnityEngine;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;

namespace GameClient
{
    /// <summary>MACERA penceresi (approved #172): bugün, sisli harita, sezon, başarımlar, ansiklopedi. Kurallar Core'daki Live sınıfında.</summary>
    public sealed partial class VillageBootstrap
    {
        private static readonly string[] AllLivePages = { "Bugün", "Harita", "Sezon", "Başarım", "Kitap", "Oyuncular" }, OfflineLivePages = { "Bugün", "Harita", "Sezon", "Başarım", "Kitap" };
#if STORE_BUILD
        private static string[] LivePages => online ? AllLivePages : OfflineLivePages; // sunucusuz sürümde çevrim içi sekme yok (Apple 2.1 yarım özellik kabul etmez)
#else
        private static string[] LivePages => AllLivePages;
#endif
        public const int PageMap = 1, PageSeason = 2, PageAch = 3, PageBook = 4, PagePlayers = 5;
        private int livePage, mapSel = -1, bookSel;
        private Vector2 liveScroll;
        private static readonly Color CardBg = new Color(0.32f, 0.20f, 0.12f, 0.92f), CardLine = UiTheme.Ink, GoldLine = new Color(1f, 0.85f, 0.35f), DoneBg = new Color(0.16f, 0.36f, 0.2f, 0.95f);

        private void OpenLive(int page) { tab = Tab.Live; livePage = page; liveScroll = Vector2.zero; team = null; selCell = new GridPos(-1, -1); if (page == PagePlayers) LoadPlayers(); }

        private static void CardBox(Rect r, Color bg, Color line, float border = 1.5f) { RD(r, bg, 0f, 10f); RD(r, line, border, 10f); }

        private static GUIStyle liveWrap;
        private static GUIStyle LiveWrap => liveWrap ??= new GUIStyle(UiTheme.Skin.label) { wordWrap = true, richText = true, alignment = TextAnchor.UpperLeft };

        /// <summary>Ödül simgesi: elmas, parşömen ya da üretim artışı.</summary>
        private static void PrizeIcon(Rect r, WheelPrize p)
        {
            if (p.Kind == WheelKind.Diamonds) GUI.DrawTexture(r, UiTheme.GemIcon(), ScaleMode.ScaleToFit, true);
            else if (p.Kind == WheelKind.Resource) GUI.DrawTexture(r, UiTheme.ResIcon(p.Value / 100), ScaleMode.ScaleToFit, true);
            else if (p.Kind != WheelKind.Boost) GUI.DrawTexture(r, UiTheme.ScrollIcon(ScrollOf(p.Kind)), ScaleMode.ScaleToFit, true);
            else GUI.Label(new Rect(r.x - 14f, r.y, r.width + 28f, r.height), "<size=13><b><color=#8fe07a>+%" + DiamondShop.BoostPct[p.Value % DiamondShop.BoostPct.Length] + "</color></b></size>", UiTheme.Center);
        }

        private static int ScrollOf(WheelKind k) => k == WheelKind.TrainSpeed ? 1 : k == WheelKind.ResearchSpeed ? 2 : 0;

        private static string PrizeText(WheelPrize[] ps) { var s = new string[ps.Length]; for (int i = 0; i < ps.Length; i++) s[i] = DiamondShop.PrizeName(ps[i]); return string.Join(" + ", s); }

        /// <summary>İşlem satırı başarılıysa sunucuya gider, kaydedilir, ses çalar.</summary>
        private void Did(string line, string msg = null) { Sync(line); if (msg != null) { Toast(msg); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); } dirty = true; LastSave(); }

        // ---------- "Senin için hazır" listesi: Bugün sayfası, açılış özeti ve sıradaki adım satırı aynı kaynaktan ----------
        private struct Ready { public string Text; public Action Go; public bool Claim; }

        private int UncollectedTotal => g.Uncollected[0] + g.Uncollected[1] + g.Uncollected[2] + g.Uncollected[3];

        private List<Ready> ReadyList()
        {
            var l = new List<Ready>();
            void Add(bool on, string text, Action go, bool claim = false) { if (on) l.Add(new Ready { Text = text, Go = go, Claim = claim }); }
            void Quests() { tab = Tab.Quests; scrollPos = Vector2.zero; }
            bool quest = false; foreach (var q in g.Quests.Visible(g.Level)) if (g.Quests.IsComplete(q)) { quest = true; break; }
            bool ach = false; foreach (var a in Live.Achievements) if (Live.AchReady(g, a)) { ach = true; break; }
            Add(g.Shop.LoginReady(DayIndex), "Giriş ödülün hazır", Quests, true);
            Add(quest, "Görev ödülün hazır", Quests, true);
            Add(g.Live.PathReady, "Sezon yolu ödülün hazır", () => OpenLive(PageSeason), true);
            Add(ach, "Başarım ödülün hazır", () => OpenLive(PageAch), true);
            Add(g.Live["book"] == 0 && g.Live.BookCount(g) >= Live.BookTotal, "Ansiklopedi tamamlandı", () => OpenLive(PageBook), true);
            Add(g.Shop.FreeSpin(DayIndex), "Ücretsiz çark hazır", () => { OpenShop(); shopTab = 4; }, true);
            Add(online && SrvEmail.Length == 0 && g.Level >= 3, "E-postanı bağla: köyün kaybolmasın", () => OpenMenu(1));
            Add(UncollectedTotal > 0, "Toplanacak kaynak: " + UncollectedTotal, CollectAll);
            Add(SpecialBattles.Block(g, SpecialKind.Revenge, 0) == null, "Baskıncıdan intikam alabilirsin", () => OpenSpecial());
            Add(g.Live["ladder"] > 0, "Merdiven seni bekliyor", () => OpenSpecial());
            Add(SpecialBattles.Block(g, SpecialKind.Boss, 0) == null, "Kara Kale bu hafta ayakta", () => OpenSpecial());
            Add(g.Live.ExploreLeft <= 0 && g.Live.MapDone < Live.Regions.Length && g.Level >= Live.RegionLevel(g.Live.MapDone) && g.ReadySoldiers >= Live.ExploreMin(g.Live.MapDone), "Keşif ekibi gönderebilirsin", () => OpenLive(PageMap));
            Add(RaidSimulator.DepotsTempting(g), "Depoların çok dolu: baskına daha çok goblin gelir. Harcayarak korun", () => tab = Tab.Village);
            Add(g.FreeBuilders > 0, "İşçin boş: bir yapı yükselt", () => tab = Tab.Village);
            Add(g.CountBuildings(BuildingType.University) > 0 && g.Research.Active.Count < g.Research.Slots, "Araştırma başlatabilirsin", () => { tab = Tab.Research; scrollPos = Vector2.zero; });
            Add(g.CountBuildings(BuildingType.Barracks) > 0 && g.ArmySize < g.ArmyCapacity, "Ordunda yer var: asker eğit", () => { tab = Tab.Barracks; scrollPos = Vector2.zero; });
            return l;
        }

        private bool LiveBadge() { foreach (var r in ReadyList()) if (r.Claim && r.Text != "Giriş ödülün hazır" && r.Text != "Görev ödülün hazır" && r.Text != "Ücretsiz çark hazır") return true; return false; }

        // ---------- Pencere ----------
        private void DrawLive(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "MACERA");
            float tw = (r.width - 28f - (LivePages.Length - 1) * 5f) / LivePages.Length;
            for (int i = 0; i < LivePages.Length; i++)
                if (SelBtn(new Rect(r.x + 14f + i * (tw + 5f), r.y + 30f, tw, 38f), Fit(LivePages[i], 15, tw - 12f, GUI.skin.button), livePage == i)) OpenLive(i);
            var a = new Rect(r.x + 14f, r.y + 76f, r.width - 28f, r.height - 88f);
            switch (livePage)
            {
                case PageMap: DrawMap(a); break;
                case PageSeason: DrawSeason(a); break;
                case PageAch: DrawAchievements(a); break;
                case PageBook: DrawBook(a); break;
                case PagePlayers: DrawPlayers(a); break;
                default: DrawToday(a); break;
            }
        }

        // ---------- Bugün ----------
        private static readonly string[] Letters =
        {
            "Komşu köyün lideri sana meydan okudu. Kabul edersen kupan iki katına oynar.",
            "Lonca üyen yazdı: \"Dün gece iki kulem yandı, sen olmasan köy düşerdi.\"",
            "Haberci: \"Kuzeyde sis inceliyor. Keşif ekibi için iyi bir gün.\"",
            "Köy demircisi: \"Koçbaşının ucunu yeniledim. Kapılar düşünsün.\"",
            "İmzasız mektup: \"Kül Beyi'nin kalesinde geceleri iki gölge yürüyor.\"",
            "Çocuklar meydanda senin son zaferini oynuyor. Rolün için kura çekmişler.",
            "Çiftçiler: \"Depolar doldukça goblinler yaklaşıyor. Harca ya da yükselt.\"",
            "Eski bir savaşçı: \"Donmuş düşmana şimşek düşerse taş gibi kırılır.\"",
            "Keşiften dönen bir asker: \"Yol uzundu, iki arkadaşımı sisin içinde bıraktım.\"",
        };

        private void DrawToday(Rect a)
        {
            float half = (a.width - 10f) * 0.5f;
            var er = new Rect(a.x, a.y, a.width, 62f);
            bool ev = Calendar.EventOf(DayIndex) != DayEvent.None;
            CardBox(er, ev ? new Color(0.45f, 0.28f, 0.08f, 0.95f) : CardBg, ev ? GoldLine : CardLine);
            GUI.Label(new Rect(er.x + 14f, er.y + 6f, er.width - 28f, 52f), "<size=16><b>" + (ev ? EventName(DayIndex) : "Etkinlik") + "</b></size>\n<size=13>" + EventText(DayIndex) + "</size>", LiveWrap);

            // sol: hazır olanlar; sağ: mektuplar
            float y = a.y + 72f, hh = a.yMax - y;
            GUI.Label(new Rect(a.x, y, half, 24f), "<size=15><b><color=#ffd560>SENİN İÇİN HAZIR</color></b></size>");
            var ready = ReadyList();
            var view0 = new Rect(a.x, y + 26f, half, hh - 26f);
            DragScroll(view0, ref liveScroll);
            liveScroll = GUI.BeginScrollView(view0, liveScroll, new Rect(0, 0, half - 22f, ready.Count * 48f));
            Action go = null;
            for (int i = 0; i < ready.Count; i++)
            {
                var row = new Rect(0f, i * 48f, half - 24f, 43f);
                CardBox(row, ready[i].Claim ? DoneBg : CardBg, ready[i].Claim ? GoldLine : CardLine);
                GUI.Label(new Rect(row.x + 10f, row.y + 2f, row.width - 112f, 39f), "<size=13>" + ready[i].Text + "</size>", new GUIStyle(LiveWrap) { alignment = TextAnchor.MiddleLeft });
                if (GUI.Button(new Rect(row.xMax - 96f, row.y + 6f, 90f, 31f), "<size=13>" + (ready[i].Claim ? "AL" : "GİT") + "</size>", ready[i].Claim ? UiTheme.BtnGreen : GUI.skin.button)) go = ready[i].Go;
            }
            GUI.EndScrollView();
            if (ready.Count == 0) GUI.Label(view0, "<size=13>Her şey yolunda. Birazdan yeni işler biter.</size>", LiveWrap);
            if (go != null) { go(); dirty = true; return; }

            float x = a.x + half + 10f;
            GUI.Label(new Rect(x, y, half, 24f), "<size=15><b><color=#ffd560>MEKTUPLAR</color></b></size>");
            for (int i = 0; i < 3; i++)
            {
                var lr = new Rect(x, y + 26f + i * 66f, half, 60f);
                GUI.Box(lr, "", UiTheme.Parchment);
                int li = (DayIndex * 3 + i) % Letters.Length;
                GUI.Label(new Rect(lr.x + 12f, lr.y + 8f, half - 24f - (li == 0 ? 96f : 0f), 48f), "<size=13>" + Letters[li] + "</size>", new GUIStyle(LiveWrap) { normal = { textColor = new Color(0.25f, 0.15f, 0.07f) } });
                if (li == 0 && GUI.Button(new Rect(lr.xMax - 98f, lr.y + 14f, 86f, 32f), "<size=13>KABUL ET</size>", UiTheme.BtnRed)) OpenSpecial();
            }
        }

        // ---------- Sisli harita ----------
        private static Vector2 MapAt(int i)
        {
            int row = i / 6, col = row == 0 ? i % 6 : 5 - i % 6;
            return new Vector2(0.09f + col * 0.164f, (row == 0 ? 0.27f : 0.73f) + (i % 2 == 0 ? -0.07f : 0.07f));
        }

        private void DrawMap(Rect a)
        {
            var L = g.Live;
            float mh = a.height - 150f;
            var m = new Rect(a.x, a.y, a.width, mh);
            if (team != null) { DrawTeam(m, new Rect(a.x, m.yMax + 8f, a.width, a.yMax - m.yMax - 8f)); return; }
            GUI.Box(m, "", UiTheme.Parchment);
            Vector2 P(int i) { var v = MapAt(i); return new Vector2(m.x + v.x * m.width, m.y + v.y * m.height); }
            for (int i = 0; i + 1 < Live.Regions.Length; i++) // noktalı yol
                for (int k = 1; k < 9; k++) { var q = Vector2.Lerp(P(i), P(i + 1), k / 9f); UiTheme.Dot(new Rect(q.x - 2.5f, q.y - 2.5f, 5f, 5f), i < L.MapDone ? new Color(0.5f, 0.25f, 0.08f) : new Color(0.55f, 0.45f, 0.35f, 0.5f)); }
            for (int i = 0; i < Live.Regions.Length; i++)
            {
                var c = P(i); var rg = Live.Regions[i];
                bool done = i < L.MapDone, now = i == L.MapDone;
                if (!done) // sis: yavaş kayan bulut
                {
                    var old = GUI.color; float s = 130f + (i * 37 % 30), dx = Mathf.Sin(Time.unscaledTime * 0.3f + i * 1.7f) * 12f;
                    GUI.color = new Color(0.93f, 0.95f, 1f, (now ? 0.55f : 0.9f) * old.a);
                    GUI.DrawTexture(new Rect(c.x - s * 0.5f + dx, c.y - s * 0.4f, s, s * 0.8f), FxKit.Smoke, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
                bool conquered = rg.Place >= 0 && L["place:" + rg.Place] > 0;
                var d = new Rect(c.x - 23f, c.y - 23f, 46f, 46f);
                float pulse = now ? 3f + 2f * Mathf.Sin(Time.unscaledTime * 4f) : 0f;
                if (now) UiTheme.Dot(new Rect(d.x - 3f - pulse, d.y - 3f - pulse, 52f + pulse * 2f, 52f + pulse * 2f), new Color(1f, 0.85f, 0.35f, 0.7f));
                if (mapSel == i) UiTheme.Dot(new Rect(d.x - 4f, d.y - 4f, 54f, 54f), Color.white);
                UiTheme.Dot(d, !done ? now ? new Color(0.85f, 0.6f, 0.2f) : new Color(0.55f, 0.58f, 0.65f) : rg.Place < 0 || conquered ? new Color(0.25f, 0.55f, 0.28f) : new Color(0.75f, 0.2f, 0.15f));
                if (done && rg.Place >= 0 && !conquered) GUI.DrawTexture(new Rect(d.x + 9f, d.y + 9f, 28f, 28f), UiTheme.IconTex(UiTheme.Icon.Swords), ScaleMode.ScaleToFit, true);
                else GUI.Label(d, "<size=18><b>" + (done ? (i + 1).ToString() : "?") + "</b></size>", UiTheme.Center);
                if (done || now) GUI.Label(new Rect(c.x - 72f, c.y + 22f, 144f, 22f), "<size=12><b><color=#3a2208>" + (done ? rg.Name : "Bilinmeyen bölge") + "</color></b></size>", UiTheme.Center);
                if (GUI.Button(new Rect(d.x - 10f, d.y - 10f, 66f, 66f), GUIContent.none, GUIStyle.none)) mapSel = i;
            }
            // ayrıntı
            int sel = mapSel >= 0 ? mapSel : Mathf.Min(L.MapDone, Live.Regions.Length - 1);
            var reg = Live.Regions[sel];
            var b = new Rect(a.x, m.yMax + 8f, a.width, a.yMax - m.yMax - 8f);
            CardBox(b, CardBg, GoldLine);
            string head, body; Rect btn = new Rect(b.xMax - 196f, b.center.y - 26f, 182f, 52f);
            if (sel < L.MapDone)
            {
                head = reg.Name; body = reg.Story;
                if (reg.Place >= 0)
                {
                    bool won = L["place:" + reg.Place] > 0;
                    body += "\n<color=#ffd560>" + Live.PlaceRules[reg.Place] + "</color>\nÖdül: " + PrizeText(SpecialBattles.PlacePrizes[reg.Place]);
                    if (won) GUI.Label(btn, "<size=15><b><color=#8fe07a>FETHEDİLDİ</color></b></size>", UiTheme.Center);
                    else if (GUI.Button(btn, "<size=17>SALDIR</size>", UiTheme.BtnRed)) { StartSpecial(SpecialKind.Place, reg.Place); return; }
                }
                else if (reg.Prize.HasValue || reg.LootPct > 0) body += "\nBulunan: " + (reg.Prize.HasValue ? DiamondShop.PrizeName(reg.Prize.Value) : "deponun %" + reg.LootPct + " kadarı kaynak");
            }
            else if (sel == L.MapDone)
            {
                head = "Bilinmeyen bölge";
                int lv = Live.RegionLevel(sel);
                int away = 0; for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) away += L.AwayOf((SoldierType)i);
                body = "Sisin ardında ne var? Askerlerin gider, dönenler anlatır.\nYolculuk: " + Dur(reg.Seconds) + "\n" + (L.ExploreLeft > 0 ? "Yoldaki asker: " + away : "Gereken asker: en az " + Live.ExploreMin(sel)) + "\n<color=#ffb0a0>Yolda ölecek asker: %" + Live.ExploreLossPct(sel) + "</color>";
                if (L.ExploreLeft > 0)
                {
                    GUI.Label(new Rect(btn.x, btn.y - 6f, btn.width, 24f), "<size=13>Ekip yolda: " + Dur(L.ExploreLeft) + "</size>", UiTheme.Center);
                    UiTheme.Bar(new Rect(btn.x, btn.y + 22f, btn.width, 16f), 1f - (float)L.ExploreLeft / reg.Seconds, new Color(0.95f, 0.75f, 0.25f));
                }
                else if (g.Level < lv) GUI.Label(btn, "<size=14>Sv " + ProgressionRules.At(lv) + " açılır</size>", UiTheme.Center);
                else if (GUI.Button(btn, "<size=17>KEŞFET</size>", UiTheme.BtnGreen)) { team = Live.SuggestTeam(g, Live.ExploreMin(sel)); }
            }
            else { head = "Sisli bölge"; body = "Önce önceki bölgeyi keşfet."; }
            GUI.Label(new Rect(b.x + 16f, b.y + 10f, b.width - 236f, b.height - 16f), "<size=17><b>" + head + "</b></size>\n<size=13>" + body + "</size>", LiveWrap);
        }

        // ---------- Keşif ekibi (approved #181): hangi askerden kaç tane gidecek ----------
        private Dictionary<SoldierType, int> team;

        private void DrawTeam(Rect m, Rect b)
        {
            int region = g.Live.MapDone, min = Live.ExploreMin(region), sum = 0;
            foreach (var kv in team) sum += kv.Value;
            CardBox(m, CardBg, CardLine);
            GUI.Label(new Rect(m.x + 14f, m.y + 8f, m.width - 400f, 28f), "<size=16><b>Keşfe kimler gitsin?</b></size>");
            if (GUI.Button(new Rect(m.xMax - 378f, m.y + 6f, 118f, 32f), "<size=13>En az sayı</size>")) team = Live.SuggestTeam(g, min);
            if (GUI.Button(new Rect(m.xMax - 254f, m.y + 6f, 118f, 32f), "<size=13>Hepsi</size>")) team = Live.SuggestTeam(g, int.MaxValue);
            if (GUI.Button(new Rect(m.xMax - 130f, m.y + 6f, 118f, 32f), "<size=13>Temizle</size>")) team.Clear();
            float cw = (m.width - 28f - 7f * 6f) / 8f, ch = (m.height - 56f - 6f) * 0.5f; int k = 0;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
            {
                var t = (SoldierType)i; int have = g.Inventory.Get(t); if (have <= 0) continue;
                team.TryGetValue(t, out int n);
                var r = new Rect(m.x + 14f + k % 8 * (cw + 6f), m.y + 46f + k / 8 * (ch + 6f), cw, ch); k++;
                CardBox(r, n > 0 ? DoneBg : new Color(0.23f, 0.15f, 0.08f, 0.95f), n > 0 ? GoldLine : CardLine);
                float ps = Mathf.Min(cw - 16f, ch - 84f);
                var pv = PreviewIcons.Soldier(t, g.SoldierLevel(t));
                if (pv != null && ps > 10f) GUI.DrawTexture(new Rect(r.center.x - ps * 0.5f, r.y + 4f, ps, ps), pv, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(r.x + 2f, r.yMax - 80f, cw - 4f, 20f), Fit(ContentCatalog.Soldier(t).Name, 12, cw - 6f, UiTheme.Center), UiTheme.Center);
                GUI.Label(new Rect(r.x, r.yMax - 61f, cw, 22f), "<size=14><b>" + n + " / " + have + "</b></size>", UiTheme.Center);
                int step = have >= 100 ? 10 : have >= 20 ? 5 : 1; float bw = (cw - 14f) * 0.5f;
                if (GUI.Button(new Rect(r.x + 5f, r.yMax - 37f, bw, 32f), "<size=14>-" + step + "</size>")) team[t] = Mathf.Max(0, n - step);
                if (GUI.Button(new Rect(r.x + 9f + bw, r.yMax - 37f, bw, 32f), "<size=14>+" + step + "</size>")) team[t] = Mathf.Min(have, n + step);
            }
            if (k == 0) GUI.Label(m, "<size=15>Hazır askerin yok. Önce kışlada asker eğit.</size>", UiTheme.Center);

            CardBox(b, CardBg, GoldLine);
            int pct = Live.ExploreLossPct(region), dead = sum * pct / 100;
            GUI.Label(new Rect(b.x + 16f, b.y + 10f, 400f, 28f), "<size=17><b>Giden asker: <color=" + (sum >= min ? "#8fe07a" : "#ff9a8a") + ">" + sum + "</color> / en az " + min + "</b></size>");
            GUI.Label(new Rect(b.x + 16f, b.y + 38f, 460f, 48f), "<size=13>Yolda ölecek asker: <color=#ff9a8a><b>" + dead + "</b></color> (%" + pct + ")\nGeri dönecek asker: <b>" + (sum - dead) + "</b>   Yolculuk: " + Dur(Live.Regions[region].Seconds) + "</size>", LiveWrap);
            var cost = Live.ExploreCost(g, region); bool pay = true; float cx = b.x + 16f;
            GUI.Label(new Rect(cx, b.y + 92f, 90f, 28f), "<size=14>Yol bedeli</size>"); cx += 94f;
            for (int i = 0; i < 4; i++)
            {
                int need = cost.Get((ResourceType)i); if (need <= 0) continue;
                bool ok = g.Wallet.Get((ResourceType)i) >= need; pay &= ok;
                GUI.DrawTexture(new Rect(cx, b.y + 92f, 26f, 26f), UiTheme.ResIcon(i));
                GUI.Label(new Rect(cx + 30f, b.y + 94f, 90f, 24f), "<size=14><color=" + (ok ? "#ffffff" : "#ff9a8a") + ">" + Short(need) + "</color></size>"); cx += 116f;
            }
            if (GUI.Button(new Rect(b.xMax - 320f, b.center.y - 26f, 120f, 52f), "<size=15>Vazgeç</size>")) { team = null; return; }
            if (!GUI.Button(new Rect(b.xMax - 192f, b.center.y - 26f, 178f, 52f), "<size=17>GÖNDER</size>", sum >= min && pay ? UiTheme.BtnGreen : GUI.skin.button)) return;
            if (!g.Live.TryExplore(g, team, out var err)) { Notice(err); return; }
            var line = new System.Text.StringBuilder("explore");
            foreach (var kv in team) if (kv.Value > 0) line.Append(' ').Append((int)kv.Key).Append(' ').Append(kv.Value);
            team = null; Did(line.ToString(), "Keşif ekibi yola çıktı");
        }

        // ---------- Sezon ----------
        private static readonly Color[] LeagueColors = { new Color(0.72f, 0.45f, 0.2f), new Color(0.75f, 0.78f, 0.84f), new Color(1f, 0.8f, 0.25f), new Color(0.45f, 0.85f, 0.8f), new Color(0.45f, 0.7f, 1f), new Color(0.92f, 0.26f, 0.30f) };

        private void DrawSeason(Rect a)
        {
            int l = Calendar.League(g.Trophies), n = Calendar.LeagueNames.Length;
            var c = new Rect(a.x, a.y, a.width, 118f);
            CardBox(c, CardBg, LeagueColors[l], 2.5f);
            UiTheme.Dot(new Rect(c.x + 18f, c.y + 16f, 86f, 86f), LeagueColors[l]);
            UiTheme.Dot(new Rect(c.x + 26f, c.y + 24f, 70f, 70f), new Color(0.12f, 0.1f, 0.14f, 0.55f));
            GUI.DrawTexture(new Rect(c.x + 38f, c.y + 36f, 46f, 46f), FxKit.Star5, ScaleMode.ScaleToFit, true);
            bool top = l == n - 1; int from = Calendar.LeagueTrophies[l], to = top ? from : Calendar.LeagueTrophies[l + 1];
            GUI.Label(new Rect(c.x + 122f, c.y + 10f, 380f, 30f), "<size=20><b>" + Calendar.LeagueNames[l] + "</b></size>   <size=14>Kupa " + g.Trophies + "</size>");
            UiTheme.Bar(new Rect(c.x + 122f, c.y + 46f, 360f, 18f), top ? 1f : (g.Trophies - from) / (float)(to - from), LeagueColors[l]);
            GUI.Label(new Rect(c.x + 122f, c.y + 68f, 400f, 44f), "<size=13>" + (top ? "En üst ligdesin" : "Sonraki lig: " + Calendar.LeagueNames[l + 1] + " (" + to + ")") + "\nSezon sonu ödülü: " + Calendar.LeagueDiamonds[l] + " elmas</size>", LiveWrap);
            GUI.Label(new Rect(c.xMax - 330f, c.y + 10f, 316f, 100f), "<size=15><b>Sezonun bitmesine kalan gün: " + Calendar.SeasonDaysLeft(DayIndex) + "</b></size>\n<size=13>Sezon bitince 500 üstü kupanın yarısı silinir, ödül yolu yenilenir ve köyün mevsimi değişir.</size>", LiveWrap);

            float y = c.yMax + 12f;
            int pts = g.Live.PathPoints, got = g.Live.PathClaimed;
            GUI.Label(new Rect(a.x, y, a.width, 26f), "<size=15><b><color=#ffd560>ÜCRETSİZ SEZON YOLU</color></b></size>   <size=13>Puanın: " + pts + " / " + Live.PathPrizes.Length * Live.PathStep + "</size>");
            UiTheme.Bar(new Rect(a.x, y + 28f, a.width, 14f), pts / (float)(Live.PathPrizes.Length * Live.PathStep), new Color(0.95f, 0.75f, 0.25f));
            float cw = (a.width - 4f * 8f) / 5f, ch = Mathf.Min(112f, (a.yMax - y - 84f) * 0.5f - 8f);
            for (int i = 0; i < Live.PathPrizes.Length; i++)
            {
                var r = new Rect(a.x + i % 5 * (cw + 8f), y + 50f + i / 5 * (ch + 8f), cw, ch);
                bool done = i < got, ready = i == got && g.Live.PathReady;
                CardBox(r, done ? DoneBg : ready ? new Color(0.55f, 0.36f, 0.1f, 0.97f) : CardBg, ready ? GoldLine : CardLine, ready ? 3f : 1.5f);
                GUI.Label(new Rect(r.x + 8f, r.y + 4f, 80f, 20f), "<size=12>" + (i + 1) * Live.PathStep + " puan</size>");
                PrizeIcon(new Rect(r.xMax - 48f, r.y + 8f, 36f, 36f), Live.PathPrizes[i]);
                GUI.Label(new Rect(r.x + 4f, r.y + 46f, cw - 8f, 22f), "<size=12>" + DiamondShop.PrizeName(Live.PathPrizes[i]) + "</size>", UiTheme.Center);
                if (done) GUI.Label(new Rect(r.x, r.yMax - 30f, cw, 24f), "<size=12><color=#8fe07a><b>ALINDI</b></color></size>", UiTheme.Center);
                else if (ready && GUI.Button(new Rect(r.x + 20f, r.yMax - 36f, cw - 40f, 30f), "<b>AL</b>", UiTheme.BtnGreen)) { if (g.Live.TryClaimPath(g, out var p, out var err)) Did("path", DiamondShop.PrizeName(p) + " kazandın"); else Notice(err); }
            }
            GUI.Label(new Rect(a.x, a.yMax - 26f, a.width, 24f), "<size=12><color=#c8d4e8>Puan: günlük görev +" + Live.PathDaily + ", haftalık görev +" + Live.PathWeekly + ", zafer +" + Live.PathWin + ", özel savaş zaferi +" + Live.PathSpecial + "</color></size>", LiveWrap);
        }

        // ---------- Başarımlar ve sırlar ----------
        private void DrawAchievements(Rect a)
        {
            DragScroll(a, ref liveScroll);
            float rw = a.width - 22f, y = 0f;
            liveScroll = GUI.BeginScrollView(a, liveScroll, new Rect(0, 0, rw, Live.Achievements.Length * 64f + 40f + Live.Secrets.Length * 52f));
            int claim = -1, wear = -1;
            for (int i = 0; i < Live.Achievements.Length; i++, y += 64f)
            {
                var d = Live.Achievements[i]; int t = g.Live.AchTier(d), val = d.Value(g), goal = d.Tiers[Mathf.Min(2, t)]; bool ready = Live.AchReady(g, d);
                var r = new Rect(0f, y, rw - 4f, 58f);
                CardBox(r, t >= 3 ? DoneBg : CardBg, ready ? GoldLine : CardLine, ready ? 3f : 1.5f);
                for (int s = 0; s < 3; s++) { var old = GUI.color; GUI.color = s < t ? new Color(1f, 0.82f, 0.25f, old.a) : new Color(0.57f, 0.36f, 0.21f, old.a); GUI.DrawTexture(new Rect(r.x + 10f + s * 26f, r.y + 16f, 26f, 26f), FxKit.Star5, ScaleMode.ScaleToFit, true); GUI.color = old; }
                GUI.Label(new Rect(r.x + 98f, r.y + 5f, rw - 290f, 24f), "<size=15><b>" + d.Name + "</b></size>   <size=12><color=#c8d4e8>" + d.Text + "</color></size>");
                UiTheme.Bar(new Rect(r.x + 98f, r.y + 33f, 300f, 14f), Mathf.Clamp01(val / (float)goal), t >= 3 ? new Color(0.5f, 0.9f, 0.4f) : new Color(0.95f, 0.75f, 0.25f));
                GUI.Label(new Rect(r.x + 406f, r.y + 28f, 130f, 24f), "<size=12>" + val + " / " + goal + "</size>");
                var b = new Rect(r.xMax - 170f, r.y + 10f, 160f, 38f);
                if (t < 3) { GUI.enabled = ready; if (GUI.Button(b, "<size=13>" + (ready ? "AL  " : "Ödül: ") + Live.TierDiamonds[t] + " elmas</size>", ready ? UiTheme.BtnGreen : GUI.skin.button)) claim = i; GUI.enabled = true; }
                else { bool on = g.Live["title"] == i + 1; if (GUI.Button(b, "<size=13>" + (on ? "Unvanı çıkar" : "Unvanı tak") + "</size>", on ? UiTheme.BtnOn : GUI.skin.button)) wear = on ? 0 : i + 1; }
            }
            GUI.Label(new Rect(4f, y + 8f, rw, 26f), "<size=15><b><color=#ffd560>GİZLİ BONUSLAR</color></b></size>"); y += 38f;
            foreach (var s in Live.Secrets)
            {
                bool f = s.Found(g);
                CardBox(new Rect(0f, y, rw - 4f, 46f), f ? DoneBg : CardBg, CardLine);
                GUI.Label(new Rect(14f, y + 4f, rw - 30f, 40f), f ? "<size=14><b>" + s.Name + "</b>   " + s.Effect + "</size>" : "<size=14><b>???</b></size>   <size=13><color=#c8d4e8>" + s.Hint + "</color></size>", new GUIStyle(LiveWrap) { alignment = TextAnchor.MiddleLeft });
                y += 52f;
            }
            GUI.EndScrollView();
            if (claim >= 0) { int dm = Live.TierDiamonds[g.Live.AchTier(Live.Achievements[claim])]; if (g.Live.TryClaimAch(g, claim, out var err)) Did("ach " + claim, dm + " elmas kazandın"); else Notice(err); }
            if (wear >= 0) { if (g.Live.TrySetTitle(wear, out var err)) Did("title " + wear, wear == 0 ? "Unvan çıkarıldı" : "Yeni unvanın: " + g.Live.Title); else Notice(err); }
        }

        // ---------- Ansiklopedi ----------
        private void DrawBook(Rect a)
        {
            int count = g.Live.BookCount(g);
            GUI.Label(new Rect(a.x, a.y, a.width - 260f, 28f), "<size=15><b>Ansiklopedi: " + count + " / " + Live.BookTotal + "</b></size>   <size=12><color=#c8d4e8>Karşılaştıkların açılır, görmediklerin siluet kalır</color></size>");
            if (g.Live["book"] == 0)
            {
                bool ok = count >= Live.BookTotal; GUI.enabled = ok;
                if (GUI.Button(new Rect(a.xMax - 220f, a.y - 2f, 220f, 32f), "<size=13>" + (ok ? "AL  " : "Tamamlama ödülü: ") + Live.BookDiamonds + " elmas</size>", ok ? UiTheme.BtnGreen : GUI.skin.button)) { if (g.Live.TryClaimBook(g, out var err)) Did("book", Live.BookDiamonds + " elmas kazandın"); else Notice(err); }
                GUI.enabled = true;
            }
            float cw = (a.width - 7f * 6f) / 8f, ch = (a.height - 32f - 96f) / 4f - 6f;
            for (int i = 0; i < Live.BookTotal; i++)
            {
                var r = new Rect(a.x + i % 8 * (cw + 6f), a.y + 34f + i / 8 * (ch + 6f), cw, ch);
                BookEntry(i, out string name, out _, out bool seen);
                CardBox(r, seen ? new Color(0.47f, 0.29f, 0.17f, 0.95f) : new Color(0.23f, 0.15f, 0.08f, 0.95f), bookSel == i ? GoldLine : CardLine, bookSel == i ? 3f : 1.2f);
                var ir = new Rect(r.center.x - (ch - 26f) * 0.5f, r.y + 4f, ch - 26f, ch - 26f);
                var tex = i < 16 ? PreviewIcons.Soldier((SoldierType)i, 1) : i >= 23 && i < 31 ? PreviewIcons.Trap((TrapType)(i - 22)) : null;
                var old = GUI.color;
                if (!seen) GUI.color = new Color(0f, 0f, 0f, 0.85f * old.a);
                if (tex != null) GUI.DrawTexture(ir, tex, ScaleMode.ScaleToFit, true);
                else if (i >= 16 && i < 23) UiTheme.Dot(ir, seen ? VillageArt.ElementColor((TowerElement)(i - 15)) : Color.black);
                else if (i == 31) GUI.DrawTexture(ir, FxKit.Star5, ScaleMode.ScaleToFit, true);
                GUI.color = old;
                GUI.Label(new Rect(r.x + 2f, r.yMax - 22f, cw - 4f, 20f), Fit(seen ? name : "???", 12, cw - 6f, UiTheme.Center), UiTheme.Center);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) bookSel = i;
            }
            BookEntry(bookSel, out string n, out string text, out bool s2);
            var b = new Rect(a.x, a.yMax - 90f, a.width, 90f);
            CardBox(b, CardBg, GoldLine);
            GUI.Label(new Rect(b.x + 14f, b.y + 8f, b.width - 28f, 78f), "<size=16><b>" + (s2 ? n : "???") + "</b></size>\n<size=13>" + (s2 ? text : "Bunu henüz görmedin. Saldırılarda karşına çıkabilir.") + "</size>", LiveWrap);
        }

        /// <summary>Kayıt sırası: 16 asker, 7 element, 8 tuzak, 1 element uyumu.</summary>
        private void BookEntry(int i, out string name, out string text, out bool seen)
        {
            if (i < 16)
            {
                var t = (SoldierType)i; var d = ContentCatalog.Soldier(t);
                name = d.Name; seen = g.SoldierUnlocked(t);
                text = "Can " + d.Hp + "   Hasar " + d.Attack + "   Yer " + GameRules.Housing(t) + "   " + AtkSpeed(d.IntervalTicks) + "\n" + SoldierHint(t);
            }
            else if (i < 23) { var e = (TowerElement)(i - 15); name = ContentCatalog.ElementName(e); text = ContentCatalog.ElementEffect(e); seen = g.Live["se" + (i - 15)] > 0; }
            else if (i < 31) { var t = TrapCatalog.Get((TrapType)(i - 22)); name = t.Name; text = t.Desc; seen = g.Live["st" + (i - 22)] > 0; }
            else { name = "Kırılgan"; text = "Buz ve Şimşek birlikte: donmuş askere şimşek 2 kat vurur. Kendi savunmanda iki kuleyi yan yana kur."; seen = g.Live["combo"] > 0; }
        }

        // ---------- Köy girişindeki bayrak ve mevsim zemini ----------
        private static readonly Color[] SeasonGround = { new Color(0.46f, 0.78f, 0.42f), new Color(0.50f, 0.74f, 0.32f), new Color(0.70f, 0.60f, 0.32f), new Color(0.80f, 0.87f, 0.90f) };

        /// <summary>Çim karosunun rengi sezonun mevsimine döner (sezon bitince köy değişir).</summary>
        private Color GroundTint(Color c) => sim != null ? c : Color.Lerp(c, SeasonGround[Calendar.Season(DayIndex) % 4], 0.4f);

        private void BuildFlag()
        {
            if (sim != null) return;
            // girişin yanında bayrak direği
            int ex = 0; for (int x = 0; x < layout.Size; x++) if (layout.IsEntrance(new GridPos(x, 0))) { ex = x; break; }
            var grp = VillageArt.Group(viewRoot, "flag", new Vector3(ex + (ex > 1 ? -1f : 1f), 0f, -0.62f));
            VillageArt.Part(grp, VillageArt.Shape.Cyl, new Vector3(0f, 0.75f, 0f), new Vector3(0.05f, 1.5f, 0.05f), VillageArt.WoodDark);
            VillageArt.Part(grp, VillageArt.Shape.Ball, new Vector3(0f, 1.52f, 0f), Vector3.one * 0.1f, VillageArt.GoldC);
            var cloth = VillageArt.Group(grp, "cloth", new Vector3(0.02f, 1.25f, 0f));
            VillageArt.Part(cloth, VillageArt.Shape.Box, new Vector3(0.32f, 0f, 0f), new Vector3(0.6f, 0.4f, 0.025f), new Color(0.85f, 0.18f, 0.14f));
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); // arma: iki yüzde de görünen düz resim
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(cloth, false); q.transform.localPosition = new Vector3(0.32f, 0f, -0.02f); q.transform.localScale = new Vector3(0.3f, 0.3f, 1f);
            var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = FxKit.Mat(UiTheme.IconTex(UiTheme.Icon.Swords), false); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            VillageArt.Animate(cloth.gameObject, ArtMotion.Kind.Sway, 2f, 6f);
        }
    }
}
