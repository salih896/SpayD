using System;
using GameCore.Progression;

namespace GameCore.Game
{
    /// <summary>
    /// Elmas, Elmas Mağazası ve parşömen çantası (approved #123). Fiyatlar GEÇİCİ. Gerçek parayla satış yok.
    /// Üretim parşömenleri yüzdeye göre ayrı sayaç tutar: en yüksek yüzde çalışır, düşükler bekler (satın alınan süre kaybolmaz).
    /// </summary>
    public sealed class DiamondShop
    {
        public static readonly int[] SpeedSeconds = { 60, 180, 300, 600, 3600, 7200, 21600, 43200 };
        public static readonly int[] SpeedCosts = { 1, 3, 5, 9, 45, 85, 240, 450 };
        public static readonly int[] BoostHours = { 1, 2, 3, 6, 12, 24 };
        public static readonly int[] BoostPct = { 10, 25, 50, 100 };
        private static readonly int[] BoostCostPerHour = { 4, 9, 16, 30 };
        private static readonly int[] BoostHourDiscountPct = { 100, 95, 92, 88, 82, 75 };
        /// <summary>Gerçek parayla satılacak elmas paketleri (approved #124). Miktarlar GEÇİCİ, fiyat yok; ödeme ve sunucu doğrulaması kurulana kadar satılmaz.</summary>
        public static readonly int[] PackDiamonds = { 100, 500, 1200, 2500, 6500, 14000 };
        public const int MaxCount = 9999, MaxBoostSeconds = 30 * 86400;

        public int Diamonds;
        public readonly int[] Speed = new int[SpeedSeconds.Length];
        /// <summary>[saat * 4 + yüzde] parşömen adedi.</summary>
        public readonly int[] Boost = new int[BoostHours.Length * BoostPct.Length];
        public readonly int[] BoostLeft = new int[BoostPct.Length];

        public static int BoostCost(int i) => Math.Max(1, BoostCostPerHour[i % BoostPct.Length] * BoostHours[i / BoostPct.Length] * BoostHourDiscountPct[i / BoostPct.Length] / 100);
        public static string TimeName(int s) => s < 3600 ? s / 60 + " dk" : s / 3600 + " saat";
        public static string BoostName(int i) => BoostHours[i / BoostPct.Length] + " saat üretim +%" + BoostPct[i % BoostPct.Length];

        /// <summary>Şu an çalışan artışın BoostPct sırası, yoksa -1.</summary>
        public int ActiveBoost
        {
            get { for (int i = BoostPct.Length - 1; i >= 0; i--) if (BoostLeft[i] > 0) return i; return -1; }
        }

        /// <summary>Geçen süreyi sayaçlardan düşer; toplam ek üretimi (yüzde × saniye) döndürür.</summary>
        public long ConsumeBoost(int seconds)
        {
            long extra = 0;
            for (int i = BoostPct.Length - 1; i >= 0 && seconds > 0; i--)
            {
                int use = Math.Min(seconds, BoostLeft[i]);
                BoostLeft[i] -= use; seconds -= use;
                extra += (long)use * BoostPct[i];
            }
            return extra;
        }

        public bool TryBuySpeed(int i, out string error)
        {
            if (i < 0 || i >= Speed.Length) { error = "Geçersiz"; return false; }
            return Buy(Speed, i, SpeedCosts[i], out error);
        }

        public bool TryBuyBoost(int i, out string error)
        {
            if (i < 0 || i >= Boost.Length) { error = "Geçersiz"; return false; }
            return Buy(Boost, i, BoostCost(i), out error);
        }

        private bool Buy(int[] bag, int i, int cost, out string error)
        {
            error = null;
            if (bag[i] >= MaxCount) { error = "Çantada yer yok"; return false; }
            if (Diamonds < cost) { error = "Yetersiz elmas: " + Diamonds + " / " + cost; return false; }
            Diamonds -= cost; bag[i]++;
            return true;
        }

        public bool TryUseBoost(int i, out string error)
        {
            error = null;
            if (i < 0 || i >= Boost.Length || Boost[i] <= 0) { error = "Bu parşömenden yok"; return false; }
            int p = i % BoostPct.Length, add = BoostHours[i / BoostPct.Length] * 3600;
            if (BoostLeft[p] + add > MaxBoostSeconds) { error = "Bu artış en çok 30 gün biriktirilir"; return false; }
            Boost[i]--; BoostLeft[p] += add;
            return true;
        }

        /// <summary>Süre parşömenini seçilen süren işe uygular: UpgradeJob, ActiveResearch ya da eğitim sırası (GameState.Queue).</summary>
        public bool TryUseSpeed(GameState g, int i, object work, out string error)
        {
            error = null;
            if (i < 0 || i >= Speed.Length || Speed[i] <= 0) { error = "Bu parşömenden yok"; return false; }
            int sec = SpeedSeconds[i];
            if (work is UpgradeJob j)
            {
                int at = g.Jobs.IndexOf(j);
                if (at < 0) { error = "Bu iş bitti"; return false; }
                if (at >= g.Builders) { error = "Bu iş sırada bekliyor: başlayınca hızlandırabilirsin"; return false; }
                if (j.RemainingSeconds <= 1) { error = "Bu iş zaten bitiyor"; return false; }
                j.RemainingSeconds = Math.Max(1, j.RemainingSeconds - sec); // 1: sonraki saniyede normal yoldan biter
            }
            else if (work is ActiveResearch a)
            {
                bool found = false;
                foreach (var r in g.Research.Active) if (ReferenceEquals(r, a)) found = true;
                if (!found) { error = "Bu araştırma bitti"; return false; }
                if (a.RemainingSeconds <= 1) { error = "Bu araştırma zaten bitiyor"; return false; }
                a.RemainingSeconds = Math.Max(1, a.RemainingSeconds - sec);
            }
            else if (work != null && ReferenceEquals(work, g.Queue))
            {
                if (g.Queue.Items.Count == 0) { error = "Eğitim sırası boş"; return false; }
                int trained = g.Queue.Advance(sec, g.Inventory);
                if (trained > 0) g.Quests.Report(QuestEvent.SoldiersTrained, trained, g.Level);
            }
            else { error = "Önce hızlandırılacak işi seç"; return false; }
            Speed[i]--;
            return true;
        }
    }
}
