using System.Collections.Generic;
using NUnit.Framework;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Tests
{
    /// <summary>Kule elementleri, geliştirme dalları ve eski kule türlerinin dönüşümü (kullanıcı kararı 25.11.2026).</summary>
    public class TowerElementTests
    {
        private static GridPos P(int x, int y) => new GridPos(x, y);

        /// <summary>Giriş (5,0), yol (5,1..6), depo (6,6); kule (4,2).</summary>
        private static DefenseSetup Setup(TowerSpec tower)
        {
            var layout = new VillageLayout(11, 20, 10);
            Assert.IsTrue(layout.ToggleEntrance(P(5, 0), out _));
            for (int y = 1; y <= 6; y++) Assert.IsTrue(layout.TryPlace(P(5, y), CellKind.Road, out _));
            Assert.IsTrue(layout.TryPlace(P(6, 6), CellKind.Building, out _));
            Assert.IsTrue(layout.TryPlace(P(4, 2), CellKind.Tower, out _));
            var s = new DefenseSetup(layout);
            s.Buildings[P(6, 6)] = new BuildingSpec(BuildingType.LumberDepot);
            s.Towers[P(4, 2)] = tower;
            return s;
        }

        private static BattleSim Start(DefenseSetup d, SoldierType t, int n)
        {
            var sim = new BattleSim(d, new Dictionary<SoldierType, int> { { t, n } }, null, 3);
            for (int i = 0; i < n; i++) Assert.IsTrue(sim.Deploy(t, 5, 1, out _));
            return sim;
        }

        private static TowerSpec Archer(TowerElement e) => new TowerSpec(TowerType.Archer) { Element = e };

        [Test]
        public void Tower_HasElementOrScience_NotBoth_AndSaved()
        {
            // approved #121: kule ya Element (Ateş/Buz/Büyü/Şimşek) ya Bilim (Ok/Zehir/Balista) taşır; yenisi eskisinin yerine geçer
            Assert.AreEqual(ResearchTree.Science, ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Arrow).Tree);
            Assert.AreSame(ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Fire), ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Fire, TowerElement.Arrow), "eski kayıtta ikisi varsa Element geçerli");
            var g = Rich(30);
            string err;
            Assert.IsTrue(g.TryPlaceTower(P(4, 1), TowerType.Archer, out err), err);
            foreach (var e in new[] { TowerElement.Fire, TowerElement.Arrow }) g.Research.ForceComplete(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)e).Id);
            Assert.IsTrue(g.TryApplyElement(P(4, 1), TowerElement.Fire, out err), err);
            g.Advance(GameRules.ElementApplySeconds + 1, 0);
            Assert.IsTrue(g.TryApplyElement(P(4, 1), TowerElement.Arrow, out err), err);
            g.Advance(GameRules.ElementApplySeconds + 1, 0);
            Assert.AreEqual(TowerElement.None, g.Towers[P(4, 1)].Element, "bilim elementin yerine geçti");
            Assert.AreEqual(TowerElement.Arrow, g.Towers[P(4, 1)].Science);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.None, h.Towers[P(4, 1)].Element);
            Assert.AreEqual(TowerElement.Arrow, h.Towers[P(4, 1)].Science);
            // eski kayıt: ikisi birden → Element kalır
            g.Towers[P(4, 1)].Element = TowerElement.Ice;
            var both = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.Ice, both.Towers[P(4, 1)].Element);
            Assert.AreEqual(TowerElement.None, both.Towers[P(4, 1)].Science);
            // eski kayıt: Balista element yuvasındaydı → Bilim yuvasına taşınır
            g.Towers[P(4, 1)].Element = TowerElement.Ballista; g.Towers[P(4, 1)].Science = TowerElement.None;
            var old = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.None, old.Towers[P(4, 1)].Element);
            Assert.AreEqual(TowerElement.Ballista, old.Towers[P(4, 1)].Science);
            // eski araştırma kaydı (v3): Element ağacındaki Ok → Bilim ağacındaki Ok
            var v3 = GameSave.Load(GameSave.Save(GameState.NewGame(), 1).Replace("rv " + GameSave.ResearchCatalogVersion, "rv 3") + "rdone 6-01-2\n", ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(v3.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Arrow).Id));
            // v4 kaydı: Ok/Ateş/Buz eski yerlerinde araştırılmış → geç seviyedeki yeni yerlerinde de yapılmış sayılır (approved #149)
            var v4 = GameSave.Load(GameSave.Save(GameState.NewGame(), 1).Replace("rv " + GameSave.ResearchCatalogVersion, "rv 4") + "rdone 5-01-4\nrdone 6-03-2\nrdone 6-06-2\n", ResourceConfig.CreateDefault(), out _);
            foreach (var e in new[] { TowerElement.Arrow, TowerElement.Fire, TowerElement.Ice })
                Assert.IsTrue(v4.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)e).Id), e.ToString());
            Assert.AreEqual(7, ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Arrow).Level);
            // sıra Buz → Ateş → Zehir → Büyü → Şimşek (12.12.2026)
            int Lv(ResearchStat st, TowerElement e) => ResearchCatalog.FindSpecial(st, (int)e).Level;
            Assert.AreEqual(5, Lv(ResearchStat.TowerAttackElement, TowerElement.Ice));
            Assert.AreEqual(6, Lv(ResearchStat.SoldierAttackElement, TowerElement.Ice));
            Assert.AreEqual(7, Lv(ResearchStat.TowerDefenseElement, TowerElement.Ice));
            Assert.AreEqual(10, Lv(ResearchStat.TowerAttackElement, TowerElement.Fire));
            Assert.Less(Lv(ResearchStat.TowerDefenseElement, TowerElement.Fire), Lv(ResearchStat.TowerAttackElement, TowerElement.Poison));
            Assert.Less(Lv(ResearchStat.TowerAttackElement, TowerElement.Poison), Lv(ResearchStat.TowerAttackElement, TowerElement.Magic));
            Assert.Less(Lv(ResearchStat.TowerAttackElement, TowerElement.Magic), Lv(ResearchStat.TowerAttackElement, TowerElement.Lightning));
            // v5 kaydı: eski yerlerde yapılmış element araştırmaları yeni yerlerinde yapılmış sayılır
            var v5 = GameSave.Load(GameSave.Save(GameState.NewGame(), 1).Replace("rv " + GameSave.ResearchCatalogVersion, "rv 5") + "rdone 6-09-2\nrdone 6-07-4\nrdone 5-09-4\nrdone 6-17-2\n", ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(v5.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Ice).Id));
            Assert.IsTrue(v5.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.SoldierAttackElement, (int)TowerElement.Fire).Id));
            Assert.IsTrue(v5.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Poison).Id));
            Assert.IsTrue(v5.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Lightning).Id));
            Assert.IsFalse(v5.Research.IsDone(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Fire).Id), "eski 6-09-2 Ateş değil Buzdu");
        }

        [Test]
        public void ArrowElement_FiresTwoArrows_AtTwoSoldiers()
        {
            // kullanıcı kararı 30.11.2026: Ok araştırması yapılmış kule her atışta 2 ok atar (başka askere; yoksa aynı hedefe)
            Assert.AreEqual(1, ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Arrow).ExtraArrows);
            var sim = Start(Setup(Archer(TowerElement.Arrow)), SoldierType.Giant, 2);
            var a = sim.Soldiers[0]; var b = sim.Soldiers[1];
            int guard = 600;
            while (guard-- > 0 && (a.Hp == a.MaxHp || b.Hp == b.MaxHp)) sim.Step(); // ikisi de menzile girdi
            Assert.Less(b.Hp, b.MaxHp, "ikinci asker de menzilde vurulur");
            int ha = a.Hp, hb = b.Hp;
            while (guard-- > 0 && a.Hp == ha && b.Hp == hb) sim.Step();
            Assert.IsTrue(a.Hp < ha && b.Hp < hb, "tek atışta iki asker birden vurulur (2 ok)");
        }

        [Test]
        public void OnlyArcherAndWall_AreBuildable()
        {
            foreach (TowerType t in System.Enum.GetValues(typeof(TowerType)))
            {
                bool buildable = ContentCatalog.Tower(t).UnlockLevel <= 30;
                Assert.AreEqual(t == TowerType.Archer || t == TowerType.Wall, buildable, t.ToString());
            }
        }

        [Test]
        public void ElementDefs_HaveTheirSignatureEffects()
        {
            var basic = ContentCatalog.TowerFor(TowerType.Archer, TowerElement.None);
            var arrow = ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Arrow);
            Assert.Less(arrow.IntervalTicks, basic.IntervalTicks); Assert.Greater(arrow.CritPct, 0); // Ok: hızlı + kritik (denge 30.11.2026: vuruş başı hasar düştü)
            var fire = ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Fire);
            Assert.Greater(fire.SplashMilli, 0); Assert.Greater(fire.BurnTicks, 0); Assert.Greater(fire.IntervalTicks, 3 * basic.IntervalTicks, "çok yavaş");
            var ice = ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Ice);
            Assert.Greater(ice.SlowTicks, 0); Assert.Greater(ice.FreezeStackPct, 0);
            var poison = ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Poison);
            Assert.Greater(poison.PoisonTicks, 0); Assert.Greater(poison.WeakenPct, 0);
            Assert.AreEqual(100, ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Magic).BonusVsAirPct);
            Assert.AreEqual(2, ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Lightning).ChainCount);
        }

        [Test]
        public void IceElement_StacksFreezeDamage()
        {
            var sim = Start(Setup(Archer(TowerElement.Ice)), SoldierType.Giant, 1);
            int maxStacks = 0;
            for (int i = 0; i < 80; i++) { sim.Step(); maxStacks = System.Math.Max(maxStacks, sim.Soldiers[0].FreezeStacks); }
            Assert.GreaterOrEqual(maxStacks, 3, "üst üste vuruşla yığın artmalı");
            Assert.Greater(sim.Soldiers[0].SlowUntil, 0);
        }

        [Test]
        public void FireElement_Burns_PoisonElement_PoisonsAndWeakens()
        {
            var fire = Start(Setup(Archer(TowerElement.Fire)), SoldierType.Giant, 1);
            for (int i = 0; i < 30; i++) fire.Step();
            Assert.Greater(fire.Soldiers[0].BurnUntil, 0, "ateş yakar");
            var poison = Start(Setup(Archer(TowerElement.Poison)), SoldierType.Giant, 1);
            for (int i = 0; i < 30; i++) poison.Step();
            Assert.Greater(poison.Soldiers[0].PoisonUntil, 0, "zehirler");
            Assert.AreEqual(30, poison.Soldiers[0].WeakPct, "hasarını düşürür");
        }

        [Test]
        public void SpeedBranch_ShootsMoreOften_WallArmor_ReducesDamage()
        {
            int Shots(TowerSpec t)
            {
                var sim = Start(Setup(t), SoldierType.Giant, 1);
                var tower = sim.Structures[0].Kind == StructKind.Tower ? sim.Structures[0] : sim.Structures[1];
                int shots = 0, prev = tower.Cooldown;
                for (int i = 0; i < 60; i++) { sim.Step(); if (tower.Cooldown > prev) shots++; prev = tower.Cooldown; }
                return shots;
            }
            Assert.Greater(Shots(new TowerSpec(TowerType.Archer) { BranchA = 15 }), Shots(new TowerSpec(TowerType.Archer)));

            int WallLoss(TowerSpec w)
            {
                var sim = Start(Setup(w), SoldierType.Swordsman, 3);
                for (int i = 0; i < 120; i++) sim.Step();
                var wall = sim.Structures[0].Kind == StructKind.Tower ? sim.Structures[0] : sim.Structures[1];
                return wall.MaxHp - wall.Hp;
            }
            Assert.Less(WallLoss(new TowerSpec(TowerType.Wall) { BranchB = 20 }), WallLoss(new TowerSpec(TowerType.Wall)));
        }

        private static GameState Rich(int level)
        {
            var g = GameState.NewGame();
            long xp = 0;
            for (int l = 1; l < level; l++) xp += ProgressionRules.XpToNextLevel(l);
            g.TotalXp = xp;
            foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType))) { g.Wallet.SetCapacity(t, 100000000); g.Wallet.SetAmount(t, 1000000); }
            return g;
        }

        [Test]
        public void Element_NeedsResearch_ThenAppliesAfterShortJob_AndSurvivesSave()
        {
            var g = Rich(10);
            string err;
            Assert.IsTrue(g.TryPlaceTower(P(4, 1), TowerType.Archer, out err), err);
            Assert.IsFalse(g.TryApplyElement(P(4, 1), TowerElement.Fire, out err));
            StringAssert.Contains("araştırması", err);
            g.Research.ForceComplete(ResearchCatalog.FindSpecial(ResearchStat.TowerAttackElement, (int)TowerElement.Fire).Id);
            Assert.IsTrue(g.TryApplyElement(P(4, 1), TowerElement.Fire, out err), err);
            Assert.AreEqual(TowerElement.None, g.Towers[P(4, 1)].Element, "iş bitmeden değişmez");
            g.Advance(GameRules.ElementApplySeconds + 1, 0);
            Assert.AreEqual(TowerElement.Fire, g.Towers[P(4, 1)].Element);

            Assert.IsTrue(g.TryStartTowerUpgrade(P(4, 1), 0, out err), err);
            g.Advance(100000, 0);
            Assert.AreEqual(2, g.Towers[P(4, 1)].Level);
            Assert.AreEqual(1, g.Towers[P(4, 1)].BranchA, "tek yükseltme hız, hasar ve menzili birlikte artırır (approved #107)");
            Assert.AreEqual(1, g.Towers[P(4, 1)].BranchB);
            Assert.AreEqual(1, g.Towers[P(4, 1)].BranchC);

            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.Fire, h.Towers[P(4, 1)].Element);
            Assert.AreEqual(1, h.Towers[P(4, 1)].BranchB);
        }

        [Test]
        public void ElementCycle_WeakAttackerDealsLess_SameDefenseResists_NoBonus()
        {
            Assert.AreEqual(60, CombatMath.ElementPct(TowerElement.Poison, TowerElement.Fire), "Ateş zehre üstün: zehirle saldıran %40 az");
            Assert.AreEqual(60, CombatMath.ElementPct(TowerElement.Ice, TowerElement.Poison));
            Assert.AreEqual(60, CombatMath.ElementPct(TowerElement.Fire, TowerElement.Ice));
            Assert.AreEqual(100, CombatMath.ElementPct(TowerElement.Fire, TowerElement.Poison), "üstün olana ek hasar yok");
            Assert.AreEqual(65, CombatMath.ElementPct(TowerElement.Ice, TowerElement.Ice), "direnç");
            Assert.AreEqual(100, CombatMath.ElementPct(TowerElement.Lightning, TowerElement.Fire), "Şimşek nötr");
            Assert.AreEqual(100, CombatMath.ElementPct(TowerElement.Fire, TowerElement.None));
        }

        [Test]
        public void FireResistantSoldier_TakesLessFromFireTower()
        {
            int Loss(TowerElement soldierDef)
            {
                var sim = new BattleSim(Setup(Archer(TowerElement.Fire)), new Dictionary<SoldierType, int> { { SoldierType.Giant, 1 } }, null, 3);
                sim.AttackerElements[SoldierType.Giant] = (TowerElement.None, soldierDef);
                Assert.IsTrue(sim.Deploy(SoldierType.Giant, 5, 1, out _));
                for (int i = 0; i < 60; i++) sim.Step();
                return sim.Soldiers[0].MaxHp - sim.Soldiers[0].Hp;
            }
            Assert.Less(Loss(TowerElement.Fire), Loss(TowerElement.None));
        }

        [Test]
        public void SoldierElement_NeedsResearch_AndSaves()
        {
            var g = Rich(30);
            string err;
            Assert.IsFalse(g.TrySetSoldierElement(SoldierType.Giant, TowerElement.Ice, out err));
            g.Research.ForceComplete(ResearchCatalog.FindSpecial(ResearchStat.SoldierDefenseElement, (int)TowerElement.Ice).Id);
            Assert.IsTrue(g.TrySetSoldierElement(SoldierType.Giant, TowerElement.Ice, out err), err);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.Ice, h.SoldierDefElement(SoldierType.Giant)); // tek element: saldırı = savunma (approved #121)
            Assert.AreEqual(TowerElement.Ice, h.SoldierAtkElement(SoldierType.Giant));
        }

        [Test]
        public void DefenseElement_OnlyOnWalls_ArcherLosesItOnLoad()
        {
            var g = Rich(30);
            string err;
            Assert.IsTrue(g.TryPlaceTower(P(4, 1), TowerType.Archer, out err), err);
            Assert.IsTrue(g.TryPlaceTower(P(5, 3), TowerType.Wall, out err), err); // duvar yolun üstünde (approved #106)
            g.Research.ForceComplete(ResearchCatalog.FindSpecial(ResearchStat.TowerDefenseElement, (int)TowerElement.Fire).Id);
            Assert.IsFalse(g.TryApplyDefElement(P(4, 1), TowerElement.Fire, out err));
            StringAssert.Contains("Duvar", err);
            Assert.IsTrue(g.TryApplyDefElement(P(5, 3), TowerElement.Fire, out err), err);
            g.Advance(GameRules.ElementApplySeconds + 1, 0);
            Assert.AreEqual(TowerElement.Fire, g.Towers[P(5, 3)].DefElement);
            // eski kayıt: Okçu Kulesinde savunma elementi → yüklemede kaldırılır
            g.Towers[P(4, 1)].DefElement = TowerElement.Ice;
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerElement.None, h.Towers[P(4, 1)].DefElement);
            Assert.AreEqual(TowerElement.Fire, h.Towers[P(5, 3)].DefElement);
        }

        [Test]
        public void Wall_GoesOnRoad_KeepsRoadCount_SurvivesSaveAndDraft()
        {
            // approved #106: duvar yalnızca yolun üstüne; yol hakkı değişmez; kayıt ve Köy Düzeni taslağı duvarı yolda tutar
            var g = Rich(30);
            string err;
            int roads = g.Layout.RoadCount;
            Assert.IsFalse(g.TryPlaceTower(P(6, 2), TowerType.Wall, out err));
            StringAssert.Contains("yol", err);
            Assert.IsTrue(g.TryPlaceTower(P(5, 3), TowerType.Wall, out err), err);
            Assert.IsTrue(g.Layout.IsWall(P(5, 3)));
            Assert.AreEqual(roads, g.Layout.RoadCount);
            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.IsTrue(h.Layout.IsWall(P(5, 3)));
            Assert.AreEqual(TowerType.Wall, h.Towers[P(5, 3)].Type);
            Assert.AreEqual(roads, h.Layout.RoadCount);
            var d = new LayoutDraft(h);
            Assert.IsTrue(d.Walls.ContainsKey(P(5, 3)));
            Assert.IsTrue(d.BuildLayout().IsWall(P(5, 3)));
        }

        [Test]
        public void FireTower_ShootsOncePerThreeSeconds_EvenWithUpgrades()
        {
            // approved #113 → #121: Ateş elementli kule 3 saniyede 1 atar (oyunda 6 adım/sn = 18 adım); hız yükseltmesi hızlandırmaz
            Assert.AreEqual(18, ContentCatalog.TowerFor(TowerType.Archer, TowerElement.Fire).IntervalTicks);
            var spec = new TowerSpec(TowerType.Archer, 1) { Element = TowerElement.Fire, BranchA = 19 }; // hız puanı var ama yavaşlamaz
            var sim = Start(Setup(spec), SoldierType.Giant, 3);
            var shots = new List<int>();
            int prev = 0;
            for (int i = 0; i < 400 && shots.Count < 3; i++)
            {
                int cd = sim.Structures[0].Cooldown;
                sim.Step();
                if (sim.Structures[0].Cooldown > cd) shots.Add(sim.Tick);
                prev = cd;
            }
            Assert.AreEqual(3, shots.Count, "kule atış yapmalı");
            Assert.AreEqual(18, shots[2] - shots[1], "atışlar arası 18 adım");
        }

        [Test]
        public void Ballista_KillsAnyUnitInOneShot()
        {
            // approved #121: Balista vurduğu her birimi tek atışta öldürür (Dev, Ejderha dahil)
            foreach (var st in new[] { SoldierType.Giant, SoldierType.DragonRider })
            {
                var sim = Start(Setup(new TowerSpec(TowerType.Archer, 1) { Science = TowerElement.Ballista }), st, 1);
                var s = sim.Soldiers[0];
                int guard = 900;
                while (guard-- > 0 && s.Hp == s.MaxHp) sim.Step();
                Assert.IsFalse(s.Alive, st + " ilk isabette ölmeli");
            }
        }

        [Test]
        public void WallUpgrade_RaisesHpAndArmorTogether()
        {
            // approved #112: duvar tek yükseltme; her yükseltme can ve zırhı birlikte artırır
            var g = Rich(30);
            string err;
            Assert.IsTrue(g.TryPlaceTower(P(5, 3), TowerType.Wall, out err), err);
            var w = g.Towers[P(5, 3)];
            int hp0 = w.WallHpPct, ar0 = w.WallArmorPct;
            Assert.IsTrue(g.TryStartTowerUpgrade(P(5, 3), 1, out err), err); // dal parametresi yok sayılır
            g.Advance(100000, 0);
            Assert.AreEqual(2, w.Level);
            Assert.Greater(w.WallHpPct, hp0);
            Assert.Greater(w.WallArmorPct, ar0);
        }

        [Test]
        public void Wall_OnRoad_BlocksSoldiersUntilDestroyed()
        {
            // approved #106: yoldaki duvar yolu kapatır; askerler duvarı yıkmadan arkasındaki yapıya geçemez
            var layout = new VillageLayout(11, 7, 1);
            for (int y = 0; y <= 6; y++) Assert.IsTrue(layout.TryPlace(P(5, y), CellKind.Road, out _));
            Assert.IsTrue(layout.ToggleEntrance(P(5, 0), out _));
            Assert.IsTrue(layout.PlaceWallOnRoad(P(5, 3), out _));
            Assert.IsTrue(layout.TryPlace(P(6, 6), CellKind.Building, out _));
            var setup = new DefenseSetup(layout);
            setup.Towers[P(5, 3)] = new TowerSpec(TowerType.Wall);
            setup.Buildings[P(6, 6)] = new BuildingSpec(BuildingType.VillagerHouse, 1);
            var sim = new BattleSim(setup, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 12 } }, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 10 } }, 1);
            for (int i = 0; i < 12; i++) sim.Deploy(SoldierType.Swordsman, 5, 1, out _);
            SimStructure wall = null, house = null;
            foreach (var st in sim.Structures) { if (st.Kind == StructKind.Tower) wall = st; else house = st; }
            int guard = BattleSim.TimeLimitTicks + 5;
            while (!sim.Finished && guard-- > 0)
            {
                sim.Step();
                if (wall.Alive) foreach (var s in sim.Soldiers) if (s.Alive) Assert.Less(s.Y, 3000, "duvar ayaktayken asker duvarın arkasına geçemez");
            }
            Assert.IsFalse(wall.Alive);
            Assert.IsFalse(house.Alive, "duvar yıkılınca yol açılır");
        }

        [Test]
        public void OldTowerTypes_LoadAsArcherWithElement()
        {
            var g = Rich(10);
            string err;
            Assert.IsTrue(g.TryPlaceTower(P(4, 1), TowerType.Archer, out err), err);
            string text = GameSave.Save(g, 1).Replace("tower 4 1 0 1 0 0 0", "tower 4 1 4 3"); // eski format: Top Kulesi Sv3
            var h = GameSave.Load(text, ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(TowerType.Archer, h.Towers[P(4, 1)].Type);
            Assert.AreEqual(TowerElement.Fire, h.Towers[P(4, 1)].Element);
            Assert.AreEqual(3, h.Towers[P(4, 1)].Level);
        }
    }
}
