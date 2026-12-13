using GameCore.Combat;
using GameCore.Game;
using NUnit.Framework;

namespace GameCore.Tests
{
    /// <summary>Boss Kuşatması (approved #177).</summary>
    public class SiegeTests
    {
        private static BattleSim Run(BattleSim s, bool powers)
        {
            int n = s.Structures.Count;
            while (!s.Finished)
            {
                if (powers && s.Powers > 0 && s.BossUnit != null && s.BossUnit.Alive)
                {
                    int x = (s.BossUnit.X + 500) / 1000, y = (s.BossUnit.Y + 500) / 1000;
                    s.UsePower(s.Tick % 2 == 0 ? SiegePower.Meteor : SiegePower.Frost, x, y);
                }
                s.Step();
            }
            return s;
        }

        internal static int Wins(int chapter, int hpPct, bool powers, int n)
        {
            int w = 0;
            for (int i = 0; i < n; i++)
            {
                int lv = BossSiege.All[chapter].Level, hidden = TargetGenerator.PowerPermille[1][lv];
                var v = TargetGenerator.Generate(lv, 1, 300 + i * 17).Defense;
                v.Mods.TowerDamage -= hidden; v.Mods.TowerHp -= hidden; v.Mods.BuildingHp -= hidden; // oyuncunun köyünde gizli güç yok (approved #180)
                var s = BossSiege.NewSim(v, chapter);
                if (hpPct > 0) s.Siege.HpPct = hpPct;
                if (Run(s, powers).BossDead) w++;
            }
            return w;
        }

        [Test]
        public void EveryBoss_BeatableAtItsLevel_ButNotFree()
        {
            for (int c = 0; c < BossSiege.Count; c++)
            {
                int w = Wins(c, 0, true, 16);
                Assert.That(w, Is.InRange(8, 16), BossSiege.All[c].Boss);
                Assert.Less(Wins(c, 0, false, 16), 16, BossSiege.All[c].Boss + " güç kullanmadan hep yenilmesin");
            }
        }

        [Test]
        public void Replay_SameResult_AndPowersLimited()
        {
            var v = TargetGenerator.Generate(5, 1, 77).Defense;
            var a = BossSiege.NewSim(v, 2);
            Assert.AreEqual(2, a.Powers);
            Assert.IsTrue(a.UsePower(SiegePower.Frost, 3, 3)); Assert.IsTrue(a.UsePower(SiegePower.Repair, 3, 3));
            Assert.IsFalse(a.UsePower(SiegePower.Meteor, 3, 3), "güç bitti");
            Run(a, true);
            var b = BossSiege.NewSim(v, 2);
            Assert.IsTrue(b.TryLoadCommands(a.CommandsText(), out var err), err);
            while (!b.Finished) b.Step();
            Assert.AreEqual(a.Tick, b.Tick); Assert.AreEqual(a.BossDead, b.BossDead); Assert.AreEqual(a.BossUnit.Hp, b.BossUnit.Hp);
            Assert.AreEqual(a.Result(default, GameCore.Economy.ResourceConfig.CreateDefault(), 5).OverallDamagePct, b.Result(default, GameCore.Economy.ResourceConfig.CreateDefault(), 5).OverallDamagePct);
        }

        [Test]
        public void Intro_IsShort_AndWonWithoutPowers()
        {
            var sim = BossSiege.Intro(out _);
            while (!sim.Finished) sim.Step();
            TestContext.WriteLine("tanıtım " + sim.Tick + " tick");
            Assert.That(sim.BossDead, Is.True);
            Assert.That(sim.Tick, Is.InRange(120, 450));
        }
    }
}
