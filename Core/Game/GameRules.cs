using System;
using GameCore.Combat;
using GameCore.Economy;

namespace GameCore.Game
{
    /// <summary>
    /// Köy ekonomisi/yükseltme kuralları. TÜM SAYILAR GEÇİCİ (dengeleme aşamasında değişir; sonra JSON'a taşınır).
    /// Kural: maliyetler yalnızca oyuncu seviyesinde AÇIK kaynaklarla ifade edilir.
    /// </summary>
    public static class GameRules
    {
        public const int MaxLevel = 30;
        public const int StarterWood = 600;

        /// <summary>Kule hakkı (kullanıcı kararı 25.11.2026): 3 ile başlar; yalnızca Akademi "Kule Hakkı I-V" araştırmalarıyla +5 → en çok 8.</summary>
        public const int StartTowerSlots = 3, MaxTowerSlots = 8;
        /// <summary>Tuzak hakkı (kullanıcı isteği): başta 4, Akademi "Tuzak Ustalığı" araştırmasıyla 6.</summary>
        public const int StartTrapSlots = 2, ResearchTrapSlots = 6; // başta 2 tuzak (kullanıcı kararı 30.11.2026), Tuzak Hakkı I-II +2'şer
        /// <summary>Tuzak Ustalığı araştırması (GEÇİCİ): 12 saat; 3000 odun, 1500 taş.</summary>
        /// <summary>Köylü evi: başta 1, Akademi "Köylü Evi I-II" araştırmalarıyla en çok 3.</summary>
        public const int StartVillagerHouses = 1, MaxVillagerHouses = 4;

        /// <summary>Kışla (kullanıcı kararı 25.11.2026): 1. Sv3'te; 2. ve 3. Akademi "Kışla II-III" araştırmasıyla. Akademi: 1. Sv5'te, 2. "Akademi II" ile.</summary>
        public const int MaxBarracksCount = 3, MaxAcademyCount = 2;

        /// <summary>
        /// Yapı başına taban sayı 1 (kullanıcı kararı 25.11.2026): kaynak yapılarının 2. kopyası Ekonomi "Bölge II" araştırmasıyla
        /// (üretim + depo birlikte; en çok 2). Kışla/Akademi/Köylü evi hakları da araştırmayla (GameState.MaxCountOf).
        /// </summary>
        public const int MaxResourceBuildingCount = 2;
        public static int MaxBuildingCount(BuildingType t, int playerLevel = MaxLevel) => 1;

        /// <summary>Tipik oyuncunun o seviyedeki kule hakkı (Kule Hakkı araştırmalarını zamanla yapar). Yapay hedef köylerin kule sayısı buna bağlı.</summary>
        public static int ExpectedTowerSlots(int playerLevel) =>
            Math.Min(MaxTowerSlots, StartTowerSlots + (playerLevel >= 6 ? 1 : 0) + (playerLevel >= 10 ? 1 : 0) + (playerLevel >= 12 ? 1 : 0) + (playerLevel >= 18 ? 1 : 0) + (playerLevel >= 20 ? 1 : 0));

        /// <summary>
        /// Askerin orduda kapladığı yer: güce göre (kullanıcı isteği 12.12.2026 "askerlerin güç dengesine göre kapladıkları yerleri tekrar belirle").
        /// Güç = can×hasar (zırh, alan, menzil, uçma dahil) ve savaş simülasyonunda %50 yıkım için gereken asker sayısı; Uzun Kılıç = 1.
        /// </summary>
        public static int Housing(SoldierType t)
        {
            switch (t)
            {
                case SoldierType.Spearman: case SoldierType.Assassin: case SoldierType.Bomber: case SoldierType.Mage: case SoldierType.Fairy: return 2;
                case SoldierType.Cavalry: case SoldierType.Shieldbearer: case SoldierType.Healer: case SoldierType.Crossbowman: return 3;
                case SoldierType.Giant: case SoldierType.Catapult: case SoldierType.Ram: return 4;
                case SoldierType.DragonRider: return 12;
                default: return 1; // Uzun Kılıç, Okçu, Goblin
            }
        }

        /// <summary>Tipik oyuncunun kışla seviyeleri toplamı (yapay ordu büyüklüğü için).</summary>
        public static int ExpectedBarracksLevelSum(int playerLevel) => playerLevel < 3 ? 0 : Curve(BarracksCurve, playerLevel);

