using NUnit.Framework;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Military;
using GameCore.Progression;

namespace GameCore.Tests
{
    public class ProductionTests
    {
        [Test]
        public void DepotUpgrade_NeverLowersCapacity()
        {
            // hata 12.12.2026: 2. depo varsayımı kereste Sv14 / taş Sv20'de depo başına payı yarıya indiriyordu (yükseltince kapasite düşüyordu)
            for (int i = 0; i < 4; i++)
                for (int d = 1; d <= GameRules.MaxLevel; d++)
                    Assert.Greater(GameRules.DepotCapacity((ResourceType)i, d), GameRules.DepotCapacity((ResourceType)i, d - 1), (ResourceType)i + " Sv" + d);
        }

        private static Wallet Funded(int level = 5)
        {
            var w = new Wallet(ResourceConfig.CreateDefault());
            w.TryAdd(ResourceType.Wood, 10000, level, out _, out _);
            if (level >= 5) w.TryAdd(ResourceType.Stone, 10000, level, out _, out _);
            return w;
        }

        [Test]
        public void Enqueue_PaysCost_AndRespectsUnlockLevel()
        {
            var w = Funded(5);
            var q = new ProductionQueue();
            Assert.IsTrue(q.TryEnqueue(SoldierType.Swordsman, w, 5, out _));
            Assert.AreEqual(10000 - 40, w.Get(ResourceType.Wood));
            Assert.IsFalse(q.TryEnqueue(SoldierType.Cavalry, w, 5, out var err));   // Sv9
            StringAssert.Contains("Sv 9", err);
            Assert.AreEqual(1, q.Items.Count);
        }

        [Test]
        public void Production_FillsBuilding_StopsWhenFull_CollectMovesToStorage()
        {
            // approved #155: üretim binada birikir (Sv1: 3 saatlik), dolunca durur; toplayınca depoya geçer
            var g = GameState.NewGame();
            g.AddBuildingDirect(new GridPos(6, 3), BuildingType.LumberDepot, 3); // depo binanın 3 saatlik üretimini alsın
            g.RecomputeCapacity();
            g.Wallet.SetAmount(ResourceType.Wood, 0);
            int cap = g.UncollectedCap(ResourceType.Wood);
            Assert.Greater(g.CapacityOf(ResourceType.Wood), cap);
            Assert.AreEqual(g.PerHour(ResourceType.Wood) * 3, cap, 1);
            g.Advance(3600, 0);
            Assert.AreEqual(0, g.Wallet.Get(ResourceType.Wood), "toplamadan depoya gelmez");
            Assert.AreEqual(g.PerHour(ResourceType.Wood), g.Uncollected[0], 1);
            g.Advance(10 * 3600, 0);
            Assert.AreEqual(cap, g.Uncollected[0], "dolunca durur");
            Assert.IsTrue(GameActions.Apply(g, "collect", 0, out var err), err);
            Assert.AreEqual(cap, g.Wallet.Get(ResourceType.Wood));
            Assert.AreEqual(0, g.Uncollected[0]);
            Assert.IsFalse(g.TryCollect(out _, out err));
            // depoya sığmayan binada kalır
            g.Wallet.SetAmount(ResourceType.Wood, g.CapacityOf(ResourceType.Wood) - 10);
            g.Advance(3600, 0);
            Assert.IsTrue(g.TryCollect(out var got, out _));
            Assert.AreEqual(10, got.Wood);
            Assert.Greater(g.Uncollected[0], 0);
            // kayıtta saklanır
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(g.Uncollected[0], h.Uncollected[0]);
        }

