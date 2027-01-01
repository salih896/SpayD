using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;

namespace GameClient
{
    /// <summary>Özel savaşlar (Kara Kale, intikam, Merdiven, bahis, gizemli yerler), Boss Kuşatması, savaş kodu ve gerçek oyuncular (approved #172, #177).</summary>
    public sealed partial class VillageBootstrap
    {
        private SpecialKind? specialKind; private int specialArg;
        private int siegeIndex = -1, siegeStars, siegeSel = -1;
        private WheelPrize[] specialWon = new WheelPrize[0];
        private SrvAct battleAct; // savaş başlarken kuyruğa giren satır; bitince komutlar eklenir (uygulama kapanırsa yenilgi sayılır)
        private SiegePower power = SiegePower.Meteor;
        private string watchCode = "";

        private void OpenSpecial(int mode = 2) { tab = Tab.Attack; attackMode = mode; selCell = new GridPos(-1, -1); }

        /// <summary>Hazır bir savaşı ekrana alır (tüm özel modlar ve izleme için ortak).</summary>
        private void BeginBattle(BattleSim s, TargetInfo t, bool test)
        {
            sim = s; curTarget = t; testBattle = test; onlineBattleId = null;
            battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; tickAcc = 0f; specialWon = new WheelPrize[0];
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (sim.StockOf((SoldierType)i) > 0) { selSoldier = (SoldierType)i; break; }
            DestroyDyn();
            tab = Tab.Village; dirty = true;
            ResetCamera();
        }

        private void QueueBattle(string line) { battleAct = null; if (!online) return; Sync(line); battleAct = pending[pending.Count - 1]; }

        private void StartSpecial(SpecialKind k, int arg)
        {
            var s = SpecialBattles.Start(g, k, arg, out var t, out var err);
            if (s == null) { Notice(err); return; }
            BeginBattle(s, t, false);
            specialKind = k; specialArg = arg;
            QueueBattle("special " + (int)k + " " + arg);
            LastSave();
            if (k == SpecialKind.Boss) Banner("KARA KALE", new Color(0.92f, 0.26f, 0.30f));
        }

        // ---------- yeni oyuncuya tanıtım savunması: ekonomi ekranından önce aksiyon (approved #179) ----------
        private bool introSiege;
        private bool IntroDue => g.TutorialStep == 0 && g.TotalXp == 0 && PlayerPrefs.GetInt("intro_seen", 0) == 0;

        private void StartIntro()
        {
            PlayerPrefs.SetInt("intro_seen", 1); PlayerPrefs.Save();
            var s = BossSiege.Intro(out var d);
            BeginBattle(s, new TargetInfo { Name = BossSiege.All[0].Boss, Level = 1, Defense = d, Pool = default }, true);
            siegeIndex = 0; siegeStars = 0; introSiege = true;
            Banner("GOBLİNLER GELİYOR!", new Color(1f, 0.45f, 0.3f));
            Toast("Haritaya dokun: göktaşını goblinlerin üstüne düşür!");
        }

        private void StartSiege(int i)
        {
            string why = BossSiege.Block(g, i);
            if (why != null) { Notice(why); return; }
            var c = BossSiege.All[i];
            var d = g.MakeDefense();
            BeginBattle(BossSiege.NewSim(d, i), new TargetInfo { Name = c.Boss, Level = g.Level, Defense = d, Pool = default }, true);
            siegeIndex = i; siegeStars = 0;
            QueueBattle("siege " + i);
            Banner("BOSS GELİYOR: " + c.Boss, new Color(1f, 0.45f, 0.3f));
        }

        private void FinishQueued()
        {
            if (battleAct == null) return;
            string cmds = sim.CommandsText();
            if (cmds.Length > 0) battleAct.a += " " + cmds;
            battleAct = null; SaveQueue();
        }

