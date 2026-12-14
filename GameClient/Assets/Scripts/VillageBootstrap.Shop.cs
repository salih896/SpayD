using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Game;
using GameCore.Progression;
using GameCore.Village;
using UnityEngine;

namespace GameClient
{
    /// <summary>Elmas Mağazası ve parşömen çantası (approved #123).</summary>
    public sealed partial class VillageBootstrap
    {
        // shortcut: ödeme kurulana kadar mağaza sürümünde elmas paketi sekmesi yok (Apple 2.1 yarım özellik kabul etmez)
#if STORE_BUILD
        private static readonly bool PacksOpen = false;
#else
        private static readonly bool PacksOpen = true;
#endif
        private int shopTab;
        private object shopWork; // çantada seçili süren iş
        private SpeedKind shopSpeedKind; // mağazada gösterilen parşömen türü

        private void OpenShop() { tab = Tab.Shop; scrollPos = Vector2.zero; selCell = new GameCore.Grid.GridPos(-1, -1); }

        /// <summary>Kaynak çubuklarının altında elmas sayısı (dokununca mağaza) ve süren üretim artışı.</summary>
        private void DrawDiamondChip(float w)
        {
            var s = g.Shop;
            var r = new Rect(w - 116f, 48f, 108f, 30f);
            uiRects.Add(r);
            if (GUI.Button(r, "<size=14><b>    " + Short(s.Diamonds) + "</b></size>", UiTheme.Chip)) OpenShop();
            GUI.DrawTexture(new Rect(r.x + 5, r.y + 2, 26, 26), UiTheme.GemIcon());
            int b = s.ActiveBoost;
            if (b >= 0) GUI.Label(new Rect(w - 216f, r.yMax + 4f, 208f, 26f), "<size=12><color=#8fe07a>Üretim +%" + DiamondShop.BoostPct[b] + "   " + Dur(s.BoostLeft[b]) + "</color></size>", UiTheme.Pill);
        }