        [Test]
        public void Depot_IsTheGateOfItsLevel()
        {
            // approved #191 (Clash of Clans düzeni): dolu depolar seviyenin en pahalı yükseltmesini alır ama birkaç katını almaz
            var cfg = ResourceConfig.CreateDefault();
            foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType)))
                for (int n = System.Math.Max(3, cfg.Get(t).UnlockLevel); n <= GameRules.MaxLevel; n++)
                {
                    double ratio = Full(t, n, GameRules.TypicalDepots(t, n)) / (double)GameRules.MaxUnlockedUpgradeCost(t, n);
                    Assert.That(ratio, Is.InRange(1.15, 2.6), t + " Sv" + n); // üst sınır: 2. depo yeni açıldığında toplam iki katına çıkar
                }
        }

        [Test]
        public void Depot_NeverLocksThePlayer()
        {
            // yeni depo hakkı veren araştırma ve deponun kendi yükseltmesi, tek depo ve araştırma bonusu olmadan da ödenebilir
            var cfg = ResourceConfig.CreateDefault();
            foreach (var d in ResearchCatalog.All)
            {
                if (d.Stat != ResearchStat.WoodDepotSlot && d.Stat != ResearchStat.StoneDepotSlot && d.Stat != ResearchStat.GoldDepotSlot && d.Stat != ResearchStat.IronDepotSlot && d.Stat != ResearchStat.StoragePct) continue;
                Fits(ResearchCatalog.BaseCost(d, cfg, d.Level), d.Level, d.Name);
            }
            foreach (var b in new[] { BuildingType.LumberDepot, BuildingType.StoneDepot })
                for (int n = 1; n < GameRules.MaxLevel; n++)
                    if (n >= ContentCatalog.Building(b).UnlockLevel) Fits(GameRules.UpgradeCost(GameRules.BuildCostOf(b), n + 1, cfg, n, 0), n, b + " Sv" + (n + 1));

            void Fits(ResourceCost c, int level, string what)
            {
                foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType)))
                    if (cfg.Get(t).UnlockLevel <= level) Assert.LessOrEqual(c.Get(t), GameRules.BaseCapacity(t) + GameRules.DepotCapacity(t, level), what + " " + t);
            }
        }

        private static long Full(ResourceType t, int n, int depots) => (long)(GameRules.BaseCapacity(t) + depots * GameRules.DepotCapacity(t, n)) * (1000 + GameRules.TypicalStoragePermille(n)) / 1000;

        [Test]
        public void NewGame_TwoUpgradesLeaveLittleWood()
        {
            // kullanıcı isteği 12.12.2026: "oyun başlangıcında 2 tane yapı yükseltince odun az kalsın"
            var cfg = ResourceConfig.CreateDefault();
            var g = GameState.NewGame(cfg);
            int spend = GameRules.UpgradeCost(GameRules.BuildCostOf(BuildingType.Forest), 2, cfg, 1, 0).Wood + GameRules.UpgradeCost(GameRules.BuildCostOf(BuildingType.VillagerHouse), 2, cfg, 1, 0).Wood;
            int left = g.Wallet.Get(ResourceType.Wood) - spend;
            Assert.That(left, Is.InRange(1, g.Wallet.Get(ResourceType.Wood) / 2), "kalan odun " + left);
            Assert.LessOrEqual(g.Wallet.Get(ResourceType.Wood), g.CapacityOf(ResourceType.Wood));
        }

        [Test]
        public void Enqueue_FailsWithoutResources()
        {
            var w = new Wallet(ResourceConfig.CreateDefault());
            var q = new ProductionQueue();
            Assert.IsFalse(q.TryEnqueue(SoldierType.Swordsman, w, 5, out var err));
            StringAssert.Contains("Yetersiz", err);
            Assert.AreEqual(0, q.Items.Count);
        }

        [Test]
        public void Queue_ProducesInOrder_AndSupportsOfflineAdvance()
        {
            var w = Funded(5);
            var q = new ProductionQueue(); var inv = new SoldierInventory();
            q.TryEnqueue(SoldierType.Swordsman, w, 5, out _);   // 30 sn (#184)
            q.TryEnqueue(SoldierType.Goblin, w, 5, out _);      // 30 sn
            Assert.AreEqual(30, q.Items[0].RemainingSeconds);
            Assert.AreEqual(0, q.Advance(29, inv));
            Assert.AreEqual(1, q.Advance(1, inv));
            Assert.AreEqual(1, inv.Get(SoldierType.Swordsman));
            Assert.AreEqual(0, inv.Get(SoldierType.Goblin));
            Assert.AreEqual(1, q.Advance(100000, inv));          // çevrimdışı büyük süre
            Assert.AreEqual(1, inv.Get(SoldierType.Goblin));
            Assert.AreEqual(0, q.Items.Count);
        }

        [Test]
        public void Cancel_RefundsFully_WaitingOrStarted()
        {
            var w = Funded(5);
            var q = new ProductionQueue(); var inv = new SoldierInventory();
            q.TryEnqueue(SoldierType.Swordsman, w, 5, out _);
            q.TryEnqueue(SoldierType.Goblin, w, 5, out _);
            int afterBoth = w.Get(ResourceType.Wood);
            Assert.IsTrue(q.Cancel(1, w, 5, out _));              // bekleyen: iade
            Assert.AreEqual(afterBoth + 20, w.Get(ResourceType.Wood));
            q.Advance(10, inv);                                    // ilk sıra başladı
            int before = w.Get(ResourceType.Wood);
            Assert.IsTrue(q.Cancel(0, w, 5, out _));               // üretimdeki de tam iade (approved #181)
            Assert.AreEqual(before + 40, w.Get(ResourceType.Wood));
        }

        [Test]
        public void Reorder_Works_ButNotStartedFirstItem()
        {
            var w = Funded(5);
            var q = new ProductionQueue(); var inv = new SoldierInventory();
            q.TryEnqueue(SoldierType.Swordsman, w, 5, out _);
            q.TryEnqueue(SoldierType.Archer, w, 5, out _);
            q.TryEnqueue(SoldierType.Goblin, w, 5, out _);
            Assert.IsTrue(q.Move(2, 0));
            Assert.AreEqual(SoldierType.Goblin, q.Items[0].Type);
            q.Advance(1, inv);
            Assert.IsFalse(q.Move(0, 1));
            Assert.IsTrue(q.Move(2, 1));
        }

        [Test]
        public void Inventory_StockCopy_AndAddAll()
        {
            var inv = new SoldierInventory();
            inv.Add(SoldierType.Goblin, 5);
            var stock = inv.ToStock();
            Assert.AreEqual(5, stock[SoldierType.Goblin]);
            Assert.IsTrue(inv.TryRemove(SoldierType.Goblin, 5));
            Assert.IsFalse(inv.TryRemove(SoldierType.Goblin, 1));
            inv.AddAll(stock);
            Assert.AreEqual(5, inv.Get(SoldierType.Goblin));
        }
    }
}