        /// <summary>true = sonuç burada işlendi.</summary>
        private bool FinishSpecial()
        {
            if (siegeIndex >= 0 && sim.IsReplay) return true; // tekrar: ödül ve yıldız işlenmez
            if (introSiege) { siegeStars = BossSiege.StarsOf(sim, lastResult.OverallDamagePct); specialWon = new WheelPrize[0]; return true; }
            if (siegeIndex >= 0)
            {
                siegeStars = BossSiege.Finish(g, siegeIndex, sim, lastResult, out specialWon);
                FinishQueued(); LastSave(); return true;
            }
            if (!specialKind.HasValue) return false;
            lastOutcome = SpecialBattles.Finish(g, specialKind.Value, specialArg, curTarget, sim, lastResult, out specialWon);
            FinishQueued();
            AddLevelUpPopups(lastOutcome.LevelUps);
            LastSave(); return true;
        }

        private void WatchByCode()
        {
            var s = BattleCode.Decode(watchCode, out var err);
            if (s == null) { Notice(err); return; }
            BeginBattle(s, new TargetInfo { Name = "Paylaşılan savaş", Level = 1, Defense = s.Setup, Pool = default }, true);
            Toast("İZLE: paylaşılan savaş oynatılıyor");
        }

        // ---------- SALDIR > ÖZEL ----------
        private void DrawSpecial(Rect r)
        {
            float top = r.y + 84f, cw = (r.width - 28f - 3f * 10f) / 4f, ch = 250f;
            string[] names = { "KARA KALE", "İNTİKAM", "MERDİVEN", "MEYDAN OKUMA" };
            int step = g.Live["ladder"];
            string[] texts =
            {
                "Haftanın kalesi. Yarısı yıkılınca uyuyan kuleler uyanır.\n<color=#ffd560>Ödül: " + PrizeText(SpecialBattles.BossPrizes) + "</color>",
                "Köyüne son baskını yapana karşı saldır.\n<color=#ffd560>Yağma +%" + SpecialBattles.RevengeLootPct + "</color>",
                "5 basamak. İstediğin an çıkıp ödülü al; yenilirsen kaybolur.\n<color=#ffd560>" + (step > 0 ? "Elindeki ödül: " + PrizeText(SpecialBattles.LadderPrizes[step - 1]) : "Son ödül: " + PrizeText(SpecialBattles.LadderPrizes[4])) + "</color>",
                "Ortaya kaynak koy: kazanırsan yağma ve kupa 2 kat.\n<color=#ffd560>Bahis: " + Short(SpecialBattles.BetCost(g)) + " " + GameState.ResLow(SpecialBattles.BetResource(g)) + "</color>",
            };
            var cols = new[] { new Color(0.30f, 0.75f, 0.45f), new Color(1f, 0.4f, 0.3f), new Color(0.4f, 0.8f, 1f), GoldLine };
            for (int i = 0; i < 4; i++)
            {
                var k = (SpecialKind)i;
                string why = SpecialBattles.Block(g, k, 0);
                float a = EaseOutBack(Mathf.Clamp01((Time.unscaledTime - tabOpenTime - i * 0.06f) / 0.35f)); // kartlar sırayla belirir
                var c = new Rect(r.x + 14f + i * (cw + 10f), top + (1f - a) * 40f, cw, ch);
                CardBox(c, CardBg, why == null ? cols[i] : CardLine, why == null ? 2.5f : 1.5f);
                UiTheme.Dot(new Rect(c.center.x - 32f, c.y + 12f, 64f, 64f), new Color(cols[i].r * 0.45f, cols[i].g * 0.45f, cols[i].b * 0.45f));
                GUI.DrawTexture(new Rect(c.center.x - 20f, c.y + 24f, 40f, 40f), i == 2 ? UiTheme.IconTex(UiTheme.Icon.Scroll) : i == 3 ? UiTheme.IconTex(UiTheme.Icon.Gem) : UiTheme.IconTex(UiTheme.Icon.Swords), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(c.x + 4f, c.y + 80f, cw - 8f, 26f), Fit(names[i] + (i == 2 ? " " + step + "/" + SpecialBattles.LadderSteps : ""), 17, cw - 16f, UiTheme.Title), UiTheme.Center);
                GUI.Label(new Rect(c.x + 12f, c.y + 108f, cw - 24f, 92f), "<size=13>" + texts[i] + "</size>", LiveWrap);
                bool cash = i == 2 && step > 0;
                var b = new Rect(c.x + 12f, c.yMax - 48f, cash ? (cw - 30f) * 0.5f : cw - 24f, 38f);
                if (why != null) GUI.Label(new Rect(c.x + 8f, c.yMax - 48f, cw - 16f, 40f), "<size=12><color=#ffb070>" + why + "</color></size>", new GUIStyle(LiveWrap) { alignment = TextAnchor.MiddleCenter });
                else if (PressBtn(b, "SALDIR", UiTheme.BtnRed)) { StartSpecial(k, 0); return; }
                if (cash && PressBtn(new Rect(b.xMax + 6f, b.y, b.width, 38f), "ÖDÜLÜ AL", UiTheme.BtnGreen))
                { if (SpecialBattles.TryCashLadder(g, out var won, out var err)) Did("ladder", PrizeText(won) + " kazandın"); else Notice(err); }
            }
            float y = top + ch + 16f;
            CardBox(new Rect(r.x + 14f, y, r.width - 28f, 84f), CardBg, CardLine);
            GUI.Label(new Rect(r.x + 28f, y + 8f, r.width - 60f, 24f), "<size=14><b>Savaş kodu ile izle</b></size>   <size=12><color=#c8d4e8>Arkadaşının gönderdiği kodu yapıştır</color></size>");
            watchCode = GUI.TextField(new Rect(r.x + 28f, y + 38f, r.width - 340f, 36f), watchCode, 20000);
            if (Btn(new Rect(r.xMax - 300f, y + 38f, 130f, 36f), "Yapıştır")) watchCode = GUIUtility.systemCopyBuffer ?? "";
            if (Btn(new Rect(r.xMax - 162f, y + 38f, 134f, 36f), "İZLE")) WatchByCode();
        }

