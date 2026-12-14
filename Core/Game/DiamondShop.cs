using System;
using GameCore.Progression;

namespace GameCore.Game
{
    public enum WheelKind { Speed, Boost, Diamonds, TrainSpeed, ResearchSpeed, Resource } // son ikisi 13.12.2026 (approved #181)

    /// <summary>Süre parşömeni türü (kullanıcı isteği 11.12.2026): her tür yalnızca kendi işini kısaltır.</summary>
    public enum SpeedKind { Build = 0, Train = 1, Research = 2 }

    /// <summary>Ödül. Value: süre parşömeni sırası, üretim parşömeni sırası, elmas sayısı ya da kaynak (tür × 100 + deponun yüzdesi).</summary>
    public struct WheelPrize { public WheelKind Kind; public int Value; }

    /// <summary>
    /// Elmas, Elmas Mağazası ve parşömen çantası (approved #123). Fiyatlar GEÇİCİ. Gerçek parayla satış yok.
    /// Üretim parşömenleri yüzdeye göre ayrı sayaç tutar: en yüksek yüzde çalışır, düşükler bekler (satın alınan süre kaybolmaz).
    /// </summary>
    public sealed class DiamondShop
    {
        public static readonly int[] SpeedSeconds = { 60, 180, 300, 600, 3600, 7200, 21600, 43200 };
        public static readonly int[] SpeedCosts = { 1, 2, 3, 5, 20, 36, 96, 180 }; // approved #186: uzun parşömenin dakikası daha ucuz
        public static readonly int[] BoostHours = { 1, 2, 3, 6, 12, 24 };
        public static readonly int[] BoostPct = { 10, 25, 50, 100 };
        /// <summary>Mağazada yalnızca en yüksek derece (+%100) satılır; düşükler görevlerden kazanılır (approved #125).</summary>
        public const int TopBoost = 3;
        private const int BoostCostPerHour = 10;
        private static readonly int[] BoostHourDiscountPct = { 100, 95, 92, 88, 82, 75 };
        /// <summary>Gerçek parayla satılacak elmas paketleri (approved #124). Miktarlar GEÇİCİ, fiyat yok; ödeme ve sunucu doğrulaması kurulana kadar satılmaz.</summary>
        public static readonly int[] PackDiamonds = { 100, 550, 1200, 2500, 6500, 14000 };
        /// <summary>Planlanan fiyat (ABD senti, approved #186). Satış açılınca ekranda mağazanın verdiği yerel fiyat yazmalı.</summary>
        public static readonly int[] PackUsdCents = { 99, 499, 999, 1999, 4999, 9999 };
        public const int MaxCount = 9999, MaxBoostSeconds = 30 * 86400;

        public int Diamonds;
        /// <summary>Yapı/kule/yol/asker yükseltme parşömenleri.</summary>
        public readonly int[] Speed = new int[SpeedSeconds.Length];
        public readonly int[] TrainSpeed = new int[SpeedSeconds.Length];
        /// <summary>Kullanılmış eğitim parşömeninden artan saniye (approved #183): sonraki üretimde kendiliğinden harcanır.</summary>
        public int TrainBank;
        public readonly int[] ResearchSpeed = new int[SpeedSeconds.Length];
        public int[] Bag(SpeedKind k) => k == SpeedKind.Train ? TrainSpeed : k == SpeedKind.Research ? ResearchSpeed : Speed;
        public static string KindName(SpeedKind k) => k == SpeedKind.Train ? "Eğitim" : k == SpeedKind.Research ? "Araştırma" : "Yapı";
        /// <summary>İşin hangi parşömenle kısaldığı: eğitim sırası, araştırma, ötekiler yapı.</summary>
        public static SpeedKind KindOf(GameState g, object work) => work != null && ReferenceEquals(work, g.Queue) ? SpeedKind.Train : work is ActiveResearch ? SpeedKind.Research : SpeedKind.Build;
        /// <summary>[saat * 4 + yüzde] parşömen adedi.</summary>
        public readonly int[] Boost = new int[BoostHours.Length * BoostPct.Length];
        public readonly int[] BoostLeft = new int[BoostPct.Length];

