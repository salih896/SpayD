using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Village;

namespace GameCore.Game
{
    /// <summary>
    /// Oyuncu çevrimdışıyken günde bir kez yapay bir saldırgan köye saldırır (Sv3'ten itibaren, geçerli savunma varsa).
    /// Oyuncunun savunma kurma motivasyonu: kule aşınması + yağma kaybı + rapor. (GEÇİCİ; gerçek PvP gelince bu kalkar.)
    /// </summary>
    public static class RaidSimulator
    {
        public const int MinLevel = 3;
        public const int MaxLootLossPct = 30; // bir baskında depodaki kaynağın en çok %30'u

        public static Dictionary<SoldierType, int> RaiderArmy(int level)
        {
            var stock = new Dictionary<SoldierType, int>();
            var unlocked = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
                if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= level && GameCore.Progression.ResearchCatalog.FindSpecial(GameCore.Progression.ResearchStat.SoldierUnlock, i) == null) unlocked.Add((SoldierType)i); // araştırmalı askerler baskında yok
            if (unlocked.Count == 0) unlocked.Add(SoldierType.Swordsman);
            int total = 5 + level * 13 / 10; // approved #104: zayıflatıldı (Sv30 58 → 44 asker); GEÇİCİ
            for (int i = 0; i < total; i++)
            {
                var t = unlocked[i % unlocked.Count];
                stock[t] = (stock.TryGetValue(t, out var n) ? n : 0) + 1;
            }
            return stock;
        }

        /// <summary>Baskın savaşı (günlük baskın ve istemcideki "Savunmayı İzle" aynı gücü kullanır). approved #104: asker seviyesi kulelerin ortalamasının en çok 1 üstü.</summary>
        public static BattleSim NewRaid(GameState g, DefenseSetup defense, int seed)
        {
            int level = g.Level, towerLevels = 0, archers = 0;
            foreach (var t in g.Towers.Values) if (t.Type != TowerType.Wall) { towerLevels += t.Level; archers++; }
            int avg = archers > 0 ? towerLevels / archers : 1, raiderLevel = Math.Min(GameRules.ExpectedStructureLevel(level), avg + 1);
            var levels = new Dictionary<SoldierType, int>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) levels[(SoldierType)i] = raiderLevel;
            int ap = TargetGenerator.ExpectedAttackResearchPermille(level) * 72 / 100;
            ap = (1000 + ap) * ContentCatalog.DefenseGrowth(avg) / 100 - 1000; // kuleler seviyeyle daha hızlı büyüyor (approved #180)
            var army = RaiderArmy(level);
            if (DepotsTempting(g)) army[SoldierType.Goblin] = (army.TryGetValue(SoldierType.Goblin, out var gob) ? gob : 0) + 1 + level / 8;
            return new BattleSim(defense, army, levels, seed) { AttackerMods = new CombatMods { SoldierDamage = ap, SoldierHp = ap } };
        }

        /// <summary>Depo riski (approved #172): depolar toplamda %80'den doluysa baskına fazladan goblin gelir; harcayan oyuncu korunur.</summary>
        public const int TemptPct = 80;
        public static bool DepotsTempting(GameState g)
        {
            long have = 0, cap = 0;
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType))) { have += g.Wallet.Get(t); cap += g.CapacityOf(t); }
            return cap > 0 && have * 100 >= cap * TemptPct;
        }

        public const int UncollectedLootPct = 50;

        public static RaidReport TryRaid(GameState g, int day)
        {
            int level = g.Level;
            if (level < MinLevel) return null;
            string err;
            if (!g.VillageValid(out err) || g.Towers.Count == 0) return null;

            var sim = NewRaid(g, g.MakeDefense(), 9001 + day * 17 + level);
            BotBattle.Play(sim, g.Layout.Size);
            return Apply(g, sim.Result(g.ResourcesNow(), g.Config, level), day);
        }

        /// <summary>Köye yapılan saldırının sonucu: kule aşınması ve kaynak kaybı. Günlük baskın ve gerçek oyuncu saldırısı (sunucu) aynı yoldan.</summary>
        public static RaidReport Apply(GameState g, BattleResult res, int day, string by = null)
        {
            int damaged = 0;
            foreach (var rec in res.TowerDamages)
            {
                if (!g.Wears.TryGetValue(rec.Pos, out var w)) { w = new TowerWear(); g.Wears[rec.Pos] = w; }
                if (rec.DamagePct > 0) { w.ApplyBattle(rec.DamagePct); damaged++; }
            }
            // Kaynak kaybı: yalnızca saldırgan kazandıysa, en çok %30
            var lost = new ResourceCost(0);
            if (res.Victory)
            {
                int w0 = Math.Min(res.Loot.Wood, g.Wallet.Get(ResourceType.Wood) * MaxLootLossPct / 100);
                int s0 = Math.Min(res.Loot.Stone, g.Wallet.Get(ResourceType.Stone) * MaxLootLossPct / 100);
                int g0 = Math.Min(res.Loot.Gold, g.Wallet.Get(ResourceType.Gold) * MaxLootLossPct / 100);
                int i0 = Math.Min(res.Loot.Iron, g.Wallet.Get(ResourceType.Iron) * MaxLootLossPct / 100);
                lost = g.Wallet.Plunder(new ResourceCost(w0, s0, g0, i0));
                var u = g.PlunderUncollected(UncollectedLootPct); // toplanmamış üretimden ayrıca (approved #155)
                lost = new ResourceCost(lost.Wood + u.Wood, lost.Stone + u.Stone, lost.Gold + u.Gold, lost.Iron + u.Iron);
            }
            return new RaidReport { Day = day, Result = res, LootLost = lost, TowersDamaged = damaged, By = by };
        }
    }
}
