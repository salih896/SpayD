using System.Collections.Generic;
using System.Text;
using UnityEngine;
using GameCore.Progression;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;

namespace GameClient
{
    /// <summary>
    /// LONCA penceresi (approved #182, yeni tema 13.12.2026): solda sancak + arma + bölümler, sağda seçili bölüm (koyu kızıl kadife, altın çerçeve).
    /// Kurallar Core'daki Guild ve GameState'te.
    /// </summary>
    public sealed partial class VillageBootstrap
    {
        private static readonly string[] GuildTabs = { "Lonca", "Üyeler", "Bağış", "Lonca Askeri", "Savaş", "Mağaza" };
        private static readonly Color GuildCard = new Color(0.44f, 0.17f, 0.20f, 0.96f), GuildLine = new Color(0.80f, 0.60f, 0.28f), GuildCloth = new Color(0.64f, 0.12f, 0.16f, 0.98f), GuildDeep = new Color(0.29f, 0.11f, 0.15f, 0.97f);
        private static readonly ResourceType[] GuildRes = { ResourceType.Wood, ResourceType.Stone, ResourceType.Gold, ResourceType.Iron };
        private string guildNameInput;
        private int guildTab, guildAmt, guildScroll;
        private bool guildLeaveAsk;
        private List<GuildListing> guildList; private int guildListDay = -1;
        private static readonly Dictionary<int, Texture2D> crests = new Dictionary<int, Texture2D>();

        private void GBox(Rect r, bool on = false) { RD(r, on ? new Color(0.42f, 0.24f, 0.07f, 0.96f) : GuildCard, 0f, 12f); RD(r, on ? GoldLine : GuildLine, on ? 2.5f : 1.5f, 12f); }
        private bool GBtn(Rect r, string text, GUIStyle st) { uiRects.Add(r); return GUI.Button(Pressed(r), text, st); }

        private void DrawGuild(float w, float h)
        {
            var r = ModalRect(w, h);
            var gu = g.MyGuild;
            Modal(r, "LONCA");
            RD(new Rect(r.x + 8f, r.y + 8f, r.width - 16f, r.height - 16f), GuildDeep, 0f, 14f);
            RD(new Rect(r.x + 8f, r.y + 8f, r.width - 16f, r.height - 16f), GuildLine, 2f, 14f);
            if (gu == null) { DrawGuildBrowse(r, r.x + 24f, r.y + 34f, r.width - 48f); return; }

            // sol: sancak
            var b = new Rect(r.x + 20f, r.y + 14f, 190f, r.height - 30f);
            RD(b, GuildCloth, 0f, 8f); RD(b, GuildLine, 2f, 8f);
            RD(new Rect(b.x - 6f, b.y - 3f, b.width + 12f, 9f), GoldLine, 0f, 4f);
            GUI.DrawTexture(new Rect(b.center.x - 47f, b.y + 16f, 94f, 94f), Crest(gu.Seed), ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(b.x + 6f, b.y + 110f, b.width - 12f, 26f), Fit("<b><color=#ffe08a>" + gu.Name + "</color></b>", 19, b.width - 16f, UiTheme.Center), UiTheme.Center);
            GUI.Label(new Rect(b.x + 6f, b.y + 134f, b.width - 12f, 20f), "<size=13>Seviye " + gu.Level + "</size>", UiTheme.Center);
            float th = Mathf.Min(48f, (b.height - 168f) / GuildTabs.Length - 6f);
            for (int i = 0; i < GuildTabs.Length; i++)
            {
                var tr = new Rect(b.x + 12f, b.y + 160f + i * (th + 6f), b.width - 24f, th);
                bool mark = i == 4 && gu.WarActive && gu.WarAttacksLeft > 0;
                if (SelBtn(tr, "<size=15><b>" + GuildTabs[i] + (mark ? " !" : "") + "</b></size>", guildTab == i)) { guildTab = i; scrollPos = Vector2.zero; guildLeaveAsk = false; }
            }

            // sağ: içerik
            var a = new Rect(b.xMax + 16f, r.y + 34f, r.xMax - b.xMax - 36f, r.height - 52f);
            switch (guildTab)
            {
                case 1: DrawGuildMembers(a, gu); break;
                case 2: DrawGuildDonate(a, gu); break;
                case 3: DrawGuildHero(a, gu); break;
                case 4: DrawGuildWar(a, gu); break;
                case 5: DrawGuildShop(a, gu); break;
                default: DrawGuildInfo(a, gu); break;
            }
        }

