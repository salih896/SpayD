using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;
using NUnit.Framework;

namespace GameCore.Tests
{
    /// <summary>
    /// 100 bot turnuvası (approved #135): her botun köy düzeni, ordusu ve araştırmaları farklıdır; her seviyede (1-30) her bot
    /// diğer 99 botun köyüne saldırır. Değişmezler denetlenir, sonuç docs/bot-turnuvasi.md dosyasına yazılır.
    /// </summary>
    public static class BotTournament
    {
        public const int Bots = 100;

        public sealed class Bot
        {
            public int Id, Level; public string Name;
            public GameState G; public DefenseSetup Defense;
            public Dictionary<SoldierType, int> Army;
            public string LayoutKey, ArmyKey, ResearchKey;
        }

        private static readonly string[] First = { "Kara", "Demir", "Altın", "Kızıl", "Gök", "Boz", "Ak", "Yıldız", "Fırtına", "Gölge" };
        private static readonly string[] Last = { "kurt", "kartal", "kale", "ok", "kalkan", "ejder", "pençe", "kılıç", "dağ", "ateş" };

        /// <summary>Botun kimliği (tohum) her seviyede aynıdır: aynı eğilimler, seviyeyle büyüyen köy.</summary>
        public static Bot Make(int id, int level)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var b = TryMake(id, level, attempt);
                if (b != null) return b;
            }
            throw new Exception("Bot köyü kurulamadı: " + id + " Sv" + level);
        }

        private static Bot TryMake(int id, int level, int attempt)
        {
            var style = new DeterministicRng(id * 9973 + 17);
            var rng = new DeterministicRng(id * 7919 + level * 104729 + attempt * 15485863 + 3);
            string e;
            var g = new GameState(ResourceConfig.CreateDefault());
            for (int l = 1; l < level; l++) g.TotalXp += ProgressionRules.XpToNextLevel(l);

            // Araştırma: her ağaçta kendi derinliği (seviyenin %20-%100'ü); eğilim bota özel, ön koşul sırasıyla
            int cap = level >= ResearchState.UniversityUnlockLevel ? level : 0;
            var rk = new StringBuilder();
            int trees = Enum.GetValues(typeof(ResearchTree)).Length;
            for (int t = 0; t < trees; t++)
            {
                int lean = 20 + style.Next(81);
                foreach (var d in ResearchCatalog.All)
                {
                    if ((int)d.Tree != t || d.Level > cap) continue;
                    bool want = d.Column == 1 ? d.Level * 100 <= cap * lean : rng.Next(100) < lean;
                    if (want && g.Research.LockReason(d, level, cap) == null) { g.Research.ForceComplete(d.Id); rk.Append(d.Id).Append(','); }
                }
            }
            int size = Math.Min(VillageLayout.MaxSize, VillageLayout.DefaultSize + g.Research.Total(ResearchStat.VillageSize));
            int roadLimit = RoadRules.RoadLimitForLevel(level) + g.Research.Total(ResearchStat.RoadSlot);
            var L = new VillageLayout(size, roadLimit, RoadRules.MaxEntrances);

            // Yollar: 1-3 giriş, rastgele büyüyen ağ (dallanma eğilimi bota özel)
            int branchy = style.Next(100), ent = 1 + style.Next(level >= 10 ? 3 : level >= 5 ? 2 : 1);
            var roads = new List<GridPos>();
            for (int i = 0; i < ent; i++)
            {
                var p = new GridPos(rng.Next(size), 0);
                if (L.Get(p) == CellKind.Empty && L.ToggleEntrance(p, out e)) roads.Add(p);
            }
            int guard = 0;
            while (L.RoadCount < roadLimit && guard++ < 5000)
            {
                var from = rng.Next(100) < branchy ? roads[rng.Next(roads.Count)] : roads[roads.Count - 1];
                int dir = rng.Next(4);
                var p = new GridPos(from.X + (dir == 0 ? 1 : dir == 1 ? -1 : 0), from.Y + (dir == 2 ? 1 : dir == 3 ? -1 : 0));
                if (guard % 7 == 0) p = new GridPos(from.X, from.Y + 1);
                if (p.Y < 1 || !L.TryPlace(p, CellKind.Road, out e)) { if (guard % 11 == 0) roads.Add(roads[rng.Next(roads.Count)]); continue; }
                roads.Add(p);
            }
            if (L.RoadCount != roadLimit) return null;
            g.Layout = L;

            var free = new List<GridPos>();
            for (int y = 1; y < size; y++) for (int x = 0; x < size; x++) { var p = new GridPos(x, y); if (L.Get(p) == CellKind.Empty && L.HasAdjacentRoad(p)) free.Add(p); }
            for (int i = free.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var tmp = free[i]; free[i] = free[j]; free[j] = tmp; }
            int fi = 0;

            // Kuleler ve duvarlar: hak kadar; seviye tipik ±2; element/bilim yalnızca araştırılmışsa
            int wallPct = style.Next(50), towerBase = GameRules.ExpectedTowerLevel(level), cap2 = GameRules.MaxStructureLevel(level);
            int Vary(int v) => Math.Max(1, Math.Min(cap2, v + rng.Next(5) - 2));
            var els = Enum.GetValues(typeof(TowerElement)).Cast<TowerElement>().Where(x => x != TowerElement.None && g.ElementUnlocked(x)).ToList();
            var defs = new[] { TowerElement.Fire, TowerElement.Ice, TowerElement.Poison }.Where(x => g.Unlocked(ResearchStat.TowerDefenseElement, x)).ToList();
            if (level >= ContentCatalog.Tower(TowerType.Archer).UnlockLevel)
                for (int i = 0; i < g.MaxTowers; i++)
                {
                    bool wall = i > 0 && level >= ContentCatalog.Tower(TowerType.Wall).UnlockLevel && rng.Next(100) < wallPct;
                    int lv = Vary(towerBase);
                    if (wall)
                    {
                        var rs = L.CellsOf(CellKind.Road).FindAll(q => q.Y >= 1 && !L.IsEntrance(q));
                        if (rs.Count == 0) continue;
                        var at = rs[rng.Next(rs.Count)];
                        if (!L.PlaceWallOnRoad(at, out e)) continue;
                        g.Towers[at] = new TowerSpec(TowerType.Wall, lv) { BranchA = lv - 1, BranchB = lv - 1, DefElement = defs.Count > 0 && rng.Next(100) < 70 ? defs[rng.Next(defs.Count)] : TowerElement.None };
                        g.Wears[at] = new TowerWear();
                        continue;
                    }
                    if (fi >= free.Count) return null;
                    var pos = free[fi++];
                    if (!L.TryPlace(pos, CellKind.Tower, out e)) continue;
                    var sp = new TowerSpec(TowerType.Archer, lv) { BranchA = lv - 1, BranchB = lv - 1, BranchC = lv - 1 };
                    if (els.Count > 0 && rng.Next(100) < 85) { var el = els[rng.Next(els.Count)]; if (ContentCatalog.IsScience(el)) sp.Science = el; else sp.Element = el; }
                    g.Towers[pos] = sp; g.Wears[pos] = new TowerWear();
                }

            // Binalar: açık türlerin hepsi (hak kadar, en az 1)
            int sb = GameRules.ExpectedStructureLevel(level);
            foreach (BuildingType bt in Enum.GetValues(typeof(BuildingType)))
            {
                if (ContentCatalog.Building(bt).UnlockLevel > level) continue;
                int n = g.MaxCountOf(bt);
                for (int i = 0; i < n && fi < free.Count; i++)
                {
                    var pos = free[fi++];
                    if (L.TryPlace(pos, CellKind.Building, out e)) g.Buildings[pos] = new BuildingSpec(bt, bt == BuildingType.University ? cap : Vary(sb));
                }
            }
            if (g.Buildings.Count == 0) return null;
            foreach (var p in L.CellsOf(CellKind.Road))
                for (int r = 1; r <= 4; r++)
                    if (level >= RoadRules.MinLevel(RoadRules.ByRank(r)) && g.RoadTierResearched(RoadRules.ByRank(r)) && rng.Next(100) < 60) L.SetRoadTier(p, RoadRules.ByRank(r));

            // Tuzaklar
            var kinds = new List<TrapType>();
            for (int k = 1; k <= TrapCatalog.Count; k++) if (TrapCatalog.Get((TrapType)k).UnlockLevel <= level) kinds.Add((TrapType)k);
            var rc = L.CellsOf(CellKind.Road).FindAll(q => !L.IsEntrance(q));
            for (int i = 0; i < g.MaxTraps && kinds.Count > 0 && rc.Count > 0; i++) { var p = rc[rng.Next(rc.Count)]; g.Traps[p] = kinds[rng.Next(kinds.Count)]; }

            if (!L.Validate(out e)) return null;
            g.RecomputeCapacity();

            // Ordu: açık askerlerden 2-5 tür, kapasite dolana kadar (oranlar bota özel)
            int capacity = g.ArmyCapacity > 0 ? g.ArmyCapacity : 24; // Sv1-2'de kışla yok: deneme ordusu
            var pool = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (g.SoldierUnlocked((SoldierType)i)) pool.Add((SoldierType)i);
            if (pool.Count == 0) pool.Add(SoldierType.Swordsman);
            var main = pool.Where(t => t != SoldierType.Healer).ToList();
            var pick = new List<SoldierType> { main.Count > 0 ? main[rng.Next(main.Count)] : SoldierType.Swordsman };
            int kindsN = 1 + rng.Next(Math.Min(5, pool.Count));
            while (pick.Count < kindsN) { var t = pool[rng.Next(pool.Count)]; if (!pick.Contains(t)) pick.Add(t); }
            var army = new Dictionary<SoldierType, int>();
            int used = 0, fail = 0;
            while (fail < 40)
            {
                var t = pick[Math.Min(rng.Next(pick.Count), rng.Next(pick.Count))];
                int h = GameRules.Housing(t);
                if (used + h > capacity) { fail++; continue; }
                army[t] = (army.TryGetValue(t, out var c) ? c : 0) + 1; used += h;
            }
            if (army.Count == 0) army[SoldierType.Swordsman] = 1;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) g.SoldierLevels[(SoldierType)i] = Vary(sb);
            var sel = new[] { TowerElement.Fire, TowerElement.Ice, TowerElement.Poison }.Where(x => g.SoldierElementUnlocked(x)).ToList();
            foreach (var t in army.Keys) if (sel.Count > 0 && rng.Next(100) < 80) g.SoldierElements[t] = One(sel[rng.Next(sel.Count)]);
            foreach (var kv in army) g.Inventory.Add(kv.Key, kv.Value);

            return new Bot
            {
                Id = id, Level = level, Name = First[id / 10] + Last[id % 10], G = g, Defense = g.MakeDefense(), Army = army, ResearchKey = rk.ToString(),
                ArmyKey = string.Join(",", army.OrderBy(k => k.Key).Select(k => k.Key + ":" + k.Value)) + "|" + string.Join(",", army.Keys.OrderBy(k => k).Select(k => g.SoldierLevel(k) + "/" + g.SoldierAtkElement(k))),
                LayoutKey = string.Join(";", L.CellsOf(CellKind.Road)) + "|" + string.Join(";", g.Towers.OrderBy(k => k.Key.Y * 100 + k.Key.X).Select(k => k.Key + "" + k.Value.Type)) + "|" + string.Join(";", g.Buildings.OrderBy(k => k.Key.Y * 100 + k.Key.X).Select(k => k.Key + "" + k.Value.Type))
            };
        }

        private static (TowerElement, TowerElement) One(TowerElement e) => (e, e);

        public sealed class Cell { public int Battles, Wins, Stars, Damage, Timeouts; public long Ticks; }

        private static BattleSim Start(Bot a, Bot d, int seed)
        {
            return new BattleSim(d.Defense, a.Army, a.G.SoldierLevels, seed)
            { AttackerMods = a.G.Research.Mods(), AttackerElements = a.G.SoldierElements };
        }

        /// <summary>Bir savaş; kural dışı durumları problems'e yazar.</summary>
        public static BattleResult Fight(Bot a, Bot d, int seed, out BattleSim sim, Action<string> problem)
        {
            sim = Start(a, d, seed);
            BotBattle.DeployAll(sim, d.Defense.Layout.Size);
            string where = "Sv" + a.Level + " bot " + a.Id + " → " + d.Id + ": ";
            int total = a.Army.Values.Sum(), left = 0;
            foreach (var t in a.Army.Keys) left += sim.StockOf(t);
            if (left > 0) problem(where + left + " asker gönderilemedi");
            var lastMove = new int[total]; var px = new int[total]; var py = new int[total]; var pa = new int[total];
            while (!sim.Finished)
            {
                sim.Step();
                for (int i = 0; i < sim.Soldiers.Count && i < total; i++)
                {
                    var s = sim.Soldiers[i];
                    if (s.Hp < 0 || s.Hp > s.MaxHp || (s.Alive && s.Hp == 0)) problem(where + s.Type + " canı geçersiz " + s.Hp + "/" + s.MaxHp);
                    if (!s.Alive || s.Idle || s.X != px[i] || s.Y != py[i] || s.AttackCount != pa[i] || s.Attack == 0) { px[i] = s.X; py[i] = s.Y; pa[i] = s.AttackCount; lastMove[i] = sim.Tick; }
                    else if (sim.Tick - lastMove[i] == 150) problem(where + s.Type + " takıldı (" + s.X + "," + s.Y + ") 15 sn hareketsiz, saldırmıyor");
                }
                if (sim.Tick > BattleSim.TimeLimitTicks) { problem(where + "süre sınırı aşıldı"); break; }
            }
            foreach (var st in sim.Structures) if (st.Hp < 0 || st.Hp > st.MaxHp || st.Alive != (st.Hp > 0)) problem(where + "yapı canı geçersiz " + st.Hp);
            var have = new ResourceCost(100000, 80000, 60000, 40000);
            var r = sim.Result(have, d.G.Config, d.Level);
            foreach (var t in a.Army)
            {
                int Sum(Dictionary<SoldierType, int> x) => x.TryGetValue(t.Key, out var n) ? n : 0;
                if (Sum(r.Returned) + Sum(r.LostDead) + Sum(r.LostInjured) + Sum(r.LostSacrificed) != t.Value) problem(where + t.Key + " sayımı tutmuyor");
            }
            bool allDown = sim.Structures.All(x => !x.Alive);
            if ((r.Stars == 3) != allDown) problem(where + "3 yıldız " + (r.Stars == 3) + " ama hepsi yıkık " + allDown);
            if (!r.Victory && !r.Loot.IsEmpty) problem(where + "yenilgide yağma");
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                if (r.Loot.Get(t) < 0 || r.Loot.Get(t) > have.Get(t) * BattleSim.LootCapPct / 100) problem(where + "yağma sınır dışı " + t);
            return r;
        }

        private sealed class Tally { public long N, Win, Dmg, Lost, Sent; }

        public static string Run(int[] levelList, string title)
        {
            var problems = new Dictionary<string, int>(); var examples = new Dictionary<string, string>();
            object lk = new object();
            void Problem(string s)
            {
                string key = s.Substring(s.IndexOf(": ", StringComparison.Ordinal) + 2);
                key = System.Text.RegularExpressions.Regex.Replace(key, @"\(.*?\)|\d+", "#");
                lock (lk) { problems[key] = (problems.TryGetValue(key, out var n) ? n : 0) + 1; if (!examples.ContainsKey(key)) examples[key] = s; }
            }
            var cells = new Dictionary<int, Cell>();
            var score = new long[Bots]; var atkWin = new int[Bots]; var defWin = new int[Bots]; var stars = new int[Bots]; int perBot = 0;
            var soldier = new Tally[30, ContentCatalog.SoldierTypeCount]; var tower = new Tally[12]; var trap = new Tally[TrapCatalog.Count + 1]; var wallT = new Tally[9]; var selT = new Tally[8];
            for (int i = 0; i < 30; i++) for (int j = 0; j < ContentCatalog.SoldierTypeCount; j++) soldier[i, j] = new Tally();
            for (int i = 0; i < tower.Length; i++) tower[i] = new Tally();
            for (int i = 0; i < trap.Length; i++) trap[i] = new Tally();
            for (int i = 0; i < wallT.Length; i++) wallT[i] = new Tally();
            for (int i = 0; i < selT.Length; i++) selT[i] = new Tally();
            int distinctBad = 0; long battles = 0, replays = 0; var champions = new List<string>();
            foreach (int level in levelList)
            {
                var bots = Enumerable.Range(0, Bots).Select(i => Make(i, level)).ToArray();
                if (bots.Select(b => b.LayoutKey).Distinct().Count() != Bots) distinctBad++;
                // kayıt gidiş-dönüş: kaydet → yükle → kaydet aynı metin, savunma aynı
                foreach (var b in bots)
                {
                    string s1 = GameSave.Save(b.G, 1000);
                    var g2 = GameSave.Load(s1, ResourceConfig.CreateDefault(), out _);
                    if (g2 == null) { Problem("Sv" + level + " bot " + b.Id + ": kayıt okunamadı"); continue; }
                    if (string.Join("\n", GameSave.Save(g2, 1000).Split('\n').OrderBy(x => x)) != string.Join("\n", s1.Split('\n').OrderBy(x => x))) Problem("Sv" + level + " bot " + b.Id + ": kayıt farklı yüklendi");
                }
                var cell = cells[level] = new Cell();
                var lvlScore = new long[Bots];
                Parallel.For(0, Bots, ai =>
                {
                    for (int di = 0; di < Bots; di++)
                    {
                        if (ai == di) continue;
                        var a = bots[ai]; var d = bots[di];
                        BattleSim sim; BattleResult r;
                        try { r = Fight(a, d, ai * 1000 + di + level * 7, out sim, Problem); }
                        catch (Exception ex) { Problem("Sv" + level + " bot " + ai + " → " + di + ": HATA " + ex.GetType().Name + " " + ex.StackTrace.Split('\n')[0]); continue; }
                        if ((ai * 31 + di) % 40 == 0) // aynı girdi = aynı sonuç
                        {
                            var r2 = Fight(a, d, ai * 1000 + di + level * 7, out var sim2, _ => { });
                            Interlocked.Increment(ref replays);
                            if (r2.OverallDamagePct != r.OverallDamagePct || sim2.Tick != sim.Tick || sim.Soldiers.Sum(s => (long)s.Hp) != sim2.Soldiers.Sum(s => (long)s.Hp)) Problem("Sv" + level + " bot " + ai + " → " + di + ": tekrar farklı sonuç verdi");
                        }
                        lock (lk)
                        {
                            battles++;
                            cell.Battles++; cell.Ticks += sim.Tick; cell.Damage += r.OverallDamagePct; cell.Stars += r.Stars;
                            if (r.Victory) cell.Wins++;
                            if (sim.Tick >= BattleSim.TimeLimitTicks) cell.Timeouts++;
                            if (r.Victory) { atkWin[ai]++; lvlScore[ai] += 3 + r.Stars; } else { defWin[di]++; lvlScore[di] += 3; }
                            stars[ai] += r.Stars;
                            int lost = r.LostDead.Values.Sum() + r.LostInjured.Values.Sum();
                            foreach (var t in a.Army.Keys) // ordudaki payı (yer) kadar ağırlık
                            {
                                var st = soldier[level - 1, (int)t]; int w = a.Army[t] * GameRules.Housing(t) * 100 / Math.Max(1, a.Army.Sum(k => k.Value * GameRules.Housing(k.Key)));
                                st.N += w; if (r.Victory) st.Win += w; st.Dmg += w * r.OverallDamagePct;
                                st.Sent += a.Army[t]; st.Lost += (r.LostDead.TryGetValue(t, out var n) ? n : 0) + (r.LostInjured.TryGetValue(t, out var m) ? m : 0);
                                var se = selT[(int)a.G.SoldierAtkElement(t)]; if (level >= 10) { se.N += w; if (r.Victory) se.Win += w; se.Dmg += w * r.OverallDamagePct; }
                            }
                            if (level >= 10)
                            {
                                foreach (var t in d.Defense.Towers.Values)
                                {
                                    var tt = tower[t.Type == TowerType.Wall ? 8 : (int)(t.Element != TowerElement.None ? t.Element : t.Science)];
                                    tt.N++; if (!r.Victory) tt.Win++; tt.Dmg += r.OverallDamagePct;
                                }
                                foreach (var t in d.Defense.Traps.Values) { var x = trap[(int)t]; x.N++; if (!r.Victory) x.Win++; x.Dmg += r.OverallDamagePct; }
                                var wt = wallT[Math.Min(8, d.Defense.Towers.Values.Count(x => x.Type == TowerType.Wall))]; wt.N++; if (!r.Victory) wt.Win++; wt.Dmg += r.OverallDamagePct;
                            }
                        }
                    }
                });
                int best = 0; for (int i = 0; i < Bots; i++) { score[i] += lvlScore[i]; if (lvlScore[i] > lvlScore[best]) best = i; }
                champions.Add("Sv" + level + ": " + bots[best].Name + " #" + best + " — " + bots[best].ArmyKey.Split('|')[0]);
                perBot += Bots - 1;
                Console.WriteLine("Sv" + level + " zafer %" + cell.Wins * 100 / cell.Battles + " hasar %" + cell.Damage / cell.Battles + " süre " + cell.Ticks / cell.Battles + " zaman aşımı " + cell.Timeouts);
            }

            var o = new StringBuilder();
            o.AppendLine("# " + title).AppendLine();
            o.AppendLine("Bot: " + Bots + " · Seviye: " + levelList.Length + " · Savaş: " + battles + " · Tekrar (determinizm) denetimi: " + replays).AppendLine();
            o.AppendLine("## Bulunan kural dışı durumlar").AppendLine();
            if (problems.Count == 0 && distinctBad == 0) o.AppendLine("Yok.");
            foreach (var p in problems.OrderByDescending(x => x.Value)) o.AppendLine("- **" + p.Value + " kez**: " + p.Key + " (örnek: " + examples[p.Key] + ")");
            if (distinctBad > 0) o.AppendLine("- " + distinctBad + " seviyede aynı düzene sahip bot var");
            o.AppendLine().AppendLine("## Seviye seviye").AppendLine();
            o.AppendLine("| Seviye | Savaş | Saldıran zaferi | Ortalama hasar | Ortalama yıldız | Süre (sn, oyunda) | Süre dolan |").AppendLine("|---|---|---|---|---|---|---|");
            foreach (var kv in cells) { var c = kv.Value; o.AppendLine("| " + kv.Key + " | " + c.Battles + " | %" + c.Wins * 100 / c.Battles + " | %" + c.Damage / c.Battles + " | " + (c.Stars * 100 / c.Battles / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " | " + c.Ticks / c.Battles / 6 + " | " + c.Timeouts + " |"); }
            o.AppendLine().AppendLine("## Seviye şampiyonları").AppendLine();
            foreach (var c in champions) o.AppendLine("- " + c);
            o.AppendLine().AppendLine("## Bot sıralaması (ilk 20)").AppendLine().AppendLine("Puan: saldırı zaferi 3 + yıldız, savunma zaferi 3.").AppendLine();
            o.AppendLine("| Sıra | Bot | Puan | Saldırı zaferi | Savunma zaferi | Yıldız |").AppendLine("|---|---|---|---|---|---|");
            int rank = 1;
            foreach (int i in Enumerable.Range(0, Bots).OrderByDescending(i => score[i]).Take(20))
                o.AppendLine("| " + rank++ + " | " + First[i / 10] + Last[i % 10] + " #" + i + " | " + score[i] + " | " + atkWin[i] + "/" + perBot + " | " + defWin[i] + "/" + perBot + " | " + stars[i] + " |");
            int worst = Enumerable.Range(0, Bots).OrderBy(i => score[i]).First();
            o.AppendLine().AppendLine("En düşük puan: " + First[worst / 10] + Last[worst % 10] + " #" + worst + " (" + score[worst] + ")").AppendLine();
            o.AppendLine("## Asker etkisi (ordudaki payına göre ağırlıklı zafer / hasar)").AppendLine();
            o.AppendLine("| Asker | Sv1-9 | Sv10-19 | Sv20-30 | Kayıp (tümü) |").AppendLine("|---|---|---|---|---|");
            for (int j = 0; j < ContentCatalog.SoldierTypeCount; j++)
            {
                string Band(int a, int b) { long n = 0, w = 0, dm = 0; for (int l = a; l <= b; l++) { n += soldier[l - 1, j].N; w += soldier[l - 1, j].Win; dm += soldier[l - 1, j].Dmg; } return n == 0 ? "—" : "%" + w * 100 / n + " / %" + dm / n; }
                long sent = 0, lost = 0; for (int l = 0; l < 30; l++) { sent += soldier[l, j].Sent; lost += soldier[l, j].Lost; }
                o.AppendLine("| " + ContentCatalog.Soldier((SoldierType)j).Name + " | " + Band(1, 9) + " | " + Band(10, 19) + " | " + Band(20, 30) + " | %" + (sent == 0 ? 0 : lost * 100 / sent) + " |");
            }
            o.AppendLine().AppendLine("## Savunma etkisi (Sv10-30; bulunduğu köyün savunma zaferi / aldığı hasar)").AppendLine().AppendLine("| Öğe | Örnek | Savunma zaferi | Alınan hasar |").AppendLine("|---|---|---|---|");
            void Row(string n, Tally t) { if (t.N > 0) o.AppendLine("| " + n + " | " + t.N + " | %" + t.Win * 100 / t.N + " | %" + t.Dmg / t.N + " |"); }
            for (int i = 0; i < 8; i++) Row(i == 0 ? "Okçu Kulesi (elementsiz)" : "Kule: " + ContentCatalog.ElementName((TowerElement)i), tower[i]);
            Row("Duvar", tower[8]);
            for (int i = 0; i < 9; i++) Row("Köyde " + i + (i == 8 ? "+" : "") + " duvar", wallT[i]);
            for (int i = 1; i <= TrapCatalog.Count; i++) Row("Tuzak: " + TrapCatalog.Get((TrapType)i).Name, trap[i]);
            o.AppendLine().AppendLine("## Asker elementi (Sv10-30, saldıran zaferi / hasar)").AppendLine().AppendLine("| Element | Zafer | Hasar |").AppendLine("|---|---|---|");
            for (int i = 0; i < 8; i++) if (selT[i].N > 0) o.AppendLine("| " + ContentCatalog.ElementName((TowerElement)i) + " | %" + selT[i].Win * 100 / selT[i].N + " | %" + selT[i].Dmg / selT[i].N + " |");
            return o.ToString();
        }
    }

    public class BotTournamentTests
    {
        [Test]
        public void KucukTurnuva_KuralDisiDurumYok()
        {
            var found = new List<string>();
            foreach (int level in new[] { 3, 12, 22, 30 })
            {
                var bots = Enumerable.Range(0, 8).Select(i => BotTournament.Make(i, level)).ToArray();
                foreach (var a in bots) foreach (var d in bots)
                    if (a != d) BotTournament.Fight(a, d, a.Id * 10 + d.Id, out _, found.Add);
            }
            Assert.IsEmpty(found, found.Count > 0 ? found[0] : "");
        }

        [Test, Explicit("100 bot x 99 rakip x 30 seviye; birkaç dakika")]
        public void TamTurnuva()
        {
            string dir = Environment.CurrentDirectory;
            for (int i = 0; i < 4 && !Directory.Exists(Path.Combine(dir, "docs")); i++) dir = Path.GetDirectoryName(dir);
            File.WriteAllText(Path.Combine(dir, "docs", "bot-turnuvasi.md"), BotTournament.Run(Enumerable.Range(1, 30).ToArray(), "100 bot turnuvası"), new UTF8Encoding(false));
        }
    }
}