        // Denge botunun ölçtüğü tipik ilerleme (docs/balance-report.txt, 12.12.2026 #172): {oyuncu seviyesi, değer x10}; arası doğrusal.
        // Asker ve Kışla ayrı: Sv5-7'de Kışla hızlı, asker yavaş artıyor; tek eğri Normal hedefi %29 zafere düşürüyordu.
        private static readonly int[,] SoldierCurve = { { 1, 10 }, { 4, 10 }, { 5, 15 }, { 8, 31 }, { 10, 41 }, { 15, 84 }, { 20, 114 }, { 25, 190 }, { 30, 258 } };
        private static readonly int[,] BarracksCurve = { { 3, 10 }, { 5, 20 }, { 8, 48 }, { 10, 60 }, { 15, 110 }, { 20, 330 }, { 25, 570 }, { 30, 870 } };
        private static int Curve(int[,] c, int level)
        {
            int n = c.GetLength(0);
            if (level <= c[0, 0]) return c[0, 1] / 10;
            for (int i = 1; i < n; i++)
                if (level <= c[i, 0]) return (c[i - 1, 1] + (c[i, 1] - c[i - 1, 1]) * (level - c[i - 1, 0]) / (c[i, 0] - c[i - 1, 0]) + 4) / 10;
            return c[n - 1, 1] / 10;
        }

        /// <summary>
        /// O oyuncu seviyesindeki tipik aktif oyuncunun ASKER seviyesi (denge simülasyonundan kalibre,
        /// bkz. docs/balance-report.txt). Yapay hedef köyler ve günlük baskın gücü buna bağlıdır; ham oyuncu seviyesine değil.
        /// </summary>
        public static int ExpectedStructureLevel(int playerLevel)
        {
            int l = Math.Max(1, Math.Min(MaxLevel, playerLevel));
            return Math.Max(1, Math.Min(MaxStructureLevel(l), Curve(SoldierCurve, l)));
        }

        /// <summary>Tipik oyuncunun KULE seviyesi (kule sayısı az olduğu için askerden hızlı yükselir). Hedef köy kuleleri buna bağlı.</summary>
        public static int ExpectedTowerLevel(int playerLevel)
        {
            int l = Math.Max(1, Math.Min(MaxLevel, playerLevel));
            return Math.Max(1, Math.Min(MaxStructureLevel(l), (l * l + 10 * l) / 40)); // Sv10→5, 15→9, 20→15, 25→21, 30→30 (100 günlük ilerleme)
        }

        /// <summary>Tuzak hasarı (%): asker canı seviyeyle büyürken tuzaklar sabit kalıyordu; tipik asker seviyesindeki büyümenin üçte biri eklenir (approved #135, GEÇİCİ).</summary>
        /// Tuzak askerle aynı ölçekte büyür; Sv4-10 arası kademeli 2 kata çıkar (approved #172: tuzaksız köye göre fark 0-2 puandı). İlk günlerin küçük ordusunu ezmesin diye Sv4'e kadar 1 kat.
        public static int TrapPowerPct(int playerLevel) => ContentCatalog.ScalePct(ExpectedStructureLevel(playerLevel)) * (6 + Math.Max(0, Math.Min(6, playerLevel - 4))) / 6;

        /// <summary>Yapı/kule seviyesi oyuncu seviyesini geçemez.</summary>
        public static int MaxStructureLevel(int playerLevel) => Math.Min(MaxLevel, playerLevel);

        public static ResourceCost Scale(ResourceCost c, ResourceConfig cfg, int level, int pct)
        {
            Func<ResourceType, int, int> f = (t, v) => ResourceRules.IsUnlocked(cfg, t, level) ? (int)((long)v * pct / 100) : 0;
            return new ResourceCost(f(ResourceType.Wood, c.Wood), f(ResourceType.Stone, c.Stone), f(ResourceType.Gold, c.Gold), f(ResourceType.Iron, c.Iron));
        }

        /// <summary>Kurma maliyeti (seviye 1 yapı). Kuleler katalogdaki BuildCost'u kullanır.</summary>
        public static ResourceCost BuildCostOf(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.VillagerHouse: return new ResourceCost(60);
                case BuildingType.Forest: return new ResourceCost(80);
                case BuildingType.LumberDepot: return new ResourceCost(100);
                case BuildingType.Barracks: return new ResourceCost(150);
                case BuildingType.StoneQuarry: return new ResourceCost(160, 60);
                case BuildingType.StoneDepot: return new ResourceCost(180, 80);
                case BuildingType.University: return new ResourceCost(300, 150);
                case BuildingType.GoldMine: return new ResourceCost(400, 250, 100);
                case BuildingType.Bank: return new ResourceCost(450, 300, 150);
                case BuildingType.IronMine: return new ResourceCost(800, 500, 300, 100);
                default: return new ResourceCost(900, 600, 350, 200);
            }
        }