        // ---------- SALDIR > BOSSLAR (kule savunması) ----------
        private void DrawSieges(Rect r)
        {
            if (siegeSel < 0) siegeSel = Mathf.Min(BossSiege.Cleared(g), BossSiege.Count - 1);
            float top = r.y + 82f, cw = (r.width - 28f - 5f * 8f) / 6f, ch = 116f;
            for (int i = 0; i < BossSiege.Count; i++)
            {
                var c = BossSiege.All[i]; int st = BossSiege.Stars(g, i); bool open = i == 0 || BossSiege.Stars(g, i - 1) > 0, sel = siegeSel == i;
                float a = EaseOutBack(Mathf.Clamp01((Time.unscaledTime - tabOpenTime - i * 0.03f) / 0.35f));
                var cr = new Rect(r.x + 14f + i % 6 * (cw + 8f), top + i / 6 * (ch + 8f) + (1f - a) * 30f, cw, ch);
                CardBox(cr, st > 0 ? DoneBg : open ? new Color(0.36f, 0.13f, 0.14f, 0.96f) : new Color(0.23f, 0.15f, 0.08f, 0.95f), sel ? GoldLine : open ? new Color(0.9f, 0.4f, 0.3f) : CardLine, sel ? 3f : 1.5f);
                float bob = sel ? Mathf.Sin(Time.unscaledTime * 3f) * 3f : 0f;
                var ir = new Rect(cr.center.x - 31f, cr.y + 4f + bob, 62f, 62f);
                var old = GUI.color; if (!open) GUI.color = new Color(0f, 0f, 0f, 0.8f * old.a);
                var tex = PreviewIcons.Soldier(c.Type, 1);
                if (tex != null) GUI.DrawTexture(ir, tex, ScaleMode.ScaleToFit, true);
                GUI.color = old;
                GUI.Label(new Rect(cr.x + 2f, cr.y + 66f, cw - 4f, 20f), Fit(open ? c.Boss : "???", 13, cw - 8f, UiTheme.Center), UiTheme.Center);
                for (int s = 0; s < 3; s++) { GUI.color = s < st ? new Color(1f, 0.82f, 0.25f, old.a) : new Color(0.47f, 0.29f, 0.17f, old.a); GUI.DrawTexture(new Rect(cr.center.x - 33f + s * 22f, cr.yMax - 27f, 22f, 22f), FxKit.Star5, ScaleMode.ScaleToFit, true); GUI.color = old; }
                if (GUI.Button(cr, GUIContent.none, GUIStyle.none)) siegeSel = i;
            }
            var b = BossSiege.All[siegeSel]; string why = BossSiege.Block(g, siegeSel); bool known = siegeSel == 0 || BossSiege.Stars(g, siegeSel - 1) > 0;
            float dy = top + 2f * (ch + 8f) + 4f;
            var dr = new Rect(r.x + 14f, dy, r.width - 28f, r.yMax - dy - 12f);
            CardBox(dr, CardBg, GoldLine, 2f);
            GUI.Label(new Rect(dr.x + 16f, dr.y + 8f, dr.width - 240f, dr.height - 12f),
                "<size=18><b>" + (siegeSel + 1) + ". " + (known ? b.Boss : "???") + "</b></size>  <size=13><color=#c8d4e8>Önerilen Sv " + b.Level + "</color></size>\n" +
                "<size=13><i>" + (known ? b.Story : "Önce önceki bossu yen") + "</i>\n" + (known ? "<color=#ff9a80>Gücü:</color> " + b.Power + "\n" : "") +
                "<color=#ffd560>Ödül:</color> " + PrizeText(b.Prize) + "   +3 elmas / yıldız\n<color=#c8d4e8>Boss köyüne yürür, kulelerin ateş eder. Sen güçleri haritaya dokunarak kullan. Köyün zarar görmez.</color></size>", LiveWrap);
            if (why == null) { if (PressBtn(new Rect(dr.xMax - 206f, dr.center.y - 32f, 190f, 64f), "<size=20>SAVUN</size>", UiTheme.BtnRed)) StartSiege(siegeSel); }
            else GUI.Label(new Rect(dr.xMax - 216f, dr.center.y - 32f, 206f, 64f), "<size=13><color=#ffb070>" + why + "</color></size>", new GUIStyle(LiveWrap) { alignment = TextAnchor.MiddleCenter });
        }