        public static int BoostIndex(int hour, int pct) => hour * BoostPct.Length + pct;
        /// <summary>Mağaza fiyatı: hour = BoostHours sırası (+%100).</summary>
        public static int BoostCost(int hour) => BoostCostPerHour * BoostHours[hour] * BoostHourDiscountPct[hour] / 100;

        /// <summary>Görevin parşömen ödülü (approved #125, GEÇİCİ): günlük 1 saat +%10; kilometre taşı basamak 1: +%10, 2-3: +%25, 4+: +%50; 5. basamaktan sonra 2 saat.</summary>
        public static int QuestBoost(QuestDef q)
        {
            if (q.Kind == QuestKind.Daily) return BoostIndex(0, 0);
            if (q.Kind == QuestKind.Weekly) return BoostIndex(1, 1); // haftalık: 2 saat +%25 (approved #172)
            int tier = int.Parse(q.Id.Substring(q.Id.LastIndexOf('_') + 1));
            return BoostIndex(tier >= 5 ? 1 : 0, tier <= 1 ? 0 : tier <= 3 ? 1 : 2);
        }

        public void AddBoost(int i) => Boost[i] = Math.Min(MaxCount, Boost[i] + 1);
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

        /// <summary>Süre parşömeni al; count ile toplu alım (approved #129): ya hepsi alınır ya hiçbiri.</summary>
        public bool TryBuySpeed(int i, out string error, int count = 1, SpeedKind kind = SpeedKind.Build)
        {
            if (i < 0 || i >= Speed.Length || kind < SpeedKind.Build || kind > SpeedKind.Research) { error = "Geçersiz"; return false; }
            return Buy(Bag(kind), i, SpeedCosts[i], out error, count);
        }

        public bool TryBuyBoost(int hour, out string error)
        {
            if (hour < 0 || hour >= BoostHours.Length) { error = "Geçersiz"; return false; }
            return Buy(Boost, BoostIndex(hour, TopBoost), BoostCost(hour), out error);
        }

