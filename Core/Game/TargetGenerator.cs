using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Game
{
    public sealed class TargetInfo
    {
        public string Name;
        public int Level;
        public int Difficulty;      // 0 kolay, 1 normal, 2 zor
        public DefenseSetup Defense;
        public ResourceCost Pool;   // yağmalanabilir kaynak havuzu
        public int Seed;
        public string PlayerName; // rakip oyuncu adı (sunucu gelene kadar yapay rakip)
        public int Trophies;      // rakibin kupası
        public string Rare;       // nadir köy adı (null = sıradan; approved #172)
        public string PlayerId;   // gerçek oyuncu köyü ise sunucudaki kimliği
    }

    /// <summary>
    /// Oyuncu seviyesine göre deterministik düşman köy üretir (aynı tohum = aynı köy). Kuralları oyuncununkilerle aynıdır
    /// (yol hakkı, giriş, kuleler yola komşu) ve Validate'ten geçer. Sayılar GEÇİCİDİR.
    /// </summary>
    public static class TargetGenerator
    {
        private static readonly string[] Names =
        {
            "Kuzey Kalesi", "Gölge Köyü", "Demirkaya", "Yeşilvadi", "Kızıltepe", "Buzdağı Karakolu", "Altınova", "Karaorman",
            "Tuzlayurt", "Rüzgârburnu", "Taşköprü", "Ejderpınarı", "Sisliada", "Kervansaray", "Bozkır Hanı", "Çamlıbel"
        };

        /// <summary>
        /// Hedef gücü düzeltmesi (‰; kule hasarı/canı ve bina canı), [zorluk][oyuncu seviyesi]. Rastgele savaş matrisinde saldıran zaferi
        /// Kolay ≈ %65, Normal ≈ %45, Zor ≈ %25 için kalibre edilir (approved #148; BalanceSimTests.CalibrateLevelPower).
        /// Oyuncu seviyesine bağlı: eskiden hedef seviyesine bağlıydı, bir değer üç zorluğu birden etkiliyordu.
        /// </summary>
        public static int[][] PowerPermille = // kalibre 13.12.2026 (approved #180: asker, kule ve duvar değerleri yenilendi, kuleler seviyeyle daha hızlı büyüyor), seviye başına 400 savaş
        {
            new[] { 0, 0, 0, 325, 75, 675, 1675, 2700, 4475, 5250, 4075, 4400, 3275, 4775, 2175, 1800, 1950, 2700, 2475, 3325, 2875, 3425, 2150, 2650, 2625, 2900, 2575, 3125, 2600, 2625, 2425 },
            new[] { 0, 0, 0, 175, 500, 1075, 1050, 1850, 2150, 1800, 350, 875, 775, 525, 175, 150, 425, 1050, 925, 1325, -25, 125, 225, 425, 300, 500, 350, 650, 525, 425, 625 },
            new[] { 0, 0, 0, 25, -300, -100, 0, 25, -350, -275, -400, -450, -500, -475, -575, -475, -525, -325, -625, -575, -575, -475, -500, -375, -425, -250, -125, 0, 100, 375, 800 },
        };
        public static readonly int[] TargetWinPct = { 65, 45, 25 };

        /// <summary>Kule sayısı çarpanı (%): denge ayarı. Varsayılan 100.</summary>
        public static int TowerScalePct = 100;

        public static int LevelFor(int playerLevel, int difficulty)
        {
            int l = playerLevel + (difficulty - 1) * 2;
            return Math.Max(1, Math.Min(GameRules.MaxLevel, l));
        }

        public static TargetInfo Generate(int playerLevel, int difficulty, int seed)
        {
            int level = LevelFor(playerLevel, difficulty);
            var rng = new DeterministicRng(seed * 7 + level * 131 + difficulty * 17 + 5);
            var layout = new VillageLayout(11, RoadRules.RoadLimitForLevel(level), RoadRules.MaxEntrances);
            string e;

            // Girişler: Sv10'dan itibaren 2, Sv20'den itibaren 3
            var entranceXs = new List<int> { 5 };
            if (level >= 10) entranceXs.Add(2);
            if (level >= 20) entranceXs.Add(8);
            foreach (int x in entranceXs) layout.ToggleEntrance(new GridPos(x, 0), out e);

            // Yol adayları (sırayla, mevcut yola komşu olanlar eklenir)
            var cand = new List<GridPos>();
            for (int y = 1; y <= 9; y++) cand.Add(new GridPos(5, y));
            // Ek girişleri omurgaya bağla (önce): giriş sütunu y=1..5, sonra 5. satırda omurgaya doğru
            foreach (int ex in entranceXs)
            {
                if (ex == 5) continue;
                for (int y = 1; y <= 5; y++) cand.Add(new GridPos(ex, y));
                int step = ex < 5 ? 1 : -1;
                for (int x = ex + step; x != 5; x += step) cand.Add(new GridPos(x, 5));
            }
            foreach (int row in new[] { 9, 5, 7, 3 })
                for (int d = 1; d <= 5; d++) { cand.Add(new GridPos(5 - d, row)); cand.Add(new GridPos(5 + d, row)); }
            foreach (int col in new[] { 2, 8, 0, 10, 3, 7 })
                for (int y = 1; y <= 9; y++) cand.Add(new GridPos(col, y));
            bool added = true;
            while (added && layout.RoadCount < layout.RoadLimit)
            {
                added = false;
                foreach (var p in cand)
                {
                    if (layout.RoadCount >= layout.RoadLimit) break;
                    if (layout.Get(p) != CellKind.Empty || !layout.InBounds(p)) continue;
                    if (!RoadNeighbour(layout, p)) continue;
                    if (layout.TryPlace(p, CellKind.Road, out e)) added = true;
                }
            }

            // Boş hücreler, yola yakınlığa göre sıralı (aynı mesafede tohumlu karışım)
            var cells = new List<GridPos>();
            for (int y = 1; y < layout.Size; y++)
                for (int x = 0; x < layout.Size; x++)
                {
                    var p = new GridPos(x, y);
                    if (layout.Get(p) == CellKind.Empty) cells.Add(p);
                }
            var keyed = new List<KeyValuePair<int, GridPos>>();
            foreach (var p in cells) keyed.Add(new KeyValuePair<int, GridPos>(rng.Next(1000) + (AdjacentRoad(layout, p) ? 0 : 5000), p));
            keyed.Sort((a, b) => a.Key.CompareTo(b.Key));

            // Savunma araştırması: o seviyedeki tipik oyuncunun kule/bina bonusu kadar (oyuncu saldırırken kendi araştırmasını kullanır)
            int rp = Math.Max(-700, ExpectedDefenseResearchPermille(level) + PowerPermille[Math.Max(0, Math.Min(2, difficulty))][Math.Max(1, Math.Min(30, playerLevel))]);
            int bp = rp + (600 - 375) * ExpectedResearchShare(level) / 1000; // Mimarlık ağacı bina canı %60, kule %37,5
            var setup = new DefenseSetup(layout) { TrapPowerPct = GameRules.TrapPowerPct(level), Mods = new CombatMods { TowerDamage = rp, TowerHp = rp, BuildingHp = bp, TowerArmor = ExpectedArmor(level, ResearchStat.TowerArmor) } };
            // Kule sayısı: o seviyedeki oyuncunun kule hakkının bir oranı (Kolay %70, Normal %85, Zor %100; yukarı yuvarlanır).
            // Seviyeler: tipik oyuncunun kule seviyesi (GameRules.ExpectedTowerLevel), Kolay -1 / Zor +1.
            int countPct = difficulty == 0 ? 70 : (difficulty == 2 ? 100 : 85); // 13.12.2026 (#180): az ama aşırı güçlü kule yerine biraz daha çok, normal güçte kule
            int towerTarget = Math.Max(1, (GameRules.ExpectedTowerSlots(level) * countPct + 99) / 100 * TowerScalePct / 100);
            int structLevel = Math.Max(1, Math.Min(GameRules.MaxStructureLevel(level), GameRules.ExpectedTowerLevel(level) + (difficulty == 0 ? -1 : difficulty == 2 ? (level >= 20 ? 3 : 2) : (level >= 20 ? 1 : 0))));
            var towerTypes = new List<TowerType>();
            foreach (TowerType t in Enum.GetValues(typeof(TowerType))) if (ContentCatalog.Tower(t).UnlockLevel <= level) towerTypes.Add(t);
            if (towerTypes.Count == 0) towerTypes.Add(TowerType.Archer); // Sv1 hedeflerde de en az bir okçu kulesi olsun
            var bldTypes = new List<BuildingType>();
            foreach (BuildingType t in Enum.GetValues(typeof(BuildingType))) if (ContentCatalog.Building(t).UnlockLevel <= level) bldTypes.Add(t);
            int bldTarget = 4 + level / 2;

            int towers = 0, blds = 0, ti = 0, bi = 0, archers = 0, walls = 0;
            // Önce yola komşu hücrelere kule, kalanlara bina
            foreach (var kv in keyed)
            {
                var p = kv.Value;
                if (towers < towerTarget && AdjacentRoad(layout, p))
                {
                    var tt = towerTypes[ti++ % towerTypes.Count];
                    if (tt == TowerType.Wall) // duvar yolun üstüne (approved #106): girişten uzak, rastgele bir yol karesi
                    {
                        var rs = layout.CellsOf(CellKind.Road).FindAll(q => q.Y >= 2 && !layout.IsEntrance(q));
                        if (rs.Count == 0) continue;
                        var at = rs[rng.Next(rs.Count)];
                        if (layout.PlaceWallOnRoad(at, out e)) { setup.Towers[at] = TargetTower(tt, structLevel, level, walls++); towers++; }
                    }
                    else if (layout.TryPlace(p, CellKind.Tower, out e)) { setup.Towers[p] = TargetTower(tt, structLevel, level, archers++); towers++; }
                }
            }
            foreach (var kv in keyed)
            {
                var p = kv.Value;
                if (blds >= bldTarget) break;
                if (layout.Get(p) != CellKind.Empty || !AdjacentRoad(layout, p)) continue;
                var bt = bldTypes[bi++ % bldTypes.Count];
                if (layout.TryPlace(p, CellKind.Building, out e)) { setup.Buildings[p] = new BuildingSpec(bt, structLevel); blds++; }
            }

            // Tuzaklar (Sv3+): yol hücrelerine, girişe değil
            if (level >= 3)
            {
                var roads = layout.CellsOf(CellKind.Road);
                // tipik oyuncu: tuzak hakkı 4, Sv14+ araştırmayla 6; tuzak türleri seviyeyle açılır
                int trapCount = Math.Min(roads.Count / 3, Math.Min(level >= 14 ? GameRules.ResearchTrapSlots : GameRules.StartTrapSlots, level / 3 + 1));
                var kinds = new List<TrapType>();
                for (int k = 1; k <= TrapCatalog.Count; k++) if (TrapCatalog.Get((TrapType)k).UnlockLevel <= level) kinds.Add((TrapType)k);
                if (kinds.Count == 0) kinds.Add(TrapType.Spikes);
                for (int i = 0; i < trapCount && roads.Count > 0; i++)
                {
                    var p = roads[rng.Next(roads.Count)];
                    if (layout.IsEntrance(p) || setup.Traps.ContainsKey(p)) continue;
                    setup.Traps[p] = kinds[i % kinds.Count];
                }
            }

            int pct = difficulty == 0 ? 80 : (difficulty == 2 ? 130 : 100);
            var cfg = ResourceConfig.CreateDefault();
            var pool = GameRules.Scale(new ResourceCost(350 * level, 200 * level, 100 * level, 50 * level), cfg, level, pct);
            return new TargetInfo { Name = Names[rng.Next(Names.Length)], Level = level, Difficulty = difficulty, Defense = setup, Pool = pool, Seed = seed };
        }

        /// <summary>
        /// Saldırı listesindeki hedef: üretilen köy, Sv5'ten sonra küçük şansla nadir köye döner (approved #172): %6 Hazine Köyü (az kule, 2 kat yağma),
        /// %5 Element Tapınağı (her kulede element, 1,5 kat yağma), %6 Tuzaklı Köy (az kule, çok tuzak). Ayrıca %15 ihtimalle bir kule ilk atışına kadar gizlidir.
        /// İstemci ve sunucu aynı tohumdan aynı köyü kurar.
        /// </summary>
        public static TargetInfo Listed(int playerLevel, int difficulty, int seed)
        {
            var t = Generate(playerLevel, difficulty, seed);
            if (playerLevel < 5) return t;
            var rng = new DeterministicRng(seed * 13 + difficulty * 101 + 31);
            int roll = rng.Next(100);
            var arch = new List<GridPos>();
            foreach (var kv in t.Defense.Towers) if (kv.Value.Type == TowerType.Archer) arch.Add(kv.Key);
            arch.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            if (arch.Count > 1 && rng.Next(100) < 15) t.Defense.Hidden.Add(arch[rng.Next(arch.Count)]);
            if (roll < 6) { t.Rare = "Hazine Köyü"; Thin(t, arch); t.Pool = Times(t.Pool, 200); }
            else if (roll < 11)
            {
                t.Rare = "Element Tapınağı"; t.Pool = Times(t.Pool, 150);
                for (int i = 0; i < arch.Count; i++) { var tw = t.Defense.Towers[arch[i]]; tw.Science = TowerElement.None; tw.Element = (TowerElement)(2 + (i + roll) % 5); if (tw.Element == TowerElement.Poison) tw.Element = TowerElement.Lightning; }
            }
            else if (roll < 17)
            {
                t.Rare = "Tuzaklı Köy"; Thin(t, arch); t.Pool = Times(t.Pool, 130);
                int kind = 0;
                foreach (var p in t.Defense.Layout.CellsOf(CellKind.Road))
                {
                    if (t.Defense.Traps.Count >= 12 || t.Defense.Layout.IsEntrance(p) || t.Defense.Traps.ContainsKey(p) || (p.X + p.Y) % 2 == 0) continue;
                    TrapType k; do k = (TrapType)(1 + kind++ % TrapCatalog.Count); while (TrapCatalog.Get(k).UnlockLevel > t.Level);
                    t.Defense.Traps[p] = k;
                }
            }
            return t;
        }

        /// <summary>Kulelerin yarısı (en az biri kalır) kaldırılır; gizli kule kaldırıldıysa gizlilik de kalkar.</summary>
        private static void Thin(TargetInfo t, List<GridPos> arch)
        {
            for (int i = 1; i < arch.Count; i += 2) { t.Defense.Towers.Remove(arch[i]); t.Defense.Hidden.Remove(arch[i]); t.Defense.Layout.Remove(arch[i]); }
        }

        private static ResourceCost Times(ResourceCost c, int pct) => new ResourceCost((int)((long)c.Wood * pct / 100), (int)((long)c.Stone * pct / 100), (int)((long)c.Gold * pct / 100), (int)((long)c.Iron * pct / 100));

        /// <summary>Tipik oyuncunun savunma araştırma bonusu (‰): Savunma ağacının bitirilen payı kadar (Sv10 ≈ %8,6, Sv20 ≈ %23, Sv30 = %37,5).</summary>
        public static int ExpectedDefenseResearchPermille(int level) => 375 * ExpectedResearchShare(level) / 1000; // Savunma ağacı: kule hasarı ve canı en çok %37,5

        /// <summary>Tipik oyuncunun bitirdiği araştırma payı (‰): Akademi oyuncudan ~4 seviye geride, ağaç Sv30'da biter (12.12.2026: iki taraf da ağaçla aynı).</summary>
        public static int ExpectedResearchShare(int level) => 1000 * Math.Max(0, Math.Min(26, level - 4)) / 26;

        /// <summary>Tipik oyuncunun saldırı araştırma bonusu (‰): baskıncı askerleri bunu alır.</summary>
        public static int ExpectedAttackResearchPermille(int level) => 375 * ExpectedResearchShare(level) / 1000; // Askerî ağacı: asker hasarı ve canı en çok %37,5

        /// <summary>Tipik oyuncunun her araştırma ağacında ulaştığı seviye (0-30): araştırma payıyla doğru orantılı.</summary>
        public static int ExpectedTreeLevel(int level) => 30 * ExpectedResearchShare(level) / 1000;

        /// <summary>Tipik oyuncunun Bilim ağacından aldığı zırh (Kule Zırhı / Asker Zırhı): ağaçta ulaştığı seviyeye kadarki araştırmaların toplamı.</summary>
        public static int ExpectedArmor(int level, ResearchStat stat)
        {
            int tree = ExpectedTreeLevel(level), sum = 0;
            foreach (var d in ResearchCatalog.All) if (d.Stat == stat && d.Level <= tree) sum += d.Permille;
            return sum;
        }

        /// <summary>Tipik saldırganın araştırması: Askerî ağacı hasar/can + Bilim ağacı asker zırhı (denge simülasyonları ve bot).</summary>
        public static CombatMods ExpectedAttackMods(int level)
        {
            int ap = ExpectedAttackResearchPermille(level);
            return new CombatMods { SoldierDamage = ap, SoldierHp = ap, SoldierArmor = ExpectedArmor(level, ResearchStat.SoldierArmor) };
        }

        private static bool RoadNeighbour(VillageLayout l, GridPos p)
        {
            return l.Get(new GridPos(p.X + 1, p.Y)) == CellKind.Road || l.Get(new GridPos(p.X - 1, p.Y)) == CellKind.Road ||
                   l.Get(new GridPos(p.X, p.Y + 1)) == CellKind.Road || l.Get(new GridPos(p.X, p.Y - 1)) == CellKind.Road;
        }

        /// <summary>Yola bağlı mı (sağ/sol/üst/alt; oyuncu köyüyle aynı kural).</summary>
        /// <summary>
        /// Hedef köy kulesi: tipik oyuncu gibi tek yükseltme; elementler tipik oyuncunun Akademi'de ulaştığı ağaç seviyesine kadar araştırılmış olanlar,
        /// araştırma sırasıyla (approved #163: Buz → Ateş → Zehir → Büyü → Şimşek; Bilim: Ok → Zehir → Balista). Duvar savunma elementi alır,
        /// okçu kuleleri sırayla bir element ya da bir bilim (approved #121). ordinal: o türün köydeki sırası.
        /// </summary>
        private static TowerSpec TargetTower(TowerType t, int structLevel, int playerLevel, int ordinal)
        {
            var spec = new TowerSpec(t, structLevel, 0);
            spec.BranchA = spec.BranchB = structLevel - 1; // tek yükseltme (approved #107, #112)
            if (t != TowerType.Wall) spec.BranchC = structLevel - 1;
            int tree = ExpectedTreeLevel(playerLevel);
            if (t == TowerType.Wall) // savunma elementi yalnızca Duvarda (approved #97)
            {
                var defs = Researched(ResearchStat.TowerDefenseElement, tree);
                if (defs.Count > 0) spec.DefElement = defs[ordinal % defs.Count];
                return spec;
            }
            if (t != TowerType.Archer) return spec;
            var atk = Researched(ResearchStat.TowerAttackElement, tree);
            var els = atk.FindAll(e => !ContentCatalog.IsScience(e)); var scs = atk.FindAll(ContentCatalog.IsScience);
            if (els.Count < 2) els.Insert(0, TowerElement.None); // az element varken bazı kuleler boş kalır
            if (scs.Count < 2) scs.Insert(0, TowerElement.None);
            var el = els[ordinal / 2 % els.Count]; var sc = scs[ordinal / 2 % scs.Count];
            bool useSc = ordinal % 2 == 1; // sırayla element / bilim; seçilen boşsa öteki
            if (useSc ? sc == TowerElement.None : el == TowerElement.None) useSc = !useSc;
            if (useSc) spec.Science = sc; else spec.Element = el;
            return spec;
        }

        /// <summary>Ağaç seviyesine kadar araştırılmış elementler (araştırma seviyesi sırasıyla).</summary>
        private static List<TowerElement> Researched(ResearchStat stat, int tree)
        {
            var found = new List<KeyValuePair<int, TowerElement>>();
            foreach (var d in ResearchCatalog.All) if (d.Stat == stat && d.Level <= tree) found.Add(new KeyValuePair<int, TowerElement>(d.Level * 16 + d.Permille, (TowerElement)d.Permille));
            found.Sort((a, b) => a.Key.CompareTo(b.Key));
            var r = new List<TowerElement>();
            foreach (var kv in found) if (!r.Contains(kv.Value)) r.Add(kv.Value);
            return r;
        }

        private static bool AdjacentRoad(VillageLayout l, GridPos p) => l.HasAdjacentRoad(p);
    }
}