        public static ResourceCost BuildCostOf(TowerType t) => ContentCatalog.Tower(t).BuildCost;

        /// <summary>Kuleye element uygulama (kullanıcı kararı 25.11.2026: 1-2 dk, biraz kaynak). GEÇİCİ: 90 sn; kule seviyesiyle artan küçük maliyet.</summary>
        public const int ElementApplySeconds = 90;
        public static ResourceCost ElementCost(int towerLevel, ResourceConfig cfg, int playerLevel) =>
            Scale(new ResourceCost(150, 75, 40, 20), cfg, playerLevel, 100 + 15 * Math.Max(0, towerLevel - 1));

        /// <summary>Hedef seviyeye (2..) yükseltme maliyeti.</summary>
        public static ResourceCost UpgradeCost(ResourceCost baseCost, int targetLevel, ResourceConfig cfg, int playerLevel, int upgradeCostReductionPermille)
        {
            int pct = (100 * targetLevel * targetLevel / 2 + 100) * (1000 - Math.Min(900, upgradeCostReductionPermille)) / 1000;
            return WoodCut(Scale(baseCost, cfg, playerLevel, pct));
        }

        /// <summary>Kurma ve yükseltmede odun maliyeti %20 düşük (approved #154). Eğitim, araştırma, yol ve onarım değişmez.</summary>
        public const int WoodCostPct = 80;
        public static ResourceCost WoodCut(ResourceCost c) => new ResourceCost((int)((long)c.Wood * WoodCostPct / 100), c.Stone, c.Gold, c.Iron);

        /// <summary>Kurma maliyeti: seviye ölçeği + odun indirimi.</summary>
        public static ResourceCost BuildCost(ResourceCost c, ResourceConfig cfg, int level) => WoodCut(Scale(c, cfg, level, 100));

        /// <summary>Yapı (bina, kule, duvar) yükseltme süresi çarpanı (approved #117: 5 kat → #120: 10 kat). Asker yükseltmesi ve araştırma etkilenmez.</summary>
        public const int StructureTimeMultiplier = 10;

        /// <summary>İlk seviyeler kısa sürer (approved #150): Sv2 %35, Sv3 %55, Sv4 %75, Sv5 %90, sonrası %100.</summary>
        public static int EarlyLevelTimePct(int targetLevel) => targetLevel <= 2 ? 35 : targetLevel == 3 ? 55 : targetLevel == 4 ? 75 : targetLevel == 5 ? 90 : 100;