        private bool Buy(int[] bag, int i, int unitCost, out string error, int count = 1)
        {
            error = null;
            if (count < 1) { error = "Geçersiz"; return false; }
            if (count > MaxCount - bag[i]) { error = "Çantada yer yok"; return false; }
            long cost = (long)unitCost * count;
            if (Diamonds < cost) { error = "Yetersiz elmas: " + Diamonds + " / " + cost; return false; }
            Diamonds -= (int)cost; bag[i] += count;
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

        // ---------- Çark (approved #126, #128, #181; ödül, ağırlık ve bedel GEÇİCİ) ----------
        public const int SpinCost = 15;
        public static readonly string[] TierNames = { "Sıradan", "Nadir", "Destansı", "Efsane" };
        /// <summary>Dilimlerin ödül seviyesi (renk).</summary>
        public static readonly int[] WheelTiers = { 0, 1, 0, 2, 0, 1, 0, 3 };

        /// <summary>Çark seviyesi: çevirdikçe artar (5, 15, 30, 50, 75, 105, 140, 180, 225 çevirme). Yükseldikçe iyi dilimlerin şansı, parşömenlerin süresi ve kaynak miktarı büyür.</summary>
        public const int MaxWheelLevel = 10;
        public static int SpinsFor(int wheelLevel) => 5 * wheelLevel * (wheelLevel - 1) / 2;
        public static int WheelLevel(int spinCount) { int l = 1; while (l < MaxWheelLevel && spinCount >= SpinsFor(l + 1)) l++; return l; }
        /// <summary>Dilim başına şans (%), ödül seviyesine göre; 8 dilimin toplamı her çark seviyesinde 100.</summary>
        public static int[] TierWeights(int wheelLevel) => new[] { 17 - wheelLevel, 11 + wheelLevel, 8 + wheelLevel, 2 + wheelLevel };

        /// <summary>Ödül havuzu, ödül seviyesine göre. up: çark seviyesiyle uzayan süre (0-2 basamak). +%100 üretim yalnızca mağazada (approved #125). En çok elmas çıksa bile ortalama bedelin altında kalır.</summary>
        private static WheelPrize[][] WheelPool(int wheelLevel)
        {
            int up = wheelLevel >= 8 ? 2 : wheelLevel >= 4 ? 1 : 0;
            WheelPrize S(int i) => new WheelPrize { Kind = WheelKind.Speed, Value = i + up };
            WheelPrize T(int i) => new WheelPrize { Kind = WheelKind.TrainSpeed, Value = i + up };
            WheelPrize A(int i) => new WheelPrize { Kind = WheelKind.ResearchSpeed, Value = i + up };
            WheelPrize P(int hour, int pct) => new WheelPrize { Kind = WheelKind.Boost, Value = BoostIndex(hour + up, pct) };
            WheelPrize R(int type, int pct) => new WheelPrize { Kind = WheelKind.Resource, Value = type * 100 + pct * (9 + wheelLevel) / 10 };
            return new[]
            {
                new[] { S(0), S(1), T(0), T(1), A(0), A(1), P(0, 0), R(0, 5), R(1, 5), D(3) },
                new[] { S(3), T(3), A(3), P(0, 1), P(1, 1), R(0, 12), R(1, 12), R(2, 10), R(3, 10), D(10) },
                new[] { S(4), T(4), A(4), P(0, 2), P(1, 2), P(2, 1), R(0, 25), R(1, 25), R(2, 20), R(3, 20), D(25) },
                new[] { S(5), T(5), A(5), P(3, 2), P(3, 1), R(2, 50), R(3, 50), D(100) },
            };
        }
        private static WheelPrize S(int i) => new WheelPrize { Kind = WheelKind.Speed, Value = i };
        private static WheelPrize P(int hour, int pct) => new WheelPrize { Kind = WheelKind.Boost, Value = BoostIndex(hour, pct) };
        private static WheelPrize D(int n) => new WheelPrize { Kind = WheelKind.Diamonds, Value = n };

        public int LastSpinDay = -1;
        /// <summary>Toplam çevirme; çarkın içeriğini ve sonucu belirler (kaydı yeniden yüklemek değiştirmez).</summary>
        public int SpinCount;

        public static string PrizeName(WheelPrize p) =>
            p.Kind == WheelKind.Diamonds ? p.Value + " elmas" : p.Kind == WheelKind.Speed ? TimeName(SpeedSeconds[p.Value]) + " süre kısaltma"
            : p.Kind == WheelKind.TrainSpeed ? TimeName(SpeedSeconds[p.Value]) + " eğitim parşömeni"
            : p.Kind == WheelKind.ResearchSpeed ? TimeName(SpeedSeconds[p.Value]) + " araştırma parşömeni"
            : p.Kind == WheelKind.Resource ? GameState.ResName((GameCore.Economy.ResourceType)(p.Value / 100)) + ": deponun %" + p.Value % 100 + " kadarı" : BoostName(p.Value);

        /// <summary>Çarkın o anki 8 dilimi: her çevirmeden sonra yenilenir, aynı ödül iki dilimde olmaz; oyuncunun açmadığı kaynak çıkmaz.</summary>
        public static WheelPrize[] WheelBoard(int spinCount, int playerLevel = GameRules.MaxLevel)
        {
            var cfg = GameCore.Economy.ResourceConfig.CreateDefault();
            var pools = WheelPool(WheelLevel(spinCount));
            var rng = new GameCore.Combat.DeterministicRng(15485863 + spinCount * 101);
            var left = new System.Collections.Generic.List<WheelPrize>[pools.Length];
            for (int t = 0; t < left.Length; t++) 
            {
                left[t] = new System.Collections.Generic.List<WheelPrize>(pools[t]);
                left[t].RemoveAll(p => p.Kind == WheelKind.Resource && !GameCore.Economy.ResourceRules.IsUnlocked(cfg, (GameCore.Economy.ResourceType)(p.Value / 100), playerLevel));
            }
            var board = new WheelPrize[WheelTiers.Length];
            for (int i = 0; i < board.Length; i++)
            {
                var pool = left[WheelTiers[i]];
                int k = rng.Next(pool.Count);
                board[i] = pool[k]; pool.RemoveAt(k);
            }
            return board;
        }

        /// <summary>Bugünün ücretsiz hakkı duruyor mu. Gün yalnızca ileri gider: saat geri alınınca ikinci hak olmaz.</summary>
        public bool FreeSpin(int dayIndex) => dayIndex > LastSpinDay;

        /// <summary>Günün ilk çevirmesi ücretsiz, sonrakiler SpinCost elmas. Ödül hemen verilir, çark yenilenir.</summary>
        public bool TrySpin(GameState g, int dayIndex, out int slot, out string error)
        {
            slot = -1; error = null;
            bool free = FreeSpin(dayIndex);
            if (!free && Diamonds < SpinCost) { error = "Yetersiz elmas: " + Diamonds + " / " + SpinCost + " (ücretsiz hak yarın yenilenir)"; return false; }
            var weights = TierWeights(WheelLevel(SpinCount));
            int roll = new GameCore.Combat.DeterministicRng(104729 + SpinCount * 37).Next(100);
            for (slot = 0; roll >= weights[WheelTiers[slot]]; slot++) roll -= weights[WheelTiers[slot]];
            var p = WheelBoard(SpinCount, g.Level)[slot];
            if (free) LastSpinDay = dayIndex; else Diamonds -= SpinCost;
            SpinCount++;
            g.Grant(p);
            return true;
        }

        // ---------- Günlük giriş ödülü (approved #138; ödüller GEÇİCİ) ----------
        /// <summary>7 günlük döngü; gün kaçırmak sırayı bozmaz. +%100 üretim yalnızca mağazada (#125).</summary>
        public static readonly WheelPrize[] LoginPrizes = { S(1), P(0, 0), D(5), S(3), P(0, 1), S(4), D(25) };
        public int LastLoginDay = -1, LoginCount;

        public bool LoginReady(int dayIndex) => dayIndex > LastLoginDay;

        public bool TryClaimLogin(int dayIndex, out WheelPrize prize, out string error)
        {
            prize = LoginPrizes[LoginCount % LoginPrizes.Length]; error = null;
            if (!LoginReady(dayIndex)) { error = "Bugünün ödülünü aldın; yenisi yarın"; return false; }
            LastLoginDay = dayIndex; LoginCount++;
            Grant(prize);
            return true;
        }

        /// <summary>Çantaya giren ödüller; kaynak ödülü cüzdan ister (GameState.Grant).</summary>
        public void Grant(WheelPrize p)
        {
            if (p.Kind == WheelKind.Diamonds) Diamonds += p.Value;
            else if (p.Kind == WheelKind.Speed) Speed[p.Value] = Math.Min(MaxCount, Speed[p.Value] + 1);
            else if (p.Kind == WheelKind.TrainSpeed) TrainSpeed[p.Value] = Math.Min(MaxCount, TrainSpeed[p.Value] + 1);
            else if (p.Kind == WheelKind.ResearchSpeed) ResearchSpeed[p.Value] = Math.Min(MaxCount, ResearchSpeed[p.Value] + 1);
            else if (p.Kind == WheelKind.Boost) AddBoost(p.Value);
        }

        /// <summary>Süre parşömenini seçilen süren işe uygular: UpgradeJob, ActiveResearch ya da eğitim sırası (GameState.Queue).</summary>
        public bool TryUseSpeed(GameState g, int i, object work, out string error)
        {
            error = null;
            var bag = Bag(KindOf(g, work));
            if (i < 0 || i >= bag.Length || bag[i] <= 0) { error = "Bu işe uyan " + KindName(KindOf(g, work)).ToLowerInvariant() + " parşömenin yok"; return false; }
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
                if (TrainBank > MaxBoostSeconds) { error = "Birikmiş eğitim süresi dolu: önce asker eğit"; return false; }
                TrainBank += sec; g.SpendTrainBank();
            }
            else { error = "Önce hızlandırılacak işi seç"; return false; }
            bag[i]--;
            return true;
        }
    }
}