        // ---------- Kuşatma ekranı ----------
        private static readonly string[] PowerNames = { "GÖKTAŞI", "AYAZ", "ONARIM" };
        private static readonly Color[] PowerColors = { new Color(1f, 0.45f, 0.15f), new Color(0.5f, 0.85f, 1f), new Color(0.45f, 0.9f, 0.4f) };

        private static GUIStyle siegePill;
        private static GUIStyle SiegePill => siegePill ??= new GUIStyle(UiTheme.Center) { wordWrap = false, normal = { background = UiTheme.Chip.normal.background, textColor = UiTheme.Cream }, border = UiTheme.Chip.border };

        private void DrawSiegeGui(float w, float h)
        {
            var c = BossSiege.All[siegeIndex]; var b = sim.BossUnit;
            float bw = Mathf.Min(560f, w - 420f); var bar = new Rect((w - bw) * 0.5f, 12f, bw, 52f);
            uiRects.Add(bar);
            CardBox(bar, new Color(0.16f, 0.05f, 0.07f, 0.92f), sim.BossEnraged ? new Color(1f, 0.3f, 0.2f) : GoldLine, 2f);
            GUI.Label(new Rect(bar.x + 8f, bar.y + 2f, bw - 16f, 24f), "<size=15><b>" + c.Boss + "</b></size>" + (sim.BossEnraged ? "  <size=12><color=#ff9a80>ÖFKELİ</color></size>" : ""), UiTheme.Center);
            UiTheme.Bar(new Rect(bar.x + 14f, bar.y + 28f, bw - 28f, 16f), b == null ? 1f : b.Hp / (float)b.MaxHp, new Color(0.9f, 0.2f, 0.18f));
            int left = b == null ? Mathf.Max(0, sim.Siege.SpawnTick - sim.Tick) : BattleSim.TimeLimitTicks - sim.Tick;
            GUI.Label(new Rect(w * 0.5f - 190f, bar.yMax - 2f, 380f, 26f), "<size=13>" + (b == null ? "Boss geliyor: " : "Kalan süre: ") + Dur((int)RealSeconds(left)) + "   Köy hasarı %" + LiveDamagePct() + "</size>", SiegePill);
            if (sim.IsReplay || sim.Finished) return;
            int n = sim.Powers; float pw = 128f, x0 = w * 0.5f - pw * 1.5f - 8f;
            GUI.Label(new Rect(w * 0.5f - 150f, h - 124f, 300f, 26f), "<size=13><b>Güç: " + n + " / " + BattleSim.MaxPowers + "</b>  " + (n > 0 ? "haritaya dokun" : "doluyor...") + "</size>", SiegePill);
            for (int i = 0; i < 3; i++)
            {
                var r = new Rect(x0 + i * (pw + 8f), h - 92f, pw, 78f); uiRects.Add(r);
                bool on = (int)power == i; float pulse = on && n > 0 ? 2f + Mathf.Sin(Time.unscaledTime * 6f) : 1.5f;
                CardBox(r, new Color(PowerColors[i].r * 0.3f, PowerColors[i].g * 0.3f, PowerColors[i].b * 0.3f, 0.95f), on ? Color.white : PowerColors[i], on ? pulse + 1f : 1.5f);
                UiTheme.Dot(new Rect(r.center.x - 17f, r.y + 8f, 34f, 34f), n > 0 ? PowerColors[i] : new Color(0.49f, 0.31f, 0.18f));
                GUI.Label(new Rect(r.x, r.y + 46f, pw, 26f), "<size=14><b>" + PowerNames[i] + "</b></size>", UiTheme.Center);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { power = (SiegePower)i; Sfx.Play(Sfx.Id.Click, 0.6f); }
            }
        }