        /// <summary>Her yapının yükseltme süresi farklı (approved #150), %80–105.</summary>
        public static int TimePct(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.Forest: case BuildingType.VillagerHouse: return 80;
                case BuildingType.LumberDepot: case BuildingType.StoneDepot: return 85;
                case BuildingType.StoneQuarry: case BuildingType.Bank: return 90;
                case BuildingType.GoldMine: case BuildingType.IronDepot: return 95;
                case BuildingType.IronMine: return 100;
                default: return 105; // Kışla, Üniversite
            }
        }

        public static int TimePct(TowerType t)
        {
            switch (t)
            {
                case TowerType.Wall: return 80;
                case TowerType.Archer: return 85;
                case TowerType.Elf: return 90;
                case TowerType.Mage: return 95;
                case TowerType.Cannon: case TowerType.Ice: return 100;
                default: return 105; // Şimşek
            }
        }

        /// <summary>Yükseltme süresi (sn); Köy Gelişimi araştırması kısaltır.</summary>
        public static int UpgradeSeconds(int targetLevel, int buildTimeReductionPermille)
        {
            long s = targetLevel <= 2 ? 8 : targetLevel == 3 ? 18 : targetLevel == 4 ? 60 : 20L * targetLevel + 6L * targetLevel * targetLevel; // ilk yapı yükseltmeleri ~25 sn, 1,5 dk, 7 dk (approved #172)
            return (int)Math.Max(5, s * (1000 - Math.Min(900, buildTimeReductionPermille)) / 1000);
        }

        public static int Builders(int villagerHouses) => Math.Max(1, Math.Min(MaxVillagerHouses, villagerHouses)); // her köylü evi 1 köylü, başta 1 (11.12.2026)

        /// <summary>Ordu kapasitesi (yer birimi; asker türüne göre 1-10 yer kaplar). Kışla seviyeleri toplamına bağlı;
        /// Akademi açılınca (Sv5) %25 artar: savunma araştırmasıyla gelen ek kule/tuzak hakkını dengeler (approved #149).</summary>
        public static int ArmyCapacity(int barracksLevelSum, int playerLevel)
        {
            if (barracksLevelSum <= 0) return 0;
            int c = 20 + barracksLevelSum * 4;
            return playerLevel >= ArmyBonusLevel ? c * (100 + ArmyBonusPct) / 100 : c;
        }
        public const int ArmyBonusLevel = 5, ArmyBonusPct = 25;

        // ---- Üretim ve depo ----
        public static ResourceType? ProducedBy(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.Forest: return ResourceType.Wood;
                case BuildingType.StoneQuarry: return ResourceType.Stone;
                case BuildingType.GoldMine: return ResourceType.Gold;
                case BuildingType.IronMine: return ResourceType.Iron;
                default: return null;
            }
        }

        /// <summary>Seviye 1 bir üretim binasının saatlik verimi.</summary>
        public static int BasePerHour(ResourceType t)
        {
            switch (t)
            {
                case ResourceType.Wood: return 450; // approved #152: 1500 → 450 (%70 düşük)
                case ResourceType.Stone: return 900;
                case ResourceType.Gold: return 500;
                default: return 300;
            }
        }

        public static int BaseCapacity(ResourceType t)
        {
            switch (t) { case ResourceType.Wood: return 1000; case ResourceType.Stone: return 600; case ResourceType.Gold: return 600; default: return 350; } // odun/taş 12.12.2026: depo asıl kapı
        }

        /// <summary>
        /// Depo kapasitesi. Altın/demir: Sv N, Sv N+1'in en pahalı yükseltmesini %10 payla alır (approved #155).
        /// Odun/taş (kullanıcı isteği 12.12.2026 "oyun başlangıcında 2 tane yapı yükseltince odun az kalsın ... diğer köylü evleri açıldığında
        /// 5-6 tane yapı geliştirebilsin full depo ile"): tipik oyuncunun dolu depoları o seviyede açık yapıların ortalama yükseltmesinden
        /// başta ~2,3, 4. köylüyle (Sv25) ~5,5 tane alır. Tek depo + tipik Geniş Depolar araştırmasıyla da en pahalı yükseltme sığar: oyun tıkanmaz.
        /// </summary>
        public static int DepotCapacity(ResourceType t, int depotLevel)
        {
            if (depotLevel <= 0) return 0;
            if (t != ResourceType.Wood && t != ResourceType.Stone)
                return Math.Max(0, (int)Math.Min(int.MaxValue / 4, (long)MaxUpgradeCost(t, depotLevel + 1) * 110 / 100) - BaseCapacity(t));
            if (woodStoneDepot == null)
            {
                // yükseltme kapasiteyi asla düşürmez: her seviye öncekinden en az %5 fazla (2. depo varsayımı Sv14/Sv20'de depo başına payı yarıya indiriyordu)
                var c = new int[2, MaxLevel + 1];
                for (int k = 0; k < 2; k++) for (int lv = 1; lv <= MaxLevel; lv++) c[k, lv] = (int)Math.Max(RawWoodStoneDepot((ResourceType)k, lv), (long)c[k, lv - 1] * 105 / 100);
                woodStoneDepot = c;
            }
            return woodStoneDepot[(int)t, Math.Min(depotLevel, MaxLevel)];
        }

        private static int[,] woodStoneDepot;

        private static int RawWoodStoneDepot(ResourceType t, int d)
        {
            int sp = 1000 + TypicalStoragePermille(d);
            long typ = (long)TypicalUpgradeCost(t, d) * UpgradesPerDepotX10(d) / 10 * 1000 / sp; // araştırma bonusu öncesi tipik toplam
            long perDepot = (typ - BaseCapacity(t)) / TypicalDepots(t, d);
            long solo = (long)MaxUnlockedUpgradeCost(t, d) * 105 / 100 * 1000 / sp - BaseCapacity(t);
            return (int)Math.Min(int.MaxValue / 4, Math.Max(300L * d, Math.Max(perDepot, solo)));
        }

        /// <summary>Dolu depoların alacağı ortalama yükseltme sayısı ×10: Sv4'e kadar 2,3, Sv25'te (4. köylü) 5,5.</summary>
        public static int UpgradesPerDepotX10(int depotLevel) => 23 + 32 * Math.Min(21, Math.Max(0, depotLevel - 4)) / 21;

        /// <summary>Tipik oyuncunun Geniş Depolar bonusu (‰): Akademi oyuncudan ~4 seviye geride, araştırma 2 seviyede bir +%4.</summary>
        public static int TypicalStoragePermille(int level) => 40 * Math.Min(15, Math.Max(0, (level - 4) / 2));

        /// <summary>Tipik depo sayısı: 2. kereste deposu ~Sv14, 2. taş deposu ~Sv20 (Ekonomi araştırması).</summary>
        public static int TypicalDepots(ResourceType t, int level) => (t == ResourceType.Wood && level >= 14) || (t == ResourceType.Stone && level >= 20) ? 2 : 1;

        private static int[,] typCostCache, maxUnlockedCache;

        /// <summary>Oyuncu Sv L'de açık bina/kulelerin Sv L+1'e ortalama yükseltme maliyeti (bu kaynağı kullananlar).</summary>
        public static int TypicalUpgradeCost(ResourceType t, int level) { FillUnlockedCosts(); return typCostCache[(int)t, Math.Max(1, Math.Min(MaxLevel, level))]; }

        /// <summary>Oyuncu Sv L'de açık bina/kulelerin Sv L+1'e en pahalı yükseltmesi.</summary>
        public static int MaxUnlockedUpgradeCost(ResourceType t, int level) { FillUnlockedCosts(); return maxUnlockedCache[(int)t, Math.Max(1, Math.Min(MaxLevel, level))]; }

        private static void FillUnlockedCosts()
        {
            if (typCostCache != null) return;
            var avg = new int[4, MaxLevel + 1]; var mx = new int[4, MaxLevel + 1];
            var cfg = ResourceConfig.CreateDefault();
            for (int L = 1; L <= MaxLevel; L++)
            {
                var sum = new long[4]; var n = new int[4];
                void Take(ResourceCost b, int unlock)
                {
                    if (unlock > L) return;
                    var u = UpgradeCost(b, L + 1, cfg, MaxLevel, 0);
                    for (int i = 0; i < 4; i++)
                    {
                        int v = u.Get((ResourceType)i);
                        if (v <= 0) continue;
                        sum[i] += v; n[i]++; mx[i, L] = Math.Max(mx[i, L], v);
                    }
                }
                foreach (BuildingType b in Enum.GetValues(typeof(BuildingType))) Take(BuildCostOf(b), ContentCatalog.Building(b).UnlockLevel);
                foreach (TowerType tw in Enum.GetValues(typeof(TowerType))) if (ContentCatalog.Tower(tw).UnlockLevel < ContentCatalog.Removed) Take(ContentCatalog.Tower(tw).BuildCost, ContentCatalog.Tower(tw).UnlockLevel);
                for (int i = 0; i < 4; i++) avg[i, L] = n[i] > 0 ? (int)(sum[i] / n[i]) : 0;
            }
            maxUnlockedCache = mx; typCostCache = avg;
        }

        /// <summary>Üretim binasının iç deposu kaç saatlik üretim alır (approved #155).</summary>
        public static int FillHours(int level) => level >= 20 ? 14 : level >= 10 ? 10 : level >= 5 ? 6 : 3;

        private static int[,] maxCostCache;

        /// <summary>Bu seviyeye en pahalı bina/kule yükseltmesi (indirimsiz, tüm kaynaklar açık; askerler hariç, #157).</summary>
        public static int MaxUpgradeCost(ResourceType t, int targetLevel)
        {
            if (targetLevel < 1) return 0;
            if (targetLevel > MaxLevel + 1) targetLevel = MaxLevel + 1;
            if (maxCostCache == null)
            {
                var c = new int[4, MaxLevel + 2];
                var cfg = ResourceConfig.CreateDefault();
                for (int L = 1; L <= MaxLevel + 1; L++)
                {
                    void Take(ResourceCost b)
                    {
                        var u = UpgradeCost(b, L, cfg, MaxLevel, 0);
                        c[0, L] = Math.Max(c[0, L], u.Wood); c[1, L] = Math.Max(c[1, L], u.Stone);
                        c[2, L] = Math.Max(c[2, L], u.Gold); c[3, L] = Math.Max(c[3, L], u.Iron);
                    }
                    foreach (BuildingType b in Enum.GetValues(typeof(BuildingType))) Take(BuildCostOf(b));
                    // asker geliştirmeleri ve oyundan kalkmış kuleler sayılmaz: depo küçük kalsın (approved #157)
                    foreach (TowerType tw in Enum.GetValues(typeof(TowerType))) if (ContentCatalog.Tower(tw).UnlockLevel < ContentCatalog.Removed) Take(ContentCatalog.Tower(tw).BuildCost);
                }
                maxCostCache = c;
            }
            return maxCostCache[(int)t, targetLevel];
        }
    }
}
