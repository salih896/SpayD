using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Tests
{
    public class GameTests
    {
        private static GridPos P(int x, int y) => new GridPos(x, y);

        // ---------- Araştırma ----------
        [Test]
        public void ResearchCatalog_Has474UniqueEntries()
        {
            Assert.AreEqual(277, ResearchCatalog.All.Count); // + Koçbaşı (12.12.2026) // + Köylü Evi III (11.12.2026) // + Köy Alanı I-VI (01.12.2026) // + ayrı depo araştırmaları I-IV, Mancınık (30.11.2026) // + Balista (27.11.2026) // + Tuzak Hakkı I-II, Yol Geliştirme I-IV (27.11.2026)
            var ids = new HashSet<string>();
            foreach (var d in ResearchCatalog.All) Assert.IsTrue(ids.Add(d.Id), d.Id);
        }

        [Test]
        public void Guild_Starts12_GrowsTo24_BotsJoin_AndSaves()
        {
            // approved #115: lonca Sv1'de 12 kişi, seviye başına +2, Sv7'de 24; yapay üyeler 2 saatte bir katılır; kayda girer
            var g = GameState.NewGame();
            string err;
            Assert.IsFalse(g.TryCreateGuild("Kartallar", out err), "Sv3'ten önce kurulamaz");
            g.AddXp(200000);
            Assert.IsFalse(g.TryCreateGuild("ab", out err), "ad çok kısa");
            Assert.IsTrue(g.TryCreateGuild("Kartallar", out err), err);
            Assert.AreEqual(12, g.MyGuild.Capacity);
            Assert.AreEqual(1, g.MyGuild.Members.Count);
            g.Advance(Guild.JoinSeconds * 30, 0);
            Assert.AreEqual(12, g.MyGuild.Members.Count, "yer dolunca katılım durur");
            g.MyGuild.AddPlayerXp(Guild.LevelXp[Guild.MaxLevel]);
            Assert.AreEqual(Guild.MaxLevel, g.MyGuild.Level);
            Assert.AreEqual(24, g.MyGuild.Capacity);
            g.Advance(Guild.JoinSeconds * 30, 0);
            Assert.AreEqual(24, g.MyGuild.Members.Count);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual("Kartallar", h.MyGuild.Name);
            Assert.AreEqual(24, h.MyGuild.Members.Count);
            Assert.AreEqual(g.MyGuild.Xp, h.MyGuild.Xp);
            Assert.IsNotNull(h.MyGuild.Player);
            Assert.AreEqual(GameSave.Save(g, 1), GameSave.Save(h, 1), "kayıt birebir");
        }

        [Test]
        public void Guild_ListJoin_Donate_Take_Scroll_War_Leave_AndSaves()
        {
            // approved #116, #182: liste + katılma, bağış → lonca deposu ve parası, depodan alma, parşömen, savaş, çıkış, kayıt
            var g = GameState.NewGame();
            g.AddXp(200000);
            string err;
            var list = Guild.Browse(100, g.Level, g.Trophies);
            Assert.AreEqual(8, list.Count);
            var open = list.Find(l => l.Members < l.Capacity && l.MinTrophies <= g.Trophies);
            Assert.IsNotNull(open, "katılınabilir lonca olmalı");
            Assert.IsTrue(g.TryJoinGuild(open, out err), err);
            var gu = g.MyGuild;
            Assert.IsFalse(gu.IsLeader);
            Assert.AreEqual(open.Members + 1, gu.Members.Count);
            // bağış
            const ResourceType W = ResourceType.Wood;
            int cap = g.CapacityOf(W), t0 = gu.Treasury, s0 = gu.Stock[0];
            g.Wallet.SetAmount(W, cap);
            Assert.AreEqual(0, gu.Coins);
            Assert.IsFalse(g.TryDonate(W, cap + 1, out err)); Assert.IsFalse(g.TryDonate(W, -5, out err)); Assert.IsFalse(g.TryDonate(W, 0, out err));
            Assert.IsTrue(g.TryDonate(W, 100, out err), err);
            Assert.AreEqual(cap - 100, g.Wallet.Get(W)); Assert.AreEqual(s0 + 100, gu.Stock[0]); Assert.Greater(gu.Treasury, t0);
            Assert.AreEqual(Guild.ReturnPct[gu.Level], gu.Coins);
            // depodan alma: stok, para ve depo yeri denetlenir
            int back = gu.Coins;
            Assert.IsFalse(g.TryTakeFromGuild(W, back + 1, out err), "para yetmez"); Assert.IsFalse(g.TryTakeFromGuild(W, -1, out err));
            Assert.IsTrue(g.TryTakeFromGuild(W, back, out err), err);
            Assert.AreEqual(0, gu.Coins); Assert.AreEqual(s0 + 100 - back, gu.Stock[0]); Assert.AreEqual(cap - 100 + back, g.Wallet.Get(W));
            gu.Coins = 1000000;
            g.Wallet.SetAmount(W, cap); Assert.IsFalse(g.TryTakeFromGuild(W, 1, out err), "depo dolu"); Assert.AreEqual(1000000, gu.Coins);
            g.Wallet.SetAmount(W, 0); gu.Stock[0] = 5; Assert.IsFalse(g.TryTakeFromGuild(W, 6, out err), "stokta yok");
            // parşömen
            Assert.IsTrue(g.TryBuyGuildScroll(SpeedKind.Train, 1, out err), err);
            Assert.AreEqual(1, g.Shop.TrainSpeed[1]); Assert.AreEqual(1000000 - g.GuildScrollPrice(1), gu.Coins);
            Assert.IsFalse(g.TryBuyGuildScroll((SpeedKind)9, 0, out err)); Assert.IsFalse(g.TryBuyGuildScroll(SpeedKind.Train, 99, out err));
            // savaş
            Assert.IsTrue(g.TryStartGuildWar(out err), err);
            Assert.AreEqual(Guild.WarAttacks, gu.WarAttacksLeft);
            gu.AddWarStars(3);
            Assert.AreEqual(3, gu.OurStars);
            // kayıt (savaş sürerken)
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(gu.Treasury, h.MyGuild.Treasury); Assert.AreEqual(gu.HeroLevel, h.MyGuild.HeroLevel); Assert.AreEqual(gu.HeroClass, h.MyGuild.HeroClass); Assert.AreEqual(gu.Stock, h.MyGuild.Stock);
            Assert.IsTrue(h.MyGuild.WarActive);
            Assert.AreEqual(gu.RivalName, h.MyGuild.RivalName);
            Assert.AreEqual(GameSave.Save(g, 1), GameSave.Save(h, 1), "kayıt birebir");
            // savaş süresi bitince sonuç ve para
            int coins = h.MyGuild.Coins;
            h.Advance(Guild.WarSeconds + 10, 0);
            Assert.IsFalse(h.MyGuild.WarActive); Assert.AreEqual(1, h.MyGuild.WarWins + h.MyGuild.WarLosses);
            Assert.Greater(h.MyGuild.Coins, coins);
            // çıkış: para oyuncuda kalır, yeni loncada geçer
            coins = h.MyGuild.Coins;
            Assert.IsTrue(h.TryLeaveGuild(out err), err); Assert.IsNull(h.MyGuild); Assert.IsFalse(h.TryLeaveGuild(out err));
            h = GameSave.Load(GameSave.Save(h, 1), ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(h.TryCreateGuild("Yeni Ocak", out err), err); Assert.AreEqual(coins, h.MyGuild.Coins);
        }

        [Test]
        public void Guild_TinyDonations_GiveNoXpOrTreasury()
        {
            var g = GameState.NewGame();
            for (int l = 1; l < 5; l++) g.TotalXp += GameCore.Progression.ProgressionRules.XpToNextLevel(l);
            Assert.IsTrue(g.TryCreateGuild("Deneme", out var err), err);
            g.Wallet.SetAmount(ResourceType.Wood, 400);
            int xp = g.MyGuild.Xp, tr = g.MyGuild.Treasury;
            for (int i = 0; i < 50; i++) Assert.IsTrue(g.TryDonate(ResourceType.Wood, 1, out err), err);
            Assert.AreEqual(xp, g.MyGuild.Xp); Assert.AreEqual(tr, g.MyGuild.Treasury);
            Assert.IsTrue(g.TryDonate(ResourceType.Wood, 100, out err), err);
            Assert.AreEqual(xp + 2, g.MyGuild.Xp); Assert.AreEqual(tr + 10, g.MyGuild.Treasury);
            Assert.IsFalse(g.TryDonate(ResourceType.Wood, -5, out _)); Assert.IsFalse(g.TryTakeFromGuild(ResourceType.Wood, -5, out _));
        }

        [Test]
        public void Guild_ReturnRate_From20To50_ForEveryResource()
        {
            // kullanıcı örneği 13.12.2026: 100 demir bağışla → ilk lonca seviyesinde 20, en gelişmişinde 50 demir geri alınır
            var want = new[] { 20, 23, 27, 32, 38, 44, 50 };
            for (int lv = 1; lv <= Guild.MaxLevel; lv++)
                foreach (ResourceType t in new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Gold, ResourceType.Iron })
                {
                    var gu = new Guild { Xp = Guild.LevelXp[lv] };
                    Assert.AreEqual(lv, gu.Level);
                    Assert.AreEqual(want[lv - 1], gu.CoinsFor(t, 100) / Guild.ValueOf(t), t + " lonca Sv " + lv);
                }
        }

        [Test]
        public void Guild_Hero_LeaderPicksClass_ChangeCostsDiamonds_SentOncePerBattle()
        {
            var g = GameState.NewGame();
            g.AddXp(200000);
            string err;
            Assert.IsTrue(g.TryCreateGuild("Kartallar", out err), err);
            g.Shop.Diamonds = 150;
            Assert.IsTrue(g.TrySetGuildHeroClass(2, out err), err); Assert.AreEqual(150, g.Shop.Diamonds, "ilk seçim ücretsiz");
            Assert.IsFalse(g.TrySetGuildHeroClass(2, out err), "aynı sınıf"); Assert.IsFalse(g.TrySetGuildHeroClass(4, out err));
            Assert.IsTrue(g.TrySetGuildHeroClass(1, out err), err); Assert.AreEqual(50, g.Shop.Diamonds);
            Assert.IsFalse(g.TrySetGuildHeroClass(0, out err), "elmas yetmez");
            g.MyGuild.IsLeader = false; g.Shop.Diamonds = 500; Assert.IsFalse(g.TrySetGuildHeroClass(0, out err), "yalnızca lider"); g.MyGuild.IsLeader = true;
            g.MyGuild.Treasury = Guild.HeroUpgradeCost(1) - 1; Assert.IsFalse(g.TryUpgradeGuildHero(out err));
            g.MyGuild.Treasury++; Assert.IsTrue(g.TryUpgradeGuildHero(out err), err); Assert.AreEqual(2, g.MyGuild.HeroLevel); Assert.AreEqual(0, g.MyGuild.Treasury);
            // savaş: ordudan ayrı, bir kez gönderilir, kayba yazılmaz
            g.Inventory.Add(SoldierType.Swordsman, 3);
            var sim = g.StartAttack(TargetGenerator.Generate(g.Level, 0, 5).Defense, 1, out err);
            Assert.AreEqual(1, sim.StockOf(BattleSim.Hero)); Assert.AreEqual(SoldierType.Shieldbearer, sim.ChampionType);
            Assert.IsTrue(sim.Deploy(BattleSim.Hero, 5, 1, out err), err);
            Assert.IsTrue(sim.Soldiers[0].Champion); Assert.AreEqual(0, sim.StockOf(BattleSim.Hero));
            Assert.IsFalse(sim.Deploy(BattleSim.Hero, 5, 1, out err), "bir kez");
            Assert.IsTrue(sim.Deploy(SoldierType.Swordsman, 5, 1, out err), err); Assert.AreEqual(2, sim.Soldiers.Count);
            while (!sim.Finished) sim.Step();
            var rep = sim.NewReplay(); while (!rep.Finished) rep.Step();
            Assert.AreEqual(sim.Tick, rep.Tick); Assert.AreEqual(sim.Soldiers[0].Hp, rep.Soldiers[0].Hp);
        }

        [Test]
        public void TowerAndWall_Convert_KeepSeparateLevels()
        {
            // approved #119: kule ↔ duvar; iki halin seviyesi ayrı, çevirince kendi seviyesiyle gelir
            var g = GameState.NewGame();
            g.AddXp(5000000);
            foreach (ResourceType rt in System.Enum.GetValues(typeof(ResourceType))) g.Wallet.SetAmount(rt, 1000000);
            g.Layout = g.Layout.WithLimits(g.Layout.RoadCount, g.Layout.EntranceLimit); // Sv30 yol hakkı: taslak tüm yolları ister
            string err;
            var tp = P(4, 5); var road = P(5, 3);
            Assert.IsTrue(g.TryPlaceTower(tp, TowerType.Archer, out err), err);
            g.Towers[tp].Level = 5;
            // kule → duvar (yolun üstüne)
            var d = new LayoutDraft(g);
            var it = d.PickUp(tp, out err);
            Assert.IsTrue(d.TryConvert(it, out err), err);
            Assert.AreEqual(TowerType.Wall, it.Tower);
            Assert.AreEqual(1, d.LevelOf(it), "duvarın kendi seviyesi");
            Assert.IsTrue(d.Place(it, road, out err), err);
            Assert.IsTrue(g.TryApplyLayout(d, out err), err);
            Assert.AreEqual(TowerType.Wall, g.Towers[road].Type);
            Assert.AreEqual(1, g.Towers[road].Level);
            Assert.AreEqual(5, g.Towers[road].AltLevel, "kule seviyesi saklı");
            g.Towers[road].Level = 3;
            // duvar → kule (yolun yanına)
            d = new LayoutDraft(g);
            it = d.PickUp(road, out err);
            Assert.IsTrue(d.TryConvert(it, out err), err);
            Assert.AreEqual(5, d.LevelOf(it));
            Assert.IsTrue(d.Place(it, tp, out err), err);
            Assert.IsTrue(g.TryApplyLayout(d, out err), err);
            Assert.AreEqual(TowerType.Archer, g.Towers[tp].Type);
            Assert.AreEqual(5, g.Towers[tp].Level);
            Assert.AreEqual(3, g.Towers[tp].AltLevel, "duvar seviyesi saklı");
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(5, h.Towers[tp].Level);
            Assert.AreEqual(3, h.Towers[tp].AltLevel);
        }

        [Test]
        public void VillageArea_GrowsFrom11To17_ByResearch_AndSaves()
        {
            // approved #118: Köy Alanı I-VI (Sv3, 7, 12, 17, 22, 27) her biri +1 kare: 11x11 → 17x17
            var g = GameState.NewGame();
            g.AddXp(5000000); // Sv30 (Köy Alanı VI Sv27)
            Assert.AreEqual(11, g.Layout.Size);
            var first = ResearchCatalog.FindSpecial(ResearchStat.VillageSize, 1);
            Assert.AreEqual(3, first.Level);
            g.Research.ForceActive(first.Id, 1);
            var ev = g.Advance(2, 0);
            Assert.AreEqual(12, g.Layout.Size);
            Assert.IsTrue(ev.Exists(e => e.Contains("12x12")));
            g.DevFinishResearch();
            Assert.AreEqual(VillageLayout.MaxSize, g.Layout.Size);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(17, h.Layout.Size);
            Assert.IsTrue(h.Layout.InBounds(new GameCore.Grid.GridPos(16, 16)));
        }

        [Test]
        public void StructureUpgrades_TakeTenTimesLonger_SoldiersUnchanged()
        {
            // approved #117 → #120: bina/kule/duvar yükseltmesi 10 kat uzun; asker yükseltmesi aynı
            Assert.AreEqual(10, GameRules.StructureTimeMultiplier);
            var g = GameState.NewGame();
            GameCore.Grid.GridPos bp = default;
            foreach (var kv in g.Buildings) { bp = kv.Key; break; }
            int baseSec = g.WithBuildSpeed(GameRules.UpgradeSeconds(2, g.Research.Total(GameCore.Progression.ResearchStat.BuildTime)));
            int pct = GameRules.EarlyLevelTimePct(2) * GameRules.TimePct(g.Buildings[bp].Type);
            Assert.AreEqual(baseSec * GameRules.StructureTimeMultiplier * pct / 10000, g.PreviewUpgrade(JobKind.Building, bp, SoldierType.Swordsman).Seconds);
            // approved #172: ilk yükseltme 30 saniyenin altında, türe göre farklı
            foreach (BuildingType t in System.Enum.GetValues(typeof(BuildingType)))
            {
                int s = GameRules.UpgradeSeconds(2, 0) * GameRules.StructureTimeMultiplier * GameRules.EarlyLevelTimePct(2) * GameRules.TimePct(t) / 10000;
                Assert.That(s, Is.InRange(20, 30), t.ToString());
            }
            foreach (TowerType t in System.Enum.GetValues(typeof(TowerType)))
            {
                int s = GameRules.UpgradeSeconds(2, 0) * GameRules.StructureTimeMultiplier * GameRules.EarlyLevelTimePct(2) * GameRules.TimePct(t) / 10000;
                Assert.That(s, Is.InRange(20, 30), t.ToString());
            }
            var soldier = g.PreviewUpgrade(JobKind.Soldier, bp, SoldierType.Swordsman).Seconds;
            Assert.Less(soldier, baseSec * GameRules.StructureTimeMultiplier);
        }

        [Test]
        public void DevRoadsUp_RaisesTiers_WithinLevelLimit_AndTrapSwapKeepsSlot()
        {
            // approved #120: Ayarlar > yolları geliştir; tuzak değiştirme hakkı tüketmez
            var g = GameState.NewGame();
            g.AddXp(5000000);
            var road = new System.Collections.Generic.List<GameCore.Grid.GridPos>(g.Layout.CellsOf(GameCore.Village.CellKind.Road));
            Assert.Greater(road.Count, 0);
            Assert.Greater(g.DevRoadsUp(false), 0);
            Assert.Greater(g.DevRoadsUp(true), 0);
            foreach (var p in road) Assert.IsTrue(GameCore.Village.RoadRules.IsMax(g.Layout.GetRoadTier(p)));
            Assert.AreEqual(0, g.DevRoadsUp(true));

            GameCore.Grid.GridPos tp = default; bool found = false;
            foreach (var p in road) if (!g.Layout.IsEntrance(p)) { tp = p; found = true; break; }
            Assert.IsTrue(found);
            g.DevFillStorage();
            Assert.IsTrue(g.TryToggleTrap(tp, TrapType.Spikes, out var e1), e1);
            int count = g.Traps.Count;
            Assert.IsTrue(g.TryToggleTrap(tp, TrapType.Shock, out var e2), e2);
            Assert.AreEqual(TrapType.Shock, g.Traps[tp]);
            Assert.AreEqual(count, g.Traps.Count);
            for (int k = 1; k <= TrapCatalog.Count; k++) Assert.IsFalse(string.IsNullOrEmpty(TrapCatalog.Get((TrapType)k).Desc));
        }

        [Test]
        public void DiamondShop_SpeedScroll_ShortensOnlyRunningWork_AndIsSpentOnce()
        {
            // approved #123
            CollectionAssert.AreEqual(new[] { 60, 180, 300, 600, 3600, 7200, 21600, 43200 }, DiamondShop.SpeedSeconds);
            Assert.AreEqual(24, GameState.NewGame().Shop.Boost.Length, "6 süre x 4 yüzde");
            var g = GameState.NewGame();
            Assert.IsFalse(g.Shop.TryBuySpeed(0, out _), "elmas yok");
            Assert.AreEqual(0, g.Shop.Speed[0]);
            g.Shop.Diamonds = 100;
            Assert.IsTrue(g.Shop.TryBuySpeed(2, out var err), err);
            Assert.AreEqual(100 - DiamondShop.SpeedCosts[2], g.Shop.Diamonds);
            GridPos bp = default; foreach (var kv in g.Buildings) { bp = kv.Key; break; }
            var job = new UpgradeJob { Kind = JobKind.Building, Pos = bp, TargetLevel = 2, RemainingSeconds = 400 };
            Assert.IsFalse(g.Shop.TryUseSpeed(g, 2, job, out _), "listede olmayan iş");
            Assert.AreEqual(1, g.Shop.Speed[2], "başarısız kullanım harcamaz");
            while (g.Jobs.Count < g.Builders) g.Jobs.Add(new UpgradeJob { Kind = JobKind.Building, Pos = bp, TargetLevel = 2, RemainingSeconds = 400 });
            g.Jobs.Add(job);
            Assert.IsFalse(g.Shop.TryUseSpeed(g, 2, job, out _), "sırada bekleyen iş");
            Assert.IsTrue(g.Shop.TryUseSpeed(g, 2, g.Jobs[0], out err), err);
            Assert.AreEqual(100, g.Jobs[0].RemainingSeconds);
            Assert.IsFalse(g.Shop.TryUseSpeed(g, 2, g.Jobs[0], out _), "parşömen bitti");
            g.Shop.Speed[7] = 1;
            Assert.IsTrue(g.Shop.TryUseSpeed(g, 7, g.Jobs[0], out err), err);
            int before = g.Jobs.Count;
            g.Advance(1, 0);
            Assert.AreEqual(before - 1, g.Jobs.Count, "bir sonraki saniyede biter");
            // araştırma ve eğitim
            g.Research.ForceActive(ResearchCatalog.All[0].Id, 1000);
            // her tür yalnızca kendi işini kısaltır (11.12.2026)
            g.Shop.Speed[3] = 2;
            foreach (var a in g.Research.Active) Assert.IsFalse(g.Shop.TryUseSpeed(g, 3, a, out _), "yapı parşömeni araştırmaya gitmez");
            g.Shop.ResearchSpeed[3] = 1;
            foreach (var a in g.Research.Active) { Assert.IsTrue(g.Shop.TryUseSpeed(g, 3, a, out err), err); Assert.AreEqual(400, a.RemainingSeconds); break; }
            Assert.AreEqual(0, g.Shop.ResearchSpeed[3]); Assert.AreEqual(2, g.Shop.Speed[3]);
            g.Shop.TrainSpeed[3] = 1;
            g.Queue.RestoreItem(new GameCore.Military.ProductionItem { Type = SoldierType.Swordsman, RemainingSeconds = 500, Started = true });
            int have = g.Inventory.Get(SoldierType.Swordsman);
            Assert.IsTrue(g.Shop.TryUseSpeed(g, 3, g.Queue, out err), err);
            Assert.AreEqual(0, g.Shop.TrainSpeed[3]);
            Assert.AreEqual(have + 1, g.Inventory.Get(SoldierType.Swordsman));
        }

        [Test]
        public void TrainScroll_LeftoverIsBanked_AndSpentByNextSoldiers()
        {
            // kullanıcı örneği 13.12.2026: dev 1 dk, 10 dk'lık parşömen, 8 dev → hepsi hazır, 2 dk birikir; ertesi gün 3 dev → 2'si anında, 1'i bekler
            var g = GameState.NewGame(ResourceConfig.CreateDefault());
            void Devs(int n) { for (int i = 0; i < n; i++) g.Queue.RestoreItem(new GameCore.Military.ProductionItem { Type = SoldierType.Giant, RemainingSeconds = 60 }); }
            int k = System.Array.IndexOf(DiamondShop.SpeedSeconds, 600); Assert.GreaterOrEqual(k, 0, "10 dk parşömen");
            Devs(8); g.Shop.TrainSpeed[k] = 1;
            Assert.IsTrue(g.Shop.TryUseSpeed(g, k, g.Queue, out var err), err);
            Assert.AreEqual(8, g.Inventory.Get(SoldierType.Giant)); Assert.AreEqual(120, g.Shop.TrainBank);
            g.Advance(86400, 1); Assert.AreEqual(120, g.Shop.TrainBank, "süre kendiliğinden erimez");
            g = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _); Assert.AreEqual(120, g.Shop.TrainBank, "kayda girer");
            int have = g.Inventory.Get(SoldierType.Giant);
            Devs(3); Assert.AreEqual(2, g.SpendTrainBank());
            Assert.AreEqual(have + 2, g.Inventory.Get(SoldierType.Giant)); Assert.AreEqual(1, g.Queue.Items.Count); Assert.AreEqual(60, g.Queue.Items[0].RemainingSeconds); Assert.AreEqual(0, g.Shop.TrainBank);
            // sıra boşken kullanılan parşömen tümüyle birikir
            g.Queue.Advance(60, g.Inventory); g.Shop.TrainSpeed[k] = 1;
            Assert.IsTrue(g.Shop.TryUseSpeed(g, k, g.Queue, out err), err); Assert.AreEqual(600, g.Shop.TrainBank);
        }

        [Test]
        public void TrainTime_GrowsWithHousingAndUnlockLevel()
        {
            // approved #184: yer × (28 + açılma seviyesi / 2) sn; aynı yeri kaplayanlardan geç açılan daha uzun
            for (int a = 0; a < ContentCatalog.SoldierTypeCount; a++)
                for (int b = 0; b < ContentCatalog.SoldierTypeCount; b++)
                {
                    var x = ContentCatalog.Soldier((SoldierType)a); var y = ContentCatalog.Soldier((SoldierType)b);
                    int hx = GameRules.Housing(x.Type), hy = GameRules.Housing(y.Type);
                    if (hx == hy && x.UnlockLevel <= y.UnlockLevel || hx < hy) Assert.LessOrEqual(x.TrainTime, y.TrainTime, x.Name + " / " + y.Name);
                }
            Assert.AreEqual(30, ContentCatalog.Soldier(SoldierType.Swordsman).TrainTime); Assert.AreEqual(140, ContentCatalog.Soldier(SoldierType.Giant).TrainTime); Assert.AreEqual(460, ContentCatalog.Soldier(SoldierType.DragonRider).TrainTime);
        }

        [Test]
        public void TrainScroll_OneMinute_ProducesQueueInstantly_RemainderKeepsTicking()
        {
            // kullanıcı örneği 12.12.2026: 5 Uzun Kılıç (10 sn) + 1 Okçu (20 sn), 1 dk eğitim parşömeni → 5 kılıç hemen hazır, okçu 10 sn bekler
            var g = GameState.NewGame(ResourceConfig.CreateDefault());
            for (int i = 0; i < 5; i++) g.Queue.RestoreItem(new GameCore.Military.ProductionItem { Type = SoldierType.Swordsman, RemainingSeconds = 10, Started = i == 0 });
            g.Queue.RestoreItem(new GameCore.Military.ProductionItem { Type = SoldierType.Archer, RemainingSeconds = 20 });
            int sw = g.Inventory.Get(SoldierType.Swordsman), ar = g.Inventory.Get(SoldierType.Archer);
            g.Shop.TrainSpeed[0] = 1;
            Assert.AreEqual(60, DiamondShop.SpeedSeconds[0]);
            Assert.IsTrue(g.Shop.TryUseSpeed(g, 0, g.Queue, out var err), err);
            Assert.AreEqual(sw + 5, g.Inventory.Get(SoldierType.Swordsman));
            Assert.AreEqual(ar, g.Inventory.Get(SoldierType.Archer));
            Assert.AreEqual(1, g.Queue.Items.Count);
            Assert.AreEqual(10, g.Queue.Items[0].RemainingSeconds);
            Assert.AreEqual(0, g.Shop.TrainSpeed[0]);
            // çarkta eğitim parşömeni var ve kazanılınca eğitim çantasına girer
            bool onWheel = false;
            for (int b = 0; b < 50; b++) foreach (var p in DiamondShop.WheelBoard(b)) if (p.Kind == WheelKind.TrainSpeed) onWheel = true;
            Assert.IsTrue(onWheel, "çarkta eğitim parşömeni yok");
        }

        [Test]
        public void DiamondShop_ProductionBoost_OnlyForItsDuration_HighestFirst_AndSaves()
        {
            // approved #123: 2 saatte 1 saatlik +%100 → 3 saatlik üretim; düşük artış bekler
            long Gain(System.Action<GameState> setup, int seconds)
            {
                var g = GameState.NewGame();
                g.Wallet.SetAmount(ResourceType.Wood, 0);
                setup(g);
                g.Advance(seconds, 0);
                return g.Uncollected[0] * 1000L + g.ProdAccumMilli[0]; // üretim binada birikir (#155)
            }
            long one = Gain(g => { }, 240);
            Assert.Greater(one, 0);
            Assert.AreEqual(one * 3, Gain(g => g.Shop.BoostLeft[3] = 240, 480), 2);
            Assert.AreEqual(one * 13 / 4, Gain(g => { g.Shop.BoostLeft[3] = 240; g.Shop.BoostLeft[1] = 240; }, 480), 2);
            var b = GameState.NewGame();
            b.Shop.Diamonds = 1000;
            Assert.IsTrue(b.Shop.TryBuyBoost(0, out var err), err); // 1 saat +%100
            b.Shop.AddBoost(4);                                     // 2 saat +%10 (mağazada satılmaz)
            Assert.IsTrue(b.Shop.TryBuySpeed(7, out err), err);
            Assert.IsTrue(b.Shop.TryBuySpeed(1, out err, 2, SpeedKind.Train), err);
            Assert.IsTrue(b.Shop.TryBuySpeed(2, out err, 3, SpeedKind.Research), err);
            Assert.IsTrue(b.Shop.TryUseBoost(3, out err), err);
            Assert.IsFalse(b.Shop.TryUseBoost(3, out _), "tek parşömen vardı");
            var h = GameSave.Load(GameSave.Save(b, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(b.Shop.Diamonds, h.Shop.Diamonds);
            CollectionAssert.AreEqual(b.Shop.Speed, h.Shop.Speed);
            CollectionAssert.AreEqual(b.Shop.TrainSpeed, h.Shop.TrainSpeed);
            CollectionAssert.AreEqual(b.Shop.ResearchSpeed, h.Shop.ResearchSpeed);
            Assert.AreEqual(2, h.Shop.TrainSpeed[1]);
            CollectionAssert.AreEqual(b.Shop.Boost, h.Shop.Boost);
            CollectionAssert.AreEqual(b.Shop.BoostLeft, h.Shop.BoostLeft);
            h.Advance(3600, 0);
            Assert.AreEqual(-1, h.Shop.ActiveBoost);
        }

        [Test]
        public void DiamondShop_SellsOnlyTopBoost_QuestsGiveLowerOnes()
        {
            // approved #125
            var g = GameState.NewGame();
            g.Shop.Diamonds = 100000;
            for (int h = 0; h < DiamondShop.BoostHours.Length; h++) Assert.IsTrue(g.Shop.TryBuyBoost(h, out var err), err);
            Assert.IsFalse(g.Shop.TryBuyBoost(DiamondShop.BoostHours.Length, out _));
            for (int i = 0; i < g.Shop.Boost.Length; i++) Assert.AreEqual(DiamondShop.BoostPct[i % 4] == 100 ? 1 : 0, g.Shop.Boost[i]);
            foreach (var q in QuestCatalog.All) Assert.Less(DiamondShop.BoostPct[DiamondShop.QuestBoost(q) % 4], 100, q.Id);
            Assert.AreEqual("1 saat üretim +%10", DiamondShop.BoostName(DiamondShop.QuestBoost(QuestCatalog.Get("d_win2"))));
            Assert.AreEqual("1 saat üretim +%25", DiamondShop.BoostName(DiamondShop.QuestBoost(QuestCatalog.Get("m_BattleWon_2"))));
            Assert.AreEqual("2 saat üretim +%50", DiamondShop.BoostName(DiamondShop.QuestBoost(QuestCatalog.Get("m_BattleWon_9"))));
            Assert.IsFalse(g.TryClaimQuest("m_BattleWon_1", out _, out _));
            Assert.AreEqual(0, g.Shop.Boost[0], "tamamlanmayan görev vermez");
            g.Quests.Report(QuestEvent.BattleWon, 1, 1);
            Assert.IsTrue(g.TryClaimQuest("m_BattleWon_1", out _, out var e2), e2);
            Assert.IsFalse(g.TryClaimQuest("m_BattleWon_1", out _, out _), "ikinci kez alınmaz");
            Assert.AreEqual(1, g.Shop.Boost[0]);
        }

        [Test]
        public void ScoutFee_WoodBeforeGold_GrowsWithStorage_PaysOnce()
        {
            var g = GameState.NewGame();
            Assert.AreEqual(ResourceType.Wood, g.ScoutFeeType, "altın Sv15'te açılır: önce odun");
            Assert.AreEqual(System.Math.Max(10, g.CapacityOf(ResourceType.Wood) / 100), g.ScoutFee);
            g.Wallet.SetAmount(ResourceType.Wood, g.ScoutFee - 1);
            Assert.IsFalse(g.PayScout(out _), "yetmeyen odunla geçilmez");
            int w = g.ScoutFee * 3; g.Wallet.SetAmount(ResourceType.Wood, w);
            Assert.IsTrue(g.PayScout(out _)); Assert.AreEqual(w - g.ScoutFee, g.Wallet.Get(ResourceType.Wood));
            while (g.Level < 15) g.AddXp(ProgressionRules.XpToNextLevel(g.Level));
            Assert.AreEqual(ResourceType.Gold, g.ScoutFeeType);
            Assert.AreEqual(System.Math.Max(10, g.CapacityOf(ResourceType.Gold) / 100), g.ScoutFee);
            g.Wallet.SetAmount(ResourceType.Gold, g.ScoutFee);
            Assert.IsTrue(g.PayScout(out var err), err); Assert.AreEqual(0, g.Wallet.Get(ResourceType.Gold));
        }

        [Test]
        public void DiamondPrices_BiggerIsAlwaysBetterValue()
        {
            var gs = GameState.NewGame(); Assert.AreEqual(45 * gs.GuildScrollPrice(0), gs.GuildScrollPrice(4), "lonca fiyatı elmas fiyatına bağlı değil");
            for (int i = 1; i < DiamondShop.SpeedCosts.Length; i++)
                Assert.Less((long)DiamondShop.SpeedCosts[i] * DiamondShop.SpeedSeconds[i - 1], (long)DiamondShop.SpeedCosts[i - 1] * DiamondShop.SpeedSeconds[i], "uzun parşömenin dakikası ucuz: " + i);
            for (int i = 1; i < DiamondShop.BoostHours.Length; i++)
                Assert.Less(DiamondShop.BoostCost(i) * DiamondShop.BoostHours[i - 1], DiamondShop.BoostCost(i - 1) * DiamondShop.BoostHours[i], "uzun üretim artışının saati ucuz: " + i);
            Assert.AreEqual(DiamondShop.PackDiamonds.Length, DiamondShop.PackUsdCents.Length);
            for (int i = 1; i < DiamondShop.PackDiamonds.Length; i++)
                Assert.Greater((long)DiamondShop.PackDiamonds[i] * DiamondShop.PackUsdCents[i - 1], (long)DiamondShop.PackDiamonds[i - 1] * DiamondShop.PackUsdCents[i], "büyük pakette elmas ucuz: " + i);
        }

        [Test]
        public void Wheel_FreeDaily_ThenCostsDiamonds_RenewsEachSpin_ReloadSafe()
        {
            // approved #126, #128
            for (int l = 1; l <= DiamondShop.MaxWheelLevel; l++)
            {
                int total = 0; foreach (int t in DiamondShop.WheelTiers) total += DiamondShop.TierWeights(l)[t];
                Assert.AreEqual(100, total, "ekrandaki şanslar yüzde");
                Assert.AreEqual(l, DiamondShop.WheelLevel(DiamondShop.SpinsFor(l))); if (l > 1) Assert.AreEqual(l - 1, DiamondShop.WheelLevel(DiamondShop.SpinsFor(l) - 1));
            }
            var g = GameState.NewGame();
            string save = GameSave.Save(g, 1);
            Assert.IsTrue(g.Shop.TrySpin(g, 100, out int a, out var err), err);
            Assert.AreEqual(1, g.Shop.SpinCount);
            var prize = DiamondShop.WheelBoard(0, g.Level)[a];
            Assert.AreEqual(prize.Kind == WheelKind.Diamonds ? prize.Value : 0, g.Shop.Diamonds, "ilk çevirme ücretsiz");
            g.Shop.Diamonds = DiamondShop.SpinCost - 1;
            Assert.IsFalse(g.Shop.TrySpin(g, 100, out _, out _), "elmas yetmez");
            Assert.IsFalse(g.Shop.TrySpin(g, 99, out _, out _), "saat geri alınınca ücretsiz hak yok");
            Assert.AreEqual(1, g.Shop.SpinCount, "başarısız çevirme çarkı değiştirmez");
            Assert.AreEqual(DiamondShop.SpinCost - 1, g.Shop.Diamonds);
            g.Shop.Diamonds = 1000;
            Assert.IsTrue(g.Shop.TrySpin(g, 100, out int b, out err), err);
            prize = DiamondShop.WheelBoard(1, g.Level)[b];
            Assert.AreEqual(1000 - DiamondShop.SpinCost + (prize.Kind == WheelKind.Diamonds ? prize.Value : 0), g.Shop.Diamonds);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(2, h.Shop.SpinCount);
            Assert.IsFalse(h.Shop.FreeSpin(100));
            Assert.IsTrue(h.Shop.FreeSpin(101));
            var again = GameSave.Load(save, ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(again.Shop.TrySpin(again, 100, out int a2, out err), err);
            Assert.AreEqual(a, a2, "yeniden yüklemek ödülü değiştirmez");
        }

        [Test]
        public void Wheel_BoardsDiffer_NoDuplicates_NoTopBoost_OddsMatch_DiamondsBelowCost()
        {
            int changed = 0;
            var seen = new int[DiamondShop.WheelTiers.Length];
            long won = 0;
            var rich = GameState.NewGame(); for (int l = 1; l < 30; l++) rich.TotalXp += ProgressionRules.XpToNextLevel(l);
            rich.RecomputeCapacity(); var shop = rich.Shop; shop.Diamonds = 1000000; var low = DiamondShop.WheelBoard(3, 1);
            foreach (var p in low) Assert.IsFalse(p.Kind == WheelKind.Resource && p.Value >= 100, "kilitli kaynak çarkta çıkmaz");
            var weights = DiamondShop.TierWeights(DiamondShop.MaxWheelLevel); int research = 0, resource = 0;
            for (int k = 0; k < 4000; k++)
            {
                var board = DiamondShop.WheelBoard(k); var next = DiamondShop.WheelBoard(k + 1);
                bool diff = false; var names = new HashSet<string>();
                for (int i = 0; i < board.Length; i++)
                {
                    Assert.IsTrue(names.Add(DiamondShop.PrizeName(board[i])), "aynı ödül iki dilimde");
                    if (board[i].Kind == WheelKind.ResearchSpeed) research++; if (board[i].Kind == WheelKind.Resource) resource++;
                    if (board[i].Kind == WheelKind.Boost) Assert.Less(DiamondShop.BoostPct[board[i].Value % 4], 100);
                    if (DiamondShop.PrizeName(board[i]) != DiamondShop.PrizeName(next[i])) diff = true;
                }
                if (diff) changed++;
                shop.LastSpinDay = 5;
                Assert.IsTrue(shop.TrySpin(rich, 5, out int s, out var err), err);
                seen[s]++;
                if (board[s].Kind == WheelKind.Diamonds) won += board[s].Value;
            }
            Assert.GreaterOrEqual(changed, 3990, "her çevirmede yenilenir");
            for (int i = 0; i < seen.Length; i++) Assert.AreEqual(weights[DiamondShop.WheelTiers[i]] * 40, seen[i], 130, "dilim " + i);
            Assert.Less(won, 4000L * DiamondShop.SpinCost * 7 / 10, "çark elmas basmaz");
            Assert.Greater(research, 1000); Assert.Greater(resource, 1000); Assert.Greater(rich.Wallet.Get(ResourceType.Wood), rich.CapacityOf(ResourceType.Wood), "kaynak ödülü dolu depoda boşa gitmez");
        }

        [Test]
        public void UpgradeJob_KeepsTotalForProgress_AfterSpeedUpAndReload()
        {
            // approved #127
            var g = GameState.NewGame();
            GridPos bp = default; foreach (var kv in g.Buildings) { bp = kv.Key; break; }
            var j = new UpgradeJob { Kind = JobKind.Building, Pos = bp, TargetLevel = 2, RemainingSeconds = 1000 };
            Assert.IsNull(g.JobAt(bp));
            g.Jobs.Add(j);
            Assert.AreSame(j, g.JobAt(bp));
            Assert.IsTrue(g.IsRunning(j));
            g.Shop.Speed[2] = 1;
            Assert.IsTrue(g.Shop.TryUseSpeed(g, 2, j, out var err), err);
            Assert.AreEqual(700, j.RemainingSeconds);
            Assert.AreEqual(1000, j.TotalSeconds);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(700, h.JobAt(bp).RemainingSeconds);
            Assert.AreEqual(1000, h.JobAt(bp).TotalSeconds);
            // eski kayıt: toplam süre yok → kalan süre toplam sayılır
            var old = GameSave.Load(GameSave.Save(g, 1).Replace(" 700 0 1000", " 700 0"), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(700, old.JobAt(bp).RemainingSeconds);
            Assert.AreEqual(700, old.JobAt(bp).TotalSeconds);
            while (g.Jobs.Count <= g.Builders) g.Jobs.Add(new UpgradeJob { Kind = JobKind.Soldier, RemainingSeconds = 5 });
            Assert.IsFalse(g.IsRunning(g.Jobs[g.Jobs.Count - 1]), "sırada");
        }

        [Test]
        public void DiamondShop_BulkSpeedBuy_AllOrNothing()
        {
            // approved #129
            var g = GameState.NewGame();
            g.Shop.Diamonds = 100;
            Assert.IsTrue(g.Shop.TryBuySpeed(2, out var err, 10), err); // 10 x 5 dk
            Assert.AreEqual(10, g.Shop.Speed[2]);
            Assert.AreEqual(100 - 10 * DiamondShop.SpeedCosts[2], g.Shop.Diamonds);
            int d = g.Shop.Diamonds;
            Assert.IsFalse(g.Shop.TryBuySpeed(2, out _, 25), "elmas yetmez");
            Assert.IsFalse(g.Shop.TryBuySpeed(2, out _, 0));
            Assert.IsFalse(g.Shop.TryBuySpeed(2, out _, -5), "eksi adet elmas vermez");
            Assert.AreEqual(d, g.Shop.Diamonds);
            Assert.AreEqual(10, g.Shop.Speed[2]);
            g.Shop.Diamonds = int.MaxValue;
            Assert.IsFalse(g.Shop.TryBuySpeed(7, out _, int.MaxValue), "taşma yok");
            g.Shop.Speed[0] = DiamondShop.MaxCount - 3;
            Assert.IsFalse(g.Shop.TryBuySpeed(0, out _, 5), "çanta sınırı");
            Assert.AreEqual(DiamondShop.MaxCount - 3, g.Shop.Speed[0]);
        }

        [Test]
        public void GuestAccount_NameRules_AndSaves()
        {
            // approved #130
            var g = GameState.NewGame();
            foreach (var bad in new[] { null, "", "ab", "   ab   ", "çok uzun bir oyuncu adı", "a  b c", "ad\nxp 999999", "ad;sil", "<b>ad</b>" })
                Assert.IsFalse(g.TrySetPlayerName(bad, out _), bad);
            Assert.AreEqual("Köy Reisi", g.PlayerName);
            foreach (var rude in new[] { "Orospu", "0r0spu 5", "S i k t i r", "Admin", "FUCK you", "Amk" }) Assert.IsFalse(g.TrySetPlayerName(rude, out _), rude);
            foreach (var fine in new[] { "Klasik", "Nazım", "Badminton", "Pınar", "I am King", "Köy Reisi", "İbrahim", "Göktürk" }) Assert.IsTrue(g.TrySetPlayerName(fine, out var e2), fine + e2);
            Assert.IsTrue(g.TrySetPlayerName("  Şahin Göz 7 ", out var err), err);
            g.PlayerId = "0123456789abcdef";
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual("Şahin Göz 7", h.PlayerName);
            Assert.AreEqual("0123456789abcdef", h.PlayerId);
            Assert.AreEqual(g.TotalXp, h.TotalXp);
        }

        private static string LangFile(string code) => File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Resources", "Lang", code + ".txt"));
        private static Translator English() => new Translator(LangFile("en"));

        [Test]
        public void GermanFrench_SameKeysAsEnglish_AndComposedTexts()
        {
            // approved #132: her dil İngilizceyle aynı anahtarlara sahip
            HashSet<string> Keys(string code)
            {
                var set = new HashSet<string>();
                foreach (var l in LangFile(code).Split('\n')) { int i = l.IndexOf("::", System.StringComparison.Ordinal); if (i > 0 && l[0] != '#') set.Add(l.Substring(0, i)); }
                return set;
            }
            var en = Keys("en");
            Assert.IsTrue(en.SetEquals(Keys("de")), "de");
            foreach (var c in new[] { "fr", "es", "ru", "uk", "ar", "zh", "ja" }) Assert.IsTrue(en.SetEquals(Keys(c)), c);
            var de = new Translator(LangFile("de")); var fr = new Translator(LangFile("fr"));
            Assert.AreEqual("<size=14>Kavallerie St. 5</size>", de.T("<size=14>Atlı Kılıçlı Sv 5</size>"));
            Assert.AreEqual("Sieg III: Gewinne 10 Kämpfe", de.T("Zafer III: 10 savaş kazan"));
            Assert.AreEqual("24 Std. Produktion +100%", de.T("24 saat üretim +%100"));
            Assert.AreEqual("Cavalier Niv. 5", fr.T("Atlı Kılıçlı Sv 5"));
            Assert.AreEqual("Pas assez de bois: 3200 / 4050", fr.T("Yetersiz Odun: 3200 / 4050"));
            var ru = new Translator(LangFile("ru")); var uk = new Translator(LangFile("uk")); var es = new Translator(LangFile("es")); var ar = new Translator(LangFile("ar"));
            Assert.AreEqual("3 алмаза", ru.T("3 elmas")); Assert.AreEqual("12 алмазов", ru.T("12 elmas")); Assert.AreEqual("22 діаманти", uk.T("22 elmas"));
            Assert.AreEqual("Вы пожертвовали 100 камня", ru.T("Sen 100 " + GameState.ResLow(ResourceType.Stone) + " bağışladın"));
            Assert.AreEqual("Дорога «Камень» открывается на ур. 5", ru.T("Taş yol Sv 5'te açılır"));
            Assert.AreEqual("Не хватает дерева: 3200 / 4050", ru.T("Yetersiz Odun: 3200 / 4050"));
            Assert.AreEqual("Вершник Рів. 5", uk.T("Atlı Kılıçlı Sv 5"));
            Assert.AreEqual("Victoria III: Gana 10 batallas", es.T("Zafer III: 10 savaş kazan"));
            var zh = new Translator(LangFile("zh")); var ja = new Translator(LangFile("ja"));
            Assert.AreEqual("骑兵 等级 5", zh.T("Atlı Kılıçlı Sv 5"));
            Assert.AreEqual("木材不足: 3200 / 4050", zh.T("Yetersiz Odun: 3200 / 4050"));
            Assert.AreEqual("騎兵 Lv 5", ja.T("Atlı Kılıçlı Sv 5"));
            Assert.AreEqual("勝利 III: 10回勝利する", ja.T("Zafer III: 10 savaş kazan"));
            foreach (var r in ResearchCatalog.All) foreach (var t in new[] { de, fr, es, ru, uk, ar, zh, ja })
                foreach (char c in t.T(r.Name)) Assert.IsFalse("ğışĞİŞ".IndexOf(c) >= 0, r.Name + " -> " + t.T(r.Name));
        }

        [Test]
        public void Determinism_SameAsServer()
        {
            // Aşama 7: Server/GameServer.Tests/DeterminismTests.Expected ile aynı sayı (Unity Mono = .NET sunucu)
            Assert.AreEqual(-3449857159022255114L, DeterminismProbe.Run());
        }

        [Test]
        public void NewTexts_TranslatedInEveryLanguage()
        {
            // approved #136-138 metinleri: tekrar, özet, giriş ödülü
            var texts = new[] { "TEKRAR: savaş baştan oynatılıyor, sonuç sayılmaz", "Tekrar İzle", "Köye Dön", "Yeni Saldırı", "Bitir",
                "En çok hasar: Büyücü (%40)", "Günlük giriş ödülü: 3. gün", "<size=12><color=#8fe07a><b>ALINDI</b></color></size>",
                "<size=13><b>AL</b></size>",
                "(Sv 5)  |  12 sn / 180  |  Hasar %40 (zafer %75)  |  Sahada 8", "<size=12><b>REHBER 3/6</b></size>", "<size=11>Rehberi geç</size>",
                "Alttaki REHBER seni adım adım yönlendirir: parlayan düğmeye bas. İstersen rehberi geçebilirsin." };
            var tg = GameState.NewGame(); var tl = new List<string>(texts);
            for (int i = 0; i < Tutorial.Done; i++) { tg.TutorialStep = i; tl.Add(Tutorial.Text(tg)); }
            foreach (var q in QuestCatalog.All) tl.Add(q.Name);
            foreach (var d in Live.Achievements) { tl.Add(d.Name); tl.Add(d.Text); }
            foreach (var r in Live.Regions) { tl.Add(r.Name); tl.Add(r.Story); }
            foreach (var x in Live.Secrets) { tl.Add(x.Name); tl.Add(x.Hint); tl.Add(x.Effect); }
            foreach (var b in BossSiege.All) { tl.Add(b.Story); tl.Add(b.Power); }
            foreach (var l in Campaign.Levels) { tl.Add(l.Name); tl.Add(l.Lesson); }
            tl.AddRange(Guild.HeroNames); tl.AddRange(Guild.HeroTexts); tl.AddRange(Live.PlaceNames); tl.AddRange(Live.PlaceRules);
            tl.AddRange(new[] { "Acemi", "Eğitimli", "Uzman", "Zırhlı", "Usta", "Kahraman", "Efsane", "GİT", "yeşil = Sv 7" });
            texts = tl.ToArray();
            foreach (var c in new[] { "en", "de", "fr", "es", "ru", "uk", "ar", "zh", "ja" })
            {
                var t = new Translator(LangFile(c));
                foreach (var s in texts) foreach (char ch in t.T(s)) Assert.IsFalse("ğışĞİŞ".IndexOf(ch) >= 0, c + ": " + s + " -> " + t.T(s));
            }
        }

        [Test]
        public void ArabicText_ShapesAndOrders()
        {
            // approved #133: سلام → sağdan sola, birleşik biçimler (seen baş, lam-elif, meem yalın)
            Assert.AreEqual("\uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام"));
            // sayı soldan sağa kalır, kelimenin soluna geçer
            Assert.AreEqual("30 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 30"));
            Assert.AreEqual("12/30 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 12/30"));
            Assert.AreEqual("+25% \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام +25%"));
            Assert.AreEqual("(5) \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام (5)"));
            // ayrı sayılar sağdan sola sıralanır ("Sv 2 | 5 sn" ters okunmasın); kesir ve saat bütün kalır, ok yönü döner
            Assert.AreEqual("5 | 2 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 2 | 5"));
            Assert.AreEqual("23% :2 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 2: 23%"));
            Assert.AreEqual("48 / 200 XP   2 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 2   48 / 200 XP"));
            Assert.AreEqual("1:30 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 1:30"));
            Assert.AreEqual("2 \uFEE1\uFEFC\uFEB3 ← 1 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 1 → سلام 2"));
            Assert.AreEqual("147 → 188 \uFEE1\uFEFC\uFEB3", RtlText.Visual("سلام 147 → 188"));
            // etiketler dengeli kalır
            Assert.AreEqual("<b>5</b><size=14> \uFEE1\uFEFC\uFEB3</size>".Length, RtlText.Visual("<size=14>سلام </size><b>5</b>").Length);
            Assert.AreEqual("abc <b>12</b>", RtlText.Visual("abc <b>12</b>"));
            // satır bölme: ilk kelimeler üstte
            Assert.AreEqual("\uFEE1\uFEFC\uFEB3\n1 \uFEE1\uFEFC\uFEB3", RtlText.Wrap("سلام سلام 1", l => l.Length <= 6));
            Assert.AreEqual("", RtlText.Visual(""));
            Assert.IsNull(RtlText.Visual(null));
        }

        [Test]
        public void LevelSuffix_FollowsTurkishPronunciation()
        {
            var want = new[] { "1'de", "3'te", "6'da", "7'de", "9'da", "10'da", "19'da", "20'de", "24'te", "26'da", "30'da", "40'ta", "100'de" };
            foreach (var w in want) Assert.AreEqual(w, GameCore.Progression.ProgressionRules.At(int.Parse(w.Split('\'')[0])));
        }

        [Test]
        public void English_ComposedTexts()
        {
            // approved #131: parçalardan birleşen metinler
            var t = English();
            Assert.AreEqual("<size=14>Cavalry Lv 5</size>", t.T("<size=14>Atlı Kılıçlı Sv 5</size>"));
            Assert.AreEqual("Not enough wood: 3200 / 4050", t.T("Yetersiz Odun: 3200 / 4050"));
            Assert.AreEqual("Not enough storage: 4050 wood needed but you can hold only 4000. Upgrade Lumber Depot first.", t.T("Depo yetersiz: 4050 odun gerekli ama depon en çok 4000 alır. Önce Kereste Deposu yükselt."));
            Assert.AreEqual("Not enough storage: 4050 wood needed but you can hold only 4000. Lumber Depot is maxed: research storage or level up.", t.T("Depo yetersiz: 4050 odun gerekli ama depon en çok 4000 alır. Kereste Deposu en üst seviyede: depo araştırması yap ya da seviye atla."));
            Assert.AreEqual("Archer unlocks at Lv 7", t.T("Okçu Sv 7'de açılır"));
            Assert.AreEqual("Stores: Wood", t.T("Odun saklar"));
            Assert.AreEqual("1 soldier trained", t.T("1 asker eğitildi"));
            Assert.AreEqual("12 soldiers trained", t.T("12 asker eğitildi"));
            Assert.AreEqual("up to Lv 14  ", t.T("en çok Sv 14  "));
            Assert.AreEqual("(9 in training)", t.T("(9 yer eğitimde)"));
            Assert.AreEqual("Win 1 battle", t.T("1 savaş kazan"));
            Assert.AreEqual("Collected: +120 wood  (depot full, 50 left in the buildings)", t.T("Toplandı: +120 odun  (depo doldu, 50 binada kaldı)"));
            Assert.AreEqual("Blast trap unlocks at Lv 15: Explodes once: heavy damage around", t.T("Patlayıcı tuzağı Sv 15'te açılır: Bir kez patlar: çevresindeki askerlere büyük hasar"));
            Assert.AreEqual("My Village Defense invite code: ABC123", t.T("Köy Savunması davet kodum: ABC123"));
            Assert.AreEqual("This region needs Lv 8", t.T("Bu bölge Sv 8'de açılır"));
            Assert.AreEqual("Nothing to collect", t.T("Toplanacak kaynak yok"));
            Assert.AreEqual("North Wind is full", t.T("Kuzey Rüzgarı dolu")); Assert.AreEqual("Storage full", t.T("Depo dolu"));
            Assert.AreEqual("Win 25 battles", t.T("25 savaş kazan"));
            Assert.AreEqual("+1 Tower slot", t.T("+1 Kule hakkı"));
            Assert.AreEqual("+2 trap slots", t.T("+2 tuzak hakkı"));
            Assert.AreEqual("Blast trap", t.T("Patlayıcı tuzak"));
            Assert.AreEqual("3 min building scroll", t.T("3 dk yapı parşömeni"));
            Assert.AreEqual("North Wind guild founded", t.T("Kuzey Rüzgarı loncası kuruldu"));
            Assert.AreEqual("Win 12 battles this week", t.T("Bu hafta 12 savaş kazan")); // tam cümle kalıptan önce gelir
            Assert.AreEqual("Raids start at Lv 5", t.T("Baskınlar Sv5'te başlar"));
            Assert.AreEqual("(unlocks at Lv 21 for you; free in the test)", t.T("(senin için Sv 21'de açılır; testte serbest)"));
            Assert.AreEqual("24 h production +100%  x2   USE", t.T("24 saat üretim +%100  x2   KULLAN"));
            Assert.AreEqual("10 min speed-up", t.T("10 dk süre kısaltma"));
            Assert.AreEqual("2h 5m", t.T("2 sa 5 dk"));
            Assert.AreEqual("Victory III: Win 10 battles", t.T("Zafer III: 10 savaş kazan"));
            Assert.AreEqual("Roads are not connected: 3 pieces do not reach the entrance", t.T("Yollar birbirine bağlı değil: 3 yol parçası girişe ulaşmıyor"));
            Assert.AreEqual("Academy: research Fire in the Element tree (Academy Lv4)", t.T("Akademi: Element ağacında Ateş araştırması gerekli (Akademi Sv4)"));
            Assert.AreEqual("Unplaced in the inventory: Archer Tower", t.T("Envanterde yerleştirilmemiş Okçu Kulesi var"));
            Assert.AreEqual("Welcome back! Away for 2m 5s\n• Lumber Depot Lv 2", t.T("Hoş geldin! 2 dk 5 sn yoktun.\n• Kereste Deposu Sv 2"));
            Assert.AreEqual("Shortened by 5 min", t.T("5 dk kısaltıldı"));
            Assert.AreEqual("Şahin Göz", t.T("Şahin Göz"), "oyuncu adı");
            Assert.AreEqual("Okulcan Devran", t.T("Okulcan Devran"), "kelime parçası çevrilmez");
            Assert.AreEqual("", t.T(""));
            Assert.IsNull(t.T(null));
        }

        [Test]
        public void English_CoversAllContentNames()
        {
            var t = English();
            var all = new List<string>();
            foreach (var r in ResearchCatalog.All) all.Add(r.Name);
            foreach (var q in QuestCatalog.All) all.Add(q.Name);
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) all.Add(ContentCatalog.Soldier((SoldierType)i).Name);
            for (int i = 1; i <= TrapCatalog.Count; i++) { all.Add(TrapCatalog.Get((TrapType)i).Name); all.Add(TrapCatalog.Get((TrapType)i).Desc); }
            foreach (BuildingType b in System.Enum.GetValues(typeof(BuildingType))) all.Add(ContentCatalog.Building(b).Name);
            for (int e = 0; e < 8; e++) { all.Add(ContentCatalog.ElementName((TowerElement)e)); all.Add(ContentCatalog.ElementEffect((TowerElement)e)); }
            for (int k = 0; k < 40; k++) foreach (var p in DiamondShop.WheelBoard(k)) all.Add(DiamondShop.PrizeName(p));
            foreach (var n in DiamondShop.TierNames) all.Add(n);
            foreach (var s in all)
            {
                string en = t.T(s);
                foreach (char c in en) Assert.IsFalse("çğıöşüÇĞİÖŞÜâî".IndexOf(c) >= 0, s + " -> " + en);
                if (s != "Goblin" && s.IndexOf("Element", System.StringComparison.Ordinal) < 0) Assert.AreNotEqual(s, en, "çevrilmedi");
            }
        }

        [Test]
        public void DevTools_RaiseLevels_AndFinishWork()
        {
            // Ayarlar > Hızlı geliştirme (01.12.2026): araştırma, yapı, kule, asker seviyeleri, süren işler
            var g = GameState.NewGame();
            g.AddXp(200000);
            int roads = g.Layout.RoadLimit;
            Assert.Greater(g.DevFinishResearch(), 100);
            Assert.Greater(g.Layout.RoadLimit, roads, "yol hakkı araştırmaları eklenir");
            Assert.AreEqual(0, g.DevResearchStep(), "hepsi bitti");
            g.DevBuildingsUp(true);
            foreach (var b in g.Buildings.Values) Assert.AreEqual(GameRules.MaxStructureLevel(g.Level), b.Level);
            g.AddTowerDirect(new GameCore.Grid.GridPos(6, 5), TowerType.Archer, 1);
            g.DevTowersUp(false);
            var t = g.Towers[new GameCore.Grid.GridPos(6, 5)];
            Assert.AreEqual(2, t.Level); Assert.AreEqual(1, t.BranchA); Assert.AreEqual(1, t.BranchC);
            g.DevSoldiersMax();
            Assert.AreEqual(GameRules.MaxStructureLevel(g.Level), g.SoldierLevel(SoldierType.Archer));
            g.DevFillStorage();
            Assert.AreEqual(g.CapacityOf(ResourceType.Wood), g.Wallet.Get(ResourceType.Wood));
            string err;
            Assert.IsTrue(g.TryStartTowerUpgrade(new GameCore.Grid.GridPos(6, 5), 0, out err), err);
            g.DevFinishAll(0);
            Assert.AreEqual(0, g.Jobs.Count, "süren iş kalmaz");
            Assert.AreEqual(3, t.Level);
        }

        [Test]
        public void CostProblem_SaysStorageTooSmall_OrMissingResource()
        {
            // 01.12.2026: Akademi Sv5 4050 odun istiyordu, depo 4000 alıyordu ve hiçbir açıklama yoktu
            var g = GameState.NewGame();
            int cap = g.CapacityOf(ResourceType.Wood);
            g.Wallet.SetAmount(ResourceType.Wood, cap);
            StringAssert.Contains("Depo yetersiz", g.CostProblem(new ResourceCost(cap + 50)));
            StringAssert.Contains("Kereste Deposu", g.CostProblem(new ResourceCost(cap + 50)));
            g.Wallet.SetAmount(ResourceType.Wood, 10);
            StringAssert.Contains("Yetersiz Odun: 10 / " + (cap - 1), g.CostProblem(new ResourceCost(cap - 1)));
            g.Wallet.SetAmount(ResourceType.Wood, cap);
            Assert.IsNull(g.CostProblem(new ResourceCost(cap - 1)));
            // depo en üst seviyedeyse "yükselt" demez (12.12.2026)
            foreach (var b in g.Buildings.Values) if (b.Type == BuildingType.LumberDepot) b.Level = GameRules.MaxStructureLevel(g.Level);
            if (g.CountBuildings(BuildingType.LumberDepot) == 0) g.AddBuildingDirect(new GridPos(6, 3), BuildingType.LumberDepot, GameRules.MaxStructureLevel(g.Level));
            cap = g.CapacityOf(ResourceType.Wood);
            g.Wallet.SetAmount(ResourceType.Wood, cap);
            StringAssert.Contains("Kereste Deposu en üst seviyede", g.CostProblem(new ResourceCost(cap + 50)));
        }

        [Test]
        public void OldV2Save_ResearchMovesToNewPlaces()
        {
            // 30.11.2026 ağaç düzeni: eski kimlikler ada göre yeni yerlerine taşınır; eski bölge araştırması hem üretim yeri hem depo hakkı verir
            var g = GameState.NewGame();
            string text = GameSave.Save(g, 1).Replace("rv " + GameSave.ResearchCatalogVersion, "rv 2") + "rdone 2-04-2\nrdone 0-08-2\nrdone 6-22-2\nrdone 4-03-2\n";
            var h = GameSave.Load(text, ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(h.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, (int)SoldierType.Shieldbearer).Id), "eski Kalkanlı");
            Assert.IsFalse(h.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.SoldierUnlock, (int)SoldierType.Assassin).Id), "Suikastçı yeni yerinde (eski Kalkanlı kimliği) yapılmış sayılmaz");
            Assert.IsTrue(h.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.WoodSlot, 1).Id));
            Assert.IsTrue(h.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.WoodDepotSlot, 1).Id));
            Assert.IsTrue(h.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Ballista).Id), "Balista Bilim'e taşındı");
            Assert.AreEqual(ResearchTree.Science, ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Ballista).Tree);
            Assert.AreEqual(2, h.MaxVillagerHouses, "eski Köylü Evi II");
        }

        [Test]
        public void Research_RequiresPreviousInSameColumn()
        {
            var g = GameState.NewGame();
            g.TotalXp = 100000; // Sv30
            g.AddBuildingDirect(P(2, 2), BuildingType.University, 30);
            g.Wallet.SetCapacity(ResourceType.Wood, 100000000);
            foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType))) { g.Wallet.SetCapacity(t, 100000000); g.Wallet.SetAmount(t, 50000000); }
            var l2 = ResearchCatalog.Find(ResearchTree.Economy, 2, 1);
            Assert.IsNotNull(g.Research.LockReason(l2, g.Level, g.UniversityLevel));
            string err;
            Assert.IsTrue(g.TryResearch(ResearchCatalog.MakeId(0, 1, 1), out err), err);
            g.Advance(100000, 1);
            Assert.IsTrue(g.Research.IsDone(ResearchCatalog.MakeId(0, 1, 1)));
            Assert.IsNull(g.Research.LockReason(l2, g.Level, g.UniversityLevel));
        }

        [Test]
        public void Research_NeedsUniversityLevel()
        {
            var g = GameState.NewGame();
            g.TotalXp = 100000;
            g.AddBuildingDirect(P(2, 2), BuildingType.University, 1);
            var d5 = ResearchCatalog.Find(ResearchTree.Economy, 5, 1);
            StringAssert.Contains("Akademi", g.Research.LockReason(d5, g.Level, g.UniversityLevel));
        }

        [Test]
        public void Research_ScienceCapsHold()
        {
            var r = new ResearchState();
            foreach (var d in ResearchCatalog.All) if (d.Tree == ResearchTree.Science) r.ForceComplete(d.Id);
            Assert.AreEqual(300, r.Total(ResearchStat.ResearchTime));
            Assert.AreEqual(200, r.Total(ResearchStat.ResearchCost));
            Assert.AreEqual(2, r.Slots);
        }

        // ---------- Görev ----------
        [Test]
        public void Quests_ChainProgressAndClaim()
        {
            var q = new QuestState();
            q.Report(QuestEvent.BattleWon, 1, 1);
            string err; QuestDef def;
            Assert.IsTrue(q.TryClaim("m_BattleWon_1", 1, out def, out err), err);
            Assert.IsFalse(q.TryClaim("m_BattleWon_1", 1, out def, out err));
            q.Report(QuestEvent.BattleWon, 2, 1);
            Assert.AreEqual(2, q.ProgressOf("m_BattleWon_2"));
            Assert.IsFalse(q.TryClaim("m_BattleWon_2", 1, out def, out err)); // hedef 3
            q.Report(QuestEvent.BattleWon, 1, 1);
            Assert.IsTrue(q.TryClaim("m_BattleWon_2", 1, out def, out err), err);
        }

        [Test]
        public void Quests_DailyDeterministicAndRolls()
        {
            var a = new QuestState(); var b = new QuestState();
            a.RollDaily(5, 10); b.RollDaily(5, 10);
            Assert.AreEqual(QuestState.DailyCount, a.DailyIds.Count);
            CollectionAssert.AreEqual(a.DailyIds, b.DailyIds);
            Assert.IsFalse(a.RollDaily(5, 10));
            Assert.IsTrue(a.RollDaily(6, 10));
        }

        // ---------- Oyun durumu ----------
        [Test]
        public void NewGame_IsValidVillage()
        {
            var g = GameState.NewGame();
            string err;
            Assert.IsTrue(g.VillageValid(out err), err);
            Assert.AreEqual(1, g.Level);
        }

        [Test]
        public void Advance_ProducesWood_RespectsCapacity()
        {
            var g = GameState.NewGame();
            int before = g.Wallet.Get(ResourceType.Wood);
            g.Advance(3600, 0);
            Assert.IsTrue(g.TryCollect(out _, out _)); // üretim binada birikir, toplanınca depoya (#155)
            Assert.Greater(g.Wallet.Get(ResourceType.Wood), before);
            g.Advance(24 * 3600, 0);
            g.TryCollect(out _, out _);
            Assert.LessOrEqual(g.Wallet.Get(ResourceType.Wood), g.CapacityOf(ResourceType.Wood));
        }

        [Test]
        public void AddXp_LevelUp_RaisesRoadLimitAndRewards()
        {
            var g = GameState.NewGame();
            int need = ProgressionRules.XpToNextLevel(1);
            var ups = g.AddXp(need);
            Assert.AreEqual(1, ups.Count);
            Assert.AreEqual(2, g.Level);
            Assert.AreEqual(RoadRules.RoadLimitForLevel(2), g.Layout.RoadLimit);
            Assert.Greater(ups[0].Reward.Wood, 0);
        }

        [Test]
        public void PlaceTower_ChargesAndRespectsUnlock()
        {
            var g = GameState.NewGame();
            string err;
            Assert.IsFalse(g.TryPlaceTower(P(4, 5), TowerType.Archer, out err)); // Sv2'de açılır
            g.AddXp(ProgressionRules.XpToNextLevel(1));
            int wood = g.Wallet.Get(ResourceType.Wood);
            Assert.IsTrue(g.TryPlaceTower(P(4, 5), TowerType.Archer, out err), err);
            Assert.Less(g.Wallet.Get(ResourceType.Wood), wood);
        }

        [Test]
        public void Upgrade_NeedsLevelAndBuilder_ThenCompletes()
        {
            var g = GameState.NewGame();
            string err;
            var pos = P(4, 3); // Orman Sv1
            Assert.IsFalse(g.TryStartUpgrade(JobKind.Building, pos, SoldierType.Swordsman, out err)); // oyuncu Sv2 gerekli
            g.AddXp(ProgressionRules.XpToNextLevel(1));
            g.Wallet.SetAmount(ResourceType.Wood, 100000);
            Assert.IsTrue(g.TryStartUpgrade(JobKind.Building, pos, SoldierType.Swordsman, out err), err);
            Assert.IsFalse(g.TryStartUpgrade(JobKind.Building, pos, SoldierType.Swordsman, out err)); // zaten sürüyor
            g.Advance(10000, 0);
            Assert.AreEqual(2, g.Buildings[pos].Level);
        }

        [Test]
        public void Train_NeedsBarracksAndCapacity()
        {
            var g = GameState.NewGame();
            g.TotalXp = 3000;
            string err;
            Assert.IsFalse(g.TryTrain(SoldierType.Swordsman, out err)); // kışla yok
            g.AddBuildingDirect(P(6, 6), BuildingType.Barracks, 1);
            g.Wallet.SetAmount(ResourceType.Wood, 100000);
            for (int i = 0; i < g.ArmyCapacity; i++) Assert.IsTrue(g.TryTrain(SoldierType.Swordsman, out err), err);
            Assert.IsFalse(g.TryTrain(SoldierType.Swordsman, out err));
        }

        // ---------- Hedef üretici ----------
        [Test]
        public void TargetGenerator_AllLevelsProduceValidVillages()
        {
            for (int lvl = 1; lvl <= 30; lvl++)
                for (int diff = 0; diff < 3; diff++)
                    for (int seed = 0; seed < 4; seed++)
                    {
                        var t = TargetGenerator.Generate(lvl, diff, seed);
                        string err;
                        Assert.IsTrue(t.Defense.Layout.Validate(out err), "Sv" + lvl + " zorluk" + diff + " tohum" + seed + ": " + err);
                        Assert.GreaterOrEqual(t.Defense.Towers.Count, 1);
                    }
        }

        [Test]
        public void TargetGenerator_IsDeterministic()
        {
            var a = TargetGenerator.Generate(12, 1, 3);
            var b = TargetGenerator.Generate(12, 1, 3);
            Assert.AreEqual(a.Name, b.Name);
            Assert.AreEqual(a.Defense.Towers.Count, b.Defense.Towers.Count);
            CollectionAssert.AreEqual(a.Defense.Layout.CellsOf(CellKind.Road), b.Defense.Layout.CellsOf(CellKind.Road));
        }

        // ---------- Kayıt ----------
        [Test]
        public void SaveLoad_RoundTrips()
        {
            var g = GameState.NewGame();
            g.TotalXp = 2500;
            g.AddBuildingDirect(P(6, 6), BuildingType.Barracks, 2);
            g.AddTowerDirect(P(4, 5), TowerType.Archer, 3);
            g.Towers[P(4, 5)].BranchC = 2; // menzil dalı kayda girer (approved #103)
            g.Traps[P(5, 4)] = TrapType.Spikes;
            g.Inventory.Add(SoldierType.Archer, 7);
            g.SoldierLevels[SoldierType.Archer] = 2;
            g.Quests.RollDaily(3, g.Level);
            g.Quests.Report(QuestEvent.BattleWon, 1, g.Level);
            g.Research.ForceComplete("0-01-1");
            g.Research.ForceActive("1-01-1", 500);
            string a = GameSave.Save(g, 1234);
            long ts;
            var h = GameSave.Load(a, ResourceConfig.CreateDefault(), out ts);
            Assert.IsNotNull(h);
            Assert.AreEqual(1234, ts);
            Assert.AreEqual(a, GameSave.Save(h, 1234));
            Assert.AreEqual(2, h.Towers[P(4, 5)].BranchC);
        }

        [Test]
        public void Campaign_EveryLevel_IsWonBySimpleSendAll()
        {
            // eğitim bölümü kazanılabilir olmalı: botun "hepsini gönder" yerleşimiyle bile zafer
            var cfg = ResourceConfig.CreateDefault();
            var sb = new StringBuilder();
            bool allWon = true;
            for (int i = 0; i < Campaign.Count; i++)
            {
                var lv = Campaign.Levels[i];
                var levels = new Dictionary<SoldierType, int>();
                for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++) levels[(SoldierType)k] = lv.SoldierLevel;
                var t = Campaign.Target(i);
                var sim = new BattleSim(t.Defense, new Dictionary<SoldierType, int>(lv.Army), levels, 9100 + i);
                // istemcideki "Hepsini Gönder" ile aynı yerleşim: girişlere sırayla, tüm türler
                var lay = t.Defense.Layout; var xs = new List<int>();
                for (int x = 0; x < lay.Size; x++) if (lay.IsEntrance(new GridPos(x, 0))) xs.Add(x);
                if (xs.Count == 0) xs.Add(lay.Size / 2);
                int n = 0;
                for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++)
                    while (sim.StockOf((SoldierType)k) > 0 && sim.Deploy((SoldierType)k, xs[n % xs.Count], 1 + (n / xs.Count) % 2, out _)) n++;
                int guard = BattleSim.TimeLimitTicks + 5;
                while (!sim.Finished && guard-- > 0) sim.Step();
                var res = sim.Result(t.Pool, cfg, t.Level);
                sb.Append(i + 1).Append(": %").Append(res.OverallDamagePct).Append(res.Victory ? " zafer " : " YENİLGİ ").Append(res.Stars).Append("*\n");
                allWon &= res.Victory;
            }
            TestContext.WriteLine(sb.ToString());
            Assert.IsTrue(allWon, sb.ToString());
        }

        [Test]
        public void Campaign_UnlocksInOrder_RewardsFirstClearOnce_AndSaves()
        {
            // approved #105: bölümler sırayla açılır; ilk zafer ödüllü, tekrar ödül yok; yıldızlar ve kupa kayda girer
            var g = GameState.NewGame();
            Assert.IsTrue(g.CampaignUnlocked(0));
            Assert.IsFalse(g.CampaignUnlocked(1));
            long xp0 = g.TotalXp;
            var win = new BattleResult { Victory = true, Stars = 2 };
            g.FinishCampaign(0, win, out bool first);
            Assert.IsTrue(first);
            Assert.AreEqual(2, g.CampaignStars[0]);
            Assert.Greater(g.TotalXp, xp0);
            Assert.IsTrue(g.CampaignUnlocked(1));
            long xp1 = g.TotalXp;
            g.FinishCampaign(0, new BattleResult { Victory = true, Stars = 3 }, out first);
            Assert.IsFalse(first);
            Assert.AreEqual(3, g.CampaignStars[0]);
            Assert.AreEqual(xp1, g.TotalXp);
            g.Trophies = 57;
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(3, h.CampaignStars[0]);
            Assert.AreEqual(57, h.Trophies);
            for (int i = 0; i < Campaign.Count; i++) Assert.IsNotNull(Campaign.Target(i).Defense);
        }

        [Test]
        public void RangeBranch_And_VillagerHouseBuildSpeed()
        {
            // approved #107, #180: tek yükseltmede menzil +%3/yükseltme (en çok +%45); köylü evi her seviye +%1,5 inşaat hızı (en çok +%50)
            var spec = new TowerSpec(TowerType.Archer, 5, 0) { BranchC = 4 };
            Assert.AreEqual(112, spec.RangePct); // yükseltme başına +%3, en çok +%45 (13.12.2026, #180)
            spec.BranchC = 40;
            Assert.AreEqual(145, spec.RangePct);
            var g = GameState.NewGame();
            Assert.AreEqual(0, g.BuildSpeedPermille);
            int before = g.WithBuildSpeed(1000);
            foreach (var kv in g.Buildings) if (kv.Value.Type == BuildingType.VillagerHouse) kv.Value.Level = 11;
            Assert.AreEqual(150, g.BuildSpeedPermille);
            Assert.Less(g.WithBuildSpeed(1000), before);
            Assert.AreEqual(869, g.WithBuildSpeed(1000));
        }

        [Test]
        public void SaveLoad_BadInputReturnsNull()
        {
            long ts;
            Assert.IsNull(GameSave.Load("rubbish", ResourceConfig.CreateDefault(), out ts));
            Assert.IsNull(GameSave.Load("", ResourceConfig.CreateDefault(), out ts));
        }
    }
}