        /// <summary>Kuşatmada haritaya dokunuş: seçili güç o kareye düşer.</summary>
        private void TapPower(GridPos p)
        {
            if (sim.IsReplay || battleOver) return;
            if (!sim.UsePower(power, p.X, p.Y)) { if (sim.Powers <= 0) Toast("Güç doluyor"); return; }
            var at = new Vector3(p.X, 0.05f, p.Y); var root = DynRoot(); var col = PowerColors[(int)power];
            FxKit.GroundRing(root, at, col, Color.white, 3.2f);
            if (power == SiegePower.Meteor) { FxKit.Impact(root, TowerElement.Fire, at + Vector3.up * 0.2f, 2.4f); FxKit.Collapse(root, at, 1.2f); Shake(0.18f, 0.35f); Sfx.Play(Sfx.Id.Explosion, 0.9f); }
            else if (power == SiegePower.Frost) { FxKit.Impact(root, TowerElement.Ice, at + Vector3.up * 0.2f, 2.4f); Sfx.Play(Sfx.Id.Trap, 0.8f); }
            else { FxKit.LevelUpBurst(root, at); Sfx.Play(Sfx.Id.Reward, 0.6f); }
        }

        private bool siegeSawBoss, siegeSawRage, siegeSawRoar; private bool sawWake, sawSilent, sawRage;
        /// <summary>Savaş içi duyurular: boss çıktı / öfkelendi / kükredi, uyuyan kuleler, susan ve hırslanan kuleler.</summary>
        private readonly HashSet<GridPos> revealed = new HashSet<GridPos>(); // gizli kuleler: ateş edince ya da vurulunca ortaya çıkar

        private void BattleMoments()
        {
            if (sim.Tick == 0) { revealed.Clear(); siegeSawBoss = siegeSawRage = siegeSawRoar = sawSilent = sawRage = false; sawWake = true; foreach (var s in sim.Structures) if (s.Dormant) sawWake = false; return; }
            if (sim.Siege != null)
            {
                if (!siegeSawBoss && sim.BossUnit != null) { siegeSawBoss = true; Banner(curTarget.Name, new Color(1f, 0.4f, 0.3f)); Shake(0.15f, 0.4f); }
                if (!siegeSawRage && sim.BossEnraged) { siegeSawRage = true; Banner("BOSS ÖFKELENDİ", new Color(1f, 0.25f, 0.15f)); Shake(0.12f, 0.3f); }
                if (sim.Roaring != siegeSawRoar) { siegeSawRoar = sim.Roaring; if (siegeSawRoar) { Toast("Boss kükredi: kuleler 2 sn sustu"); Shake(0.1f, 0.25f); } }
                return;
            }
            if (revealed.Count < curTarget.Defense.Hidden.Count)
                foreach (var s in sim.Structures)
                    if ((s.Cooldown > 0 || s.Hp < s.StartHp) && curTarget.Defense.Hidden.Contains(s.Pos) && revealed.Add(s.Pos)) { dirty = true; Banner("GİZLİ KULE!", new Color(1f, 0.6f, 0.25f)); Shake(0.08f, 0.25f); }
            if (!sawWake) { bool any = false; foreach (var s in sim.Structures) any |= s.Dormant; if (!any) { sawWake = true; Banner("UYUYAN KULELER UYANDI", new Color(0.92f, 0.26f, 0.30f)); Shake(0.15f, 0.4f); } }
            if (!sawSilent && sim.TowersSilent) { sawSilent = true; Banner("KULELER SUSTU!", new Color(0.5f, 0.9f, 1f)); }
            if (!sawRage && sim.TowersRaging) { sawRage = true; Banner("KULELER HIRSLANDI!", new Color(1f, 0.5f, 0.2f)); }
        }

