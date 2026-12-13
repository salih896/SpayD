using System;
using System.Collections.Generic;
using GameCore.Combat;

namespace GameCore.Game
{
    /// <summary>
    /// Otomatik saldırgan: tüm askerleri başta alana yayar ve savaşı sonuna kadar oynatır.
    /// Kullanımı: çevrimdışı baskın simülasyonu ve denge testleri. İnsan oyuncu bunun yerine dokunarak ve zamanlayarak oynar.
    /// </summary>
    public static class BotBattle
    {
        private static readonly SoldierType[] Order =
        {
            // önde dayanıklılar, arkada uzaktan vuranlar; yeni türler de gönderilir (30.11.2026: Kalkanlı/Suikastçı/Bombacı/Arbaletli/Şifacı hiç gönderilmiyordu)
            SoldierType.Ram, SoldierType.Giant, SoldierType.Shieldbearer, SoldierType.Spearman, SoldierType.Swordsman, SoldierType.Cavalry, SoldierType.Assassin, SoldierType.Bomber,
            SoldierType.Archer, SoldierType.Crossbowman, SoldierType.Mage, SoldierType.Healer, SoldierType.Catapult, SoldierType.Fairy, SoldierType.DragonRider, SoldierType.Goblin
        };

        public static BattleSim Run(DefenseSetup defense, Dictionary<SoldierType, int> stock, Dictionary<SoldierType, int> levels, CombatMods mods, int seed)
        {
            var sim = new BattleSim(defense, stock, levels, seed);
            if (mods != null) sim.AttackerMods = mods;
            Play(sim, defense.Layout.Size);
            return sim;
        }

        /// <summary>Tüm orduyu gönderir ve savaşı sonuna kadar oynatır.</summary>
        public static void Play(BattleSim sim, int size)
        {
            DeployAll(sim, size);
            while (!sim.Finished) sim.Step(); // süre sınırı savaşı bitirir
        }

        /// <summary>Botun yerleştirmesi: tüm askerler başta, sırayla alana yayılır (Run ve istemcideki "Savunmayı İzle" aynı kuralı kullanır).</summary>
        public static void DeployAll(BattleSim sim, int size)
        {
            int i = 0;
            if (sim.StockOf(BattleSim.Hero) > 0) sim.Deploy(BattleSim.Hero, size / 2, 1, out _);
            foreach (var t in Order)
            {
                int n = sim.StockOf(t);
                for (int k = 0; k < n; k++, i++)
                {
                    string err;
                    sim.Deploy(t, (i * 3) % size, 1 + (i % VillageLayoutRows), out err);
                }
            }
        }

        private const int VillageLayoutRows = 4;
    }
}
