using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;
using NUnit.Framework;

namespace GameCore.Tests
{
    /// <summary>100 bot turnuvası ve kod incelemesinde bulunan hataların testleri (approved #135).</summary>
    public class NightFixTests
    {
        private static DefenseSetup Village(int forestLevel = 1)
        {
            var L = new VillageLayout(11, 10, 10);
            L.ToggleEntrance(new GridPos(5, 0), out _);
            for (int y = 1; y <= 9; y++) L.TryPlace(new GridPos(5, y), CellKind.Road, out _);
            var d = new DefenseSetup(L);
            L.TryPlace(new GridPos(4, 5), CellKind.Building, out _);
            d.Buildings[new GridPos(4, 5)] = new BuildingSpec(BuildingType.Forest, forestLevel);
            return d;
        }

        [Test]
        public void AyaktakiYapi_YuzdeYuzSayilmaz()
        {
            var sim = new BattleSim(Village(), new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 1 } }, null, 1);
            sim.Structures[0].Hp = 1;
            var r = sim.Result(new ResourceCost(0), ResourceConfig.CreateDefault(), 1);
            Assert.AreEqual(99, r.OverallDamagePct);
            Assert.Less(r.Stars, 3);
        }

        [Test]
        public void HedefYoldayaDegisince_AskerTakilmaz()
        {
            // İki orman aynı kareye komşu; ilk hedef başkası tarafından yıkılınca kareden çıkmış asker geri dönüp vurabilmeli
            var d = Village();
            var far = new GridPos(4, 8);
            d.Layout.TryPlace(far, CellKind.Building, out _);
            d.Buildings[far] = new BuildingSpec(BuildingType.Forest, 1);
            var sim = new BattleSim(d, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 1 } }, null, 1);
            sim.Deploy(SoldierType.Swordsman, 5, 1, out _);
            var s = sim.Soldiers[0];
            int near = sim.Structures[0].Pos.Y == 5 ? 0 : 1;
            sim.Structures[near].Alive = false; // asker uzaktakine yürür
            while (s.Y < 5450) sim.Step();
            sim.Structures[near].Alive = true;  // geçtiği karenin yanındaki yapı hedef olsun
            sim.Structures[1 - near].Alive = false; sim.Structures[1 - near].Hp = 0;
            int before = sim.Structures[near].Hp;
            for (int i = 0; i < 100; i++) sim.Step();
            Assert.Less(sim.Structures[near].Hp, before, "asker yapıya vurmalı");
        }

        [Test]
        public void YalnizSifaciKalinca_SavasBiter()
        {
            var sim = BotBattle.Run(Village(30), new Dictionary<SoldierType, int> { { SoldierType.Healer, 2 } }, null, null, 1);
            Assert.Less(sim.Tick, BattleSim.TimeLimitTicks);
        }

        [Test]
        public void LoncaSavasi_SaniyelikIlerlemeAyniSonucuVerir()
        {
            var a = Guild.Join(new GuildListing { Name = "A", Level = 3, Members = 10, Seed = 5 }, 10, 100);
            var b = Guild.Join(new GuildListing { Name = "A", Level = 3, Members = 10, Seed = 5 }, 10, 100);
            a.TryStartWar(out _); b.TryStartWar(out _);
            for (int i = 0; i < 3600; i++) a.Advance(1, 10, 100);
            b.Advance(3600, 10, 100);
            Assert.AreEqual(b.OurStarsMilli, a.OurStarsMilli);
            Assert.AreEqual(b.RivalStarsMilli, a.RivalStarsMilli);
            Assert.Greater(a.OurStarsMilli, 1000);
        }

        [Test]
        public void YolGelistirme_DuvarVeAcikDuzenEkranindaKaybolmaz()
        {
            var g = GameState.NewGame();
            var p = new GridPos(5, 4);
            var draft = new LayoutDraft(g);
            g.Layout.SetRoadTier(p, RoadTier.Stone); // düzen ekranı açıkken geliştirme bitti
            Assert.AreEqual(RoadTier.Stone, draft.BuildLayout().GetRoadTier(p));
            g.Layout.PlaceWallOnRoad(p, out _);
            Assert.IsTrue(g.Layout.SetRoadTier(p, RoadTier.Iron));
            Assert.AreEqual(RoadTier.Iron, g.Layout.GetRoadTier(p));
        }

        [Test]
        public void BilinmeyenArastirma_KayittaOyunuCokertmez()
        {
            var g = GameState.NewGame();
            g.Research.ForceActive("9-99-9", 5);
            Assert.DoesNotThrow(() => g.Advance(10, 1));
            var loaded = GameSave.Load(GameSave.Save(GameState.NewGame(), 1) + "\nract 9-99-9 5\n", ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(0, loaded.Research.Active.Count);
        }

        [Test]
        public void ZayifTuzak_GucluYanmayiEzmez()
        {
            var d = Village();
            d.Traps[new GridPos(5, 1)] = TrapType.Poison;
            var sim = new BattleSim(d, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 1 } }, null, 1);
            sim.Deploy(SoldierType.Swordsman, 5, 1, out _);
            var s = sim.Soldiers[0];
            s.MaxHp = s.Hp = 100000; s.BurnPerTick = 9; s.BurnUntil = 1000;
            for (int i = 0; i < 60; i++) sim.Step();
            Assert.AreEqual(9, s.BurnPerTick);
            Assert.AreEqual(1000, s.BurnUntil);
        }

        [Test]
        public void TuzakGucu_SeviyeyleArtar()
        {
            Assert.AreEqual(100, GameRules.TrapPowerPct(1));
            Assert.Greater(GameRules.TrapPowerPct(30), GameRules.TrapPowerPct(15));
        }
    }
}