        // ---------- Oyuncular: sıralama, baskınlar ve intikam, davet ----------
        private SrvResp topData, raidData, inviteData; private string inviteInput = "";

        private void LoadPlayers() { if (online && srvReady) StartCoroutine(PlayersCo()); }

        private IEnumerator PlayersCo()
        {
            while (srvBusy) yield return null;
            srvBusy = true;
            yield return Send("GET", "/v1/top", null, (c, x) => { if (c == 200) topData = x; }, 8);
            yield return Send("GET", "/v1/raids", null, (c, x) => { if (c == 200) raidData = x; }, 8);
            yield return Send("GET", "/v1/invite", null, (c, x) => { if (c == 200) inviteData = x; }, 8);
            srvBusy = false;
        }

        private IEnumerator UseInvite(string code)
        {
            while (srvBusy) yield return null;
            if (pending.Count > 0) yield return Flush();
            srvBusy = true; long cd = 0; SrvResp r = null;
            yield return Send("POST", "/v1/invite", "{\"code\":" + J(code) + "}", (c, x) => { cd = c; r = x; }, 8);
            srvBusy = false;
            if (cd != 200) { Notice(r.error ?? "Sunucuya ulaşılamadı"); yield break; }
            if (!string.IsNullOrEmpty(r.data)) Adopt(r.data, r.version);
            Notice("Davet ödülü\n1 saatlik yapı ve eğitim parşömeni çantanda.");
        }

        private const string BotTag = "  <size=11><color=#9fc8ff>BOT</color></size>"; // bot gerçek oyuncu sanılmasın (karar #196)

