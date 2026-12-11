using NUnit.Framework;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Military;

namespace GameCore.Tests
{
    public class ProductionTests
    {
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
            g.Wallet.SetAmount(ResourceType.Wood, 0);
            int cap = g.UncollectedCap(ResourceType.Wood);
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
        public void Depot_HoldsNextLevelsMostExpensiveUpgrade()
        {
            // approved #155: depo Sv N, Sv N+1'in en pahalı yükseltmesini alır (oyun tıkanmaz)
            // kereste ve taş deposu yarı (12.12.2026): en pahalı (Demir Deposu) yerine demir dışı en pahalıyı (Banka) alır
            var cfg = ResourceConfig.CreateDefault();
            foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType)))
                for (int n = 1; n < GameRules.MaxLevel; n++)
                {
                    int cap = GameRules.BaseCapacity(t) + GameRules.DepotCapacity(t, n);
                    bool half = t == ResourceType.Wood || t == ResourceType.Stone;
                    var bank = GameRules.UpgradeCost(GameRules.BuildCostOf(BuildingType.Bank), n + 1, cfg, GameRules.MaxLevel, 0);
                    Assert.GreaterOrEqual(cap, half ? (t == ResourceType.Wood ? bank.Wood : bank.Stone) : GameRules.MaxUpgradeCost(t, n + 1), t + " Sv" + n);
                    if (half) Assert.Less(cap, GameRules.MaxUpgradeCost(t, n + 1), "yarı depo " + t + " Sv" + n);
                }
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
            q.TryEnqueue(SoldierType.Swordsman, w, 5, out _);   // 20 sn (katalog 120 / 6, #156)
            q.TryEnqueue(SoldierType.Goblin, w, 5, out _);      // 20 sn
            Assert.AreEqual(20, q.Items[0].RemainingSeconds);
            Assert.AreEqual(0, q.Advance(19, inv));
            Assert.AreEqual(1, q.Advance(1, inv));
            Assert.AreEqual(1, inv.Get(SoldierType.Swordsman));
            Assert.AreEqual(0, inv.Get(SoldierType.Goblin));
            Assert.AreEqual(1, q.Advance(100000, inv));          // çevrimdışı büyük süre
            Assert.AreEqual(1, inv.Get(SoldierType.Goblin));
            Assert.AreEqual(0, q.Items.Count);
        }

        [Test]
        public void Cancel_WaitingItem_RefundsFully_StartedItem_DoesNot()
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
            Assert.IsTrue(q.Cancel(0, w, 5, out _));               // üretimdeki: iade yok
            Assert.AreEqual(before, w.Get(ResourceType.Wood));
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
