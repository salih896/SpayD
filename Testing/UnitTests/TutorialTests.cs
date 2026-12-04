using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Village;
using NUnit.Framework;

namespace GameCore.Tests
{
    public class TutorialTests
    {
        private static GridPos P(int x, int y) => new GridPos(x, y);

        [Test]
        public void Rehber_SiraylaIlerler_GeriDonmez_KayittaKalir()
        {
            var g = GameState.NewGame();
            Assert.AreEqual(Tutorial.Depot, g.TutorialStep);
            Assert.IsFalse(Tutorial.Advance(g));
            Assert.AreEqual(TutorialTarget.Layout, Tutorial.Target(g));

            // gerçek akış: depo Köy Düzeni'nden kurulur → seviye 2, kule adımı
            var d = new LayoutDraft(g);
            var it = d.AddNew(DraftKind.Building, (int)BuildingType.LumberDepot, out string err);
            Assert.IsTrue(d.Place(it, P(6, 3), out err), err);
            Assert.IsTrue(g.TryApplyLayout(d, out err), err);
            Assert.IsTrue(Tutorial.Advance(g));
            Assert.AreEqual(Tutorial.Tower, g.TutorialStep);

            g.Towers[P(7, 3)] = new TowerSpec(TowerType.Archer);
            Tutorial.Advance(g);
            Assert.AreEqual(Tutorial.Campaign1, g.TutorialStep);
            Assert.AreEqual(TutorialTarget.Attack, Tutorial.Target(g));

            g.CampaignStars[0] = 2;
            Tutorial.Advance(g);
            Assert.AreEqual(Tutorial.Barracks, g.TutorialStep);
            Assert.Less(g.Level, 3);
            Assert.AreEqual(TutorialTarget.Quests, Tutorial.Target(g), "kışla seviyesi gelmeden bekleme metni");
            StringAssert.Contains("Sv 3", Tutorial.Text(g));

            g.Buildings[P(8, 3)] = new BuildingSpec(BuildingType.Barracks, 1);
            g.Inventory.Add(SoldierType.Swordsman, 3);
            Tutorial.Advance(g);
            Assert.AreEqual(Tutorial.PlayerAttack, g.TutorialStep, "kışla ve asker birlikte geçilir");
            g.Inventory.TryRemove(SoldierType.Swordsman, 3);
            Tutorial.Advance(g);
            Assert.AreEqual(Tutorial.PlayerAttack, g.TutorialStep, "asker harcanınca geri dönmez");

            var h = GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);
            Assert.AreEqual(Tutorial.PlayerAttack, h.TutorialStep);

            g.BattlesFought = 1;
            Tutorial.Advance(g);
            Assert.IsFalse(Tutorial.Active(g));
            Assert.AreEqual("", Tutorial.Text(g));
        }

        [Test]
        public void Rehber_Gecilebilir_EskiKayittaBitmis()
        {
            var g = GameState.NewGame();
            Tutorial.Skip(g);
            Assert.IsFalse(Tutorial.Active(g));
            var old = GameSave.Save(GameState.NewGame(), 1).Replace("tutorial 0\n", "").Replace("tutorial 0\r\n", "");
            StringAssert.DoesNotContain("tutorial", old);
            Assert.IsFalse(Tutorial.Active(GameSave.Load(old, ResourceConfig.CreateDefault(), out _)), "satırı olmayan eski kayıt");
        }
    }
}
