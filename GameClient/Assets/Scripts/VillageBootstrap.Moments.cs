using UnityEngine;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;

namespace GameClient
{
    /// <summary>Küçük anlar (approved #172, #177): sıradaki adım satırı, savaş sonu ekleri, gün adları.</summary>
    public sealed partial class VillageBootstrap
    {
        private bool dailyOpened; private float quitUntil;

        private static string EventName(int day)
        {
            switch (Calendar.EventOf(day))
            {
                case DayEvent.DoubleLoot: return "2 kat yağma";
                case DayEvent.ElementFestival: return "Element Festivali";
                case DayEvent.BossDay: return "Boss Günü";
                case DayEvent.TrainDay: return "Kışla Günü";
                case DayEvent.BuilderDay: return "Ustalar Günü";
                default: return "";
            }
        }

        private static string EventText(int day)
        {
            switch (Calendar.EventOf(day))
            {
                case DayEvent.DoubleLoot: return "Bütün saldırılarda yağma 2 kat";
                case DayEvent.ElementFestival: return "Kule elementi yarı fiyat";
                case DayEvent.BossDay: return "Günün ilk boss zaferi ek parşömen verir";
                case DayEvent.TrainDay: return "Asker eğitimi yarı sürede biter";
                case DayEvent.BuilderDay: return "Yapı yükseltmeleri %25 daha kısa";
                default: return "Yarın Boss Günü: bosslar ek ödül verir";
            }
        }

        /// <summary>Alt ortada tek satır: şimdi ne yapabilirsin (Bugün sayfasıyla aynı liste).</summary>
        private void DrawNextStep(float w, float h)
        {
            var l = ReadyList();
            if (l.Count == 0) return;
            int i = l.Count == 1 ? 0 : (int)(Time.unscaledTime / 6f) % Mathf.Min(3, l.Count); // ilk üç iş sırayla görünür
            float k = Mathf.Clamp01((Time.unscaledTime % 6f) / 0.35f);
            var r = new Rect(16f, h - BarTop - 42f + (1f - k) * 14f, Mathf.Min(400f, w * 0.5f - 96f), 38f);
            uiRects.Add(r);
            var st = l[i].Claim ? UiTheme.BtnGreen : UiTheme.Skin.button; // hazır ödül yeşil düğme, iş önerisi mavi
            if (GUI.Button(Pressed(r), Fit(l[i].Text + "   >", 15, r.width - 24f, st), st)) { l[i].Go(); dirty = true; }
            if (l[i].Claim) Shine(r);
        }

        // ---------- Savaş sonu ----------
        private void SiegeResultLines(Rect box, ref float y)
        {
            Line(box, ref y, sim.BossDead ? BossSiege.All[siegeIndex].Boss + " devrildi" : "Boss kalan can: %" + (sim.BossUnit == null ? 100 : (int)(sim.BossUnit.Hp * 100L / sim.BossUnit.MaxHp)));
            if (!sim.BossDead && sim.BossUnit != null && sim.BossUnit.Hp * 100L < sim.BossUnit.MaxHp * 25L) Line(box, ref y, "<b><color=#a03010>Az kalmıştı!</color></b>");
            Line(box, ref y, "2 yıldız: köy hasarı %50 altı, 3 yıldız: %20 altı");
            if (specialWon.Length > 0) Line(box, ref y, "<b>Ödül: " + PrizeText(specialWon) + "</b>");
        }

        private void ResultExtras(Rect box, ref float y, float t)
        {
            var o = lastOutcome;
            if (o == null) return;
            if (!lastResult.Victory && lastResult.OverallDamagePct >= 60) Line(box, ref y, "<b><color=#a03010>Az kalmıştı! Zafere %" + (75 - lastResult.OverallDamagePct) + " kaldı</color></b>");
            if (g.Live["streak"] > 1) Line(box, ref y, "Galibiyet serisi: " + g.Live["streak"]);
            if (o.Guessed) Line(box, ref y, "Elementi doğru tahmin ettin: ek yağma");
            if (specialWon.Length > 0) Line(box, ref y, "<b>Ödül: " + PrizeText(specialWon) + "</b>");
            if (o.Chest.HasValue && t > 1.2f)
            {
                var c = new Rect(box.x + 24f, box.yMax - 108f, box.width - 48f, 44f); float k = EaseOutBack(Mathf.Clamp01((t - 1.2f) / 0.35f));
                c.y += (1f - k) * 24f;
                RD(c, new Color(0.55f, 0.36f, 0.1f, 0.97f), 0f, 10f); RD(c, GoldLine, 2f, 10f);
                PrizeIcon(new Rect(c.x + 10f, c.y + 6f, 32f, 32f), o.Chest.Value);
                GUI.Label(new Rect(c.x + 50f, c.y + 2f, c.width - 58f, 42f), "<size=14><b>SANDIK: " + DiamondShop.PrizeName(o.Chest.Value) + "</b></size>\n<size=11>Şans: sıradan %" + Live.ChestPct[0] + ", nadir %" + Live.ChestPct[1] + ", epik %" + Live.ChestPct[2] + ", efsane %" + Live.ChestPct[3] + "</size>");
            }
        }

        /// <summary>Az farkla kaybedilen köye yeniden saldırı.</summary>
        private void SameVillage()
        {
            var t = curTarget;
            CloseBattle();
            if (online) StartCoroutine(OnlineAttack(t.Difficulty, "again")); else StartBattle(t);
        }

        private static string SoldierHint(SoldierType t)
        {
            var d = ContentCatalog.Soldier(t);
            return d.Flying ? "Uçar: duvarları ve tuzakları aşar." : d.RangeMilli > 2000 ? "Uzaktan vurur: önünde dayanıklı asker olsun." : d.Mounted ? "Atlı: hızlı yürür." : "Yakın dövüşür: kule ateşini üstüne çeker.";
        }
    }
}