        private void DrawPlayers(Rect a)
        {
            if (!online) { GUI.Label(a, "<size=15>Gerçek oyuncular, sıralama ve davet çevrim içi modda açılır.\nAyarlar > Test araçları > Çevrim içi mod</size>", UiTheme.Center); return; }
            float cw = (a.width - 12f) * 0.5f;
            GUI.Label(new Rect(a.x, a.y, cw, 26f), "<size=15><b><color=#ffd560>SIRALAMA</color></b></size>" + (topData != null ? "   <size=13>Senin sıran: " + topData.rank + "</size>" : ""));
            var lr = new Rect(a.x, a.y + 28f, cw, a.height - 28f);
            int n = topData?.top?.Length ?? 0;
            DragScroll(lr, ref liveScroll);
            liveScroll = GUI.BeginScrollView(lr, liveScroll, new Rect(0, 0, cw - 22f, n * 34f));
            for (int i = 0; i < n; i++)
            {
                var p = topData.top[i]; var row = new Rect(0f, i * 34f, cw - 24f, 31f);
                CardBox(row, p.me ? new Color(0.45f, 0.33f, 0.1f, 0.95f) : CardBg, i < 3 ? GoldLine : CardLine);
                GUI.Label(new Rect(10f, row.y + 4f, 44f, 24f), "<b>" + (i + 1) + "</b>"); RawLabel(new Rect(56f, row.y + 4f, 190f, 24f), p.name + (p.bot ? BotTag : ""));
                GUI.Label(new Rect(250f, row.y + 4f, cw - 280f, 24f), "<size=13>Sv " + p.level + "   Kupa " + p.trophies + "</size>");
            }
            GUI.EndScrollView();
            if (SupportEmail.Length > 0 && GUI.Button(new Rect(a.x + cw - 172f, a.y - 2f, 150f, 27f), "<size=12>Uygunsuz ad bildir</size>")) // Apple 1.2: bildirme yolu
                Application.OpenURL("mailto:" + SupportEmail + "?subject=" + Uri.EscapeDataString(Lang.T("Uygunsuz ad bildir")) + "&body=" + Uri.EscapeDataString("Oyuncu adı / Player name: \nID: " + MyId));
            float x = a.x + cw + 12f;
            if (PressBtn(new Rect(x, a.y, cw, 52f), "<size=17>RAKİBE SALDIR</size>", UiTheme.BtnRed)) { tab = Tab.Attack; attackMode = 0; return; } // köyü ve geçme ücretini saldırı ekranı yönetir (karar #188)
            GUI.Label(new Rect(x, a.y + 60f, cw, 24f), "<size=15><b><color=#ffd560>KÖYÜNE SALDIRANLAR</color></b></size>");
            int m = raidData?.raids?.Length ?? 0;
            for (int i = 0; i < Mathf.Min(m, 5); i++)
            {
                var q = raidData.raids[i]; var row = new Rect(x, a.y + 86f + i * 42f, cw, 38f);
                CardBox(row, CardBg, CardLine); RawLabel(new Rect(row.x + 10f, row.y + 8f, 170f, 24f), q.name + (q.bot ? BotTag : ""));
                GUI.Label(new Rect(row.x + 180f, row.y + 8f, 160f, 24f), "<size=12>Sv " + q.level + "   " + (q.result != null && q.result.StartsWith("win") ? "<color=#ff9a80>Köyün düştü</color>" : "<color=#8fe07a>Savundun</color>") + "</size>");
                if (q.revenge && GUI.Button(new Rect(row.xMax - 96f, row.y + 4f, 90f, 30f), "<size=13>İNTİKAM</size>", UiTheme.BtnRed)) { StartCoroutine(OnlineAttack(1, "revenge", q.id)); return; }
            }
            if (m == 0) GUI.Label(new Rect(x, a.y + 86f, cw, 24f), "<size=13>Son günlerde saldırı yok</size>");
            float iy = a.yMax - 108f;
            CardBox(new Rect(x, iy, cw, 108f), CardBg, GoldLine);
            GUI.Label(new Rect(x + 12f, iy + 6f, cw - 24f, 44f), "<size=14><b>Davet kodun: " + (inviteData?.code ?? "...") + "</b></size>\n<size=12><color=#c8d4e8>Arkadaşın Sv 3'te kodu girince ikiniz de parşömen alırsınız. Davet ettiklerin: " + (inviteData?.count ?? 0) + "</color></size>", LiveWrap);
            inviteInput = GUI.TextField(new Rect(x + 12f, iy + 62f, cw - 270f, 36f), inviteInput, 8);
            if (Btn(new Rect(x + cw - 250f, iy + 62f, 116f, 36f), "Kodu kullan")) StartCoroutine(UseInvite(inviteInput));
            if (inviteData != null && Btn(new Rect(x + cw - 128f, iy + 62f, 116f, 36f), "Paylaş")) ShareText(Lang.T("Köy Savunması davet kodum: " + inviteData.code));
        }

        /// <summary>Oyuncu adı çevrilmeden yazılır.</summary>
        private static void RawLabel(Rect r, string s) => UnityEngine.GUI.Label(r, s);

        /// <summary>Android paylaşım penceresi; başka yerde panoya kopyalar.</summary>
        private void ShareText(string s)
        {
            GUIUtility.systemCopyBuffer = s;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var i = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND"))
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var ic = new AndroidJavaClass("android.content.Intent"))
                {
                    i.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
                    i.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", s).Dispose();
                    using (var ch = ic.CallStatic<AndroidJavaObject>("createChooser", i, null)) act.Call("startActivity", ch);
                }
                return;
            }
            catch (Exception e) { Debug.LogWarning("Paylaşım açılamadı: " + e.Message); }
#endif
            Toast("Panoya kopyalandı");
        }
    }
}
