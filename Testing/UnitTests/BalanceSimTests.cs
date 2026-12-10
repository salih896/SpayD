using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// <summary>
    /// Denge simülasyonu: kurallara uyan, açgözlü "aktif oyuncu" botu GameState'i gerçek API ile oynar
    /// (yol/bina/kule kurar, yükseltir, araştırır, eğitir, Normal hedefe saldırır, görev ödülü alır).
    /// Ölçülen: her seviyeye kaç günde ulaşıldığı ve o anki gerçek orduyla Kolay/Normal/Zor kazanma oranı.
    /// Çıktı: docs/balance-report.txt. Tüm sayılar GEÇİCİ dengeleme içindir.
    /// </summary>
    public sealed class PlayerSim
    {
        public readonly GameState G = GameState.NewGame();
        public readonly int CheckInHours;
        public int Day, Attacks, Wins, Stars, RaidsTotal, RaidsDefended, TargetSeed = 1;
        public long XpQuest, XpPlace, XpTime, XpBattle; // XP kaynak dökümü (XpTime = biten yükseltmeler)
        public readonly Dictionary<int, double> DayReached = new Dictionary<int, double> { { 1, 0 } };
        public readonly List<string> Snapshots = new List<string>();
        private static readonly int[] SnapshotLevels = { 3, 5, 8, 10, 15, 20, 25, 30 };
        private readonly HashSet<int> snapped = new HashSet<int>();

        public PlayerSim(int checkInHours) { CheckInHours = checkInHours; }

        private static readonly (BuildingType t, int want)[] BuildPlan =
        {
            (BuildingType.VillagerHouse, 5), (BuildingType.Barracks, 1), (BuildingType.University, 1),
            (BuildingType.Forest, 2), (BuildingType.LumberDepot, 2), (BuildingType.StoneQuarry, 2), (BuildingType.StoneDepot, 1),
            (BuildingType.GoldMine, 2), (BuildingType.Bank, 1), (BuildingType.IronMine, 2), (BuildingType.IronDepot, 1),
            (BuildingType.Barracks, 2), (BuildingType.Forest, 3), (BuildingType.StoneQuarry, 3), (BuildingType.Barracks, 3),
        };

        /// <summary>Gün gün oynatır; maxDays dolunca ya da Sv30'da durur.</summary>
        public void Run(int maxDays)
        {
            for (Day = 0; Day < maxDays && G.Level < 30; Day++)
            {
                var raidBefore = G.LastRaid;
                long x0 = G.TotalXp;
                G.Advance(8 * 3600, Day); // gece (çevrimdışı üretim + günlük baskın)
                XpTime += G.TotalXp - x0;
                if (G.LastRaid != null && G.LastRaid != raidBefore) { RaidsTotal++; if (!G.LastRaid.Result.Victory) RaidsDefended++; }
                Mark(0);
                for (int h = 0; h < 16; h += CheckInHours)
                {
                    Act(h);
                    long x1 = G.TotalXp;
                    G.Advance(CheckInHours * 3600, Day);
                    XpTime += G.TotalXp - x1;
                    Mark(h + CheckInHours);
                }
            }
        }

        private void Mark(int hourOfDay)
        {
            G.PendingLevelUps.Clear();
            for (int l = 2; l <= G.Level; l++) if (!DayReached.ContainsKey(l)) DayReached[l] = Day + hourOfDay / 24.0;
        }

        private int ArmyCount => G.ReadyHousing; // hazır askerlerin kapladığı yer

        private void Act(int hourOfDay)
        {
            G.TryCollect(out _, out _); // her girişte üretimi topla (approved #155)
            long x = G.TotalXp;
            ClaimQuests();
            XpQuest += G.TotalXp - x; x = G.TotalXp;
            FillRoads();
            PlaceBuildings();
            PlaceTowers();
            FillRoads();
            XpPlace += G.TotalXp - x;
            StartUpgrades();
            StartResearch();
            Train();
            x = G.TotalXp;
            for (int k = 0; k < 2 && G.ArmyCapacity > 0 && ArmyCount >= Math.Max(1, G.ArmyCapacity * 6 / 10); k++) { Attack(); Train(); }
            XpBattle += G.TotalXp - x; x = G.TotalXp;
            ClaimQuests();
            XpQuest += G.TotalXp - x;
            Mark(hourOfDay);
            foreach (int s in SnapshotLevels) if (G.Level >= s && snapped.Add(s)) Snapshots.Add(Snapshot(s));
        }

        private void ClaimQuests()
        {
            bool any = true;
            int guard = 50;
            while (any && guard-- > 0)
            {
                any = false;
                foreach (var q in QuestCatalog.All)
                {
                    if (!G.Quests.IsActive(q, G.Level) || G.Quests.IsClaimed(q.Id) || !G.Quests.IsComplete(q)) continue;
                    if (G.TryClaimQuest(q.Id, out _, out _)) any = true;
                }
            }
        }

        private IEnumerable<GridPos> Cells()
        {
            for (int y = 1; y < G.Layout.Size; y++)
                for (int x = 0; x < G.Layout.Size; x++) yield return new GridPos(x, y);
        }

        private bool Road4(GridPos p)
        {
            var L = G.Layout;
            return L.Get(new GridPos(p.X + 1, p.Y)) == CellKind.Road || L.Get(new GridPos(p.X - 1, p.Y)) == CellKind.Road ||
                   L.Get(new GridPos(p.X, p.Y + 1)) == CellKind.Road || L.Get(new GridPos(p.X, p.Y - 1)) == CellKind.Road;
        }

        private bool Road8(GridPos p)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if ((dx != 0 || dy != 0) && G.Layout.Get(new GridPos(p.X + dx, p.Y + dy)) == CellKind.Road) return true;
            return false;
        }

        /// <summary>Yol hakkını doldurur: tek satırlarda yatay kollarla ağaç gibi büyür.</summary>
        private void FillRoads()
        {
            int guard = 200;
            while (G.Layout.RoadCount < G.Layout.RoadLimit && guard-- > 0)
            {
                GridPos best = new GridPos(-1, -1); int bestScore = int.MaxValue;
                foreach (var p in Cells())
                {
                    if (G.Layout.Get(p) != CellKind.Empty || !Road4(p)) continue;
                    int score = (p.Y % 2 == 1 ? 0 : 100) + Math.Abs(p.X - 5) * 3 + p.Y;
                    if (score < bestScore) { bestScore = score; best = p; }
                }
                if (bestScore == int.MaxValue || !G.TryPlaceRoad(best, out _)) break;
            }
        }

        private void PlaceBuildings()
        {
            foreach (var (t, want) in BuildPlan)
            {
                if (G.Level < ContentCatalog.Building(t).UnlockLevel) continue;
                if (G.CountBuildings(t) >= want) continue;
                if (!G.Wallet.CanAfford(GameRules.Scale(GameRules.BuildCostOf(t), G.Config, G.Level, 100), G.Level, SpendArea.Building, out _)) continue;
                // bina yola bağlı olmalı (sağ/sol/üst/alt): ilk uygun hücreyi dene
                foreach (var p in Cells())
                {
                    if (G.Layout.Get(p) != CellKind.Empty || !Road4(p)) continue;
                    G.TryPlaceBuilding(p, t, out _);
                    break;
                }
            }
        }

        private int towerCycle;
        private void PlaceTowers()
        {
            var types = new List<TowerType>();
            foreach (TowerType t in Enum.GetValues(typeof(TowerType))) if (ContentCatalog.Tower(t).UnlockLevel <= G.Level) types.Add(t);
            if (types.Count == 0) return;
            int guard = 40;
            while (G.Towers.Count < G.MaxTowers && guard-- > 0)
            {
                var tt = types[towerCycle % types.Count];
                bool placed = false;
                foreach (var p in Cells())
                {
                    if (G.Layout.Get(p) != CellKind.Empty || !Road4(p)) continue;
                    if (G.TryPlaceTower(p, tt, out _)) { placed = true; towerCycle++; }
                    break;
                }
                if (!placed) break;
            }
        }

        private void StartUpgrades()
        {
            int guard = 12;
            while (G.FreeBuilders > 0 && guard-- > 0)
            {
                JobKind bk = JobKind.Building; GridPos bp = default; SoldierType bs = SoldierType.Swordsman;
                int bestKey = int.MaxValue;
                void Consider(JobKind k, GridPos p, SoldierType s, int prio)
                {
                    var info = G.PreviewUpgrade(k, p, s);
                    if (info.Block != null) return;
                    if (!G.Wallet.CanAfford(info.Cost, G.Level, SpendArea.Upgrade, out _)) return;
                    int key = info.TargetLevel * 10 + prio;
                    if (key < bestKey) { bestKey = key; bk = k; bp = p; bs = s; }
                }
                foreach (var kv in G.Buildings)
                {
                    var t = kv.Value.Type;
                    int prio = GameRules.ProducedBy(t).HasValue || ContentCatalog.Building(t).IsDepot ? 0 : (t == BuildingType.Barracks ? 1 : 3);
                    Consider(JobKind.Building, kv.Key, SoldierType.Swordsman, prio);
                }
                foreach (var kv in G.Towers) Consider(JobKind.Tower, kv.Key, SoldierType.Swordsman, 2);
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
                    if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= G.Level) Consider(JobKind.Soldier, default, (SoldierType)i, 2);
                if (bestKey == int.MaxValue) break;
                if (!G.TryStartUpgrade(bk, bp, bs, out _)) break;
            }
        }

        private void StartResearch()
        {
            if (G.UniversityLevel <= 0 || G.Research.Active.Count >= G.Research.Slots) return;
            ResearchDef pick = null;
            foreach (var d in ResearchCatalog.All)
            {
                if (pick != null && d.Level >= pick.Level) continue;
                if (G.Research.LockReason(d, G.Level, G.UniversityLevel) != null) continue;
                if (!G.Wallet.CanAfford(G.Research.CostFor(d, G.Config, G.Level), G.Level, SpendArea.Research, out _)) continue;
                pick = d;
            }
            if (pick != null) G.TryResearch(pick.Id, out _);
        }

        private void Train()
        {
            var types = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= G.Level) types.Add((SoldierType)i);
            if (types.Count == 0) return;
            int k = 0, guard = 400, fails = 0;
            while (G.ArmySize < G.ArmyCapacity && guard-- > 0 && fails < types.Count)
                fails = G.TryTrain(types[k++ % types.Count], out _) ? 0 : fails + 1; // sığmayan büyük asker atlanır
        }

        private void Attack()
        {
            var tgt = TargetGenerator.Generate(G.Level, 1, TargetSeed++);
            var sim = G.StartAttack(tgt.Defense, TargetSeed * 13, out _);
            if (sim == null) return;
            Deploy(sim, tgt.Defense.Layout.Size);
            var res = sim.Result(tgt.Pool, G.Config, tgt.Level);
            G.FinishAttack(sim, res, tgt.Level);
            Attacks++; if (res.Victory) Wins++; Stars += res.Stars;
        }

        public static void Deploy(BattleSim sim, int size)
        {
            int i = 0;
            for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++)
            {
                var t = (SoldierType)k;
                int n = sim.StockOf(t);
                for (int j = 0; j < n; j++, i++) sim.Deploy(t, (i * 3) % size, 1 + (i % VillageLayout.AttackZoneRows), out _);
            }
            int guard = BattleSim.TimeLimitTicks + 5;
            while (!sim.Finished && guard-- > 0) sim.Step();
        }

        /// <summary>O anki tam ordu (kapasite kadar, açık türler eşit, mevcut asker seviyeleri) ile 3 zorlukta 6'şar savaş.</summary>
        private string Snapshot(int lvl)
        {
            var types = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= G.Level) types.Add((SoldierType)i);
            var levels = new Dictionary<SoldierType, int>();
            int lvSum = 0;
            foreach (var t in types) { levels[t] = G.SoldierLevel(t); lvSum += G.SoldierLevel(t); }
            int cap = G.ArmyCapacity;
            int towerLv = 0; foreach (var kv in G.Towers) towerLv += kv.Value.Level;
            var sb = new StringBuilder();
            sb.Append("Sv").Append(lvl).Append(" gün ").Append(Day).Append(" | ordu ").Append(cap)
              .Append(" | asker sv ").Append(types.Count > 0 ? (lvSum / (double)types.Count).ToString("0.0", CultureInfo.InvariantCulture) : "-")
              .Append(" | kule ").Append(G.Towers.Count).Append(" sv ").Append(G.Towers.Count > 0 ? (towerLv / (double)G.Towers.Count).ToString("0.0", CultureInfo.InvariantCulture) : "-")
              .Append(" | araşt ").Append(G.Research.Done.Count);
            if (cap <= 0 || types.Count == 0) return sb.Append(" | ordu yok").ToString();
            for (int diff = 0; diff < 3; diff++)
            {
                int wins = 0, stars = 0;
                for (int seed = 100; seed < 106; seed++)
                {
                    var stock = BalanceSimTests.EvenArmy(types, cap);
                    var tgt = TargetGenerator.Generate(G.Level, diff, seed);
                    var sim = new BattleSim(tgt.Defense, stock, levels, seed) { AttackerMods = G.Research.Mods() };
                    Deploy(sim, tgt.Defense.Layout.Size);
                    var res = sim.Result(tgt.Pool, G.Config, tgt.Level);
                    if (res.Victory) wins++; stars += res.Stars;
                }
                sb.Append(" | ").Append(diff == 0 ? "Kolay " : diff == 1 ? "Normal " : "Zor ").Append(wins).Append("/6 ")
                  .Append((stars / 6.0).ToString("0.0", CultureInfo.InvariantCulture)).Append('*');
            }
            return sb.ToString();
        }
    }

    public class BalanceSimTests
    {
        public static string RunReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("DENGE RAPORU (otomatik, BalanceSimTests). Bot: kurallara uyan açgözlü oyuncu; günde 16 saat uyanık.");
            sb.AppendLine("Hedef (kullanıcı kararı 14.11.2026): Sv30 ≈ 100 gün (2 saatte bir giren aktif oyuncu); Normal ~%60-80 zafer, Kolay ~%90+, Zor ~%25-50.");
            foreach (int every in new[] { 2, 4 })
            {
                var p = new PlayerSim(every);
                p.Run(200);
                sb.AppendLine();
                sb.AppendLine("=== Giriş aralığı: " + every + " saat ===");
                var days = new StringBuilder("Seviyeye ulaşılan gün: ");
                foreach (int l in new[] { 2, 3, 5, 8, 10, 15, 20, 25, 30 })
                    days.Append("Sv").Append(l).Append('=').Append(p.DayReached.TryGetValue(l, out var d) ? d.ToString("0.0", CultureInfo.InvariantCulture) : "-").Append("  ");
                sb.AppendLine(days.ToString());
                sb.AppendLine("Saldırı " + p.Attacks + ", zafer " + p.Wins + " (%" + (p.Attacks > 0 ? p.Wins * 100 / p.Attacks : 0) + "), ort yıldız "
                    + (p.Attacks > 0 ? (p.Stars / (double)p.Attacks).ToString("0.0", CultureInfo.InvariantCulture) : "-")
                    + " | XP: görev " + p.XpQuest + ", kurma " + p.XpPlace + ", yükseltme " + p.XpTime + ", savaş " + p.XpBattle
                    + " | baskın " + p.RaidsTotal + ", savunulan " + p.RaidsDefended + " | son seviye " + p.G.Level + " (gün " + p.Day + ")");
                foreach (var s in p.Snapshots) sb.AppendLine("  " + s);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Her seviye için 10 rastgele savaş: rastgele zorluk + rastgele köy (TargetGenerator), rastgele ordu
        /// (açık türlerden karışık, tipik ordu büyüklüğü, tipik asker seviyesi ±1, tipik araştırma). Sabit tohum: tekrarlanabilir.
        /// Çıktı: docs/battle-matrix.txt.
        /// </summary>
        public static string RunBattleMatrix(int trials = 10)
        {
            var rng = new System.Random(20261114);
            var cfg = ResourceConfig.CreateDefault();
            string[] dn = { "Kolay", "Normal", "Zor" };
            var sb = new StringBuilder();
            sb.AppendLine("SAVAŞ MATRİSİ — her seviyede " + trials + " rastgele savaş (rastgele savunma + rastgele ordu, bot yerleştirme). Sabit tohum 20261114.");
            sb.AppendLine("Sv | Zafer | Ort.hasar | Ort.yıldız | Kolay/Normal/Zor zafer | Ort.kule | Ort.tuzak | Ordu | Asker sv | Kayıp %");
            int totalW = 0, totalN = 0;
            for (int lvl = 1; lvl <= 30; lvl++)
            {
                var types = new List<SoldierType>();
                for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= lvl) types.Add((SoldierType)i);
                if (types.Count == 0) types.Add(SoldierType.Swordsman); // Sv1: kışla yok; karşılaştırma için Kılıçlı
                int army = ArmyHousing(lvl);
                int baseLv = GameRules.ExpectedStructureLevel(lvl);
                int ap = TargetGenerator.ExpectedAttackResearchPermille(lvl);
                int wins = 0, dmg = 0, stars = 0, towers = 0, traps = 0, lostPct = 0, soldiers = 0;
                int[] dW = new int[3], dN = new int[3];
                int lvSum = 0;
                for (int t = 0; t < trials; t++)
                {
                    int diff = rng.Next(3);
                    var tgt = TargetGenerator.Generate(lvl, diff, rng.Next(1, 1000000));
                    var stock = RandomArmy(rng, types, army, out int count);
                    soldiers += count;
                    var levels = new Dictionary<SoldierType, int>();
                    foreach (var st in types) { int sl = System.Math.Max(1, baseLv + rng.Next(-1, 2)); levels[st] = sl; lvSum += sl; }
                    var sim = BotBattle.Run(tgt.Defense, stock, levels, new CombatMods { SoldierDamage = ap, SoldierHp = ap }, rng.Next(1, 1000000));
                    var res = sim.Result(tgt.Pool, cfg, tgt.Level);
                    dN[diff]++;
                    if (res.Victory) { wins++; dW[diff]++; }
                    dmg += res.OverallDamagePct; stars += res.Stars; towers += tgt.Defense.Towers.Count; traps += tgt.Defense.Traps.Count;
                    lostPct += (BattleResult.Total(res.LostDead) + BattleResult.Total(res.LostInjured)) * 100 / System.Math.Max(1, count);
                }
                totalW += wins; totalN += trials;
                var ci = CultureInfo.InvariantCulture;
                sb.Append(lvl.ToString().PadLeft(2)).Append(" | ").Append(wins).Append("/").Append(trials)
                  .Append(" | %").Append(dmg / trials)
                  .Append(" | ").Append((stars / (double)trials).ToString("0.0", ci))
                  .Append(" | ").Append(dW[0]).Append("/").Append(dN[0]).Append("  ").Append(dW[1]).Append("/").Append(dN[1]).Append("  ").Append(dW[2]).Append("/").Append(dN[2])
                  .Append(" | ").Append((towers / (double)trials).ToString("0.0", ci))
                  .Append(" | ").Append((traps / (double)trials).ToString("0.0", ci))
                  .Append(" | ").Append(army).Append(" yer/").Append(soldiers / trials).Append(" asker")
                  .Append(" | ").Append((lvSum / (double)(trials * types.Count)).ToString("0.0", ci))
                  .Append(" | %").Append(lostPct / trials)
                  .AppendLine(lvl < 2 ? "   (kışla Sv2'de açılır; yalnızca karşılaştırma)" : "");
            }
            sb.AppendLine();
            sb.AppendLine("TOPLAM: " + totalW + "/" + totalN + " zafer (%" + totalW * 100 / totalN + ")");
            return sb.ToString();
        }

        /// <summary>Tipik ordu büyüklüğü (yer birimi): tipik kışla sayısı × tipik seviye. Sv1 karşılaştırma için 10.</summary>
        public static int ArmyHousing(int lvl) => lvl < 3 ? 10 : GameRules.ArmyCapacity(GameRules.ExpectedBarracksLevelSum(lvl), lvl);

        /// <summary>Rastgele ordu: yer dolana kadar sığan türlerden rastgele seçer (asker yer kaplar: GameRules.Housing).</summary>
        public static Dictionary<SoldierType, int> RandomArmy(System.Random rng, List<SoldierType> types, int housing, out int count)
        {
            var stock = new Dictionary<SoldierType, int>();
            count = 0;
            var fit = new List<SoldierType>();
            while (true)
            {
                fit.Clear();
                foreach (var t in types) if (GameRules.Housing(t) <= housing) fit.Add(t);
                if (fit.Count == 0) break;
                var st = fit[rng.Next(fit.Count)];
                stock[st] = (stock.TryGetValue(st, out var n) ? n : 0) + 1;
                housing -= GameRules.Housing(st);
                count++;
            }
            return stock;
        }

        /// <summary>Eşit dağılımlı ordu (sırayla her türden bir, sığmayan atlanır).</summary>
        public static Dictionary<SoldierType, int> EvenArmy(List<SoldierType> types, int housing)
        {
            var stock = new Dictionary<SoldierType, int>();
            bool any = true;
            while (any)
            {
                any = false;
                foreach (var t in types)
                {
                    if (GameRules.Housing(t) > housing) continue;
                    stock[t] = (stock.TryGetValue(t, out var n) ? n : 0) + 1;
                    housing -= GameRules.Housing(t);
                    any = true;
                }
            }
            return stock;
        }

        /// <summary>Bir seviyede rastgele savaş bloğu (matrisle aynı dağılım). Dönen: zafer sayısı.</summary>
        public static int TrialBlock(int lvl, int trials, int seed, int fixedDiff = -1)
        {
            var rng = new System.Random(seed);
            var cfg = ResourceConfig.CreateDefault();
            var types = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= lvl) types.Add((SoldierType)i);
            if (types.Count == 0) types.Add(SoldierType.Swordsman);
            int army = ArmyHousing(lvl);
            int baseLv = GameRules.ExpectedStructureLevel(lvl);
            int ap = TargetGenerator.ExpectedAttackResearchPermille(lvl);
            int wins = 0;
            for (int t = 0; t < trials; t++)
            {
                int diff = rng.Next(3);
                if (fixedDiff >= 0) diff = fixedDiff;
                var tgt = TargetGenerator.Generate(lvl, diff, rng.Next(1, 1000000));
                var stock = RandomArmy(rng, types, army, out _);
                var levels = new Dictionary<SoldierType, int>();
                foreach (var st in types) levels[st] = System.Math.Max(1, baseLv + rng.Next(-1, 2));
                var sim = BotBattle.Run(tgt.Defense, stock, levels, new CombatMods { SoldierDamage = ap, SoldierHp = ap }, rng.Next(1, 1000000));
                if (sim.Result(tgt.Pool, cfg, tgt.Level).Victory) wins++;
            }
            return wins;
        }

        /// <summary>
        /// Her zorluk ve oyuncu seviyesi için hedef gücü düzeltmesini (‰) ikili aramayla bulur: rastgele savaşlarda
        /// TargetGenerator.TargetWinPct zaferi (Kolay 65, Normal 45, Zor 25; approved #148). Sv1-2 atlanır (kışla yok).
        /// Sonuç docs/power-calibration.txt'e yazılır; TargetGenerator.PowerPermille'e elle işlenir.
        /// </summary>
        private const int CalTrials = 400;

        [Test, Explicit("Uzun kalibrasyon; elle çalıştırılır")]
        public void CalibrateLevelPower()
        {
            var sb = new StringBuilder("zorluk | Sv | düzeltme ‰ | zafer/" + CalTrials + "\n");
            var code = new StringBuilder();
            for (int d = 0; d < 3; d++)
            {
                var row = TargetGenerator.PowerPermille[d];
                var saved = (int[])row.Clone();
                var outp = new int[31];
                for (int lvl = 3; lvl <= 30; lvl++)
                {
                    int lo = -950, hi = 9000, best = 0, bestGap = int.MaxValue;
                    for (int it = 0; it < 12; it++)
                    {
                        int mid = (lo + hi) / 2;
                        row[lvl] = mid;
                        int w = TrialBlock(lvl, CalTrials, 777 + lvl * 31 + d, d);
                        int gap = System.Math.Abs(w * 100 - TargetGenerator.TargetWinPct[d] * CalTrials);
                        if (gap < bestGap) { bestGap = gap; best = mid; }
                        if (w * 100 > TargetGenerator.TargetWinPct[d] * CalTrials) lo = mid; else hi = mid;
                    }
                    outp[lvl] = (int)System.Math.Round(best / 25.0) * 25;
                    row[lvl] = outp[lvl];
                    sb.Append(d).Append(" | ").Append(lvl).Append(" | ").Append(outp[lvl]).Append(" | ").Append(TrialBlock(lvl, CalTrials, 777 + lvl * 31 + d, d)).Append("\n");
                }
                code.Append("new[] { 0, 0, 0");
                for (int lvl = 3; lvl <= 30; lvl++) code.Append(", ").Append(outp[lvl]);
                code.Append(" },\n");
                System.Array.Copy(saved, row, 31);
            }
            sb.Append("\nC#:\n").Append(code);
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "power-calibration.txt");
            try { File.WriteAllText(path, sb.ToString()); } catch { }
            Assert.Pass(sb.ToString());
        }

        /// <summary>Doğrulama: kalibrasyonda kullanılmayan tohumlarla her seviyede 100 rastgele savaş.</summary>
        [Test, Explicit("Uzun doğrulama; elle çalıştırılır")]
        public void BattleMatrix_Verify100PerLevel()
        {
            var sb = new StringBuilder("DOĞRULAMA — her seviyede 100 rastgele savaş (kalibrasyondan bağımsız tohumlar 5000+Sv)\nSv | zafer %\n");
            int tw = 0, tn = 0, inBand = 0;
            for (int lvl = 3; lvl <= 30; lvl++)
            {
                int w = TrialBlock(lvl, 100, 5000 + lvl);
                tw += w; tn += 100; if (w >= 45 && w <= 55) inBand++;
                sb.Append(lvl).Append(" | ").Append(w).Append("\n");
            }
            sb.Append("\nTOPLAM %").Append(tw * 100 / tn).Append("  |  %45-55 bandındaki seviye: ").Append(inBand).Append("/28\n");
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "battle-verify.txt");
            try { File.WriteAllText(path, sb.ToString()); } catch { }
            Assert.Pass(sb.ToString());
        }

        /// <summary>Asker türü taraması: her seviyede yalnızca o türden ordu (tipik yer, seviye, araştırma) × Normal köy. Aşırı güçlü/zayıf türleri bulmak için.</summary>
        [Test, Explicit("Denge taraması; elle çalıştırılır")]
        public void UnitSweep_PerTypeWinRate()
        {
            var cfg = ResourceConfig.CreateDefault();
            int[] lvls = { 5, 10, 15, 20, 25, 30 };
            var sb = new StringBuilder("TÜR TARAMASI — yalnızca o tür, Normal köy, 30 savaş/hücre. hücre = zafer% / ort.hasar%\nTür");
            foreach (var l in lvls) sb.Append(" | Sv").Append(l);
            sb.Append("\n");
            for (int ti = 0; ti < ContentCatalog.SoldierTypeCount; ti++)
            {
                var t = (SoldierType)ti; var def = ContentCatalog.Soldier(t);
                sb.Append(def.Name.PadRight(17));
                foreach (var lvl in lvls)
                {
                    if (def.UnlockLevel > lvl) { sb.Append(" |    -   "); continue; }
                    int army = ArmyHousing(lvl), n = System.Math.Max(1, army / GameRules.Housing(t));
                    int baseLv = GameRules.ExpectedStructureLevel(lvl), ap = TargetGenerator.ExpectedAttackResearchPermille(lvl);
                    int wins = 0, dmg = 0;
                    var rng = new System.Random(9000 + lvl * 37 + ti);
                    for (int k = 0; k < 30; k++)
                    {
                        var tgt = TargetGenerator.Generate(lvl, 1, rng.Next(1, 1000000));
                        var sim = BotBattle.Run(tgt.Defense, new Dictionary<SoldierType, int> { { t, n } }, new Dictionary<SoldierType, int> { { t, baseLv } }, new CombatMods { SoldierDamage = ap, SoldierHp = ap }, rng.Next(1, 1000000));
                        var res = sim.Result(tgt.Pool, cfg, tgt.Level);
                        if (res.Victory) wins++;
                        dmg += res.OverallDamagePct;
                    }
                    sb.Append(" | ").Append((wins * 100 / 30).ToString().PadLeft(3)).Append("/").Append((dmg / 30).ToString().PadLeft(3));
                }
                sb.Append("\n");
            }
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "unit-sweep.txt");
            try { File.WriteAllText(path, sb.ToString()); } catch { }
            Assert.Pass(sb.ToString());
        }

        /// <summary>
        /// Kule geliştirme taraması: Normal köyün tüm Okçu Kuleleri aynı tek geliştirmeyle (Element ya da Bilim, approved #121); tipik karışık ordu saldırır.
        /// Hücre = saldıranın zafer% / ort.hasar% (düşük = kule güçlü). Sv10/20/30, 40 savaş.
        /// </summary>
        [Test, Explicit("Denge taraması; elle çalıştırılır")]
        public void TowerSweep_PerUpgrade()
        {
            var cfg = ResourceConfig.CreateDefault();
            int[] lvls = { 10, 20, 30 };
            var ups = new[] { TowerElement.None, TowerElement.Fire, TowerElement.Ice, TowerElement.Magic, TowerElement.Lightning, TowerElement.Arrow, TowerElement.Poison, TowerElement.Ballista };
            var sb = new StringBuilder("KULE TARAMASI — tüm okçu kuleleri aynı tek geliştirme, Normal köy, tipik karışık ordu, 40 savaş. hücre = saldıran zafer% / hasar% (düşük = kule güçlü)\nGeliştirme");
            foreach (var l in lvls) sb.Append(" | Sv").Append(l);
            sb.Append("\n");
            foreach (var u in ups)
            {
                var e = ContentCatalog.IsScience(u) ? TowerElement.None : u; var sc = ContentCatalog.IsScience(u) ? u : TowerElement.None;
                sb.Append(ContentCatalog.ElementName(u).PadRight(18));
                foreach (var lvl in lvls)
                {
                    var types = new List<SoldierType>();
                    for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (ContentCatalog.Soldier((SoldierType)i).UnlockLevel <= lvl) types.Add((SoldierType)i);
                    int army = ArmyHousing(lvl), baseLv = GameRules.ExpectedStructureLevel(lvl), ap = TargetGenerator.ExpectedAttackResearchPermille(lvl);
                    var rng = new System.Random(4242 + lvl);
                    int wins = 0, dmg = 0;
                    for (int k = 0; k < 40; k++)
                    {
                        var tgt = TargetGenerator.Generate(lvl, 1, rng.Next(1, 1000000));
                        foreach (var tw in tgt.Defense.Towers.Values) if (tw.Type == TowerType.Archer) { tw.Element = e; tw.Science = sc; }
                        var stock = RandomArmy(rng, types, army, out _);
                        var levels = new Dictionary<SoldierType, int>();
                        foreach (var st in types) levels[st] = baseLv;
                        var res = BotBattle.Run(tgt.Defense, stock, levels, new CombatMods { SoldierDamage = ap, SoldierHp = ap }, rng.Next(1, 1000000)).Result(tgt.Pool, cfg, tgt.Level);
                        if (res.Victory) wins++;
                        dmg += res.OverallDamagePct;
                    }
                    sb.Append(" | ").Append((wins * 100 / 40).ToString().PadLeft(3)).Append("/").Append((dmg / 40).ToString().PadLeft(3));
                }
                sb.Append("\n");
            }
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "tower-sweep.txt");
            try { File.WriteAllText(path, sb.ToString()); } catch { }
            Assert.Pass(sb.ToString());
        }

        [Test, Explicit("Tanı: editör kaydındaki yapıların yükseltme engelleri")]
        public void Probe_SaveUpgradeBlocks()
        {
            string path = System.Environment.GetEnvironmentVariable("USERPROFILE") + "\\AppData\\LocalLow\\DefaultCompany\\GameClient\\save.txt";
            var g = GameSave.Load(File.ReadAllText(path), ResourceConfig.CreateDefault(), out _);
            var sb = new StringBuilder("Sv " + g.Level + "  kaynak: " + g.Wallet.Get(ResourceType.Wood) + "/" + g.CapacityOf(ResourceType.Wood) + " odun, " + g.Wallet.Get(ResourceType.Stone) + "/" + g.CapacityOf(ResourceType.Stone) + " taş, " + g.Wallet.Get(ResourceType.Gold) + "/" + g.CapacityOf(ResourceType.Gold) + " altın, " + g.Wallet.Get(ResourceType.Iron) + "/" + g.CapacityOf(ResourceType.Iron) + " demir  işçi " + g.FreeBuilders + "/" + g.Builders + "\n");
            foreach (var kv in g.Buildings)
            {
                var info = g.PreviewUpgrade(JobKind.Building, kv.Key, SoldierType.Swordsman);
                g.Wallet.CanAfford(info.Cost, g.Level, SpendArea.Upgrade, out var err);
                sb.Append(ContentCatalog.Building(kv.Value.Type).Name + " Sv" + kv.Value.Level + " → " + info.TargetLevel + ": " + info.Cost + " | engel: " + (info.Block ?? "-") + " | para: " + (err ?? "yeter") + "\n");
            }
            Assert.Pass(sb.ToString());
        }

        [Test]
        public void BattleMatrix_RandomTenTrialsPerLevel()
        {
            string text = RunBattleMatrix(10);
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "battle-matrix.txt");
            try { File.WriteAllText(path, text); } catch { }
            Assert.Pass(text);
        }

        [Test]
        public void BalanceReport_ActivePlayerSimulation()
        {
            string text = RunReport();
            string path = Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "balance-report.txt");
            try { File.WriteAllText(path, text); } catch { /* yazılamazsa sessiz geç */ }
            Assert.Pass(text);
        }
    }
}
