using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Military;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Game
{
    public enum JobKind { Building, Tower, Soldier, Road, TowerElement }

    public sealed class UpgradeJob
    {
        public JobKind Kind;
        public GridPos Pos;
        public SoldierType Soldier;
        public int TargetLevel;       // TowerElement işinde: uygulanacak element
        private int remaining;
        /// <summary>Kalan süre; ilk verilen değer işin toplam süresi olur (ilerleme kutusu, approved #127).</summary>
        public int RemainingSeconds { get => remaining; set { remaining = value; if (value > TotalSeconds) TotalSeconds = value; } }
        public int TotalSeconds { get; private set; }
        public int Branch;            // Kule yükseltmesi: 1 = A dalı (Okçu hız / Duvar can), 2 = B dalı (Okçu hasar / Duvar zırh)
    }

    public sealed class LevelUpInfo
    {
        public int NewLevel;
        public ResourceCost Reward;
        public List<string> Unlocks = new List<string>();
    }

    public sealed class RaidReport
    {
        public int Day;
        public BattleResult Result;
        public ResourceCost LootLost;
        public int TowersDamaged;
        public string By; // saldıran gerçek oyuncunun adı (günlük baskında null)
    }

    public sealed class AttackOutcome
    {
        public List<LevelUpInfo> LevelUps = new List<LevelUpInfo>();
        public int XpGained;
        public ResourceCost LootGained;
        public int BonusLootPct;      // seri, hafta sonu, intikam, bahis (approved #172)
        public WheelPrize? Chest;     // zaferde ganimet sandığından çıkan
        public bool Guessed;          // keşifte görünmeyen element doğru tahmin edildi
    }

    /// <summary>
    /// Oyuncunun tüm oyun durumu (saf C#, sunucu aynı sınıfı kullanabilir). İstemci yalnızca bu sınıfın metotlarını çağırır;
    /// kaynak/XP doğrudan değiştirilmez. Tüm sayılar GEÇİCİDİR.
    /// </summary>
    public sealed class GameState
    {
        public const int MaxOfflineSeconds = 24 * 3600;
        public const int PlacementXpBuilding = 20, PlacementXpTower = 30, UpgradeXpPerLevel = 8;
        /// <summary>Savaş XP'si hedef seviyesinin her basamağında bu kadar % artar (denge simülasyonuyla ayarlandı).</summary>
        public const int BattleXpPctPerTargetLevel = 6;

        /// <summary>Bina/kule kurma veya yükseltme tamamlanınca kazanılan seviye atlamaları; arayüz okuyup boşaltır.</summary>
        public readonly List<LevelUpInfo> PendingLevelUps = new List<LevelUpInfo>();

        public readonly ResourceConfig Config;
        public long TotalXp;
        public Wallet Wallet;
        public VillageLayout Layout;
        public Dictionary<GridPos, TowerSpec> Towers = new Dictionary<GridPos, TowerSpec>();
        public Dictionary<GridPos, BuildingSpec> Buildings = new Dictionary<GridPos, BuildingSpec>();
        public Dictionary<GridPos, TrapType> Traps = new Dictionary<GridPos, TrapType>();
        public Dictionary<GridPos, TowerWear> Wears = new Dictionary<GridPos, TowerWear>();
        public SoldierInventory Inventory = new SoldierInventory();
        // ---------- Misafir hesap (approved #130): yalnızca cihazda; sunucu hesabı Aşama 7 ----------
        public const int MinNameLength = 3, MaxNameLength = 16;
        public string PlayerId = "", PlayerName = "Köy Reisi";

        /// <summary>Ad: 3-16 harf, rakam, tek boşluk. Kayıt satırını bozacak karakter kabul edilmez.</summary>
        public bool TrySetPlayerName(string name, out string error)
        {
            error = null;
            name = (name ?? "").Trim();
            if (name.Length < MinNameLength || name.Length > MaxNameLength) { error = "Ad " + MinNameLength + "-" + MaxNameLength + " karakter olmalı"; return false; }
            for (int i = 0; i < name.Length; i++)
                if (!char.IsLetterOrDigit(name[i]) && !(name[i] == ' ' && name[i - 1] != ' ')) { error = "Adda yalnızca harf, rakam ve tek boşluk olabilir"; return false; }
            if (NameFilter.Bad(name)) { error = "Bu ad kullanılamaz, başka bir ad seç"; return false; }
            PlayerName = name;
            return true;
        }

        /// <summary>Elmas ve parşömenler (approved #123).</summary>
        public readonly DiamondShop Shop = new DiamondShop();
        public Dictionary<SoldierType, int> SoldierLevels = new Dictionary<SoldierType, int>();
        public ProductionQueue Queue = new ProductionQueue();
        public ResearchState Research = new ResearchState();
        public QuestState Quests = new QuestState();
        public List<UpgradeJob> Jobs = new List<UpgradeJob>();
        public long[] ProdAccumMilli = new long[4];
        /// <summary>Üretim binalarında biriken, henüz toplanmamış kaynak (approved #155). Toplanınca depoya geçer.</summary>
        public int[] Uncollected = new int[4];
        public int BattlesFought, BattlesWon, TotalStars;
        /// <summary>Kupa (approved #105): saldırı zaferinde +8 + 4×yıldız, yenilgide -6 (0'ın altına inmez). Rakip eşleştirmesinde kullanılır.</summary>
        public int Trophies;
        public int TutorialStep; // Tutorial adımı (approved #140); yeni oyunda 0
        /// <summary>Sefer bölümlerinde alınan en iyi yıldız (0 = kazanılmadı).</summary>
        public int[] CampaignStars = new int[Campaign.Count];

        public bool CampaignUnlocked(int i) => i == 0 || (i > 0 && i < Campaign.Count && CampaignStars[i - 1] > 0);

        /// <summary>Sefer sonucu: en iyi yıldız kaydı; ilk zaferde bölüm ödülü (kaynak + XP). Ordu harcanmaz.</summary>
        public List<LevelUpInfo> FinishCampaign(int i, BattleResult r, out bool firstClear)
        {
            firstClear = false;
            var ups = new List<LevelUpInfo>();
            if (i < 0 || i >= Campaign.Count || !CampaignUnlocked(i)) return ups;
            firstClear = r.Victory && CampaignStars[i] == 0;
            if (r.Stars > CampaignStars[i]) CampaignStars[i] = r.Stars;
            if (firstClear)
            {
                var lv = Campaign.Levels[i];
                foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                    if (lv.Reward.Get(t) > 0) Wallet.TryAdd(t, lv.Reward.Get(t), Level, out _, out _);
                ups = AddXp(lv.Xp);
                MyGuild?.AddPlayerXp(25); // lonca katkısı
            }
            return ups;
        }
        public int LastRaidDay = -1;
        /// <summary>Asker yükseltme taban bedeli = eğitim bedeli x bu (approved #172: 8 → 5; Sv14-24'te bedel depoyu aşıyordu).</summary>
        public const int SoldierUpgradeCostMul = 5;
        /// <summary>Uzun soluklu içerik sayaçları (approved #172).</summary>
        public readonly Live Live = new Live();
        /// <summary>Son ilerletilen gün (UTC gün numarası); 0 = hiç ilerletilmedi (etkinlik yok).</summary>
        public int Today => Live["day"];
        public RaidReport LastRaid;

        /// <summary>Lonca (approved #115); kurulmadıysa null.</summary>
        public Guild MyGuild;

        public bool TryCreateGuild(string name, out string error)
        {
            error = null;
            if (MyGuild != null) { error = "Zaten bir loncadasın"; return false; }
            if (Level < Guild.UnlockLevel) { error = "Lonca Sv " + ProgressionRules.At(Guild.UnlockLevel) + " açılır"; return false; }
            name = (name ?? "").Trim().Replace('\n', ' ').Replace('\r', ' ');
            if (name.Length < 3 || name.Length > 20) { error = "Lonca adı 3-20 harf olmalı"; return false; }
            for (int i = 0; i < name.Length; i++)
                if (!char.IsLetterOrDigit(name[i]) && !(name[i] == ' ' && name[i - 1] != ' ')) { error = "Lonca adında yalnızca harf, rakam ve tek boşluk olabilir"; return false; }
            if (NameFilter.Bad(name)) { error = "Bu ad kullanılamaz, başka bir ad seç"; return false; }
            MyGuild = Guild.Create(name, (int)(TotalXp % 100000) + 1, Level, Trophies);
            EnterGuild();
            return true;
        }

        /// <summary>Depo boyları yazılır; eski loncadan kalan lonca parası yeni loncaya taşınır.</summary>
        private void EnterGuild() { GuildDepot(); MyGuild.Coins = Live["gcoins"]; Live["gcoins"] = 0; }
        private void GuildDepot() { foreach (ResourceType t in Enum.GetValues(typeof(ResourceType))) MyGuild.Depot[(int)t] = ResourceRules.IsUnlocked(Config, t, Level) ? CapacityOf(t) : 0; }

        /// <summary>Loncadan çıkış: lonca parası oyuncuda kalır; süren savaştaki puanlar kalır, ödülü alınamaz. Lider çıkarsa lonca devredilir.</summary>
        public bool TryLeaveGuild(out string error)
        {
            error = null;
            if (MyGuild == null) { error = "Bir loncada değilsin"; return false; }
            Live["gcoins"] = MyGuild.Coins; MyGuild = null;
            return true;
        }

        public bool TryJoinGuild(GuildListing l, out string error)
        {
            error = null;
            if (MyGuild != null) { error = "Zaten bir loncadasın"; return false; }
            if (Level < Guild.UnlockLevel) { error = "Lonca Sv " + ProgressionRules.At(Guild.UnlockLevel) + " açılır"; return false; }
            if (l.Members >= l.Capacity) { error = l.Name + " dolu"; return false; }
            if (Trophies < l.MinTrophies) { error = "Kupa şartı " + l.MinTrophies + " (sende " + Trophies + ")"; return false; }
            MyGuild = Guild.Join(l, Level, Trophies);
            EnterGuild();
            for (int i = 0; i < 4; i++) MyGuild.Stock[i] = MyGuild.Depot[i] / 2; // üyelerin önceki bağışları
            return true;
        }

        // ---------- Lonca deposu ve mağazası (approved #116, #182) ----------
        /// <summary>Oyuncu kaynağını lonca deposuna bağışlar, lonca parası kazanır.</summary>
        public bool TryDonate(ResourceType t, int amount, out string error)
        {
            error = null;
            if (MyGuild == null) { error = "Önce bir loncaya katıl"; return false; }
            if (!ResourceRules.IsUnlocked(Config, t, Level)) { error = ResName(t) + " henüz açılmadı"; return false; }
            if (amount <= 0) { error = "Geçersiz miktar"; return false; }
            if (Wallet.Get(t) < amount) { error = "Yetersiz " + ResName(t) + " (" + amount + " gerekli)"; return false; }
            Wallet.SetAmount(t, Wallet.Get(t) - amount);
            MyGuild.Donated(t, amount);
            return true;
        }

        /// <summary>Lonca deposundan kaynak alır: fiyat = miktar × kaynağın değeri (lonca parası).</summary>
        public bool TryTakeFromGuild(ResourceType t, int amount, out string error)
        {
            error = null;
            if (MyGuild == null) { error = "Önce bir loncaya katıl"; return false; }
            if (!ResourceRules.IsUnlocked(Config, t, Level)) { error = ResName(t) + " henüz açılmadı"; return false; }
            if (amount <= 0) { error = "Geçersiz miktar"; return false; }
            if (MyGuild.Stock[(int)t] < amount) { error = "Lonca deposunda bu kadar " + ResLow(t) + " yok"; return false; }
            if (amount > CapacityOf(t) - Wallet.Get(t)) { error = "Depon bu kadarını almaz"; return false; }
            long price = (long)amount * Guild.ValueOf(t);
            if (MyGuild.Coins < price) { error = "Lonca parası yetmiyor (" + MyGuild.Coins + "/" + price + ")"; return false; }
            MyGuild.Coins -= (int)price; MyGuild.Stock[(int)t] -= amount;
            Wallet.SetAmount(t, Wallet.Get(t) + amount);
            return true;
        }

        private static readonly int[] GuildScrollBase = { 1, 3, 5, 9, 45, 85, 240, 450 }; // elmas fiyatından bağımsız (#186 elması ucuzlattı, lonca parası aynı kaldı)
        /// <summary>Parşömenin lonca parası fiyatı: taban × depo boyu (deposu büyüyen oyuncunun lonca parası da büyür).</summary>
        public int GuildScrollPrice(int i) => GuildScrollBase[i] * Math.Max(5, CapacityOf(ResourceType.Wood) / 400);

        public bool TryBuyGuildScroll(SpeedKind kind, int i, out string error)
        {
            error = null;
            if (MyGuild == null) { error = "Önce bir loncaya katıl"; return false; }
            if (i < 0 || i >= DiamondShop.SpeedSeconds.Length || !Enum.IsDefined(typeof(SpeedKind), kind)) { error = "Geçersiz"; return false; }
            int price = GuildScrollPrice(i);
            if (MyGuild.Coins < price) { error = "Lonca parası yetmiyor (" + MyGuild.Coins + "/" + price + ")"; return false; }
            if (Shop.Bag(kind)[i] >= DiamondShop.MaxCount) { error = "Çantada yer yok"; return false; }
            MyGuild.Coins -= price; Shop.Bag(kind)[i]++;
            return true;
        }

        public bool TryUpgradeGuildHero(out string error)
        {
            if (MyGuild == null) { error = "Önce bir loncaya katıl"; return false; }
            return MyGuild.TryUpgradeHero(out error);
        }

        /// <summary>Lonca Askeri'nin sınıfını yalnızca lider belirler: ilk seçim ücretsiz, değiştirmek elmasla.</summary>
        public bool TrySetGuildHeroClass(int cls, out string error)
        {
            error = null;
            var gu = MyGuild;
            if (gu == null) { error = "Önce bir loncaya katıl"; return false; }
            if (cls < 0 || cls >= Guild.HeroNames.Length) { error = "Geçersiz"; return false; }
            if (!gu.IsLeader) { error = "Sınıfı yalnızca lonca lideri belirler"; return false; }
            if (gu.HeroPicked && gu.HeroClass == cls) { error = "Zaten bu sınıfta"; return false; }
            if (gu.HeroPicked)
            {
                if (Shop.Diamonds < Guild.HeroClassDiamonds) { error = "Yeterli elmas yok (" + Guild.HeroClassDiamonds + " gerekli)"; return false; }
                Shop.Diamonds -= Guild.HeroClassDiamonds;
            }
            gu.HeroClass = cls; gu.HeroPicked = true;
            gu.Note("Lonca Askeri artık " + Guild.HeroNames[cls]);
            return true;
        }

        public bool TryStartGuildWar(out string error)
        {
            error = null;
            if (MyGuild == null) { error = "Önce bir loncaya katıl"; return false; }
            if (Today > 0 && Live["gwarday"] == Today) { error = "Bugün zaten bir lonca savaşı başlattın"; return false; } // loncadan çıkıp girerek yenilenmesin
            if (!MyGuild.TryStartWar(out error)) return false;
            Live["gwarday"] = Today;
            return true;
        }

        public string GuildWarBlock()
        {
            if (MyGuild == null) return "Önce bir loncaya katıl";
            if (!MyGuild.WarActive) return "Şu an lonca savaşı yok";
            if (MyGuild.WarAttacksLeft <= 0) return "Bu savaştaki saldırı hakkın bitti";
            if (ReadySoldiers <= 0) return "Saldırmak için asker eğit";
            return null;
        }

        /// <summary>Rakip loncanın kalesi: tipik köy + rakip loncanın gücü (kulelere +%2 hasar/can / seviye).</summary>
        public TargetInfo GuildWarTarget()
        {
            var gu = MyGuild;
            var t = TargetGenerator.Generate(Level, 1, gu.Seed * 7 + gu.WarAttacksLeft * 101 + (int)(gu.WarRemaining / 3600));
            t.Defense.Mods.TowerDamage += gu.RivalPower * 20;
            t.Defense.Mods.TowerHp += gu.RivalPower * 20;
            t.Name = gu.RivalName + " kalesi";
            t.PlayerName = gu.RivalName;
            return t;
        }
        public long LastUnixSeconds;
        /// <summary>Yol geliştirme araştırması: tamamlandı mı, sürüyorsa kalan saniye (-1 = başlamadı).</summary>
        /// <summary>Yol bir sonraki basamağa geliştirilebilir mi: Köy Gelişimi'nde o basamağın Yol Geliştirme araştırması (27.11.2026).</summary>
        public bool RoadTierResearched(RoadTier next) => Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.RoadTier, RoadRules.Rank(next))?.Id ?? "");
        /// <summary>Tuzak Ustalığı araştırması (tuzak hakkı 4 → 6).</summary>
        /// <summary>Tuzak hakkı: başta 4, Savunma ağacında Tuzak Hakkı I-II ile en çok 6 (27.11.2026).</summary>
        public int MaxTraps => Math.Min(GameRules.ResearchTrapSlots, GameRules.StartTrapSlots + Research.Total(ResearchStat.TrapSlot));

        public GameState(ResourceConfig cfg)
        {
            Config = cfg;
            Wallet = new Wallet(cfg);
        }

        public int Level
        {
            get { return ProgressionRules.LevelFromTotalXp(TotalXp, out _); }
        }

        public int XpIntoLevel
        {
            get { ProgressionRules.LevelFromTotalXp(TotalXp, out int x); return x; }
        }

        /// <summary>Yeni oyun (approved #3): Sv1, 10 yol hakkı (giriş + yol), yalnızca orman + köylü evi. Kereste deposunu oyuncu kurar (#4).</summary>
        public static GameState NewGame(ResourceConfig cfg = null)
        {
            var g = new GameState(cfg ?? ResourceConfig.CreateDefault());
            g.Layout = new VillageLayout(11, RoadRules.RoadLimitForLevel(1), RoadRules.MaxEntrances);
            string e;
            g.Layout.ToggleEntrance(new GridPos(5, 0), out e);
            for (int y = 1; y <= 9; y++) g.Layout.TryPlace(new GridPos(5, y), CellKind.Road, out e);
            g.AddBuildingDirect(new GridPos(4, 3), BuildingType.Forest, 1);
            g.AddBuildingDirect(new GridPos(4, 6), BuildingType.VillagerHouse, 1);
            g.Wallet.SetAmount(ResourceType.Wood, GameRules.StarterWood);
            g.RecomputeCapacity();
            return g;
        }

        public void AddBuildingDirect(GridPos p, BuildingType t, int level)
        {
            string e;
            if (Layout.TryPlace(p, CellKind.Building, out e)) Buildings[p] = new BuildingSpec(t, level);
        }

        public void AddTowerDirect(GridPos p, TowerType t, int level)
        {
            string e;
            if (Layout.TryPlace(p, CellKind.Tower, out e)) { Towers[p] = new TowerSpec(t, level, 0); Wears[p] = new TowerWear(); }
        }

        // ---------- Türetilmiş değerler ----------
        public int CountBuildings(BuildingType t)
        {
            int n = 0;
            foreach (var kv in Buildings) if (kv.Value.Type == t) n++;
            return n;
        }

        public int MaxBuildingLevelOf(BuildingType t)
        {
            int m = 0;
            foreach (var kv in Buildings) if (kv.Value.Type == t && kv.Value.Level > m) m = kv.Value.Level;
            return m;
        }

        public int BarracksLevelSum()
        {
            int s = 0;
            foreach (var kv in Buildings) if (kv.Value.Type == BuildingType.Barracks) s += kv.Value.Level;
            return s;
        }

        public int UniversityLevel => MaxBuildingLevelOf(BuildingType.University);

        // ---------- Yapı hakları (Akademi: Köy Gelişimi 4. sütun araştırmaları) ----------
        /// <summary>Kule hakkı: 3 + Kule Hakkı I-V araştırmaları → en çok 8.</summary>
        public int MaxTowers => Math.Min(GameRules.MaxTowerSlots, GameRules.StartTowerSlots + Research.Total(ResearchStat.TowerSlot));
        public int MaxVillagerHouses => Math.Min(GameRules.MaxVillagerHouses, GameRules.StartVillagerHouses + Research.Total(ResearchStat.VillagerHouseSlot));
        public int MaxCountOf(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.VillagerHouse: return MaxVillagerHouses;
                case BuildingType.Barracks: return Math.Min(GameRules.MaxBarracksCount, 1 + Research.Total(ResearchStat.BarracksSlot));
                case BuildingType.University: return Math.Min(GameRules.MaxAcademyCount, 1 + Research.Total(ResearchStat.AcademySlot));
                // üretim yeri ve depo ayrı araştırılır (kullanıcı kararı 30.11.2026)
                case BuildingType.Forest: return ResourceSlots(ResearchStat.WoodSlot);
                case BuildingType.LumberDepot: return ResourceSlots(ResearchStat.WoodDepotSlot);
                case BuildingType.StoneQuarry: return ResourceSlots(ResearchStat.StoneSlot);
                case BuildingType.StoneDepot: return ResourceSlots(ResearchStat.StoneDepotSlot);
                case BuildingType.GoldMine: return ResourceSlots(ResearchStat.GoldSlot);
                case BuildingType.Bank: return ResourceSlots(ResearchStat.GoldDepotSlot);
                case BuildingType.IronMine: return ResourceSlots(ResearchStat.IronSlot);
                case BuildingType.IronDepot: return ResourceSlots(ResearchStat.IronDepotSlot);
                default: return GameRules.MaxBuildingCount(t, Level);
            }
        }

        /// <summary>Mimarlık "Tasarruflu Yapım": yeni yapı/kule bedeli de düşer (yükseltmeyle aynı oran; kullanıcı kararı 30.11.2026).</summary>
        public ResourceCost BuildDiscount(ResourceCost c) => ResearchCatalog.Scale(c, Research.Total(ResearchStat.UpgradeCost));

        private int ResourceSlots(ResearchStat s) => Math.Min(GameRules.MaxResourceBuildingCount, 1 + Research.Total(s));

        /// <summary>Yol hakkı: seviyeyle + Köy Gelişimi "Yol Hakkı I-IV" (+2'şer; araştırma bitince eklenir, kayıtta saklanır).</summary>
        private void AddRoadSlots(int n) => Layout = Layout.WithLimits(Layout.RoadLimit + n, RoadRules.MaxEntrances);

        /// <summary>Köy alanı büyür (Köy Alanı araştırması): yeni kareler üst ve sağ kenara eklenir, giriş kenarı (alt) yerinde kalır.</summary>
        private void GrowVillage(int n) { int to = Math.Min(VillageLayout.MaxSize, Layout.Size + Math.Max(0, n)); if (to > Layout.Size) Layout = Layout.Resized(to); }

        // ---------- Test araçları: hızlı geliştirme (Ayarlar; kullanıcı isteği 01.12.2026) ----------
        private int ForceResearch(Predicate<ResearchDef> which)
        {
            int n = 0;
            foreach (var d in ResearchCatalog.All)
            {
                if (Research.IsDone(d.Id) || !which(d)) continue;
                Research.ForceComplete(d.Id); n++;
                if (d.Stat == ResearchStat.RoadSlot) AddRoadSlots(d.Permille); // araştırma bitince eklenen yol hakkı
                if (d.Stat == ResearchStat.VillageSize) GrowVillage(d.Permille);
            }
            RecomputeCapacity();
            return n;
        }

        /// <summary>Oyuncu seviyesine kadar tüm araştırmalar biter (Akademi seviyesi şartı aranmaz).</summary>
        public int DevFinishResearch() => ForceResearch(d => d.Level <= Level);

        /// <summary>Her ağaçta yapılmamış en düşük araştırma seviyesi biter (araştırma +1 seviye).</summary>
        public int DevResearchStep()
        {
            var next = new Dictionary<ResearchTree, int>();
            foreach (var d in ResearchCatalog.All)
                if (!Research.IsDone(d.Id) && d.Level <= Level && (!next.TryGetValue(d.Tree, out var l) || d.Level < l)) next[d.Tree] = d.Level;
            return ForceResearch(d => next.TryGetValue(d.Tree, out var l) && d.Level == l);
        }

        /// <summary>Tüm yapılar +1 seviye (ya da en üste: oyuncu seviyesi).</summary>
        public int DevBuildingsUp(bool max)
        {
            int cap = GameRules.MaxStructureLevel(Level), n = 0;
            foreach (var b in Buildings.Values) { int to = max ? cap : Math.Min(cap, b.Level + 1); if (to > b.Level) { b.Level = to; n++; } }
            RecomputeCapacity();
            return n;
        }

        /// <summary>Tüm kuleler/duvarlar +1 seviye (ya da en üste); yükseltme puanları seviyeyle birlikte (tek yükseltme kuralı).</summary>
        public int DevTowersUp(bool max)
        {
            int cap = GameRules.MaxStructureLevel(Level), n = 0;
            foreach (var t in Towers.Values)
            {
                int to = max ? cap : Math.Min(cap, t.Level + 1);
                if (to <= t.Level) continue;
                int add = to - t.Level;
                t.Level = to; t.BranchA += add; t.BranchB += add; if (t.Type != TowerType.Wall) t.BranchC += add;
                n++;
            }
            return n;
        }

        /// <summary>Test aracı: tüm yollar bir basamak (max: seviyenin izin verdiği en üst basamak) geliştirilir; araştırma şartı aranmaz.</summary>
        public int DevRoadsUp(bool max)
        {
            int n = 0;
            foreach (var p in Layout.CellsOf(CellKind.Road))
            {
                bool any = false;
                while (!RoadRules.IsMax(Layout.GetRoadTier(p)) && Level >= RoadRules.MinLevel(RoadRules.Next(Layout.GetRoadTier(p))) && Layout.TryUpgradeRoad(p, out _))
                {
                    any = true;
                    if (!max) break;
                }
                if (any) n++;
            }
            return n;
        }

        /// <summary>Tüm asker türleri en üst seviyeye (oyuncu seviyesi).</summary>
        public void DevSoldiersMax()
        {
            int cap = GameRules.MaxStructureLevel(Level);
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) SoldierLevels[(SoldierType)i] = cap;
        }

        /// <summary>Süren tüm yükseltmeler, araştırmalar ve eğitim hemen biter; olaylar döner.</summary>
        public List<string> DevFinishAll(int dayIndex)
        {
            foreach (var j in Jobs) j.RemainingSeconds = 1;
            foreach (var a in Research.Active) a.RemainingSeconds = 1;
            foreach (var q in Queue.Items) q.RemainingSeconds = 1;
            return Advance(Jobs.Count + Queue.Items.Count + 3, dayIndex);
        }

        public void DevFillStorage()
        {
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                if (ResourceRules.IsUnlocked(Config, t, Level)) Wallet.SetAmount(t, CapacityOf(t));
        }

        /// <summary>Lonca ve Lonca Askeri en üst seviye, 100.000 lonca parası.</summary>
        public bool DevGuildMax()
        {
            if (MyGuild == null) return false;
            MyGuild.AddPlayerXp(Math.Max(0, Guild.LevelXp[Guild.MaxLevel] - MyGuild.Xp));
            MyGuild.HeroLevel = Guild.MaxHeroLevel;
            MyGuild.AddCoins(100000);
            return true;
        }

        /// <summary>Sınırı araştırmayla artan yapılar için ipucu: gereken araştırmanın adı ve yeri (kullanıcı isteği 30.11.2026).</summary>
        public string LimitHint(BuildingType t)
        {
            var st = SlotStatOf(t);
            return st.HasValue && MaxCountOf(t) < SlotMaxOf(t) ? " — " + SlotResearchHint(st.Value) : "";
        }

        public static ResearchStat? SlotStatOf(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.VillagerHouse: return ResearchStat.VillagerHouseSlot;
                case BuildingType.Barracks: return ResearchStat.BarracksSlot;
                case BuildingType.University: return ResearchStat.AcademySlot;
                case BuildingType.Forest: return ResearchStat.WoodSlot;
                case BuildingType.LumberDepot: return ResearchStat.WoodDepotSlot;
                case BuildingType.StoneQuarry: return ResearchStat.StoneSlot;
                case BuildingType.StoneDepot: return ResearchStat.StoneDepotSlot;
                case BuildingType.GoldMine: return ResearchStat.GoldSlot;
                case BuildingType.Bank: return ResearchStat.GoldDepotSlot;
                case BuildingType.IronMine: return ResearchStat.IronSlot;
                case BuildingType.IronDepot: return ResearchStat.IronDepotSlot;
                default: return null;
            }
        }

        private static int SlotMaxOf(BuildingType t) => t == BuildingType.VillagerHouse ? GameRules.MaxVillagerHouses : t == BuildingType.Barracks ? GameRules.MaxBarracksCount
            : t == BuildingType.University ? GameRules.MaxAcademyCount : GameRules.MaxResourceBuildingCount;

        /// <summary>Hakkı artıran sıradaki (yapılmamış) araştırma: "Akademi > Savunma: Kule Hakkı II araştırması gerekli (Akademi Sv6)".</summary>
        public string SlotResearchHint(ResearchStat stat)
        {
            foreach (var d in ResearchCatalog.All)
                if (d.Stat == stat && !Research.IsDone(d.Id))
                    return "Akademi > " + ResearchCatalog.TreeName(d.Tree) + ": " + d.Name + " araştırması gerekli (Akademi Sv" + d.Level + ")";
            return "en çok sayıya ulaşıldı";
        }

        // ---------- Yol geliştirme ----------
        /// <summary>Yol geliştirme: basamağın araştırması + seviye şartı + işçi + kaynak; süre dolunca basamak yükselir (JobKind.Road).</summary>
        public bool TryUpgradeRoad(GridPos p, out string error)
        {
            if (Layout.Get(p) != CellKind.Road) { error = "Geliştirmek için bir yola dokun"; return false; }
            var cur = Layout.GetRoadTier(p);
            if (RoadRules.IsMax(cur)) { error = "Bu yol zaten en üst seviyede (Kristal)"; return false; }
            if (IsUpgrading(JobKind.Road, p, SoldierType.Swordsman)) { error = "Bu yol zaten geliştiriliyor"; return false; }
            var next = RoadRules.Next(cur);
            if (Level < RoadRules.MinLevel(next)) { error = RoadRules.Name(next) + " yol Sv " + ProgressionRules.At(RoadRules.MinLevel(next)) + " açılır"; return false; }
            if (!RoadTierResearched(next)) { error = "Akademi: Köy Gelişimi'nde Yol Geliştirme " + RoadRules.Rank(next) + " (" + RoadRules.Name(next) + ") araştırması gerekli"; return false; }
            if (FreeBuilders <= 0) { error = "Boşta köylü yok (hepsi çalışıyor)"; return false; }
            var cost = RoadRules.UpgradeCost(next);
            if (!Wallet.TrySpend(cost, Level, SpendArea.Upgrade, out error)) return false;
            int secs = WithBuildSpeed((int)Math.Max(5, (long)RoadRules.UpgradeSeconds(next) * (1000 - Math.Min(900, Research.Total(ResearchStat.BuildTime))) / 1000));
            Jobs.Add(new UpgradeJob { Kind = JobKind.Road, Pos = p, TargetLevel = (int)next, RemainingSeconds = secs });
            error = null;
            return true;
        }

        /// <summary>Ordu kapasitesi (yer birimi). Asker türüne göre 1-10 yer kaplar (GameRules.Housing).</summary>
        public int ArmyCapacity => GameRules.ArmyCapacity(BarracksLevelSum(), Level);
        /// <summary>Kullanılan yer: hazır askerler + keşiftekiler + eğitim sırası.</summary>
        public int ArmySize
        {
            get
            {
                int n = 0;
                foreach (var it in Queue.Items) n += GameRules.Housing(it.Type);
                return n + ReadyHousing + Live.AwayHousing;
            }
        }
        /// <summary>Hazır askerlerin kapladığı yer.</summary>
        public int ReadyHousing
        {
            get
            {
                int n = 0;
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) n += Inventory.Get((SoldierType)i) * GameRules.Housing((SoldierType)i);
                return n;
            }
        }
        /// <summary>Ödülü verir. Kaynak ödülü deponun yüzdesidir ve depoyu aşabilir (depo doluyken ödül boşa gitmesin).</summary>
        public void Grant(WheelPrize p)
        {
            if (p.Kind != WheelKind.Resource) { Shop.Grant(p); return; }
            var t = (ResourceType)(p.Value / 100);
            Wallet.SetAmount(t, (int)Math.Min(int.MaxValue, Wallet.Get(t) + (long)CapacityOf(t) * (p.Value % 100) / 100));
        }
        /// <summary>Hazır asker adedi.</summary>
        public int ReadySoldiers
        {
            get
            {
                int n = 0;
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) n += Inventory.Get((SoldierType)i);
                return n;
            }
        }
        public int Builders => GameRules.Builders(CountBuildings(BuildingType.VillagerHouse));

        /// <summary>
        /// Köylü evi seviyesi inşaat hızını artırır (kullanıcı kararı 28.11.2026, approved #103): her köylü evinin 1'in üstündeki
        /// her seviyesi +%1,5 hız, toplam en çok +%50. Binde olarak döner (0..500). Yeni başlayan işlerin süresine uygulanır.
        /// </summary>
        public int BuildSpeedPermille
        {
            get
            {
                int extra = 0;
                foreach (var b in Buildings.Values) if (b.Type == BuildingType.VillagerHouse) extra += Math.Max(0, b.Level - 1);
                return Math.Min(500, extra * 15);
            }
        }

        /// <summary>Köylü hızına göre iş süresi (en az 5 sn).</summary>
        public int WithBuildSpeed(int seconds) => (int)Math.Max(5, (long)seconds * 1000 / (1000 + BuildSpeedPermille));
        /// <summary>Köylü başına sıralı iş (Mimarlık İş Sırası I-II): 1 → 2 → 3. Aynı anda köylü sayısı kadar iş ilerler, gerisi sırada bekler.</summary>
        public int JobQueueDepth => Math.Min(3, 1 + Research.Total(ResearchStat.JobQueue));
        public int FreeBuilders => Math.Max(0, Builders * JobQueueDepth - Jobs.Count);
        public int SoldierLevel(SoldierType t) => SoldierLevels.TryGetValue(t, out var l) ? Math.Max(1, l) : 1;

        public int PerHour(ResourceType t)
        {
            long sum = 0;
            foreach (var kv in Buildings)
            {
                var prod = GameRules.ProducedBy(kv.Value.Type);
                if (prod.HasValue && prod.Value == t)
                    sum += (long)GameRules.BasePerHour(t) * ContentCatalog.ScalePct(kv.Value.Level) / 100;
            }
            return (int)(sum * (1000 + Research.Total(ResearchStat.ProductionPct)) / 1000);
        }

        /// <summary>Üretim binalarının iç deposu: seviyeye göre 3/6/10/14 saatlik üretim (approved #155).</summary>
        public int UncollectedCap(ResourceType t)
        {
            long sum = 0;
            foreach (var kv in Buildings)
            {
                var prod = GameRules.ProducedBy(kv.Value.Type);
                if (prod.HasValue && prod.Value == t)
                    sum += (long)GameRules.BasePerHour(t) * ContentCatalog.ScalePct(kv.Value.Level) / 100 * GameRules.FillHours(kv.Value.Level);
            }
            return (int)Math.Min(int.MaxValue / 2, sum * (1000 + Research.Total(ResearchStat.ProductionPct)) / 1000);
        }

        /// <summary>Toplanmamış kaynak depoya geçer; sığmayan binada kalır (approved #155).</summary>
        public bool TryCollect(out ResourceCost got, out string error)
        {
            int lvl = Level; var a = new int[4]; bool any = false;
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
            {
                int u = Uncollected[(int)t];
                if (u <= 0) continue;
                any = true;
                Wallet.TryAdd(t, u, lvl, out int added, out _);
                Uncollected[(int)t] = u - added; a[(int)t] = added; // sığmayan binada kalır
            }
            got = new ResourceCost(a[0], a[1], a[2], a[3]);
            error = !any ? "Toplanacak kaynak yok" : got.Wood + got.Stone + got.Gold + got.Iron == 0 ? "Depo dolu" : null;
            return error == null;
        }

        /// <summary>Baskında toplanmamış üretimin bir kısmı yağmalanır (approved #155). Banka yoksa altın yağmalanmaz (#11).</summary>
        public ResourceCost PlunderUncollected(int pct)
        {
            var a = new int[4];
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
            {
                if (t == ResourceType.Gold && CountBuildings(BuildingType.Bank) == 0) continue;
                a[(int)t] = Uncollected[(int)t] * pct / 100;
                Uncollected[(int)t] -= a[(int)t];
            }
            return new ResourceCost(a[0], a[1], a[2], a[3]);
        }

        public int CapacityOf(ResourceType t)
        {
            long cap = GameRules.BaseCapacity(t);
            foreach (var kv in Buildings)
            {
                var def = ContentCatalog.Building(kv.Value.Type);
                if (def.IsDepot && def.Stores == t) cap += GameRules.DepotCapacity(t, kv.Value.Level);
            }
            return (int)(cap * (1000 + Research.Total(ResearchStat.StoragePct)) / 1000);
        }

        public void RecomputeCapacity()
        {
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType))) Wallet.SetCapacity(t, CapacityOf(t));
        }

        public DefenseSetup MakeDefense()
        {
            var d = new DefenseSetup(Layout) { Mods = Live.WithSecrets(this, Research.Mods(), false), TrapPowerPct = GameRules.TrapPowerPct(Level) };
            foreach (var kv in Towers)
            {
                int perm = Wears.TryGetValue(kv.Key, out var w) ? w.PermanentDamagePct : 0;
                d.Towers[kv.Key] = kv.Value.With(perm);
            }
            foreach (var kv in Buildings) d.Buildings[kv.Key] = kv.Value;
            foreach (var kv in Traps) d.Traps[kv.Key] = kv.Value;
            return d;
        }

        public bool VillageValid(out string error) => Layout.Validate(out error);

        public ResourceCost ResourcesNow() => new ResourceCost(Wallet.Get(ResourceType.Wood), Wallet.Get(ResourceType.Stone), Wallet.Get(ResourceType.Gold), Wallet.Get(ResourceType.Iron));

        // ---------- XP / seviye ----------
        public List<LevelUpInfo> AddXp(int xp)
        {
            var ups = new List<LevelUpInfo>();
            if (xp <= 0) return ups;
            int old = Level;
            TotalXp += xp;
            int now = Level;
            for (int l = old + 1; l <= now; l++)
            {
                var info = new LevelUpInfo { NewLevel = l };
                int w = 120 * l;
                info.Reward = GameRules.Scale(new ResourceCost(w, w / 2, w / 4, w / 6), Config, l, 100);
                foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                    if (info.Reward.Get(t) > 0) Wallet.TryAdd(t, info.Reward.Get(t), l, out _, out _);
                Layout = Layout.WithLimits(RoadRules.RoadLimitForLevel(l) + Research.Total(ResearchStat.RoadSlot), RoadRules.MaxEntrances);
                info.Unlocks.Add("Yol hakkı " + (RoadRules.RoadLimitForLevel(l) + Research.Total(ResearchStat.RoadSlot)));
                foreach (ResourceType t in Enum.GetValues(typeof(ResourceType))) if (Config.Get(t).UnlockLevel == l) info.Unlocks.Add("Kaynak: " + ResName(t));
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) { var d = ContentCatalog.Soldier((SoldierType)i); if (d.UnlockLevel == l && ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, i) == null) info.Unlocks.Add("Asker: " + d.Name); }
                foreach (TowerType t in Enum.GetValues(typeof(TowerType))) { var d = ContentCatalog.Tower(t); if (d.UnlockLevel == l) info.Unlocks.Add("Kule: " + d.Name); }
                foreach (BuildingType t in Enum.GetValues(typeof(BuildingType))) { var d = ContentCatalog.Building(t); if (d.UnlockLevel == l && l > 1) info.Unlocks.Add("Bina: " + d.Name); }
                if (l == ResearchState.UniversityUnlockLevel) info.Unlocks.Add("Araştırma ağaçları");
                if (l % 5 == 0) // ara hedef: her 5 seviyede büyük ödül (approved #172)
                {
                    Shop.Diamonds += MilestoneDiamonds(l);
                    Shop.Grant(new WheelPrize { Kind = WheelKind.Speed, Value = 4 });
                    info.Unlocks.Add("Ara hedef ödülü: " + MilestoneDiamonds(l) + " elmas + 1 saat süre kısaltma");
                }
                ups.Add(info);
            }
            if (ups.Count > 0) RecomputeCapacity();
            return ups;
        }

        public static int MilestoneDiamonds(int level) => 10 + level * 2;

        private static readonly string[] DepotNames = { "Kereste Deposu", "Taş Deposu", "Banka", "Demir Deposu" };
        private static readonly BuildingType[] DepotTypes = { BuildingType.LumberDepot, BuildingType.StoneDepot, BuildingType.Bank, BuildingType.IronDepot };

        /// <summary>Depo büyütülebilir mi: kurulabilecek depo kaldı ya da biri oyuncu seviyesinin altında (yoksa "yükselt" demek yanıltır).</summary>
        private bool DepotCanGrow(ResourceType t)
        {
            var dt = DepotTypes[(int)t];
            if (CountBuildings(dt) < MaxCountOf(dt)) return true;
            foreach (var b in Buildings.Values) if (b.Type == dt && b.Level < GameRules.MaxStructureLevel(Level)) return true;
            return false;
        }

        /// <summary>
        /// Bedel ödenemiyorsa nedeni (yoksa null): önce depo sınırı (bedel depodan büyükse beklemek işe yaramaz: depoyu yükselt),
        /// sonra eksik kaynak ("Yetersiz Odun: 3200 / 4050").
        /// </summary>
        public string CostProblem(ResourceCost c)
        {
            int[] need = { c.Wood, c.Stone, c.Gold, c.Iron };
            for (int i = 0; i < 4; i++)
            {
                var t = (ResourceType)i;
                if (need[i] <= 0) continue;
                if (!ResourceRules.IsUnlocked(Config, t, Level)) return ResName(t) + " henüz açılmadı";
                if (need[i] > Wallet.Get(t) && need[i] > CapacityOf(t))
                    return "Depo yetersiz: " + need[i] + " " + ResLow(t) + " gerekli ama depon en çok " + CapacityOf(t) + " alır. "
                        + (DepotCanGrow(t) ? "Önce " + DepotNames[i] + " yükselt." : DepotNames[i] + " en üst seviyede: depo araştırması yap ya da seviye atla.");
            }
            for (int i = 0; i < 4; i++)
            {
                var t = (ResourceType)i;
                if (need[i] > 0 && need[i] > Wallet.Get(t)) return "Yetersiz " + ResName(t) + ": " + Wallet.Get(t) + " / " + need[i];
            }
            return null;
        }

        /// <summary>Sayının yanında: "5 odun". Çekimli diller küçük harfli yazıdan doğru eki bulur.</summary>
        public static string ResLow(ResourceType t) => ResName(t).ToLowerInvariant();
        public static string ResName(ResourceType t)
        {
            switch (t) { case ResourceType.Wood: return "Odun"; case ResourceType.Stone: return "Taş"; case ResourceType.Gold: return "Altın"; default: return "Demir"; }
        }

        // ---------- Zaman ----------
        /// <summary>Geçen süreyi uygular (çevrimdışı dahil, en çok 24 saat). Olayları metin listesi olarak döndürür.</summary>
        public List<string> Advance(int seconds, int dayIndex)
        {
            var events = new List<string>();
            if (seconds < 0) seconds = 0;
            if (seconds > MaxOfflineSeconds) seconds = MaxOfflineSeconds;
            int lvl = Level;
            RecomputeCapacity();
            if (MyGuild != null) GuildDepot();
            if (MyGuild != null) events.AddRange(MyGuild.Advance(seconds, lvl, Trophies)); // yapay üyeler katılır, katkı verir
            Live.Advance(this, seconds, dayIndex, events); // harita, gün dönümü, sezon
            lvl = Level;

            // Üretim (kesirler kaybolmasın diye mili birim biriktirilir)
            long prodPct = (long)seconds * 100 + Shop.ConsumeBoost(seconds); // parşömen yalnızca kendi süresi kadar ekler (#123); #153 kalktı (#155)
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
            {
                if (!ResourceRules.CanProduce(Config, t, lvl)) continue;
                int ph = PerHour(t);
                if (ph <= 0) continue;
                ProdAccumMilli[(int)t] += ph * prodPct / 360;
                int whole = (int)(ProdAccumMilli[(int)t] / 1000);
                if (whole > 0)
                {
                    // üretim binanın iç deposunda birikir; dolunca durur (approved #155)
                    int added = Math.Min(whole, Math.Max(0, UncollectedCap(t) - Uncollected[(int)t]));
                    Uncollected[(int)t] += added;
                    ProdAccumMilli[(int)t] %= 1000;
                    if (added < whole) ProdAccumMilli[(int)t] = 0;
                }
            }

            int trained = Queue.Advance(seconds, Inventory);
            if (trained > 0) { Quests.Report(QuestEvent.SoldiersTrained, trained, lvl); events.Add(trained + " asker eğitildi"); }


            Research.BonusSlots = Math.Max(0, CountBuildings(BuildingType.University) - 1);
            foreach (var d in Research.Advance(seconds))
            {
                Quests.Report(QuestEvent.ResearchDone, 1, lvl);
                events.Add("Araştırma tamamlandı: " + d.Name);
                if (d.Stat == ResearchStat.RoadSlot) AddRoadSlots(d.Permille);
                if (d.Stat == ResearchStat.VillageSize) { GrowVillage(d.Permille); events.Add("Köy alanı büyüdü: " + Layout.Size + "x" + Layout.Size); }
            }
            RecomputeCapacity();

            // İşler: listedeki ilk "köylü sayısı" kadarı ilerler; biten işin yerine sıradaki başlar (çevrimdışı sürede de sırayla)
            int left = seconds;
            while (Jobs.Count > 0)
            {
                int active = Math.Min(Builders, Jobs.Count);
                int step = left;
                for (int i = 0; i < active; i++) step = Math.Min(step, Math.Max(0, Jobs[i].RemainingSeconds));
                for (int i = 0; i < active; i++) Jobs[i].RemainingSeconds -= step;
                left -= step;
                bool done = false;
                for (int i = active - 1; i >= 0; i--)
                {
                    var j = Jobs[i];
                    if (j.RemainingSeconds > 0) continue;
                    Jobs.RemoveAt(i); done = true;
                    events.Add(CompleteJob(j));
                    PendingLevelUps.AddRange(AddXp(UpgradeXpPerLevel * (j.Kind == JobKind.Road ? RoadRules.Rank((RoadTier)j.TargetLevel) : j.TargetLevel) * (j.Kind == JobKind.Soldier ? 5 : 8) / 8)); // asker bedeli 5/8'e indi, XP'si de (#172): Sv30 ~100 gün kalsın
                    Quests.Report(QuestEvent.BuildingsUpgraded, 1, lvl);
                }
                if (!done) break;
            }
            RecomputeCapacity();

            if (Quests.RollDaily(dayIndex, lvl)) events.Add("Yeni günlük görevler");
            if (Quests.RollWeekly(Calendar.Week(dayIndex), lvl)) events.Add("Yeni haftalık görevler");
            if (dayIndex > LastRaidDay) // gün yalnızca ileri gider; saat geri alınınca ikinci baskın olmaz
            {
                LastRaidDay = dayIndex;
                var rep = RaidSimulator.TryRaid(this, dayIndex);
                if (rep != null) { LastRaid = rep; events.Add("Köyüne saldırıldı! %" + rep.Result.OverallDamagePct + " hasar" + (rep.Result.Victory ? " (saldırgan kazandı)" : " (savundun)")); RaidOutcome(dayIndex, rep.Result.Victory, events); }
                // Mimarlık "Otomatik Tamir": kalıcı aşınma kendiliğinden (ücretsiz) onarılır
                if (rep != null && Research.Total(ResearchStat.AutoRepair) > 0 && DamagedTowerCount() > 0)
                {
                    foreach (var k in new List<GridPos>(Wears.Keys)) Wears[k] = new TowerWear();
                    events.Add("Otomatik tamir: kuleler onarıldı");
                }
            }
            return events;
        }

        /// <summary>Baskın sonrası (approved #172): kaybedince 1 günlük intikam hakkı, savununca baskıncının bıraktığı ganimet (depoların %5'i).</summary>
        public void RaidOutcome(int dayIndex, bool raiderWon, List<string> events)
        {
            if (raiderWon) { Live["revenge"] = dayIndex; return; }
            Live.Add("def", 1);
            events?.Add("Baskıncının bıraktığı ganimet: " + Live.GiveResources(this, 5));
        }

        public const int ShieldHours = 3; // approved #14

        /// <summary>Savunmacının gerçek oyuncuya kaptırabileceği havuz: yağma tavanı %70 olduğu için deponun %43'ü, yani en çok %30'u gider.</summary>
        /// <summary>Saldırıda sonraki köye geçme ücreti (karar #188): deposunun %1'i, en az 10. Altın açılana (Sv15) kadar odun, sonra altın. İlk gösterilen köy ücretsiz.</summary>
        public ResourceType ScoutFeeType => ResourceRules.IsUnlocked(Config, ResourceType.Gold, Level) ? ResourceType.Gold : ResourceType.Wood;
        public int ScoutFee => Math.Max(10, CapacityOf(ScoutFeeType) / 100);
        public bool PayScout(out string error) => Wallet.TrySpend(ScoutFeeType == ResourceType.Gold ? new ResourceCost(0, 0, ScoutFee) : new ResourceCost(ScoutFee), Level, SpendArea.Training, out error);

        public ResourceCost PvpPool() => new ResourceCost(Wallet.Get(ResourceType.Wood) * 43 / 100, Wallet.Get(ResourceType.Stone) * 43 / 100, Wallet.Get(ResourceType.Gold) * 43 / 100, Wallet.Get(ResourceType.Iron) * 43 / 100);

        /// <summary>Gerçek oyuncu saldırısı (sunucu): o günün yapay baskını yerine geçer.</summary>
        public void SufferAttack(BattleResult r, int day, string by)
        {
            LastRaid = RaidSimulator.Apply(this, r, day, by);
            LastRaidDay = Math.Max(LastRaidDay, day);
            Trophies = Math.Max(0, Trophies + (r.Victory ? -(4 + 2 * r.Stars) : 6));
            if (!r.Victory) RaidOutcome(day, false, null); // intikam gerçek rakibe sunucudan (yapay intikam hakkı verilmez)
        }

        private string CompleteJob(UpgradeJob j)
        {
            switch (j.Kind)
            {
                case JobKind.Building:
                    if (Buildings.TryGetValue(j.Pos, out var b)) { b.Level = j.TargetLevel; return ContentCatalog.Building(b.Type).Name + " Sv " + j.TargetLevel; }
                    return "Yapı yükseltildi";
                case JobKind.Tower:
                    if (Towers.TryGetValue(j.Pos, out var t))
                    {
                        t.Level = j.TargetLevel;
                        if (j.Branch == 0) { t.BranchA++; t.BranchB++; if (t.Type != TowerType.Wall) t.BranchC++; } // tek yükseltme: kule hız+hasar+menzil (#107), duvar can+zırh (#112)
                        else if (j.Branch == 1) t.BranchA++; else if (j.Branch == 2) t.BranchB++; else if (j.Branch == 3) t.BranchC++;
                        return ContentCatalog.Tower(t.Type).Name + " Sv " + j.TargetLevel + (j.Branch > 0 ? " (" + BranchName(t.Type, j.Branch) + ")" : "");
                    }
                    return "Kule yükseltildi";
                case JobKind.TowerElement:
                    if (Towers.TryGetValue(j.Pos, out var te))
                    {
                        if (j.TargetLevel >= DefElementJobOffset)
                        {
                            if (te.Type != TowerType.Wall) return "Savunma elementi yalnızca Duvarda"; // eski kayıttaki yarım iş
                            te.DefElement = (TowerElement)(j.TargetLevel - DefElementJobOffset); return "Duvar savunma elementi: " + ContentCatalog.ElementName(te.DefElement);
                        }
                        var ne = (TowerElement)j.TargetLevel; // kule ya Bilim ya Element taşır: yenisi eskisinin yerine geçer (approved #121)
                        if (ContentCatalog.IsScience(ne)) { te.Science = ne; te.Element = TowerElement.None; return "Kule bilim geliştirmesi: " + ContentCatalog.ElementName(ne); }
                        te.Element = ne; te.Science = TowerElement.None; return "Kule elementi: " + ContentCatalog.ElementName(ne);
                    }
                    return "Element uygulandı";
                case JobKind.Road:
                    Layout.SetRoadTier(j.Pos, (RoadTier)j.TargetLevel);
                    return "Yol: " + RoadRules.Name((RoadTier)j.TargetLevel);
                default:
                    SoldierLevels[j.Soldier] = j.TargetLevel;
                    return ContentCatalog.Soldier(j.Soldier).Name + " Sv " + j.TargetLevel;
            }
        }

        // ---------- Köy düzenleme ----------
        public bool TryPlaceRoad(GridPos p, out string error) => Layout.TryPlace(p, CellKind.Road, out error);
        public bool TryToggleEntrance(GridPos p, out string error) => Layout.ToggleEntrance(p, out error);

        public bool TryPlaceBuilding(GridPos p, BuildingType t, out string error)
        {
            var def = ContentCatalog.Building(t);
            int lvl = Level;
            if (lvl < def.UnlockLevel) { error = def.Name + " Sv " + ProgressionRules.At(def.UnlockLevel) + " açılır"; return false; }
            if (CountBuildings(t) >= MaxCountOf(t))
            {
                error = def.Name + " sınırı " + MaxCountOf(t) + LimitHint(t);
                return false;
            }
            if (!Layout.InBounds(p) || Layout.Get(p) != CellKind.Empty) { error = "Hücre dolu"; return false; }
            if (!Layout.HasAdjacentRoad(p)) { error = "Bina yola bağlı olmalı"; return false; }
            var cost = BuildDiscount(GameRules.BuildCost(GameRules.BuildCostOf(t), Config, lvl));
            if (!Wallet.CanAfford(cost, lvl, SpendArea.Building, out error)) return false;
            if (!Layout.TryPlace(p, CellKind.Building, out error)) return false;
            Wallet.TrySpend(cost, lvl, SpendArea.Building, out error);
            Buildings[p] = new BuildingSpec(t, 1);
            PendingLevelUps.AddRange(AddXp(PlacementXpBuilding));
            // approved #4: rehberin kurdurduğu kereste deposu bitince seviye 2 GARANTİ (XP formülünden bağımsız)
            if (t == BuildingType.LumberDepot && Level < 2)
                PendingLevelUps.AddRange(AddXp((int)(ProgressionRules.XpToNextLevel(1) - XpIntoLevel)));
            return true;
        }

        public bool TryPlaceTower(GridPos p, TowerType t, out string error)
        {
            var def = ContentCatalog.Tower(t);
            int lvl = Level;
            if (lvl < def.UnlockLevel) { error = def.Name + " Sv " + ProgressionRules.At(def.UnlockLevel) + " açılır"; return false; }
            if (Towers.Count >= MaxTowers) { error = "Kule sınırı " + MaxTowers + (MaxTowers < GameRules.MaxTowerSlots ? " — " + SlotResearchHint(ResearchStat.TowerSlot) : ""); return false; }
            var cost = BuildDiscount(GameRules.BuildCost(def.BuildCost, Config, lvl));
            if (!Wallet.CanAfford(cost, lvl, SpendArea.Building, out error)) return false;
            if (t == TowerType.Wall && Traps.ContainsKey(p)) { error = "Bu yolda tuzak var"; return false; }
            if (!(t == TowerType.Wall ? Layout.PlaceWallOnRoad(p, out error) : Layout.TryPlace(p, CellKind.Tower, out error))) return false; // duvar yolun üstüne (approved #106)
            Wallet.TrySpend(cost, lvl, SpendArea.Building, out error);
            Towers[p] = new TowerSpec(t, 1, 0);
            Wears[p] = new TowerWear();
            Quests.Report(QuestEvent.TowersBuilt, 1, lvl);
            PendingLevelUps.AddRange(AddXp(PlacementXpTower));
            return true;
        }

        public bool TryToggleTrap(GridPos p, TrapType t, out string error)
        {
            error = null;
            if (Layout.Get(p) != CellKind.Road) { error = "Tuzak yalnızca yola konur"; return false; }
            if (Layout.IsEntrance(p)) { error = "Girişe tuzak konmaz"; return false; }
            if (Traps.TryGetValue(p, out var cur) && cur == t) { Traps.Remove(p); return true; } // aynı tuzağa dokun = kaldır
            var d = TrapCatalog.Get(t);
            if (d == null) { error = "Geçersiz tuzak"; return false; }
            int lvl = Level;
            if (lvl < d.UnlockLevel) { error = d.Name + " tuzağı Sv " + ProgressionRules.At(d.UnlockLevel) + " açılır"; return false; }
            if (!Traps.ContainsKey(p) && Traps.Count >= MaxTraps)
            { error = "Tuzak hakkı " + MaxTraps + (MaxTraps < GameRules.ResearchTrapSlots ? " — " + SlotResearchHint(ResearchStat.TrapSlot) : ""); return false; }
            var cost = GameRules.BuildCost(d.Cost, Config, lvl);
            if (!Wallet.TrySpend(cost, lvl, SpendArea.Building, out error)) return false;
            Traps[p] = t;
            error = null;
            return true;
        }

        // ---------- Köy Düzeni ----------
        /// <summary>
        /// Köy Düzeni taslağını uygular (kullanıcı kararı 15.11.2026): kurallar denetlenir, yeni yapıların bedeli ödenir,
        /// satılanların %50'si iade edilir; var olan yapılar seviye/aşınma/yükseltme işiyle birlikte yeni yerlerine taşınır.
        /// Başarısızsa köy değişmez.
        /// </summary>
        public bool TryApplyLayout(LayoutDraft d, out string error)
        {
            if (!d.Validate(out error)) return false;
            int lvl = Level;
            foreach (BuildingType t in Enum.GetValues(typeof(BuildingType)))
                if (d.CountBuildings(t) > MaxCountOf(t)) { error = ContentCatalog.Building(t).Name + " sınırı " + MaxCountOf(t); return false; }
            if (d.TowerCount > MaxTowers) { error = "Kule sınırı " + MaxTowers; return false; }
            if (d.TrapCount > MaxTraps) { error = "Tuzak hakkı " + MaxTraps; return false; }
            var placed = new List<KeyValuePair<GridPos, DraftItem>>(d.Cells);
            placed.AddRange(d.Walls); // yoldaki duvarlar (approved #106)
            foreach (var kv in placed)
            {
                var it = kv.Value;
                if (!it.IsNew) continue;
                int unlock = it.Kind == DraftKind.Building ? ContentCatalog.Building(it.Building).UnlockLevel : ContentCatalog.Tower(it.Tower).UnlockLevel;
                if (lvl < unlock) { error = LayoutDraft.NameOf(it) + " Sv " + ProgressionRules.At(unlock) + " açılır"; return false; }
            }
            foreach (var kv in d.Traps)
                if (kv.Value.IsNew && lvl < TrapCatalog.Get(kv.Value.Trap).UnlockLevel) { error = LayoutDraft.NameOf(kv.Value) + " henüz açılmadı"; return false; }
            var cost = d.NewCost();
            if (!Wallet.CanAfford(cost, lvl, SpendArea.Building, out error)) return false;

            var newLayout = d.BuildLayout();
            var nb = new Dictionary<GridPos, BuildingSpec>();
            var nt = new Dictionary<GridPos, TowerSpec>();
            var nw = new Dictionary<GridPos, TowerWear>();
            var ntr = new Dictionary<GridPos, TrapType>();
            var move = new Dictionary<GridPos, GridPos>();
            int newBuildings = 0, newTowers = 0;
            bool newLumberDepot = false;
            foreach (var kv in placed)
            {
                var it = kv.Value;
                if (it.Kind == DraftKind.Building)
                {
                    if (it.HasOrigin && Buildings.TryGetValue(it.Origin, out var b)) { nb[kv.Key] = b; move[it.Origin] = kv.Key; }
                    else { nb[kv.Key] = new BuildingSpec(it.Building, 1); newBuildings++; if (it.Building == BuildingType.LumberDepot) newLumberDepot = true; }
                }
                else if (it.Kind == DraftKind.Tower)
                {
                    if (it.HasOrigin && Towers.TryGetValue(it.Origin, out var t))
                    {
                        if (it.Converted && t.Type == (it.Tower == TowerType.Wall ? TowerType.Archer : TowerType.Wall)) t.Convert(); // kule ↔ duvar (approved #119)
                        nt[kv.Key] = t; move[it.Origin] = kv.Key;
                        nw[kv.Key] = Wears.TryGetValue(it.Origin, out var w) ? w : new TowerWear();
                    }
                    else { nt[kv.Key] = new TowerSpec(it.Tower, 1, 0); nw[kv.Key] = new TowerWear(); newTowers++; }
                }
            }
            foreach (var kv in d.Traps) ntr[kv.Key] = kv.Value.Trap;

            Wallet.TrySpend(cost, lvl, SpendArea.Building, out error);
            foreach (var j in Jobs)
                if ((j.Kind == JobKind.Building || j.Kind == JobKind.Tower || j.Kind == JobKind.TowerElement) && move.TryGetValue(j.Pos, out var np)) j.Pos = np;
            Layout = newLayout; Buildings = nb; Towers = nt; Wears = nw; Traps = ntr;

            for (int i = 0; i < newBuildings; i++) PendingLevelUps.AddRange(AddXp(PlacementXpBuilding));
            for (int i = 0; i < newTowers; i++) { Quests.Report(QuestEvent.TowersBuilt, 1, lvl); PendingLevelUps.AddRange(AddXp(PlacementXpTower)); }
            // approved #4: kereste deposu kurulunca seviye 2 GARANTİ
            if (newLumberDepot && Level < 2) PendingLevelUps.AddRange(AddXp((int)(ProgressionRules.XpToNextLevel(1) - XpIntoLevel)));
            RecomputeCapacity();
            error = null;
            return true;
        }

        // ---------- Yükseltme ----------
        public sealed class UpgradeInfo
        {
            public int TargetLevel; public ResourceCost Cost; public int Seconds; public string Block;
        }

        public UpgradeInfo PreviewUpgrade(JobKind kind, GridPos pos, SoldierType soldier)
        {
            int lvl = Level;
            var info = new UpgradeInfo();
            ResourceCost baseCost; int cur; int typePct = 100;
            switch (kind)
            {
                case JobKind.Building:
                    if (!Buildings.TryGetValue(pos, out var b)) { info.Block = "Yapı yok"; return info; }
                    cur = b.Level; baseCost = GameRules.BuildCostOf(b.Type); typePct = GameRules.TimePct(b.Type); break;
                case JobKind.Tower:
                    if (!Towers.TryGetValue(pos, out var t)) { info.Block = "Kule yok"; return info; }
                    cur = t.Level; baseCost = ContentCatalog.Tower(t.Type).BuildCost; typePct = GameRules.TimePct(t.Type); break;
                case JobKind.Road:
                    info.Block = "Yol için TryUpgradeRoad kullanılır"; return info;
                default:
                    cur = SoldierLevel(soldier); baseCost = MulCost(ContentCatalog.Soldier(soldier).Cost, SoldierUpgradeCostMul); break;
            }
            info.TargetLevel = cur + 1;
            info.Cost = GameRules.UpgradeCost(baseCost, info.TargetLevel, Config, lvl, Research.Total(ResearchStat.UpgradeCost));
            info.Seconds = WithBuildSpeed(GameRules.UpgradeSeconds(info.TargetLevel, Research.Total(ResearchStat.BuildTime)));
            // asker türüne göre süre: uzun eğitilen asker daha uzun geliştirilir (eğitim 3 dk = 1x; 2 dk 0,67x … 10 dk 3,3x)
            if (kind == JobKind.Soldier) info.Seconds = (int)Math.Max(5, (long)info.Seconds * Math.Max(120, ContentCatalog.Soldier(soldier).TrainSeconds) / 180);
            else info.Seconds = (int)Math.Max(5, Math.Min(int.MaxValue / 2, (long)info.Seconds * GameRules.StructureTimeMultiplier * GameRules.EarlyLevelTimePct(info.TargetLevel) * typePct / 10000)); // yapılar 10 kat uzun (approved #117, #120), ilk seviyeler kısa ve türe göre farklı (#150)
            if (kind != JobKind.Soldier && Calendar.EventOf(Today) == DayEvent.BuilderDay) info.Seconds = (int)Math.Max(5, (long)info.Seconds * Calendar.BuilderDayPct / 100);
            if (info.TargetLevel > GameRules.MaxStructureLevel(lvl)) info.Block = info.TargetLevel > GameRules.MaxLevel ? "En üst seviye" : "Oyuncu seviyesi " + info.TargetLevel + " gerekli";
            else if (kind == JobKind.Soldier && BarracksMaxLevel() < info.TargetLevel) info.Block = "Kışla Sv " + info.TargetLevel + " gerekli";
            else if (kind == JobKind.Soldier && !SoldierUnlocked(soldier)) info.Block = SoldierLockReason(soldier);
            else if (IsUpgrading(kind, pos, soldier)) info.Block = "Yükseltme sürüyor";
            else if (kind == JobKind.Tower && IsUpgrading(JobKind.TowerElement, pos, soldier)) info.Block = "Element uygulanıyor";
            else if (FreeBuilders <= 0) info.Block = "Boşta köylü yok (hepsi çalışıyor)";
            else info.Block = CostProblem(info.Cost); // eksik kaynak ya da yetmeyen depo (kullanıcı isteği 01.12.2026)
            return info;
        }

        private int BarracksMaxLevel() => MaxBuildingLevelOf(BuildingType.Barracks);

        private static ResourceCost MulCost(ResourceCost c, int k) => new ResourceCost(c.Wood * k, c.Stone * k, c.Gold * k, c.Iron * k);

        /// <summary>Bu karedeki yapı/kule/yol işi (asker yükseltmesi hariç), yoksa null.</summary>
        public UpgradeJob JobAt(GridPos pos)
        {
            foreach (var j in Jobs) if (j.Kind != JobKind.Soldier && j.Pos.Equals(pos)) return j;
            return null;
        }

        /// <summary>İş şu an ilerliyor mu (yoksa boş köylü sırası bekliyor).</summary>
        public bool IsRunning(UpgradeJob j) { int i = Jobs.IndexOf(j); return i >= 0 && i < Builders; }

        public bool IsUpgrading(JobKind kind, GridPos pos, SoldierType soldier)
        {
            foreach (var j in Jobs)
            {
                if (j.Kind != kind) continue;
                if (kind == JobKind.Soldier ? j.Soldier == soldier : j.Pos.Equals(pos)) return true;
            }
            return false;
        }

        public bool TryStartUpgrade(JobKind kind, GridPos pos, SoldierType soldier, out string error)
        {
            var info = PreviewUpgrade(kind, pos, soldier);
            error = info.Block;
            if (error != null) return false;
            if (!Wallet.TrySpend(info.Cost, Level, SpendArea.Upgrade, out error)) return false;
            Jobs.Add(new UpgradeJob { Kind = kind, Pos = pos, Soldier = soldier, TargetLevel = info.TargetLevel, RemainingSeconds = info.Seconds });
            return true;
        }

        // ---------- Element atamaları (kullanıcı kararı 25.11.2026) ----------
        /// <summary>Asker türü başına tek element (Ateş/Buz/Zehir): saldırı ve savunma aynı (approved #121). Kışladan ücretsiz seçilir.</summary>
        public Dictionary<SoldierType, (TowerElement atk, TowerElement def)> SoldierElements = new Dictionary<SoldierType, (TowerElement, TowerElement)>();

        public bool Unlocked(ResearchStat stat, TowerElement e)
        {
            if (e == TowerElement.None) return true;
            var d = ResearchCatalog.FindSpecial(stat, (int)e);
            return d != null && Research.IsDone(d.Id);
        }

        public TowerElement SoldierAtkElement(SoldierType t) => SoldierElements.TryGetValue(t, out var v) ? v.atk : TowerElement.None;
        public TowerElement SoldierDefElement(SoldierType t) => SoldierElements.TryGetValue(t, out var v) ? v.def : TowerElement.None;

        /// <summary>Asker elementi açık mı: o elementin Silahları ya da Zırhı araştırması yeter (approved #121).</summary>
        public bool SoldierElementUnlocked(TowerElement e) => Unlocked(ResearchStat.SoldierAttackElement, e) || Unlocked(ResearchStat.SoldierDefenseElement, e);

        /// <summary>Askerin tek elementi: saldırı ve savunma aynı element olur (approved #121).</summary>
        public bool TrySetSoldierElement(SoldierType t, TowerElement e, out string error)
        {
            error = null;
            if (e != TowerElement.None && !CombatMath.IsCore(e)) { error = "Askerler yalnızca Ateş, Buz veya Zehir alır"; return false; }
            if (!SoldierElementUnlocked(e))
            { error = "Akademi > Element ağacında " + ContentCatalog.ElementName(e) + " Silahları ya da " + ContentCatalog.ElementName(e) + " Zırhı gerekli"; return false; }
            SoldierElements[t] = (e, e);
            return true;
        }

        /// <summary>Duvara savunma elementi uygular (Ateş/Buz/Zehir Kalkanı araştırması; 90 sn + biraz kaynak).
        /// Kullanıcı kararı 27.11.2026: savunma elementi yalnızca Duvarda; Okçu Kulesi yalnızca saldırı elementi alır.</summary>
        public string DefElementBlock(GridPos pos, TowerElement e, out ResourceCost cost)
        {
            cost = default;
            if (!Towers.TryGetValue(pos, out var t)) return "Kule yok";
            cost = ElementPrice(t.Level);
            if (t.Type != TowerType.Wall) return "Savunma elementi yalnızca Duvara uygulanır";
            if (!CombatMath.IsCore(e)) return "Savunma elementi: Ateş, Buz veya Zehir";
            if (t.DefElement == e) return "Zaten " + ContentCatalog.ElementName(e) + " savunması";
            if (!Unlocked(ResearchStat.TowerDefenseElement, e)) return "Akademi: Element ağacında " + ContentCatalog.ElementName(e) + " Kalkanı gerekli";
            if (IsUpgrading(JobKind.Tower, pos, SoldierType.Swordsman) || IsUpgrading(JobKind.TowerElement, pos, SoldierType.Swordsman)) return "Kulede iş sürüyor";
            if (FreeBuilders <= 0) return "Boşta köylü yok (hepsi çalışıyor)";
            return null;
        }

        public bool TryApplyDefElement(GridPos pos, TowerElement e, out string error)
        {
            error = DefElementBlock(pos, e, out var cost);
            if (error != null) return false;
            if (!Wallet.TrySpend(cost, Level, SpendArea.Upgrade, out error)) return false;
            Jobs.Add(new UpgradeJob { Kind = JobKind.TowerElement, Pos = pos, TargetLevel = DefElementJobOffset + (int)e, RemainingSeconds = GameRules.ElementApplySeconds });
            return true;
        }

        /// <summary>TowerElement işinde TargetLevel ≥ 100 → savunma elementi.</summary>
        public const int DefElementJobOffset = 100;

        // ---------- Kule geliştirme dalları ve element (kullanıcı kararı 25.11.2026) ----------
        public static string BranchName(TowerType t, int branch) => t == TowerType.Wall ? (branch == 1 ? "Can" : branch == 2 ? "Zırh" : "Can + zırh") : (branch == 1 ? "Saldırı hızı" : branch == 2 ? "Saldırı hasarı" : branch == 3 ? "Menzil" : "Hız + hasar + menzil");

        /// <summary>Kuleye tıklayarak yükseltme: saldıran kule tek yükseltme (dal yok, approved #107); Duvar can (1) / zırh (2) seçer.</summary>
        public bool TryStartTowerUpgrade(GridPos pos, int branch, out string error)
        {
            branch = 0; // kule ve duvar tek yükseltme (approved #107, #112)
            var info = PreviewUpgrade(JobKind.Tower, pos, SoldierType.Swordsman);
            error = info.Block;
            if (error != null) return false;
            if (!Wallet.TrySpend(info.Cost, Level, SpendArea.Upgrade, out error)) return false;
            Jobs.Add(new UpgradeJob { Kind = JobKind.Tower, Pos = pos, TargetLevel = info.TargetLevel, RemainingSeconds = info.Seconds, Branch = branch });
            return true;
        }

        public bool ElementUnlocked(TowerElement e)
        {
            var d = ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)e);
            return d != null && Research.IsDone(d.Id);
        }

        /// <summary>Element uygulama bedeli; element festivalinde yarı fiyat (approved #172).</summary>
        private ResourceCost ElementPrice(int towerLevel)
        {
            var c = GameRules.ElementCost(towerLevel, Config, Level);
            return Calendar.EventOf(Today) == DayEvent.ElementFestival ? new ResourceCost(c.Wood / 2, c.Stone / 2, c.Gold / 2, c.Iron / 2) : c;
        }

        /// <summary>Element uygulama önizlemesi: null = uygulanabilir, aksi halde sebep.</summary>
        public string ElementBlock(GridPos pos, TowerElement e, out ResourceCost cost)
        {
            cost = default;
            if (!Towers.TryGetValue(pos, out var t)) return "Kule yok";
            if (t.Type != TowerType.Archer) return "Yalnızca Okçu Kulesi";
            cost = ElementPrice(t.Level);
            if (e == TowerElement.None) return "Element seç";
            if (t.Element == e || t.Science == e) return "Zaten " + ContentCatalog.ElementName(e);
            if (!ElementUnlocked(e)) { var rd = ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)e); return "Akademi: " + (rd != null ? ResearchCatalog.TreeName(rd.Tree) : "Element") + " ağacında " + ContentCatalog.ElementName(e) + " araştırması gerekli" + (rd != null ? " (Akademi Sv" + rd.Level + ")" : ""); }
            if (IsUpgrading(JobKind.Tower, pos, SoldierType.Swordsman) || IsUpgrading(JobKind.TowerElement, pos, SoldierType.Swordsman)) return "Kulede iş sürüyor";
            if (FreeBuilders <= 0) return "Boşta köylü yok (hepsi çalışıyor)";
            return null;
        }

        public bool TryApplyElement(GridPos pos, TowerElement e, out string error)
        {
            error = ElementBlock(pos, e, out var cost);
            if (error != null) return false;
            if (!Wallet.TrySpend(cost, Level, SpendArea.Upgrade, out error)) return false;
            Jobs.Add(new UpgradeJob { Kind = JobKind.TowerElement, Pos = pos, TargetLevel = (int)e, RemainingSeconds = GameRules.ElementApplySeconds });
            return true;
        }

        // ---------- Kule tamiri ----------
        public bool TryRepair(GridPos p, out string error)
        {
            error = null;
            if (!Wears.TryGetValue(p, out var w) || w.PermanentDamagePct <= 0 || !Towers.TryGetValue(p, out var t)) { error = "Onarılacak hasar yok"; return false; }
            int lvl = Level;
            var cost = w.RepairCost(t.Level, Config, lvl);
            if (!Wallet.TrySpend(cost, lvl, SpendArea.Repair, out error)) return false;
            w.RepairAll();
            return true;
        }

        public int DamagedTowerCount()
        {
            int n = 0;
            foreach (var kv in Wears) if (kv.Value.PermanentDamagePct > 0) n++;
            return n;
        }

        public bool TryRepairAll(out string error)
        {
            error = null;
            int fixedCount = 0;
            foreach (var p in new List<GridPos>(Wears.Keys))
                if (Wears[p].PermanentDamagePct > 0)
                {
                    if (!TryRepair(p, out error)) return fixedCount > 0;
                    fixedCount++;
                }
            if (fixedCount == 0) error = "Onarılacak hasar yok";
            return fixedCount > 0;
        }

        // ---------- Eğitim ----------
        public bool TryTrain(SoldierType t, out string error)
        {
            if (BarracksLevelSum() <= 0) { error = "Önce Kışla kur"; return false; }
            if (!SoldierUnlocked(t)) { error = SoldierLockReason(t); return false; }
            if (ArmySize + GameRules.Housing(t) > ArmyCapacity) { error = "Ordu kapasitesi dolu (" + ArmySize + "/" + ArmyCapacity + "; " + ContentCatalog.Soldier(t).Name + " " + GameRules.Housing(t) + " yer kaplar)"; return false; }
            if (!Queue.TryEnqueue(t, Wallet, Level, out error)) return false;
            var it = Queue.Items[Queue.Items.Count - 1];
            it.RemainingSeconds = Math.Max(5, (int)((long)it.RemainingSeconds * (1000 - Research.Total(ResearchStat.TrainTime)) / 1000));
            if (Calendar.EventOf(Today) == DayEvent.TrainDay) it.RemainingSeconds = Math.Max(5, it.RemainingSeconds * Calendar.TrainDayPct / 100);
            SpendTrainBank();
            return true;
        }

        /// <summary>
        /// Birikmiş eğitim süresini sıraya harcar (approved #183): 10 dk'lık parşömen 8 dk'lık sırayı anında bitirir, 2 dk birikir;
        /// sonra eğitilen askerler önce bu 2 dk'yı kullanır. Dönen: anında hazır olan asker sayısı.
        /// </summary>
        public int SpendTrainBank()
        {
            int use = Math.Min(Shop.TrainBank, Queue.TotalSecondsRemaining);
            if (use <= 0) return 0;
            Shop.TrainBank -= use;
            int trained = Queue.Advance(use, Inventory);
            if (trained > 0) Quests.Report(QuestEvent.SoldiersTrained, trained, Level);
            return trained;
        }

        /// <summary>Asker açık mı: oyuncu seviyesi ve (araştırmayla açılanlar için) Askerî ağaç araştırması.</summary>
        public bool SoldierUnlocked(SoldierType t)
        {
            if (Level < ContentCatalog.Soldier(t).UnlockLevel) return false;
            var r = ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, (int)t);
            return r == null || Research.IsDone(r.Id);
        }

        public string SoldierLockReason(SoldierType t)
        {
            var d = ContentCatalog.Soldier(t);
            var r = ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, (int)t);
            if (r != null && !Research.IsDone(r.Id)) return d.Name + ": Akademi > " + ResearchCatalog.TreeName(r.Tree) + " ağacında " + r.Name + " araştırması gerekli (Akademi Sv" + r.Level + ")";
            return d.Name + " Sv " + ProgressionRules.At(d.UnlockLevel) + " açılır";
        }

        public bool TryCancelTrain(int index, out string error) => Queue.Cancel(index, Wallet, Level, out error);

        // ---------- Araştırma ----------
        public bool TryResearch(string id, out string error)
        {
            var d = ResearchCatalog.Get(id);
            if (d == null) { error = "Araştırma yok"; return false; }
            Research.BonusSlots = Math.Max(0, CountBuildings(BuildingType.University) - 1); // 2. Akademi +1 yuva
            if (Research.LockReason(d, Level, UniversityLevel) == null && Research.Active.Count < Research.Slots)
            {
                var cp = CostProblem(Research.CostFor(d, Config, Level));
                if (cp != null) { error = cp; return false; } // depo/kaynak nedeni açık yazılsın
            }
            bool ok = Research.TryStart(d, Wallet, Config, Level, UniversityLevel, out error);
            return ok;
        }

        // ---------- Saldırı ----------
        public BattleSim StartAttack(DefenseSetup target, int seed, out string error, Func<SoldierType, bool> allowed = null)
        {
            error = null;
            if (ReadySoldiers <= 0) { error = "Saldırmak için asker eğit"; return null; }
            var stock = Inventory.ToStock();
            if (allowed != null) foreach (var k in new List<SoldierType>(stock.Keys)) if (!allowed(k)) stock.Remove(k);
            foreach (var k in new List<SoldierType>(stock.Keys)) Inventory.TryRemove(k, stock[k]);
            var sim = new BattleSim(target, stock, new Dictionary<SoldierType, int>(SoldierLevels), seed) { Twist = Today > 0 && Level >= 5 ? Calendar.Surprise(seed) : null, AttackerMods = Live.WithSecrets(this, Research.Mods(), true), AttackerElements = new Dictionary<SoldierType, (TowerElement, TowerElement)>(SoldierElements) };
            MyGuild?.Equip(sim, Level); // Lonca Askeri (approved #182)
            return sim;
        }

        /// <summary>Yağma bonusu (%): zafer serisi (zafer başına +%5, en çok +%25) ve hafta sonu 2 kat (approved #172).</summary>
        public int LootBonusPct => Math.Min(25, 5 * Live["streak"]) + (Calendar.EventOf(Today) == DayEvent.DoubleLoot ? 100 : 0);

        public const int GuessLootPct = 10;
        /// <summary>Gizli element (approved #172): keşifte "Element ?" yazar; hedefteki bir kule elementinin zırhıyla asker gönderen doğru tahmin etmiş sayılır.</summary>
        public static bool GuessedElement(BattleSim sim)
        {
            foreach (var s in sim.Soldiers)
                if (s.DefElement != TowerElement.None)
                    foreach (var st in sim.Structures) if (st.Kind == StructKind.Tower && st.Element == s.DefElement) return true;
            return false;
        }

        /// <summary>Savaş sonucunu oyuncuya işler: dönen askerler, yağma, XP (hedef seviyesiyle büyür), görev ilerlemesi.</summary>
        public AttackOutcome FinishAttack(BattleSim sim, BattleResult r, int targetLevel, int extraLootPct = 0)
        {
            var o = new AttackOutcome();
            int lvl = Level;
            Inventory.AddAll(r.Returned);
            o.Guessed = r.Victory && GuessedElement(sim);
            o.BonusLootPct = extraLootPct + LootBonusPct + (o.Guessed ? GuessLootPct : 0);
            int lootTotal = 0;
            var gained = new int[4];
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
            {
                int n = (int)((long)r.Loot.Get(t) * (100 + o.BonusLootPct) / 100);
                if (n <= 0) continue;
                Wallet.TryAdd(t, n, lvl, out int added, out _);
                gained[(int)t] = added; lootTotal += added;
            }
            o.LootGained = new ResourceCost(gained[0], gained[1], gained[2], gained[3]);
            int towersDown = 0, iceDown = 0;
            foreach (var st in sim.Structures) if (st.Kind == StructKind.Tower && !st.Alive) { towersDown++; if (st.Element == TowerElement.Ice) iceDown++; }
            BattlesFought++;
            if (r.Victory) BattlesWon++;
            TotalStars += r.Stars;
            Trophies = Math.Max(0, Trophies + (r.Victory ? 8 + 4 * r.Stars : -6));
            Live.Add("td", towersDown); Live.Add("ti", iceDown); Live.Max("bestcup", Trophies); Live.Witness(sim);
            if (r.Victory)
            {
                Live.Add("streak", 1); Live.Max("beststreak", Live["streak"]); Live.Add("sp", Live.PathWin);
                if (r.Stars == 3) Live.Add("star3", 1);
                o.Chest = Live.OpenChest(this);
            }
            else Live["streak"] = 0;
            if (r.Victory) MyGuild?.AddPlayerXp(10 + 10 * r.Stars); // lonca katkısı: zafer + yıldız
            Quests.Report(QuestEvent.BattleFought, 1, lvl);
            if (r.Victory) Quests.Report(QuestEvent.BattleWon, 1, lvl);
            Quests.Report(QuestEvent.StarsEarned, r.Stars, lvl);
            Quests.Report(QuestEvent.TowersDestroyed, towersDown, lvl);
            Quests.Report(QuestEvent.LootTaken, lootTotal, lvl);
            o.XpGained = (int)((long)r.Xp * (100 + BattleXpPctPerTargetLevel * (Math.Max(1, targetLevel) - 1)) / 100);
            o.LevelUps = AddXp(o.XpGained);
            return o;
        }

        public const int WeeklyQuestDiamonds = 10;

        // ---------- Görev ödülü ----------
        public bool TryClaimQuest(string id, out List<LevelUpInfo> levelUps, out string error)
        {
            levelUps = new List<LevelUpInfo>();
            int lvl = Level;
            if (!Quests.TryClaim(id, lvl, out var q, out error)) return false;
            var reward = QuestCatalog.RewardFor(q, Config, lvl);
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                if (reward.Get(t) > 0) Wallet.TryAdd(t, reward.Get(t), lvl, out _, out _);
            Shop.AddBoost(DiamondShop.QuestBoost(q)); // düşük derece üretim parşömeni (approved #125)
            if (q.Kind == QuestKind.Weekly) { Shop.Grant(new WheelPrize { Kind = WheelKind.Speed, Value = 4 }); Shop.Diamonds += WeeklyQuestDiamonds; }
            Live.Add("sp", q.Kind == QuestKind.Weekly ? Live.PathWeekly : q.Kind == QuestKind.Daily ? Live.PathDaily : 0);
            levelUps = AddXp(q.Xp);
            MyGuild?.AddPlayerXp(5); // lonca katkısı: görev
            return true;
        }
    }
}