        // ---------- Lonca (bilgiler, son olaylar, çıkış) ----------
        private void DrawGuildInfo(Rect a, Guild gu)
        {
            int lv = gu.Level, next = gu.NextLevelXp, prev = Guild.LevelXp[lv];
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width, 30f), "LONCA BİLGİLERİ");
            var bar = new Rect(a.x, a.y + 38f, a.width, 24f);
            UiTheme.Bar(bar, next < 0 ? 1f : Mathf.Clamp01((gu.Xp - prev) / (float)Mathf.Max(1, next - prev)), new Color(0.85f, 0.45f, 0.20f));
            GUI.Label(bar, "<size=13><b>" + (next < 0 ? "En üst seviye" : "Sv " + lv + "  →  Sv " + (lv + 1) + "     " + gu.Xp + " / " + next + " XP") + "</b></size>", UiTheme.Center);
            var lead = gu.Leader; int pct = Guild.ReturnPct[lv];
            string[] k = { "Lider", "Üye", "Lonca paran", "Hazine", "Lonca Askeri", "Savaşlar", "Geri alma oranı", "Senin katkın" };
            string[] v =
            {
                lead == null ? "-" : lead.IsPlayer ? "Sen" : lead.Name, gu.Members.Count + " / " + gu.Capacity, Short(gu.Coins), Short(gu.Treasury),
                Guild.HeroNames[gu.HeroClass] + " Sv " + gu.HeroLevel, gu.WarWins + " galibiyet, " + gu.WarLosses + " yenilgi",
                "%" + pct + (lv < Guild.MaxLevel ? "  <color=#9fe88a>(Sv " + (lv + 1) + ": %" + Guild.ReturnPct[lv + 1] + ")</color>" : ""), gu.Player == null ? "0" : gu.Player.Contribution + " XP"
            };
            float cw = (a.width - 3 * 10f) / 4f, y = a.y + 72f;
            for (int i = 0; i < 8; i++)
            {
                var c = new Rect(a.x + (i % 4) * (cw + 10f), y + (i / 4) * 66f, cw, 58f);
                GBox(c);
                GUI.Label(new Rect(c.x + 4f, c.y + 5f, cw - 8f, 18f), "<size=12><color=#e0b890>" + k[i] + "</color></size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 4f, c.y + 25f, cw - 8f, 26f), Fit("<b>" + v[i] + "</b>", 16, cw - 12f, UiTheme.Center), UiTheme.Center);
            }
            y += 136f;
            var nb = new Rect(a.x, y, a.width, a.yMax - y - 54f);
            GBox(nb);
            GUI.Label(new Rect(nb.x + 12f, nb.y + 6f, nb.width - 24f, 22f), "<size=14><b><color=#ffe08a>SON OLAYLAR</color></b></size>");
            var sb = new StringBuilder("<size=13>");
            int lines = Mathf.Max(1, (int)((nb.height - 36f) / 18f));
            for (int i = 0; i < gu.News.Count && i < lines; i++) sb.Append("• ").Append(gu.News[i]).Append('\n');
            if (gu.News.Count == 0) sb.Append("Henüz bir olay yok");
            GUI.Label(new Rect(nb.x + 12f, nb.y + 28f, nb.width - 24f, nb.height - 34f), sb.Append("</size>").ToString());
            // çıkış: iki dokunuş
            float by = a.yMax - 44f;
            if (!guildLeaveAsk)
            {
                if (GBtn(new Rect(a.xMax - 210f, by, 210f, 42f), "<size=15><b>Loncadan çık</b></size>", UiTheme.BtnRed)) guildLeaveAsk = true;
                GUI.Label(new Rect(a.x, by + 4f, a.width - 224f, 36f), "<size=12><color=#d8b8a0>Çevrimiçi sunucu gelene kadar diğer üyeler yapay oyunculardır.</color></size>");
                return;
            }
            GUI.Label(new Rect(a.x, by - 6f, a.width - 320f, 54f), "<size=12><color=#ffb070>" + (gu.IsLeader ? "Lider sensin: çıkarsan lonca başka bir üyeye kalır. " : "") + "Lonca paran sende kalır, savaş puanın loncada kalır. Emin misin?</color></size>");
            if (GBtn(new Rect(a.xMax - 310f, by, 150f, 42f), "<size=15><b>Evet, çık</b></size>", UiTheme.BtnRed))
            {
                guildLeaveAsk = false; string nm = gu.Name;
                if (g.TryLeaveGuild(out var err)) { Sync("gleave"); Toast("Loncadan çıktın: " + nm); guildTab = 0; scrollPos = Vector2.zero; LastSave(); } else Notice(err);
            }
            if (GBtn(new Rect(a.xMax - 150f, by, 150f, 42f), "<size=15><b>Vazgeç</b></size>", GUI.skin.button)) guildLeaveAsk = false;
        }

