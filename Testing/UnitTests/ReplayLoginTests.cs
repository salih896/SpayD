using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Game;
using NUnit.Framework;

namespace GameCore.Tests
{
    public class ReplayLoginTests
    {
        private static BattleSim NewBattle(TargetInfo t) => new BattleSim(t.Defense,
            new Dictionary<SoldierType, int> { { SoldierType.Archer, 10 }, { SoldierType.Cavalry, 6 }, { SoldierType.Fairy, 4 } },
            new Dictionary<SoldierType, int> { { SoldierType.Archer, 8 }, { SoldierType.Cavalry, 8 }, { SoldierType.Fairy, 8 } }, 77) { ChampionLevel = 4 };

        private static int[] State(BattleSim s)
        {
            var o = new List<int> { s.Tick, s.Retreated ? 1 : 0, s.Soldiers.Count };
            foreach (var st in s.Structures) o.Add(st.Hp);
            foreach (var so in s.Soldiers) { o.Add(so.Hp); o.Add(so.X); o.Add(so.Y); }
            foreach (long d in s.DamageByType) o.Add((int)d);
            return o.ToArray();
        }

        [Test]
        public void Tekrar_AyniSavasiVerir([Values(false, true)] bool retreat)
        {
            var t = TargetGenerator.Generate(12, 1, 5);
            var sim = NewBattle(t);
            int size = t.Defense.Layout.Size;
            for (int tick = 0; !sim.Finished && tick < 4000; tick++)
            {
                if (tick % 9 == 0)
                    foreach (var ty in new[] { SoldierType.Archer, SoldierType.Cavalry, SoldierType.Fairy }) sim.Deploy(ty, tick % size, 1 + tick % 3, out _);
                if (retreat && tick == 120) sim.Retreat();
                sim.Step();
            }
            var rep = sim.NewReplay();
            for (int i = 0; i < 4000 && !rep.Finished; i++) rep.Step();
            Assert.IsTrue(rep.IsReplay && !sim.IsReplay);
            Assert.AreEqual(State(sim), State(rep));
            var again = rep.NewReplay(); // tekrarın tekrarı, yarıda başlatılsa da
            for (int i = 0; i < 4000 && !again.Finished; i++) again.Step();
            Assert.AreEqual(State(sim), State(again));
        }

        [Test]
        public void Hasar_YapilarinKaybinaEsit()
        {
            var t = TargetGenerator.Generate(12, 1, 5);
            var sim = NewBattle(t);
            foreach (var ty in new[] { SoldierType.Archer, SoldierType.Cavalry }) while (sim.Deploy(ty, 3, 1, out _)) { }
            for (int i = 0; i < 4000 && !sim.Finished; i++) sim.Step();
            long lost = 0, dealt = 0;
            foreach (var st in sim.Structures) lost += st.StartHp - st.Hp;
            foreach (long d in sim.DamageByType) dealt += d;
            Assert.AreEqual(lost, dealt);
            Assert.Greater(dealt, 0);
        }

        [Test]
        public void Giris_GundeBirKez_YediGunDoner_KayittaKalir()
        {
            var g = GameState.NewGame();
            int day = 100;
            for (int i = 0; i < 8; i++, day += i == 3 ? 5 : 1) // 5 gün kaçırmak sırayı bozmaz
            {
                Assert.IsTrue(g.Shop.TryClaimLogin(day, out var p, out _));
                Assert.AreEqual(DiamondShop.LoginPrizes[i % 7], p);
                Assert.IsFalse(g.Shop.TryClaimLogin(day, out _, out _));
                Assert.IsFalse(g.Shop.TryClaimLogin(day - 1, out _, out _), "saat geri alınınca ikinci hak yok");
            }
            foreach (var p in DiamondShop.LoginPrizes)
                if (p.Kind == WheelKind.Boost) Assert.Less(p.Value % DiamondShop.BoostPct.Length, DiamondShop.TopBoost);
            Assert.AreEqual(30, g.Shop.Diamonds);
            string s = GameSave.Save(g, 5);
            var g2 = GameSave.Load(s, g.Config, out _);
            Assert.AreEqual(8, g2.Shop.LoginCount);
            Assert.AreEqual(g.Shop.LastLoginDay, g2.Shop.LastLoginDay);
        }
    }
}