        private void DrawShop(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "ELMAS MAĞAZASI");
            float x = r.x + 20, y = r.y + 34, iw = r.width - 40;
            GUI.DrawTexture(new Rect(x, y - 1, 28, 28), UiTheme.GemIcon());
            GUI.Label(new Rect(x + 34, y, iw - 34, 28), "<size=17>Elmas: <color=#7fdcff><b>" + g.Shop.Diamonds + "</b></color></size>");
            y += 30;
            string[] tabs = { "Süre kısaltma", "Üretim hızlandırma", "Çantam", PacksOpen ? "Elmas al" : "", g.Shop.FreeSpin(DayIndex) ? "Çark !" : "Çark" };
            int shown = PacksOpen ? 5 : 4, col = 0;
            float tw = (iw - (shown - 1) * 6f) / shown;
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i].Length == 0) continue;
                var tr = new Rect(x + col++ * (tw + 6f), y, tw, 38);
                uiRects.Add(tr);
                if (SelBtn(tr, "<size=14>" + tabs[i] + "</size>", shopTab == i)) { shopTab = i; scrollPos = Vector2.zero; }
            }
            y += 46;
            var area = new Rect(x, y, iw, r.yMax - y - 14);
            if (shopTab == 0) DrawShopSpeed(area); else if (shopTab == 1) DrawShopBoost(area); else if (shopTab == 2) DrawBag(area); else if (shopTab == 3) DrawPacks(area); else DrawWheel(area);
        }

        // ---------- Süren yükseltme: geri sayım kutusu + hızlandırma (approved #127) ----------
        private UpgradeJob speedJob; // hızlandırma penceresi açık olan iş

        /// <summary>Geri sayım kutusu: geçen süre kadar yeşil dolar.</summary>
        private void DrawJobBox(Rect r, UpgradeJob j, int font)
        {
            bool run = g.IsRunning(j);
            float f = j.TotalSeconds > 0 ? 1f - j.RemainingSeconds / (float)j.TotalSeconds : 0f;
            RD(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), new Color(0.85f, 0.70f, 0.38f), 0f, 8f);
            UiTheme.Bar(r, run ? f : 0f, new Color(0.30f, 0.75f, 0.28f));
            string lv = j.Kind == JobKind.Road ? RoadRules.Name((RoadTier)j.TargetLevel) : j.Kind == JobKind.TowerElement ? "Element" : "Sv " + j.TargetLevel;
            GUI.Label(r, "<size=" + font + "><b>" + lv + "   " + (run ? Dur(j.RemainingSeconds) : "sırada") + "</b></size>", UiTheme.Center);
        }

        /// <summary>Panelde yükseltme düğmesinin yerine: geri sayım kutusu + Hızlandır düğmesi.</summary>
        private void DrawJobRow(Rect r, UpgradeJob j, int font)
        {
            float bw = Mathf.Min(150f, r.width * 0.42f);
            DrawJobBox(new Rect(r.x, r.y, r.width - bw - 10f, r.height), j, font);
            var b = new Rect(r.xMax - bw, r.y, bw, r.height);
            uiRects.Add(b);
            if (GUI.Button(b, "<size=" + font + "><b>Hızlandır</b></size>", UiTheme.BtnGreen)) OpenSpeed(j);
        }

        /// <summary>Kışla: eğitim parşömeni seç. Süre önce sırayı bitirir, artanı birikir (approved #183).</summary>
        private void DrawTrainPicker(float w, float h)
        {
            uiRects.Add(new Rect(0, 0, w, h));
            GUI.DrawTexture(new Rect(0, 0, w, h), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.55f), 0f, 0f);
            var r = new Rect(w * 0.5f - 300f, h * 0.5f - 160f, 600f, 320f);
            Panel(r);
            if (PressBtn(new Rect(r.xMax - 40f, r.y - 12f, 40f, 40f), "X", UiTheme.BtnRed)) { trainPick = false; return; }
            float x = r.x + 20f, iw = r.width - 40f;
            var s = g.Shop;
            GUI.Label(new Rect(x, r.y + 12f, iw - 40f, 28f), "Eğitim parşömeni", UiTheme.Header);
            GUI.Label(new Rect(x, r.y + 44f, iw, 44f), "<size=13>Süre önce sıradaki askerleri anında bitirir, artanı birikir. Sonra eğittiğin askerler birikmiş süreyi kendiliğinden kullanır.</size>");
            GUI.Label(new Rect(x, r.y + 90f, iw, 22f), "<size=13>Sıra: <color=#ffd560>" + Dur(g.Queue.TotalSecondsRemaining) + "</color>    Birikmiş süre: <color=#ffd560>" + Dur(s.TrainBank) + "</color></size>");
            float bw = (iw - 30f) / 4f;
            for (int i = 0; i < s.TrainSpeed.Length; i++)
            {
                var b = new Rect(x + (i % 4) * (bw + 10f), r.y + 120f + (i / 4) * 64f, bw, 56f);
                if (!ScrollBtn(b, 1, DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]), s.TrainSpeed[i]) || s.TrainSpeed[i] <= 0) continue;
                int before = InvCount(); string sl = SpeedLine(i, g.Queue);
                if (!s.TryUseSpeed(g, i, g.Queue, out var err)) { Notice(err); continue; }
                Sync(sl); dirty = true; LastSave();
                int made = InvCount() - before;
                PlayScrollFx(b, new Vector2(r.center.x, r.y + 100f), 1, made > 0 ? "+" + made + " asker" : "+" + DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]));
                Toast((made > 0 ? made + " asker anında hazır" : "Süre birikti") + (s.TrainBank > 0 ? ", birikmiş süre " + Dur(s.TrainBank) : "")); Sfx.Play(Sfx.Id.Reward, 0.7f, 0.1f);
            }
            if (Btn(new Rect(r.center.x - 110f, r.yMax - 62f, 220f, 44f), "Mağazaya git")) { trainPick = false; OpenShop(); shopTab = 0; shopSpeedKind = SpeedKind.Train; }
        }

        private void OpenSpeed(UpgradeJob j)
        {
            if (!g.IsRunning(j)) { Notice("Bu iş sırada bekliyor: başlayınca hızlandırabilirsin"); return; }
            speedJob = j;
        }

        /// <summary>Çantadaki süre kısaltma parşömenlerinden seçtirir; dokunulan parşömen hemen kullanılır.</summary>
        private void DrawSpeedPicker(float w, float h)
        {
            uiRects.Add(new Rect(0, 0, w, h));
            GUI.DrawTexture(new Rect(0, 0, w, h), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.55f), 0f, 0f);
            var r = new Rect(w * 0.5f - 300f, h * 0.5f - 160f, 600f, 320f);
            Panel(r);
            if (PressBtn(new Rect(r.xMax - 40f, r.y - 12f, 40f, 40f), "X", UiTheme.BtnRed)) { speedJob = null; return; }
            float x = r.x + 20f, iw = r.width - 40f;
            GUI.Label(new Rect(x, r.y + 12f, iw - 40f, 28f), JobName(speedJob), UiTheme.Header);
            DrawJobBox(new Rect(x, r.y + 48f, iw, 34f), speedJob, 15);
            var s = g.Shop;
            int total = 0;
            foreach (var n in s.Speed) total += n;
            GUI.Label(new Rect(x, r.y + 92f, iw, 22f), total > 0 ? "<size=13>Kullanacağın yapı parşömenini seç (fazla süre yanar):</size>" : "<size=13><color=#ffb070>Çantanda yapı parşömeni yok.</color></size>");
            float bw = (iw - 30f) / 4f;
            for (int i = 0; i < s.Speed.Length; i++)
            {
                var b = new Rect(x + (i % 4) * (bw + 10f), r.y + 120f + (i / 4) * 64f, bw, 56f);
                GUI.enabled = s.Speed[i] > 0;
                GUI.enabled = true;
                bool hit = ScrollBtn(b, 0, DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]), s.Speed[i]);
                if (!hit || s.Speed[i] <= 0) continue;
                string sl = SpeedLine(i, speedJob);
                if (!s.TryUseSpeed(g, i, speedJob, out var err)) { Notice(err); continue; }
                Sync(sl);
                PlayScrollFx(b, new Vector2(r.center.x, r.y + 64f), 0, "-" + DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]));
                Toast(DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]) + " kısaltıldı"); Sfx.Play(Sfx.Id.Reward, 0.7f, 0.1f);
                dirty = true; LastSave();
                if (speedJob.RemainingSeconds <= 1) { speedJob = null; return; }
            }
            if (Btn(new Rect(r.center.x - 110f, r.yMax - 62f, 220f, 44f), "Mağazaya git")) { speedJob = null; OpenShop(); shopTab = 0; shopSpeedKind = SpeedKind.Build; }
        }

        // ---------- Parşömen düğmesi ve kullanma animasyonu (kullanıcı isteği 12.12.2026: "parşömenlerin görsellerini oluştur ve parşömen kullanınca animasyon ekle") ----------
        private struct ScrollFxItem { public Vector2 From, To; public float T0; public int Kind; public string Label; }
        private readonly List<ScrollFxItem> scrollFx = new List<ScrollFxItem>();
        private const float ScrollFxDur = 1.25f;

        /// <summary>Parşömen düğmeden hedefe kavisle uçar, açılır; ışık halkası ve kıvılcımlar saçılır, kısaltılan süre yükselerek söner.</summary>
        private void PlayScrollFx(Rect from, Vector2 to, int kind, string label)
        {
            scrollFx.Add(new ScrollFxItem { From = GUIUtility.GUIToScreenPoint(from.center), To = GUIUtility.GUIToScreenPoint(to), T0 = Time.unscaledTime, Kind = kind, Label = label });
            Sfx.Play(Sfx.Id.Magic, 0.6f, 0.05f);
        }

        private void DrawScrollFx()
        {
            if (Event.current.type != EventType.Repaint) return; // yalnızca çizim: dokunuş almaz
            var m0 = GUI.matrix; var c0 = GUI.color;
            GUI.matrix = Matrix4x4.identity; // ekran pikseli (GUIToScreenPoint ile kaydedildi)
            float s = uiScale;
            for (int i = scrollFx.Count - 1; i >= 0; i--)
            {
                var f = scrollFx[i];
                float t = (Time.unscaledTime - f.T0) / ScrollFxDur;
                if (t >= 1f) { scrollFx.RemoveAt(i); continue; }
                Vector2 p; float sc, rot = 0f;
                if (t < 0.38f)
                {
                    float k = 1f - Mathf.Pow(1f - t / 0.38f, 3f);
                    var mid = (f.From + f.To) * 0.5f + new Vector2(0f, -110f * s);
                    p = Vector2.Lerp(Vector2.Lerp(f.From, mid, k), Vector2.Lerp(mid, f.To, k), k);
                    sc = 1f + 0.5f * k; rot = Mathf.Sin(k * Mathf.PI) * 28f;
                }
                else { p = f.To; float k = Mathf.Clamp01((t - 0.38f) / 0.2f); sc = 1.5f + 0.25f * Mathf.Sin(k * Mathf.PI); }
                var col = UiTheme.ScrollColors[Mathf.Clamp(f.Kind, 0, 2)];
                if (t > 0.38f)
                {
                    float k = (t - 0.38f) / 0.62f;
                    float rr = Mathf.Lerp(20f, 130f, 1f - (1f - k) * (1f - k)) * s; // ışık halkası
                    GUI.DrawTexture(new Rect(p.x - rr, p.y - rr, rr * 2f, rr * 2f), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(col.r, col.g, col.b, 0.75f * (1f - k)), 6f * s, rr);
                    GUI.DrawTexture(new Rect(p.x - rr * 0.6f, p.y - rr * 0.6f, rr * 1.2f, rr * 1.2f), UiTheme.Circle, ScaleMode.StretchToFill, true, 0f, new Color(1f, 0.95f, 0.7f, 0.35f * (1f - k)), 0f, 0f);
                    for (int sp = 0; sp < 12; sp++) // kıvılcımlar
                    {
                        float ang = sp * 30f * Mathf.Deg2Rad + f.T0, d = (30f + 120f * k) * s, z = (9f - 6f * k) * s;
                        GUI.DrawTexture(new Rect(p.x + Mathf.Cos(ang) * d - z * 0.5f, p.y + Mathf.Sin(ang) * d - z * 0.5f, z, z), UiTheme.Circle, ScaleMode.StretchToFill, true, 0f, new Color(1f, 0.9f, 0.45f, 1f - k), 0f, 0f);
                    }
                    if (!string.IsNullOrEmpty(f.Label)) // kısaltılan süre yükselir
                    {
                        if (fxLabel == null) fxLabel = new GUIStyle(UiTheme.Skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
                        fxLabel.fontSize = Mathf.RoundToInt(26 * s);
                        float ly = p.y - (50f + 60f * k) * s;
                        GUI.color = new Color(0f, 0f, 0f, 0.6f * (1f - k)); GUI.Label(new Rect(p.x - 150f * s + 2f, ly + 2f, 300f * s, 40f * s), f.Label, fxLabel);
                        GUI.color = new Color(1f, 0.86f, 0.35f, 1f - k); GUI.Label(new Rect(p.x - 150f * s, ly, 300f * s, 40f * s), f.Label, fxLabel);
                    }
                }
                float ia = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f, sz = 56f * s * sc;
                float open = t > 0.38f ? Mathf.Clamp01((t - 0.38f) / 0.15f) : 0f; // açılınca boyu uzar
                var ir = new Rect(p.x - sz * 0.5f, p.y - sz * (0.5f + 0.15f * open), sz, sz * (1f + 0.3f * open));
                var mr = GUI.matrix;
                GUI.matrix = Matrix4x4.TRS(new Vector3(p.x, p.y, 0f), Quaternion.Euler(0f, 0f, rot), Vector3.one) * Matrix4x4.TRS(new Vector3(-p.x, -p.y, 0f), Quaternion.identity, Vector3.one);
                GUI.color = new Color(1f, 1f, 1f, ia);
                GUI.DrawTexture(ir, UiTheme.ScrollIcon(f.Kind), ScaleMode.StretchToFill, true);
                GUI.matrix = mr;
            }
            GUI.matrix = m0; GUI.color = c0;
        }
        private static GUIStyle fxLabel;

        /// <summary>Parşömen düğmesi: ikon, süre ve çantadaki adet rozeti; yoksa soluk.</summary>
        private bool ScrollBtn(Rect r, int kind, string label, int count)
        {
            uiRects.Add(r);
            var pr = Pressed(r);
            bool on = count > 0;
            RD(pr, on ? new Color(0.30f, 0.20f, 0.10f, 0.95f) : new Color(0.18f, 0.18f, 0.22f, 0.9f), 0f, 9f);
            RD(pr, on ? UiTheme.ScrollColors[Mathf.Clamp(kind, 0, 2)] : new Color(0.4f, 0.4f, 0.45f), 2f, 9f);
            float isz = pr.height - 6f;
            var c0 = GUI.color;
            if (!on) GUI.color = new Color(1f, 1f, 1f, 0.5f * c0.a);
            float bob = on ? Mathf.Sin(Time.unscaledTime * 3f + kind) * 1.5f : 0f;
            GUI.DrawTexture(new Rect(pr.x + 3f, pr.y + 3f + bob, isz, isz), UiTheme.ScrollIcon(kind), ScaleMode.ScaleToFit, true);
            GUI.color = c0;
            GUI.Label(new Rect(pr.x + isz + 2f, pr.y, pr.width - isz - 4f, pr.height), "<size=13><b>" + label + "</b></size>", UiTheme.Center);
            var bd = new Rect(pr.xMax - 18f, pr.y - 8f, 24f, 18f);
            RD(bd, on ? new Color(0.85f, 0.25f, 0.15f) : new Color(0.35f, 0.35f, 0.4f), 0f, 9f);
            GUI.Label(bd, "<size=11><b>" + count + "</b></size>", UiTheme.Center);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private float spinStart = -100f;
        private int spinSlot = -1, spinBoard = -1; // spinBoard: gösterilen (çevrilen) çarkın sırası
        private bool spinShown = true;
        private const float SpinSeconds = 3.5f, SpinHold = 2f;

        public static readonly Color[] TierColors = { new Color(0.56f, 0.60f, 0.68f), new Color(0.20f, 0.52f, 0.98f), new Color(0.64f, 0.32f, 0.92f), new Color(0.98f, 0.70f, 0.14f) };

        /// <summary>Çark (approved #126, #128, #181): dilimler ödül seviyesine göre renkli, her çevirmeden sonra yenilenir. Ödül dokunulduğu anda kaydedilir; dönüş gösteridir.</summary>
        private void DrawWheel(Rect area)
        {
            var s = g.Shop;
            float since = Time.unscaledTime - spinStart;
            bool spinning = spinSlot >= 0 && since < SpinSeconds;
            bool showOld = spinSlot >= 0 && since < SpinSeconds + SpinHold; // kazanılan dilim görülsün, sonra yeni çark
            int shownSpin = showOld ? spinBoard : s.SpinCount, level = DiamondShop.WheelLevel(shownSpin);
            var board = DiamondShop.WheelBoard(shownSpin, g.Level);
            var odds = DiamondShop.TierWeights(level);
            int n = board.Length;
            float step = 360f / n, d = Mathf.Min(area.height - 6f, 380f);
            var wr = new Rect(area.x + 6f, area.y + (area.height - d) * 0.5f, d, d);
            float ease = 1f - Mathf.Pow(1f - Mathf.Clamp01(since / SpinSeconds), 3f);
            float ang = showOld ? (360f * 5f - spinSlot * step) * ease : 0f;
            var m0 = GUI.matrix;
            Vector3 c = wr.center;
            GUI.matrix = m0 * Matrix4x4.TRS(c, Quaternion.Euler(0f, 0f, ang), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
            GUI.DrawTexture(wr, UiTheme.Wheel(DiamondShop.WheelTiers, TierColors));
            var m1 = GUI.matrix;
            for (int i = 0; i < n; i++)
            {
                GUI.matrix = m1 * Matrix4x4.TRS(c, Quaternion.Euler(0f, 0f, i * step), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
                var p = board[i];
                float top = wr.y + d * 0.07f;
                if (p.Kind == WheelKind.Diamonds)
                {
                    GUI.DrawTexture(new Rect(c.x - 15f, top, 30f, 30f), UiTheme.GemIcon());
                    GUI.Label(new Rect(c.x - 50f, top + 28f, 100f, 22f), "<size=15><b>" + p.Value + "</b></size>", UiTheme.Center);
                    continue;
                }
                if (p.Kind == WheelKind.Resource)
                {
                    GUI.DrawTexture(new Rect(c.x - 17f, top, 34f, 34f), UiTheme.ResIcon(p.Value / 100));
                    GUI.Label(new Rect(c.x - 50f, top + 32f, 100f, 22f), "<size=14><b>%" + p.Value % 100 + "</b></size>", UiTheme.Center);
                    continue;
                }
                bool scroll = p.Kind != WheelKind.Boost;
                string txt = scroll ? "<b>" + DiamondShop.TimeName(DiamondShop.SpeedSeconds[p.Value]) + "</b>\n" + (p.Kind == WheelKind.Speed ? "süre" : p.Kind == WheelKind.TrainSpeed ? "eğitim" : "araştırma")
                    : "<b>+%" + DiamondShop.BoostPct[p.Value % DiamondShop.BoostPct.Length] + "</b>\n" + DiamondShop.BoostHours[p.Value / DiamondShop.BoostPct.Length] + " saat";
                GUI.Label(new Rect(c.x - 50f, top, 100f, 44f), "<size=14>" + txt + "</size>", UiTheme.Center);
                if (scroll) // parşömen ikonu (12.12.2026)
                    GUI.DrawTexture(new Rect(c.x - 13f, top + 42f, 26f, 26f), UiTheme.ScrollIcon(ScrollOf(p.Kind)), ScaleMode.ScaleToFit, true);
            }
            GUI.matrix = m0;
            GUI.DrawTexture(new Rect(c.x - 15f, wr.y - 12f, 30f, 26f), UiTheme.WheelPointer());
            UiTheme.Dot(new Rect(c.x - 22f, c.y - 22f, 44f, 44f), new Color(0.98f, 0.80f, 0.40f));

            if (!spinning && !spinShown) { spinShown = true; Toast(DiamondShop.PrizeName(DiamondShop.WheelBoard(spinBoard, g.Level)[spinSlot]) + " kazandın"); Sfx.Play(Sfx.Id.Reward, 0.9f, 0f); if (DiamondShop.WheelTiers[spinSlot] == 3) { Banner("ALTIN DİLİM!", new Color(1f, 0.85f, 0.35f)); Shake(0.1f, 0.3f); } }

            // sağ: ödüller ve şansları (mağaza kuralları gereği görünür), çevir düğmesi
            float x = wr.xMax + 24f, w = area.xMax - x, y = area.y + 2f;
            bool top10 = level >= DiamondShop.MaxWheelLevel; int from = DiamondShop.SpinsFor(level), to = DiamondShop.SpinsFor(level + 1);
            GUI.Label(new Rect(x, y, w, 26f), "<size=17><b><color=#ffd560>Çark Sv " + level + "</color></b></size>   <size=13>" + (top10 ? "En yüksek seviye" : "Sonraki seviyeye kalan çevirme: " + (to - shownSpin)) + "</size>");
            UiTheme.Bar(new Rect(x, y + 28f, w, 12f), top10 ? 1f : (shownSpin - from) / (float)(to - from), new Color(0.98f, 0.70f, 0.14f));
            GUI.Label(new Rect(x, y + 42f, w, 22f), Fit("<color=#c8d4e8>Çevirdikçe çark seviye atlar: nadir ödüllerin şansı, süreler ve kaynaklar artar.</color>", 12, w, UiTheme.Center));
            y += 66f;
            float rowH = Mathf.Min(30f, (area.height - 190f) / n);
            for (int i = 0; i < n; i++)
            {
                int tier = DiamondShop.WheelTiers[i];
                var row = new Rect(x, y + i * rowH, w, rowH - 3f);
                bool won = showOld && !spinning && i == spinSlot;
                RD(row, won ? new Color(0.30f, 0.62f, 0.26f, 0.95f) : new Color(0.12f, 0.16f, 0.26f, 0.85f), 0f, 6f);
                RD(new Rect(row.x + 4f, row.y + 4f, 10f, row.height - 8f), TierColors[tier], 0f, 3f);
                GUI.Label(new Rect(row.x + 20f, row.y, w - 70f, row.height), "<size=12>" + DiamondShop.PrizeName(board[i]) + "  <color=#c8d4e8>(" + DiamondShop.TierNames[tier] + ")</color></size>");
                GUI.Label(new Rect(row.xMax - 48f, row.y, 44f, row.height), "<size=12><b>%" + odds[tier] + "</b></size>", UiTheme.Center);
            }
            y += n * rowH + 6f;
            string result = spinShown && spinSlot >= 0 ? "Kazandın: <color=#ffd560><b>" + DiamondShop.PrizeName(DiamondShop.WheelBoard(spinBoard, g.Level)[spinSlot]) + "</b></color>" : "Günün ilk çevirmesi ücretsiz, sonrakiler " + DiamondShop.SpinCost + " elmas.";
            GUI.Label(new Rect(x, y, w, 24f), "<size=14>" + result + "</size>");
            y += 28f;
            var b = new Rect(x, y, Mathf.Min(w, 280f), 54f);
            uiRects.Add(b);
            bool free = s.FreeSpin(DayIndex), can = !spinning && (free || s.Diamonds >= DiamondShop.SpinCost);
            string lab = spinning ? "Dönüyor..." : free ? "ÇEVİR (ücretsiz)" : "ÇEVİR          " + DiamondShop.SpinCost;
            bool hit = GUI.Button(b, "<size=17>" + lab + "</size>", can ? UiTheme.BtnGreen : GUI.skin.button);
            if (!spinning && !free) GUI.DrawTexture(new Rect(b.center.x + 8f, b.center.y - 13f, 26f, 26f), UiTheme.GemIcon());
            if (!hit || spinning) return;
            int count = s.SpinCount;
            if (s.TrySpin(g, DayIndex, out int slot, out var err)) { Sync("spin"); spinSlot = slot; spinBoard = count; spinStart = Time.unscaledTime; spinShown = false; LastSave(); } else Notice(err);
        }

        /// <summary>Elmas paketleri (approved #124): ödeme kurulana kadar yalnızca vitrin, elmas vermez.</summary>
        private void DrawPacks(Rect area)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 22), "<size=13><color=#c8d4e8>Elmas paketleri yakında satışa açılacak. Şu an ödeme alınmıyor.</color></size>");
            float cw = (area.width - 24f) / 3f, ch = Mathf.Min(170f, (area.height - 40f) / 2f);
            for (int i = 0; i < DiamondShop.PackDiamonds.Length; i++)
            {
                var c = new Rect(area.x + (i % 3) * (cw + 12f), area.y + 28f + (i / 3) * (ch + 10f), cw, ch);
                RD(c, new Color(0.12f, 0.16f, 0.26f, 0.72f), 0f, 12f);
                GUI.DrawTexture(new Rect(c.center.x - 22, c.y + 8, 44, 44), UiTheme.GemIcon());
                GUI.Label(new Rect(c.x + 6, c.y + 54, c.width - 12, 30), "<size=19><b>" + DiamondShop.PackDiamonds[i] + " elmas</b></size>", UiTheme.Center);
                var b = new Rect(c.x + 10, c.yMax - 50, c.width - 20, 42);
                uiRects.Add(b);
                int usd = DiamondShop.PackUsdCents[i];
                if (GUI.Button(b, "<size=16><b>$" + usd / 100 + "." + usd % 100 + "</b></size>")) Notice("Elmas satışı henüz açılmadı");
            }
        }

        private static readonly int[] BulkCounts = { 1, 5, 10, 25, 50, 100 };
        private int shopQty = 1;

        private string BulkTime(int unit)
        {
            int m = unit * shopQty / 60;
            return m < 60 ? m + " dk" : m / 60 + " saat" + (m % 60 > 0 ? " " + m % 60 + " dk" : "");
        }

        private void DrawShopSpeed(Rect area)
        {
            // tür: her parşömen yalnızca kendi işini kısaltır (kullanıcı isteği 11.12.2026)
            string[] kinds = { "Yapı / yükseltme", "Asker eğitimi", "Araştırma" };
            float kw = Mathf.Min(170f, (area.width - 260f) / 3f);
            for (int k = 0; k < 3; k++)
            {
                var kr = new Rect(area.x + k * (kw + 6f), area.y, kw, 32f);
                uiRects.Add(kr);
                if (SelBtn(kr, "<size=13>" + kinds[k] + "</size>", (int)shopSpeedKind == k)) shopSpeedKind = (SpeedKind)k;
            }
            GUI.Label(new Rect(area.x + 3 * (kw + 6f) + 4f, area.y, area.width - 3 * (kw + 6f) - 4f, 32f), "<size=12><color=#c8d4e8>" + (shopSpeedKind == SpeedKind.Train ? "Kışladaki eğitim sırasını kısaltır." : shopSpeedKind == SpeedKind.Research ? "Akademideki araştırmayı kısaltır." : "Yapı, kule, yol ve asker yükseltmesini kısaltır.") + "</color></size>");
            var bag = g.Shop.Bag(shopSpeedKind);
            // toplu alım: adet seç, kartlardaki fiyat ve toplam süre ona göre (approved #129)
            GUI.Label(new Rect(area.x, area.y + 40f, 80f, 34f), "<size=14><b>Adet:</b></size>");
            for (int q = 0; q < BulkCounts.Length; q++)
            {
                var qr = new Rect(area.x + 80f + q * 84f, area.y + 38f, 78f, 34f);
                uiRects.Add(qr);
                if (SelBtn(qr, "<size=14>x" + BulkCounts[q] + "</size>", shopQty == BulkCounts[q])) shopQty = BulkCounts[q];
            }
            float cw = (area.width - 36f) / 4f, ch = Mathf.Min(170f, (area.height - 98f) / 2f);
            for (int i = 0; i < DiamondShop.SpeedSeconds.Length; i++)
            {
                var c = new Rect(area.x + (i % 4) * (cw + 12f), area.y + 82f + (i / 4) * (ch + 10f), cw, ch);
                string name = DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]);
                RD(c, new Color(0.12f, 0.16f, 0.26f, 0.72f), 0f, 12f);
                var scol = UiTheme.ScrollColors[(int)shopSpeedKind];
                RD(c, new Color(scol.r, scol.g, scol.b, 0.55f), 1.5f, 12f);
                GUI.DrawTexture(new Rect(c.x + 6f, c.y + 4f + Mathf.Sin(Time.unscaledTime * 2.5f + i) * 1.5f, 38f, 38f), UiTheme.ScrollIcon((int)shopSpeedKind), ScaleMode.ScaleToFit, true);
                GUI.Label(new Rect(c.x + 6, c.y + 10, c.width - 12, 30), "<size=19><b>" + name + "</b></size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 6, c.y + 42, c.width - 12, 40), "<size=12>" + (shopQty > 1 ? shopQty + " adet = <color=#ffd560>" + BulkTime(DiamondShop.SpeedSeconds[i]) + "</color>" : DiamondShop.KindName(shopSpeedKind) + " parşömeni") + "\nÇantada: " + bag[i] + "</size>", UiTheme.Center);
                if (!BuyButton(new Rect(c.x + 10, c.yMax - 50, c.width - 20, 42), DiamondShop.SpeedCosts[i] * shopQty)) continue;
                int q = shopQty; var sk = shopSpeedKind;
                if (g.Shop.TryBuySpeed(i, out var err, q, sk)) { Sync("buyspeed " + i + " " + q + " " + (int)sk); Bought((q > 1 ? q + " x " : "") + name + " " + DiamondShop.KindName(sk).ToLowerInvariant() + " parşömeni"); } else Notice(err);
            }
        }

        private void DrawShopBoost(Rect area)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 22), "<size=13><color=#c8d4e8>Tüm kaynak üretimi iki katına çıkar. Daha düşük artışlar (+%10, +%25, +%50) görevlerden ve çarktan kazanılır.</color></size>");
            float cw = (area.width - 24f) / 3f, ch = Mathf.Min(170f, (area.height - 40f) / 2f);
            for (int i = 0; i < DiamondShop.BoostHours.Length; i++)
            {
                var c = new Rect(area.x + (i % 3) * (cw + 12f), area.y + 28f + (i / 3) * (ch + 10f), cw, ch);
                int idx = DiamondShop.BoostIndex(i, DiamondShop.TopBoost);
                RD(c, new Color(0.12f, 0.16f, 0.26f, 0.72f), 0f, 12f);
                GUI.Label(new Rect(c.x + 6, c.y + 10, c.width - 12, 30), "<size=19><b>" + DiamondShop.BoostHours[i] + " saat  <color=#8fe07a>+%" + DiamondShop.BoostPct[DiamondShop.TopBoost] + "</color></b></size>", UiTheme.Center);
                GUI.Label(new Rect(c.x + 6, c.y + 42, c.width - 12, 40), "<size=12>Üretim hızlandırma parşömeni\nÇantada: " + g.Shop.Boost[idx] + "</size>", UiTheme.Center);
                if (!BuyButton(new Rect(c.x + 10, c.yMax - 50, c.width - 20, 42), DiamondShop.BoostCost(i))) continue;
                if (g.Shop.TryBuyBoost(i, out var err)) { Sync("buyboost " + i); Bought(DiamondShop.BoostName(idx)); } else Notice(err);
            }
        }

        /// <summary>Elmas yetmese de dokunulur: nedeni ekran ortasında bildirimle yazar.</summary>
        private bool BuyButton(Rect b, int cost)
        {
            uiRects.Add(b);
            bool hit = GUI.Button(b, "<size=14>      " + cost + "</size>", g.Shop.Diamonds >= cost ? UiTheme.BtnGreen : GUI.skin.button);
            GUI.DrawTexture(new Rect(b.center.x - 34f, b.center.y - 12f, 24f, 24f), UiTheme.GemIcon());
            return hit;
        }

        private void Bought(string what) { Toast(what + " alındı (Çantam)"); Sfx.Play(Sfx.Id.Reward, 0.7f, 0.1f); LastSave(); }

        private void DrawBag(Rect area)
        {
            var s = g.Shop;
            var works = new List<KeyValuePair<object, string>>();
            for (int i = 0; i < g.Jobs.Count && i < g.Builders; i++) works.Add(new KeyValuePair<object, string>(g.Jobs[i], JobName(g.Jobs[i]) + "\n" + Dur(g.Jobs[i].RemainingSeconds)));
            foreach (var a in g.Research.Active) { var d = ResearchCatalog.Get(a.Id); works.Add(new KeyValuePair<object, string>(a, "Araştırma: " + (d != null ? d.Name : a.Id) + "\n" + Dur(a.RemainingSeconds))); }
            if (g.CountBuildings(BuildingType.Barracks) > 0)
            {
                int total = 0;
                foreach (var q in g.Queue.Items) total += q.RemainingSeconds;
                works.Add(new KeyValuePair<object, string>(g.Queue, "Eğitim sırası (" + g.Queue.Items.Count + ")\n" + (total > 0 ? Dur(total) : "Birikmiş süre: " + Dur(s.TrainBank))));
            }
            if (!works.Exists(k => ReferenceEquals(k.Key, shopWork))) shopWork = null; // biten işin yerine başkası kendiliğinden seçilmez

            DragScroll(area, ref scrollPos);
            GUILayout.BeginArea(area);
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            float cw = area.width - 28f;
            UiTheme.SectionHeaderLayout("SÜRE KISALTMA: önce işi seç, sonra parşömene dokun", cw);
            if (works.Count == 0) GUILayout.Label("<size=13>Şu an süren yükseltme, araştırma ya da eğitim yok.</size>");
            for (int i = 0; i < works.Count; i += 3)
            {
                GUILayout.BeginHorizontal();
                for (int k = i; k < i + 3 && k < works.Count; k++)
                    if (GUILayout.Button("<size=12>" + works[k].Value + "</size>", ReferenceEquals(works[k].Key, shopWork) ? UiTheme.BtnOn : GUI.skin.button, GUILayout.Width(cw / 3f - 6f), GUILayout.Height(44))) shopWork = works[k].Key;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(6);
            var kind = DiamondShop.KindOf(g, shopWork); // seçili işe uyan tür; iş seçilmemişse yapı
            var bag = s.Bag(kind);
            GUILayout.Label("<size=13><color=#ffd560>" + DiamondShop.KindName(kind) + " parşömenleri</color>" + (shopWork == null ? "  <color=#c8d4e8>(işi seçince ona uyan parşömenler görünür)</color>" : "") + "</size>");
            GUILayout.Space(8); // adet rozetleri yazının üstüne binmesin
            for (int row = 0; row < bag.Length; row += 4)
            {
                GUILayout.BeginHorizontal();
                for (int i = row; i < row + 4; i++)
                {
                    string name = DiamondShop.TimeName(DiamondShop.SpeedSeconds[i]);
                    GUILayout.Space(4);
                    var br = GUILayoutUtility.GetRect(cw / 4f - 10f, 46f, GUILayout.Width(cw / 4f - 10f), GUILayout.Height(46f));
                    if (!ScrollBtn(br, (int)kind, name, bag[i])) continue;
                    string sl = SpeedLine(i, shopWork); if (s.TryUseSpeed(g, i, shopWork, out var err)) { Sync(sl); PlayScrollFx(br, new Vector2(br.center.x, br.y - 60f), (int)kind, "-" + name); Toast(name + " kısaltıldı"); dirty = true; LastSave(); } else Notice(err);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);
            UiTheme.SectionHeaderLayout("ÜRETİM HIZLANDIRMA", cw);
            for (int p = s.BoostLeft.Length - 1; p >= 0; p--)
                if (s.BoostLeft[p] > 0) GUILayout.Label("<size=13><color=#8fe07a>+%" + DiamondShop.BoostPct[p] + "  kalan " + Dur(s.BoostLeft[p]) + (s.ActiveBoost == p ? "  (çalışıyor)" : "  (sırada)") + "</color></size>");
            bool any = false;
            for (int i = 0; i < s.Boost.Length; i++)
            {
                if (s.Boost[i] <= 0) continue;
                any = true;
                if (!GUILayout.Button("<size=13>" + DiamondShop.BoostName(i) + "  x" + s.Boost[i] + "   KULLAN</size>", UiTheme.BtnGreen, GUILayout.Width(Mathf.Min(cw, 420f)), GUILayout.Height(40))) continue;
                if (s.TryUseBoost(i, out var err)) { Sync("useboost " + i); Toast(DiamondShop.BoostName(i) + " eklendi"); LastSave(); } else Notice(err);
            }
            if (!any) GUILayout.Label("<size=13>Çantada üretim parşömeni yok.</size>");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private string JobName(UpgradeJob j)
        {
            switch (j.Kind)
            {
                case JobKind.Soldier: return ContentCatalog.Soldier(j.Soldier).Name + " Sv " + j.TargetLevel;
                case JobKind.Building: return (g.Buildings.TryGetValue(j.Pos, out var b) ? ContentCatalog.Building(b.Type).Name : "Yapı") + " Sv " + j.TargetLevel;
                case JobKind.Road: return "Yol geliştirme";
                case JobKind.TowerElement: return "Kule geliştirmesi";
                default: return (g.Towers.TryGetValue(j.Pos, out var t) ? ContentCatalog.Tower(t.Type).Name : "Kule") + " Sv " + j.TargetLevel;
            }
        }
    }
}