        // ---------- Üyeler ----------
        private void DrawGuildMembers(Rect a, Guild gu)
        {
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width, 30f), "ÜYELER  " + gu.Members.Count + " / " + gu.Capacity);
            var la = new Rect(a.x - 4f, a.y + 36f, a.width + 8f, a.height - 36f);
            DragScroll(la, ref scrollPos); GUILayout.BeginArea(la);
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            var lead = gu.Leader;
            var members = new List<GuildMember>(gu.Members);
            members.Sort((m, n) => n.Contribution.CompareTo(m.Contribution));
            float iw = a.width - 24f;
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var row = GUILayoutUtility.GetRect(iw, 38f, GUILayout.Height(38f));
                GBox(row, m.IsPlayer);
                UiTheme.Dot(new Rect(row.x + 8f, row.y + 7f, 24f, 24f), i == 0 ? new Color(1f, 0.82f, 0.3f) : i == 1 ? new Color(0.78f, 0.82f, 0.88f) : i == 2 ? new Color(0.82f, 0.55f, 0.32f) : new Color(0.36f, 0.20f, 0.18f));
                GUI.Label(new Rect(row.x + 8f, row.y + 7f, 24f, 24f), "<size=12><b>" + (i + 1) + "</b></size>", UiTheme.Center);
                GUI.Label(new Rect(row.x + 42f, row.y + 8f, row.width * 0.40f, 24f), Fit((m.IsPlayer ? "<color=#ffd560><b>Sen</b></color>" : m.Name) + (m == lead ? "  <color=#ffb84a>Lider</color>" : ""), 15, row.width * 0.40f, GUI.skin.label));
                GUI.Label(new Rect(row.x + row.width * 0.48f, row.y + 9f, 80f, 24f), "<size=13>Sv " + m.Level + "</size>");
                GUI.Label(new Rect(row.x + row.width * 0.60f, row.y + 9f, 120f, 24f), "<size=13><color=#e8c070>Kupa " + m.Trophies + "</color></size>");
                GUI.Label(new Rect(row.x + row.width * 0.77f, row.y + 9f, row.width * 0.23f, 24f), "<size=13>Katkı " + m.Contribution + "</size>");
                GUILayout.Space(5f);
            }
            if (members.Count < gu.Capacity) GUILayout.Label("<size=13><color=#d9bdb2>" + (gu.Capacity - members.Count) + " boş yer: 2 saatte bir yeni üye katılır</color></size>");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ---------- Miktar seçimi (bağış ve mağaza ortak) ----------
        private static readonly string[] GuildAmts = { "100", "%5", "%10", "%25" };
        private int GuildAmount(ResourceType t) => guildAmt == 0 ? 100 : Mathf.Max(1, (int)((long)g.CapacityOf(t) * (guildAmt == 1 ? 5 : guildAmt == 2 ? 10 : 25) / 100));

        private void DrawGuildAmounts(float x, float y)
        {
            GUI.Label(new Rect(x, y + 5f, 190f, 24f), "<size=13><color=#e0b890>Miktar (deponun yüzdesi):</color></size>");
            for (int i = 0; i < GuildAmts.Length; i++)
                if (SelBtn(new Rect(x + 190f + i * 72f, y, 66f, 32f), "<size=14>" + GuildAmts[i] + "</size>", guildAmt == i)) guildAmt = i;
        }

        private void DrawCoins(Rect a, Guild gu)
        {
            var p = new Rect(a.xMax - 190f, a.y, 190f, 28f);
            RD(p, new Color(0.10f, 0.05f, 0.03f, 0.95f), 0f, 12f); RD(p, GoldLine, 1.5f, 12f);
            UiTheme.Dot(new Rect(p.x + 5f, p.y + 4f, 20f, 20f), new Color(1f, 0.80f, 0.28f));
            UiTheme.Dot(new Rect(p.x + 9f, p.y + 8f, 12f, 12f), new Color(0.72f, 0.12f, 0.14f));
            GUI.Label(new Rect(p.x + 24f, p.y, p.width - 28f, p.height), Fit("<b>Lonca paran: <color=#ffd560>" + Short(gu.Coins) + "</color></b>", 14, p.width - 34f, UiTheme.Center), UiTheme.Center);
        }

        // ---------- Bağış ----------
        private void DrawGuildDonate(Rect a, Guild gu)
        {
            int lv = gu.Level, pct = Guild.ReturnPct[lv];
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width - 200f, 30f), "BAĞIŞ");
            DrawCoins(a, gu);
            GUI.Label(new Rect(a.x, a.y + 36f, a.width, 66f), "<size=14>Bağışladığın kaynak lonca deposuna girer, diğer üyeler alabilir. Sen de lonca parası kazanırsın.\n100 bağışla, aynı kaynaktan geri alacağın miktar: <b><color=#9fe88a>" + pct + "</color></b>"
                + (lv < Guild.MaxLevel ? "  (Sv " + (lv + 1) + ": " + Guild.ReturnPct[lv + 1] + ", Sv " + Guild.MaxLevel + ": " + Guild.ReturnPct[Guild.MaxLevel] + ")" : "") + "\nBağışın onda biri Lonca Askeri'ni geliştiren hazineye de yazılır.</size>");
            DrawGuildAmounts(a.x, a.y + 106f);
            float cw = (a.width - 3 * 12f) / 4f, ch = Mathf.Min(250f, a.yMax - a.y - 150f);
            for (int i = 0; i < 4; i++)
            {
                var t = GuildRes[i];
                var c = new Rect(a.x + i * (cw + 12f), a.y + 148f, cw, ch);
                GBox(c);
                bool open = ResourceRules.IsUnlocked(g.Config, t, g.Level);
                int amt = Mathf.Min(GuildAmount(t), g.Wallet.Get(t));
                GUI.DrawTexture(new Rect(c.center.x - 24f, c.y + 10f, 48f, 48f), UiTheme.ResIcon(i), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(c.x, c.y + 60f, cw, 24f), "<size=16><b>" + ResName(t) + "</b></size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 4f, c.y + 84f, cw - 8f, 20f), "<size=12><color=#e0b890>Değeri: " + Guild.ValueOf(t) + " lonca parası</color></size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 4f, c.y + 104f, cw - 8f, 20f), "<size=12>Sende: " + Short(g.Wallet.Get(t)) + "</size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 4f, c.y + 124f, cw - 8f, 20f), "<size=12>Lonca deposu: " + Short(gu.Stock[(int)t]) + "</size>", UiTheme.Center);
                if (open && amt > 0) GUI.Label(new Rect(c.x + 4f, c.yMax - 78f, cw - 8f, 22f), "<size=14><b><color=#ffd560>+" + Short(gu.CoinsFor(t, amt)) + " lonca parası</color></b></size>", UiTheme.Center);
                var bb = new Rect(c.x + 10f, c.yMax - 52f, cw - 20f, 42f);
                if (!open) { GUI.Label(bb, "<size=13><color=#d9bdb2>henüz açılmadı</color></size>", UiTheme.Center); continue; }
                if (!GBtn(bb, "<size=15><b>Bağışla " + Short(Mathf.Max(0, amt)) + "</b></size>", amt > 0 ? UiTheme.BtnGreen : GUI.skin.button)) continue;
                int coins = gu.Coins;
                if (amt <= 0) Notice("Bağışlayacak " + GameState.ResLow(t) + " yok");
                else if (g.TryDonate(t, amt, out var err)) { Sync("gdonate " + (int)t + " " + amt); Toast(amt + " " + GameState.ResLow(t) + " bağışlandı, +" + (gu.Coins - coins) + " lonca parası"); Sfx.Play(Sfx.Id.Reward, 0.6f, 0.1f); LastSave(); }
                else Notice(err);
            }
        }

        // ---------- Lonca Askeri ----------
        private void DrawGuildHero(Rect a, Guild gu)
        {
            int hl = gu.HeroLevel, cost = Guild.HeroUpgradeCost(hl), sl = gu.HeroSoldierLevel(g.Level), pct = gu.HeroPct(g.Level);
            var type = Guild.HeroBase[gu.HeroClass]; var d = ContentCatalog.Soldier(type); var mods = g.Research.Mods();
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width, 30f), "LONCA ASKERİ");
            // sol: karakter
            var l = new Rect(a.x, a.y + 38f, a.width * 0.40f, a.height - 38f);
            GBox(l, true);
            var pv = PreviewIcons.Hero(type, sl);
            float ps = Mathf.Min(l.width - 20f, l.height - 190f);
            if (pv != null) GUI.DrawTexture(new Rect(l.center.x - ps * 0.5f, l.y + 8f, ps, ps), pv, ScaleMode.ScaleToFit, true);
            float y = l.y + ps + 10f;
            GUI.Label(new Rect(l.x, y, l.width, 28f), "<size=19><b><color=#ffe08a>" + Guild.HeroNames[gu.HeroClass] + "</color>  Sv " + hl + "</b></size>", UiTheme.Center);
            GUI.Label(new Rect(l.x + 8f, y + 28f, l.width - 16f, 22f), "<size=14>Can <b>" + (int)((long)CombatMods.Apply(ContentCatalog.Scaled(d.Hp, sl), mods.SoldierHp) * pct / 100) + "</b>    Hasar <b>" + (int)((long)CombatMods.Apply(ContentCatalog.Scaled(d.Attack, sl), mods.SoldierDamage) * pct / 100) + "</b></size>", UiTheme.Center);
            int my = gu.HeroLevelFor(g.Level);
            GUI.Label(new Rect(l.x + 8f, y + 52f, l.width - 16f, 52f), my < hl ? "<size=12><color=#ffb070>Senin savaşlarında Sv " + my + " gücüyle gelir. Seviyen yükseldikçe artar.</color></size>" : "<size=12><color=#fff0d0>Her üye her savaşta bir kez gönderir. Ölse de sonraki savaşta hazırdır.</color></size>", UiTheme.Center);
            var ub = new Rect(l.x + 14f, l.yMax - 62f, l.width - 28f, 50f);
            uiRects.Add(ub);
            if (cost < 0) GUI.Label(ub, "<size=15><b>En üst seviye</b></size>", UiTheme.Center);
            else
            {
                bool can = gu.Treasury >= cost;
                if (can ? UpgradeButton(ub, "Geliştir → Sv " + (hl + 1) + "\n<size=12>Hazine " + Short(cost) + "</size>") : GUI.Button(ub, "<size=14>Geliştir → Sv " + (hl + 1) + "\nHazine " + Short(gu.Treasury) + " / " + Short(cost) + "</size>"))
                {
                    if (g.TryUpgradeGuildHero(out var err)) { Sync("ghero"); Toast("Lonca Askeri Sv " + gu.HeroLevel + " oldu"); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); LastSave(); } else Notice(err);
                }
            }
            // sağ: sınıflar
            float x = l.xMax + 14f, iw = a.xMax - x;
            GUI.Label(new Rect(x, a.y + 38f, iw, 40f), "<size=14>" + (gu.IsLeader ? gu.HeroPicked ? "Sınıfını sen belirlersin. Değiştirme bedeli: <color=#9fd0ff>" + Guild.HeroClassDiamonds + " elmas</color>" : "<color=#9fe88a>Lider sensin: sınıfını seç (ilk seçim ücretsiz).</color>" : "Sınıfı lonca lideri belirler: <color=#ffe08a>" + (gu.Leader == null ? "-" : gu.Leader.Name) + "</color>") + "</size>");
            float rh = Mathf.Min(92f, (a.height - 84f) / 4f - 8f);
            for (int i = 0; i < Guild.HeroNames.Length; i++)
            {
                var c = new Rect(x, a.y + 82f + i * (rh + 8f), iw, rh);
                bool on = gu.HeroClass == i && (gu.HeroPicked || !gu.IsLeader);
                GBox(c, on);
                var cp = PreviewIcons.Hero(Guild.HeroBase[i], 1);
                if (cp != null) GUI.DrawTexture(new Rect(c.x + 6f, c.y + 4f, rh - 8f, rh - 8f), cp, ScaleMode.ScaleToFit, true);
                float bw = gu.IsLeader || on ? 132f : 0f;
                GUI.Label(new Rect(c.x + rh + 4f, c.y + 6f, iw - rh - bw - 16f, 24f), "<size=16><b>" + Guild.HeroNames[i] + "</b></size>");
                GUI.Label(new Rect(c.x + rh + 4f, c.y + 29f, iw - rh - bw - 16f, rh - 32f), "<size=12><color=#e8d4c4>" + Guild.HeroTexts[i] + "</color></size>");
                var cb = new Rect(c.xMax - bw - 6f, c.center.y - 20f, bw - 4f, 40f);
                if (on) { GUI.Label(cb, "<size=14><b><color=#9fe88a>SEÇİLİ</color></b></size>", UiTheme.Center); continue; }
                if (!gu.IsLeader) continue;
                bool hit = gu.HeroPicked ? BuyButton(cb, Guild.HeroClassDiamonds) : GBtn(cb, "<size=14><b>Seç</b></size>", UiTheme.BtnGreen);
                if (!hit) continue;
                if (g.TrySetGuildHeroClass(i, out var e2)) { Sync("gclass " + i); Toast("Lonca Askeri artık " + Guild.HeroNames[i]); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); LastSave(); } else Notice(e2);
            }
        }

        // ---------- Savaş ----------
        private void DrawGuildWar(Rect a, Guild gu)
        {
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width, 30f), "LONCA SAVAŞI");
            var c = new Rect(a.x, a.y + 40f, a.width, 190f);
            GBox(c);
            if (!gu.WarActive)
            {
                GUI.Label(new Rect(c.x + 16f, c.y + 12f, c.width - 32f, 170f), "<size=15>• Savaş 24 saat sürer, günde bir kez başlatılır.\n• Saldırı hakkın: <b>" + Guild.WarAttacks + "</b>. Diğer üyeler de saldırır.\n• Kazanılan yıldızlar loncanın puanı olur. Puanı yüksek olan lonca kazanır.\n• Kazanınca: <color=#ffd560>+" + Short(gu.WarCoins(true)) + " lonca parası</color>, +" + Guild.WarWinXp + " lonca XP\n• Kaybedince: <color=#ffd560>+" + Short(gu.WarCoins(false)) + " lonca parası</color></size>");
                if (GBtn(new Rect(a.center.x - 140f, c.yMax + 18f, 280f, 58f), "<size=19><b>SAVAŞ BAŞLAT</b></size>", UiTheme.BtnRed)) { if (g.TryStartGuildWar(out var err)) { Sync("gwar"); Toast("Savaş açıldı: " + gu.RivalName); Sfx.Play(Sfx.Id.Reward, 0.8f, 0f); LastSave(); } else Notice(err); }
                GUI.Label(new Rect(a.x, c.yMax + 84f, a.width, 24f), "<size=14><color=#e0b890>Geçmiş: " + gu.WarWins + " galibiyet, " + gu.WarLosses + " yenilgi</color></size>", UiTheme.Center);
                return;
            }
            int our = gu.OurStars, riv = gu.RivalStars, tot = Mathf.Max(1, our + riv);
            GUI.DrawTexture(new Rect(c.x + 46f, c.y + 14f, 92f, 92f), Crest(gu.Seed), ScaleMode.ScaleToFit, true);
            GUI.DrawTexture(new Rect(c.xMax - 138f, c.y + 14f, 92f, 92f), Crest(gu.RivalName.Length * 31 + gu.RivalName[0]), ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(c.x + 184f, c.y + 12f, c.width - 368f, 54f), "<size=40><b><color=#9fd0ff>" + our + "</color> - <color=#ff9a8a>" + riv + "</color></b></size>", UiTheme.Center);
            GUI.Label(new Rect(c.x + 184f, c.y + 66f, c.width - 368f, 22f), "<size=14>" + (our == riv ? "Berabere" : our > riv ? "<color=#9fe88a>Öndesiniz</color>" : "<color=#ff9a8a>Gerisiniz</color>") + "</size>", UiTheme.Center);
            GUI.Label(new Rect(c.x + 184f, c.y + 88f, c.width - 368f, 22f), "<size=13><color=#e0b890>Kalan süre " + Dur((int)gu.WarRemaining) + "</color></size>", UiTheme.Center);
            GUI.Label(new Rect(c.x + 2f, c.y + 108f, 180f, 24f), Fit("<b>" + gu.Name + "</b>", 15, 174f, UiTheme.Center), UiTheme.Center);
            GUI.Label(new Rect(c.xMax - 182f, c.y + 108f, 180f, 24f), Fit("<b>" + gu.RivalName + "</b>", 15, 174f, UiTheme.Center), UiTheme.Center);
            var bar = new Rect(c.x + 16f, c.y + 144f, c.width - 32f, 28f);
            RD(bar, new Color(0.62f, 0.18f, 0.15f, 0.97f), 0f, 9f);
            RD(new Rect(bar.x, bar.y, bar.width * (our + riv == 0 ? 0.5f : our / (float)tot), bar.height), new Color(0.22f, 0.48f, 0.88f, 0.97f), 0f, 9f);
            RD(bar, GuildLine, 1.5f, 9f);
            string block = g.GuildWarBlock();
            GUI.Label(new Rect(a.x, c.yMax + 12f, a.width, 24f), "<size=15>Saldırı hakkın: <b>" + gu.WarAttacksLeft + " / " + Guild.WarAttacks + "</b></size>", UiTheme.Center);
            var ab = new Rect(a.center.x - 150f, c.yMax + 42f, 300f, 58f);
            GUI.enabled = block == null;
            if (GBtn(ab, "<size=19><b>SAVAŞ SALDIRISI</b></size>", UiTheme.BtnRed)) { tab = Tab.Village; StartGuildWarBattle(); }
            GUI.enabled = true;
            if (block != null) GUI.Label(new Rect(a.x, ab.yMax + 6f, a.width, 24f), "<size=13><color=#ffb070>" + block + "</color></size>", UiTheme.Center);
        }

        // ---------- Mağaza: lonca parasıyla kaynak (üyelerin bağışladığı) ve parşömen ----------
        private void DrawGuildShop(Rect a, Guild gu)
        {
            UiTheme.SectionHeader(new Rect(a.x, a.y, a.width - 200f, 30f), "KAYNAK AL (lonca deposundan)");
            DrawCoins(a, gu);
            DrawGuildAmounts(a.x, a.y + 36f);
            float cw = (a.width - 3 * 12f) / 4f, ch = 146f;
            for (int i = 0; i < 4; i++)
            {
                var t = GuildRes[i];
                var c = new Rect(a.x + i * (cw + 12f), a.y + 76f, cw, ch);
                GBox(c);
                bool open = ResourceRules.IsUnlocked(g.Config, t, g.Level);
                int space = Mathf.Max(0, g.CapacityOf(t) - g.Wallet.Get(t)), amt = Mathf.Min(GuildAmount(t), Mathf.Min(gu.Stock[(int)t], space));
                long price = (long)amt * Guild.ValueOf(t);
                GUI.DrawTexture(new Rect(c.x + 10f, c.y + 10f, 40f, 40f), UiTheme.ResIcon(i), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(c.x + 54f, c.y + 8f, cw - 58f, 22f), "<size=15><b>" + ResName(t) + "</b></size>");
                GUI.Label(new Rect(c.x + 54f, c.y + 30f, cw - 58f, 20f), Fit("<color=#e0b890>Depoda: " + Short(gu.Stock[(int)t]) + "</color>", 12, cw - 60f, GUI.skin.label));
                if (!open) { GUI.Label(new Rect(c.x, c.y + 70f, cw, 40f), "<size=13><color=#d9bdb2>henüz açılmadı</color></size>", UiTheme.Center); continue; }
                string why = gu.Stock[(int)t] <= 0 ? "Lonca deposunda yok" : space <= 0 ? "Senin depon dolu" : null;
                GUI.Label(new Rect(c.x + 4f, c.y + 58f, cw - 8f, 24f), why != null ? "<size=13><color=#ffb070>" + why + "</color></size>" : "<size=16><b>+" + Short(amt) + "</b></size>", UiTheme.Center);
                if (why != null) continue;
                var bb = new Rect(c.x + 8f, c.yMax - 52f, cw - 16f, 44f);
                if (!GBtn(bb, "<size=14><b>" + Short((int)System.Math.Min(int.MaxValue, price)) + " lonca parası</b></size>", gu.Coins >= price ? UiTheme.BtnGreen : GUI.skin.button)) continue;
                if (g.TryTakeFromGuild(t, amt, out var err)) { Sync("gtake " + (int)t + " " + amt); Toast(amt + " " + GameState.ResLow(t) + " alındı"); Sfx.Play(Sfx.Id.Reward, 0.7f, 0.1f); dirty = true; LastSave(); } else Notice(err);
            }
            float y = a.y + 76f + ch + 12f;
            UiTheme.SectionHeader(new Rect(a.x, y, a.width - 390f, 30f), "PARŞÖMEN AL");
            for (int k = 0; k < 3; k++)
                if (SelBtn(new Rect(a.xMax - 384f + k * 130f, y, 124f, 32f), "<size=13>" + DiamondShop.KindName((SpeedKind)k) + "</size>", guildScroll == k)) guildScroll = k;
            y += 42f;
            float sw = (a.width - 3 * 10f) / 4f, sh = Mathf.Min(86f, (a.yMax - y - 8f) / 2f);
            var bag = g.Shop.Bag((SpeedKind)guildScroll);
            for (int i = 0; i < DiamondShop.SpeedSeconds.Length; i++)
            {
                var c = new Rect(a.x + (i % 4) * (sw + 10f), y + (i / 4) * (sh + 8f), sw, sh);
                GBox(c);
                int price = g.GuildScrollPrice(i); string nm = DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]);
                GUI.DrawTexture(new Rect(c.x + 6f, c.y + 4f, 34f, 34f), UiTheme.ScrollIcon(guildScroll), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(c.x + 44f, c.y + 3f, sw - 48f, 20f), "<size=14><b>" + nm + "</b></size>");
                GUI.Label(new Rect(c.x + 44f, c.y + 21f, sw - 48f, 18f), "<size=11><color=#e0b890>Çantanda " + bag[i] + "</color></size>");
                if (!GBtn(new Rect(c.x + 6f, c.yMax - 38f, sw - 12f, 33f), "<size=13><b>" + Short(price) + " lonca parası</b></size>", gu.Coins >= price ? UiTheme.BtnGreen : GUI.skin.button)) continue;
                if (g.TryBuyGuildScroll((SpeedKind)guildScroll, i, out var err)) { Sync("gscroll " + guildScroll + " " + i); Bought(nm + " " + DiamondShop.KindName((SpeedKind)guildScroll).ToLowerInvariant() + " parşömeni"); } else Notice(err);
            }
        }

        // ---------- Lonca yokken: kur ya da katıl ----------
        private void DrawGuildBrowse(Rect r, float x, float y, float iw)
        {
            if (g.Level < Guild.UnlockLevel) { GUI.Label(new Rect(x, y, iw, 30f), "<color=#ffb070>Lonca Sv " + ProgressionRules.At(Guild.UnlockLevel) + " açılır</color>"); return; }
            var cr = new Rect(x, y, iw, 96f);
            GBox(cr, true);
            GUI.DrawTexture(new Rect(cr.x + 10f, cr.y + 8f, 80f, 80f), Crest(7), ScaleMode.ScaleToFit, true);
            const string head = "<size=17><b><color=#ffe08a>KENDİ LONCANI KUR</color></b></size>";
            GUI.Label(new Rect(cr.x + 100f, cr.y + 6f, iw - 110f, 24f), head);
            float hw = GUI.skin.label.CalcSize(new GUIContent(head)).x + 114f; // açıklama başlığın bittiği yerden başlar (uzun diller)
            GUI.Label(new Rect(cr.x + hw, cr.y + 6f, iw - hw - 10f, 40f), "<size=12><color=#fff0d0>Lider sen olursun, Lonca Askeri'nin sınıfını sen seçersin. 12 kişiyle başlar, en çok 24 kişi.</color></size>");
            GUI.Label(new Rect(cr.x + 100f, cr.y + 54f, 90f, 30f), "<size=14>Lonca adı:</size>");
            var tf = new Rect(cr.x + 190f, cr.y + 48f, Mathf.Min(320f, iw - 410f), 38f);
            uiRects.Add(tf);
            guildNameInput = GUI.TextField(tf, guildNameInput ?? (Lang.Code == "ar" ? "Köy Birliği" : Lang.Show("Köy Birliği")), 20); // yazı kutusu Arapça harfleri birleştirmez
            if (GBtn(new Rect(tf.xMax + 14f, cr.y + 44f, 180f, 46f), "<size=16><b>LONCA KUR</b></size>", UiTheme.BtnGreen))
            {
                if (g.TryCreateGuild(guildNameInput, out var err)) { Sync("gcreate " + guildNameInput); Toast(g.MyGuild.Name + " kuruldu!"); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); guildTab = 0; LastSave(); } else Notice(err);
            }
            y += 108f;
            if (guildList == null || guildListDay != DayIndex) { guildList = Guild.Browse(DayIndex, g.Level, g.Trophies); guildListDay = DayIndex; }
            UiTheme.SectionHeader(new Rect(x, y, iw, 30f), "YA DA BİR LONCAYA KATIL");
            y += 36f;
            var area = new Rect(x - 4f, y, iw + 8f, r.yMax - y - 44f); DragScroll(area, ref scrollPos); GUILayout.BeginArea(area);
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            GuildListing join = null;
            foreach (var l in guildList)
            {
                var row = GUILayoutUtility.GetRect(iw - 24f, 54f, GUILayout.Height(54f));
                bool full = l.Members >= l.Capacity, low = g.Trophies < l.MinTrophies;
                GBox(row);
                GUI.DrawTexture(new Rect(row.x + 8f, row.y + 5f, 44f, 44f), Crest(l.Seed), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(row.x + 60f, row.y + 6f, row.width * 0.36f, 24f), "<size=16><b>" + l.Name + "</b></size>");
                GUI.Label(new Rect(row.x + 60f, row.y + 29f, row.width * 0.40f, 20f), "<size=12><color=#e0b890>Lonca Askeri: " + Guild.HeroNames[l.HeroClass] + "   Geri alma %" + Guild.ReturnPct[Mathf.Clamp(l.Level, 1, Guild.MaxLevel)] + "</color></size>");
                GUI.Label(new Rect(row.x + row.width * 0.47f, row.y + 17f, 70f, 24f), "<size=14>Sv " + l.Level + "</size>");
                GUI.Label(new Rect(row.x + row.width * 0.55f, row.y + 17f, 100f, 24f), "<size=13>" + (full ? "<color=#ff9a8a>" : "<color=#ffffff>") + "Üye " + l.Members + "/" + l.Capacity + "</color></size>");
                GUI.Label(new Rect(row.x + row.width * 0.68f, row.y + 17f, 140f, 24f), Fit((low ? "<color=#ff9a8a>" : "<color=#e8c070>") + "Kupa şartı " + l.MinTrophies + "</color>", 13, 138f, GUI.skin.label));
                GUI.enabled = !full && !low;
                if (GUI.Button(new Rect(row.xMax - 132f, row.y + 8f, 122f, 38f), full ? "Dolu" : low ? "Kupa az" : "KATIL", UiTheme.BtnGreen)) join = l;
                GUI.enabled = true;
                GUILayout.Space(6f);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.Label(new Rect(x, r.yMax - 38f, iw, 24f), "<size=12><color=#d9bdb2>Çevrimiçi sunucu gelene kadar listedeki loncalar ve üyeler yapay oyunculardır.</color></size>");
            if (join == null) return;
            int ji = guildList.IndexOf(join);
            if (g.TryJoinGuild(join, out var jerr)) { Sync("gjoin " + ji); Toast("Loncaya katıldın: " + join.Name); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); guildTab = 0; scrollPos = Vector2.zero; LastSave(); } else Notice(jerr);
        }

        // ---------- Arma: lonca tohumundan kalkan, iki renk, bölme ve simge ----------
        private static readonly Color[] CrestColors =
        {
            new Color(0.72f, 0.12f, 0.14f), new Color(0.14f, 0.30f, 0.62f), new Color(0.12f, 0.45f, 0.24f), new Color(0.40f, 0.16f, 0.55f), new Color(0.80f, 0.45f, 0.10f), new Color(0.16f, 0.18f, 0.24f)
        };

        private static Texture2D Crest(int seed)
        {
            int key = (seed & 0x7fffffff) % 216; // 6 renk x 6 ikinci renk x 3 bölme x 2 simge
            if (crests.TryGetValue(key, out var t) && t != null) return t;
            Color a = CrestColors[key % 6], b = CrestColors[(key % 6 + 1 + key / 6 % 5) % 6], gold = new Color(1f, 0.80f, 0.32f);
            int split = key / 36 % 3, sign = key / 108 % 2;
            const int n = 128, ss = 2;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            float Shield(float u, float v, float s) // > 0 içeride
            {
                u = Mathf.Abs(u) / s; v = v / s;
                if (v > 0.46f) return -1f;
                float hw = v > -0.02f ? 0.40f : 0.40f * Mathf.Sqrt(Mathf.Max(0f, 1f - (v + 0.02f) * (v + 0.02f) / (0.46f * 0.46f)));
                return hw - u;
            }
            bool Sign(float u, float v)
            {
                v -= 0.03f;
                if (sign == 0) // yıldız
                {
                    float an = Mathf.Atan2(u, v), rr = Mathf.Sqrt(u * u + v * v), f = Mathf.Abs(Mathf.Repeat(an / (2f * Mathf.PI) * 5f + 0.5f, 1f) - 0.5f) * 2f;
                    return rr < Mathf.Lerp(0.23f, 0.095f, f);
                }
                if (v > -0.15f && v < -0.07f) return Mathf.Abs(u) < 0.2f; // taç
                if (v < -0.07f || v > 0.18f) return false;
                float tooth = Mathf.Abs(Mathf.Repeat(u / 0.2f + 0.5f, 1f) - 0.5f) * 2f;
                return Mathf.Abs(u) < 0.2f + 0.1f * (v + 0.07f) && v < 0.17f - 0.2f * tooth;
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color sum = Color.clear;
                    for (int k = 0; k < ss * ss; k++)
                    {
                        float u = (x + (k % ss + 0.5f) / ss) / n - 0.5f, v = (y + (k / ss + 0.5f) / ss) / n - 0.5f;
                        if (Shield(u, v, 1f) <= 0f) continue;
                        Color c;
                        if (Shield(u, v, 0.90f) <= 0f) c = Color.Lerp(gold, new Color(0.62f, 0.40f, 0.12f), 0.5f - v);
                        else if (Sign(u, v)) c = Color.Lerp(gold, Color.white, Mathf.Clamp01(v * 1.6f + 0.25f));
                        else c = Color.Lerp(split == 0 ? u > 0f ? a : b : split == 1 ? u + v > 0f ? a : b : Mathf.Abs(u) < 0.13f ? b : a, Color.black, Mathf.Clamp01(0.18f - v * 0.35f));
                        c.a = 1f; sum += c;
                    }
                    t.SetPixel(x, y, sum.a <= 0f ? Color.clear : new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a / (ss * ss)));
                }
            t.Apply();
            return crests[key] = t;
        }
    }
}
