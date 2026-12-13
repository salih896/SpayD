using System;
using System.Collections.Generic;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Combat
{
    public enum StructKind { Tower = 0, Building = 1 }

    public sealed class SimStructure
    {
        public int Id; public GridPos Pos; public StructKind Kind;
        public TowerType TowerType; public BuildingType BuildingType;
        public int Level, Hp, MaxHp, StartHp;
        public bool Alive = true, Disabled, IsResource, IsDepot;
        public bool Dormant; // boss köyü: uyanana kadar ateş etmez, hedef olmaz, hasar almaz (approved #172)
        public ResourceType Stores;
        public int Cooldown;   // mili-tick (1000 = 1 adım); ateş edince artar (istemci atış görseli bunu izler)
        public TowerElement Element, Science, DefElement;
        public int IntervalPct = 100, DamagePct = 100, RangePct = 100, ArmorPct; // kule geliştirme dalları (Duvar: zırh)
        public int CenterX => Pos.X * 1000;
        public int CenterY => Pos.Y * 1000;
    }

    public sealed class SimSoldier
    {
        public int Id; public SoldierType Type; public int Level;
        public readonly List<GridPos> Trapped = new List<GridPos>(); // bu askeri etkilemiş tuzaklar
        public bool Boss; // kuşatma bossu (approved #177)
        public bool Champion; // Lonca Askeri ya da boss: stoktan gelmez, kayıp/dönüş sayımına girmez
        public int Hp, MaxHp, Attack, IntervalTicks, RangeMilli, SpeedMilli, ArmorPct, FireResistPct, SplashMilli;
        public bool Flying, Mounted, Alive = true, Idle;
        public int X, Y;                       // mili-hücre
        public int TargetId = -1;
        public int Phase;                      // 0: girişe yürüyor, 1: yolda / uçuyor
        public GridPos Entrance, LastCell;
        public List<GridPos> Path; public int PathIndex;
        public int Cooldown, SlowUntil, BurnUntil, BurnPerTick;
        public int RootUntil, AttackCount, NextHealTick, FairyWindowEnd, FairyHeals;
        public int FreezeStacks, FreezeUntil;              // Buz kulesi yığını
        public TowerElement AtkElement, DefElement;        // asker saldırı / savunma elementi
        public int PoisonUntil, PoisonPerTick, WeakUntil, WeakPct; // Zehir kulesi
        public SoldierPerks Perks = new SoldierPerks();
        /// <summary>Yolda kapladığı şerit (Dev/Mancınık 2, diğerleri 1; yol 3 şerit). Cell: tuttuğu yol karesi.</summary>
        public int Slots = 1, Lane = -1, Stagger;
        public bool HasCell;
        public GridPos Cell;
        /// <summary>Görsel yana kayma (mili-hücre): şeride göre yolun ortasından sapma. Menzil/çarpışma hesabı X,Y ile yapılır.</summary>
        public int OffX, OffY;
    }

    /// <summary>
    /// Deterministik savaş simülasyonu (10 tick/sn, tamsayı, float yok). Defans düzeni savaş başında değişmez kabul edilir.
    /// Köy sahibinin askerleri savaşmaz; yalnızca kuleler savunur (GDD Bölüm 13).
    /// Aynı girdi + aynı komutlar = aynı sonuç (sunucu otoritesi için).
    /// </summary>
    /// <summary>Boss kuşatması (approved #177): köye zamanlı dalgalar ve boss gelir; oyuncu kuleleri ve üç köy gücüyle savunur.</summary>
    public sealed class SiegeSpec
    {
        public SoldierType Boss; public int Level = 1, HpPct = 100, AtkPct = 100, ArmorAdd, SpawnTick = 200;
        public TowerElement Element;
        public SoldierType Summon; public int SummonCount, SummonEvery;  // boss adam çağırır
        public int RoarEvery;                                            // kükreme: kuleler 2 sn susar
        public List<(int Tick, SoldierType Type, int X)> Waves = new List<(int, SoldierType, int)>();
    }

    public enum SiegePower { Meteor, Frost, Repair }

    public sealed class BattleSim
    {
        public const int TicksPerSecond = 10;
        public const int TimeLimitTicks = 3 * 60 * TicksPerSecond;   // GEÇİCİ: 3 dakika
        public const int InjuredHpPct = 25;                          // GEÇİCİ: bu veya altı = yaralı = kayıp
        public const int RetreatLossPct = 25;                        // GDD Bölüm 15
        public const int LootCapPct = 70;                            // GDD Bölüm 18

        private readonly DefenseSetup setup;
        private readonly List<SimStructure> structures = new List<SimStructure>();
        private readonly List<SimSoldier> soldiers = new List<SimSoldier>();
        private readonly Dictionary<SoldierType, int> stock = new Dictionary<SoldierType, int>();
        private readonly Dictionary<SoldierType, int> levels;
        private readonly HashSet<GridPos> roads;
        private readonly List<SimStructure> roadWalls = new List<SimStructure>(); // yolu kapatan duvarlar (approved #106)
        private readonly List<GridPos> entrances;
        private readonly DeterministicRng rng;
        private readonly int size;

        public int Tick { get; private set; }
        public bool Finished { get; private set; }
        public bool Retreated { get; private set; }
        public IReadOnlyList<SimStructure> Structures => structures;
        public IReadOnlyList<SimSoldier> Soldiers => soldiers;
        public static int TowerTypeCount => System.Enum.GetValues(typeof(TowerType)).Length;
        public int StockOf(SoldierType t) => t == Hero ? (ChampionLevel > 0 && !championOut ? 1 : 0) : stock.TryGetValue(t, out var n) ? n : 0;

        /// <summary>Saldıranın araştırma bonusları (Deploy'dan önce atanır).</summary>
        public CombatMods AttackerMods = new CombatMods();
        /// <summary>Lonca Askeri (approved #182): savaşta bir kez Deploy(Hero, ...) ile gönderilir; ordudan sayılmaz, ölse de sonraki savaşta hazırdır.</summary>
        public static readonly SoldierType Hero = (SoldierType)ContentCatalog.SoldierTypeCount;
        /// <summary>Level &gt; 0 ise lonca askeri vardır; Type: sınıfının davrandığı asker türü, Pct: o türün can ve hasarına göre gücü (%).</summary>
        public int ChampionLevel, ChampionPct = 100;
        public SoldierType ChampionType = SoldierType.Swordsman;
        private bool championOut;

        /// <summary>Savaş ortası sürpriz (approved #172); null = etki yok. Deploy'dan önce atanır.</summary>
        public BattleTwist Twist;
        /// <summary>"Kırılgan" vuruş sayısı: donmuş askere şimşek 2 kat vurur (Buz + Şimşek, approved #172).</summary>
        public int Combos { get; private set; }
        /// <summary>Tetiklenen tuzak türleri (bit = TrapType); ansiklopedi bunu okur.</summary>
        public int TrapsSeen { get; private set; }
        private int dormantLeft;

        /// <summary>Saldıranın tür başına verdiği gerçek hasar (kalan candan fazlası sayılmaz; savaş sonu özeti).</summary>
        public readonly long[] DamageByType = new long[ContentCatalog.SoldierTypeCount];

        // ---------- Tekrar (approved #137): aynı girdi + aynı komutlar = aynı savaş ----------
        private struct Command { public int Tick; public SoldierType Type; public int X, Row; public bool Retreat, Power; }
        private readonly List<Command> log = new List<Command>();
        private readonly Dictionary<SoldierType, int> startStock;
        private readonly int seed;
        private List<Command> script;
        private int scriptAt;
        public bool IsReplay => script != null;
        // savaş kodu (BattleCode) için girdiler
        public DefenseSetup Setup => setup;
        internal IReadOnlyDictionary<SoldierType, int> StartStock => startStock;
        internal int Seed => seed;
        internal int LevelOf(SoldierType t) => levels != null && levels.TryGetValue(t, out var l) ? Math.Max(1, l) : 1;

        /// <summary>Bu savaşı baştan oynatan kopya; komutlar kendi adımlarında kendiliğinden verilir.</summary>
        public BattleSim NewReplay() => new BattleSim(setup, startStock, levels, seed)
        {
            AttackerMods = AttackerMods, AttackerElements = AttackerElements, ChampionLevel = ChampionLevel, ChampionType = ChampionType, ChampionPct = ChampionPct, Twist = Twist, Siege = Siege,
            script = new List<Command>(script ?? log)
        };

        /// <summary>Sunucuya gidecek komut metni (Aşama 7): "tick,tür,x,satır" veya "tick,R" (geri çekil), ";" ile ayrılır.</summary>
        public string CommandsText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in log)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(c.Tick).Append(',');
                if (c.Retreat) sb.Append('R'); else if (c.Power) sb.Append("P,").Append((int)c.Type).Append(',').Append(c.Row * 100 + c.X); else sb.Append((int)c.Type).Append(',').Append(c.X).Append(',').Append(c.Row);
            }
            return sb.ToString();
        }

        public const int MaxCommands = 2000;

        /// <summary>
        /// Sunucu: güvenilmeyen komut metnini bu (henüz başlamamış) savaşa tekrar olarak yükler. Bozuk, sırasız, süre dışı
        /// veya çok uzun metin reddedilir. Geçerli biçimdeki ama kurala aykırı komutlar (stokta olmayan asker, yasak alan) Deploy'da zaten düşer.
        /// </summary>
        public bool TryLoadCommands(string text, out string error)
        {
            error = null;
            if (Tick != 0 || script != null || log.Count > 0) { error = "Savaş başlamış"; return false; }
            var list = new List<Command>();
            if (!string.IsNullOrEmpty(text))
            {
                var parts = text.Split(';');
                if (parts.Length > MaxCommands) { error = "Çok fazla komut"; return false; }
                int last = 0;
                foreach (var p in parts)
                {
                    var f = p.Split(',');
                    if (f.Length < 2 || !int.TryParse(f[0], out int tick) || tick < last || tick > TimeLimitTicks) { error = "Bozuk komut"; return false; }
                    last = tick;
                    if (f.Length == 2 && f[1] == "R") { list.Add(new Command { Tick = tick, Retreat = true }); continue; }
                    if (f.Length == 4 && f[1] == "P")
                    {
                        if (!int.TryParse(f[2], out int pk) || !int.TryParse(f[3], out int cell) || pk < 0 || pk > 2 || cell < 0 || cell % 100 >= size || cell / 100 >= size) { error = "Bozuk komut"; return false; }
                        list.Add(new Command { Tick = tick, Power = true, Type = (SoldierType)pk, X = cell % 100, Row = cell / 100 });
                        continue;
                    }
                    if (f.Length != 4 || !int.TryParse(f[1], out int ty) || !int.TryParse(f[2], out int x) || !int.TryParse(f[3], out int row)
                        || ty < 0 || ty > ContentCatalog.SoldierTypeCount) { error = "Bozuk komut"; return false; }
                    list.Add(new Command { Tick = tick, Type = (SoldierType)ty, X = x, Row = row });
                }
            }
            script = list;
            return true;
        }

        private void RunScript()
        {
            for (; script != null && scriptAt < script.Count && script[scriptAt].Tick <= Tick; scriptAt++)
            {
                var c = script[scriptAt];
                if (c.Retreat) Retreat(); else if (c.Power) UsePower((SiegePower)(int)c.Type, c.X, c.Row); else Deploy(c.Type, c.X, c.Row, out _);
            }
        }
        /// <summary>Saldıranın asker türü başına (saldırı, savunma) elementi; Deploy'da askere yazılır.</summary>
        public Dictionary<SoldierType, (TowerElement atk, TowerElement def)> AttackerElements = new Dictionary<SoldierType, (TowerElement, TowerElement)>();

        public BattleSim(DefenseSetup defense, Dictionary<SoldierType, int> attackerStock,
                         Dictionary<SoldierType, int> soldierLevels, int seed)
        {
            setup = defense;
            size = defense.Layout.Size;
            levels = soldierLevels ?? new Dictionary<SoldierType, int>();
            rng = new DeterministicRng(seed);
            this.seed = seed;
            startStock = new Dictionary<SoldierType, int>(attackerStock);
            foreach (var kv in attackerStock) if (kv.Value > 0) stock[kv.Key] = kv.Value;

            roads = new HashSet<GridPos>(defense.Layout.CellsOf(CellKind.Road));
            entrances = defense.Layout.EntrancePositions();

            foreach (var p in defense.Layout.CellsOf(CellKind.Tower))
            {
                if (!defense.Towers.TryGetValue(p, out var spec)) spec = new TowerSpec(TowerType.Archer);
                var def = ContentCatalog.TowerFor(spec.Type, spec.Element, spec.Science);
                bool wall = spec.Type == TowerType.Wall;
                int max = CombatMods.Apply(ContentCatalog.ScaledDefense(def.Hp, spec.Level) * (wall ? spec.WallHpPct : 100) / 100, defense.Mods.TowerHp);
                int perm = Math.Max(0, Math.Min(100, spec.PermanentDamagePct));
                int start = Math.Max(1, max * (100 - perm) / 100);
                structures.Add(new SimStructure
                {
                    Id = structures.Count, Pos = p, Kind = StructKind.Tower, TowerType = spec.Type, Level = spec.Level, Element = spec.Element, Science = spec.Science, DefElement = spec.DefElement,
                    IntervalPct = wall ? 100 : spec.IntervalPct, DamagePct = wall ? 100 : spec.DamagePct, RangePct = wall ? 100 : spec.RangePct, ArmorPct = Math.Min(70, (wall ? spec.WallArmorPct : 0) + defense.Mods.TowerArmor),
                    MaxHp = max, Hp = start, StartHp = start, Disabled = perm >= 70
                });
                if (defense.Layout.IsWall(p)) roadWalls.Add(structures[structures.Count - 1]);
                if (defense.Dormant.Contains(p)) { structures[structures.Count - 1].Dormant = true; dormantLeft++; }
            }
            foreach (var p in defense.Layout.CellsOf(CellKind.Building))
            {
                if (!defense.Buildings.TryGetValue(p, out var spec)) spec = new BuildingSpec(BuildingType.VillagerHouse);
                var def = ContentCatalog.Building(spec.Type);
                int max = CombatMods.Apply(ContentCatalog.ScaledDefense(def.Hp, spec.Level), defense.Mods.BuildingHp);
                structures.Add(new SimStructure
                {
                    Id = structures.Count, Pos = p, Kind = StructKind.Building, BuildingType = spec.Type, Level = spec.Level,
                    MaxHp = max, Hp = max, StartHp = max, IsResource = def.IsResource, IsDepot = def.IsDepot, Stores = def.Stores
                });
            }
        }

        // ---------- Komutlar ----------
        public bool Deploy(SoldierType type, int x, int row, out string error)
        {
            error = null;
            if (Finished) { error = "Savaş bitti"; return false; }
            if (x < 0 || x >= size || row < 1 || row > VillageLayout.AttackZoneRows) { error = "Gönderim alanı dışı"; return false; }
            if (StockOf(type) <= 0) { error = "Bu türden asker kalmadı"; return false; }
            bool hero = type == Hero;
            var def = ContentCatalog.Soldier(hero ? ChampionType : type);
            if (!def.Flying && entrances.Count == 0) { error = "Savunmada giriş yok"; return false; }
            if (hero)
            {
                championOut = true; Spawn(ChampionType, ChampionLevel, x, row, true);
                var h = soldiers[soldiers.Count - 1]; h.MaxHp = h.Hp = (int)Math.Min(int.MaxValue, (long)h.MaxHp * ChampionPct / 100); h.Attack = (int)((long)h.Attack * ChampionPct / 100);
                log.Add(new Command { Tick = Tick, Type = type, X = x, Row = row });
                return true;
            }

            int lvl = levels.TryGetValue(type, out var l) ? Math.Max(1, l) : 1;
            Spawn(type, lvl, x, row, false);
            stock[type] = StockOf(type) - 1;
            log.Add(new Command { Tick = Tick, Type = type, X = x, Row = row });
            return true;
        }

        private void Spawn(SoldierType type, int lvl, int x, int row, bool champion)
        {
            var def = ContentCatalog.Soldier(type);
            var perks = SoldierAbilities.PerksFor(type, lvl);
            var s = new SimSoldier
            {
                Id = soldiers.Count, Type = type, Level = lvl, Perks = perks, Champion = champion,
                MaxHp = CombatMods.Apply(ContentCatalog.Scaled(def.Hp, lvl), AttackerMods.SoldierHp), Attack = CombatMods.Apply(ContentCatalog.Scaled(def.Attack, lvl), AttackerMods.SoldierDamage),
                IntervalTicks = def.IntervalTicks, RangeMilli = def.RangeMilli * (100 + perks.RangePct) / 100, SpeedMilli = def.SpeedMilli * (100 + perks.SpeedPct) / 100,
                ArmorPct = Math.Min(80, def.ArmorPct + perks.ArmorAdd + AttackerMods.SoldierArmor), FireResistPct = def.FireResistPct, SplashMilli = def.SplashMilli + perks.SplashAdd,
                Flying = def.Flying, Mounted = def.Mounted,
                // aynı noktaya basılı tutunca askerler üst üste doğmasın: kimliğe bağlı küçük dağılım (±0,2 kare, deterministik)
                X = x * 1000 + ((soldiers.Count * 37) % 400 - 200), Y = -row * 1000 + ((soldiers.Count * 53 + 211) % 400 - 200), Phase = def.Flying ? 1 : 0
            };
            s.Hp = s.MaxHp;
            if (AttackerElements.TryGetValue(type, out var el)) { s.AtkElement = el.atk; s.DefElement = el.def; }
            s.Slots = RoadSlots(type);
            // her asker kendi temposunda yürür (±%6, kimliğe bağlı, deterministik): aynı anda gönderilenler blok gibi ilerlemez
            s.SpeedMilli = Math.Max(1, s.SpeedMilli * (94 + (s.Id * 7) % 13) / 100);
            if (def.Flying) { s.OffX = (s.Id % 3 - 1) * 250; s.OffY = (s.Id / 3 % 3 - 1) * 250; } // uçanlar üst üste binmesin (görsel)
            if (!def.Flying)
            {
                long best = long.MaxValue;
                foreach (var e in entrances)
                {
                    long d = CombatMath.DistSq(s.X, s.Y, e.X * 1000, 0);
                    if (d < best) { best = d; s.Entrance = e; }
                }
                s.LastCell = s.Entrance;
            }
            soldiers.Add(s);
        }

        /// <summary>Geri çekilme: savaş hemen biter; sağlıklı gönderilmiş askerlerin %25'i tohumlu rastgele seçimle feda edilir.</summary>
        public void Retreat()
        {
            if (Finished) return;
            log.Add(new Command { Tick = Tick, Retreat = true });
            Retreated = true;
            Finished = true;
        }

        // ---------- Boss kuşatması ----------
        public SiegeSpec Siege;
        public SimSoldier BossUnit { get; private set; }
        public int SiegeWave { get; private set; } // çıkan dalga askeri sayısı
        public bool BossEnraged { get; private set; }
        public bool BossDead => BossUnit != null && !BossUnit.Alive;
        public const int PowerEvery = 120, MaxPowers = 4, PowerRadius = 1600;
        private int powersUsed, roarUntil;
        public bool Roaring => Tick < roarUntil;
        /// <summary>Kullanılabilir güç: 2 ile başlar, 12 savaş saniyesinde bir artar, en çok 4 birikir.</summary>
        public int Powers => Siege == null ? 0 : Math.Min(MaxPowers, 2 + Tick / PowerEvery - powersUsed);

        /// <summary>Köy gücü: Göktaşı alan hasarı, Ayaz dondurur, Onarım yapıları iyileştirir. Aynı komutlar sunucuda da işler.</summary>
        public bool UsePower(SiegePower k, int x, int y)
        {
            if (Finished || Siege == null || x < 0 || y < 0 || x >= size || y >= size || Powers <= 0) return false;
            powersUsed = 2 + Tick / PowerEvery - Powers + 1; // biriken fazlası yanmış sayılır
            log.Add(new Command { Tick = Tick, Power = true, Type = (SoldierType)(int)k, X = x, Row = y });
            const long r2 = (long)PowerRadius * PowerRadius;
            if (k == SiegePower.Repair)
            {
                foreach (var st in structures) if (st.Alive && CombatMath.DistSq(st.CenterX, st.CenterY, x * 1000, y * 1000) <= r2) st.Hp = Math.Min(st.MaxHp, st.Hp + st.MaxHp * 35 / 100);
                return true;
            }
            foreach (var s in soldiers)
            {
                if (!s.Alive || CombatMath.DistSq(s.X, s.Y, x * 1000, y * 1000) > r2) continue;
                if (k == SiegePower.Frost) { s.RootUntil = Math.Max(s.RootUntil, Tick + (s.Boss ? 25 : 50)); s.SlowUntil = Math.Max(s.SlowUntil, Tick + 80); }
                else { s.Hp -= s.MaxHp * (s.Boss ? 4 : 60) / 100; if (s.Hp <= 0) { s.Hp = 0; s.Alive = false; } }
            }
            return true;
        }

        private void StepSiege()
        {
            for (; SiegeWave < Siege.Waves.Count && Siege.Waves[SiegeWave].Tick <= Tick; SiegeWave++)
                SpawnFoe(Siege.Waves[SiegeWave].Type, Siege.Waves[SiegeWave].X);
            if (BossUnit == null)
            {
                if (Tick < Siege.SpawnTick) return;
                var b = SpawnFoe(Siege.Boss, size / 2);
                b.Boss = true; b.MaxHp = b.Hp = (int)Math.Min(int.MaxValue, (long)b.MaxHp * Siege.HpPct / 100); b.Attack = (int)((long)b.Attack * Siege.AtkPct / 100);
                b.ArmorPct = Math.Min(80, b.ArmorPct + Siege.ArmorAdd); b.AtkElement = b.DefElement = Siege.Element; b.SpeedMilli = Math.Max(1, b.SpeedMilli * 80 / 100);
                BossUnit = b; return;
            }
            if (!BossUnit.Alive) return;
            int age = Tick - Siege.SpawnTick;
            if (Siege.SummonEvery > 0 && age % Siege.SummonEvery == 0) for (int i = 0; i < Siege.SummonCount; i++) SpawnFoe(Siege.Summon, (size / 2 + i * 2 + 1) % size);
            if (Siege.RoarEvery > 0 && age % Siege.RoarEvery == 0) roarUntil = Tick + 20;
            if (!BossEnraged && BossUnit.Hp * 2L <= BossUnit.MaxHp) { BossEnraged = true; BossUnit.Attack = BossUnit.Attack * 140 / 100; BossUnit.SpeedMilli = BossUnit.SpeedMilli * 125 / 100; }
        }

        private SimSoldier SpawnFoe(SoldierType t, int x)
        {
            Spawn(t, Siege.Level, x, 1 + soldiers.Count % VillageLayout.AttackZoneRows, true);
            return soldiers[soldiers.Count - 1];
        }

        // ---------- Adım ----------
        public void Step()
        {
            if (Finished) return;
            RunScript();
            if (Finished) return; // tekrar: geri çekilme anı
            if (Siege != null) StepSiege();
            StepTowers();
            for (int i = 0; i < soldiers.Count; i++) StepSoldier(soldiers[i]);
            for (int i = roadWalls.Count - 1; i >= 0; i--) // yıkılan duvarın karesi yürünebilir yol olur
                if (!roadWalls[i].Alive) { roads.Add(roadWalls[i].Pos); roadWalls.RemoveAt(i); }
            if (dormantLeft > 0) WakeDormant();
            Tick++;
            CheckFinish();
        }

        /// <summary>Boss köyü ikinci aşaması: uyanık yapıların yarısı yıkılınca uyuyan kuleler çalışmaya başlar.</summary>
        private void WakeDormant()
        {
            int total = 0, down = 0;
            foreach (var st in structures) if (!st.Dormant) { total++; if (!st.Alive) down++; }
            if (down * 2 < total) return;
            foreach (var st in structures) st.Dormant = false;
            foreach (var s in soldiers) if (s.Alive) { s.Idle = false; s.TargetId = -1; }
            dormantLeft = 0;
        }

        private void CheckFinish()
        {
            bool anyStruct = false;
            for (int i = 0; i < structures.Count; i++) if (structures[i].Alive) { anyStruct = true; break; }
            if (!anyStruct || Tick >= TimeLimitTicks) { Finished = true; return; }
            if (Siege != null) { if (BossDead) Finished = true; return; } // boss ölünce kuşatma biter

            int stockLeft = StockOf(Hero);
            foreach (var kv in stock) stockLeft += kv.Value;
            if (stockLeft > 0) return;

            bool anyActive = false;
            for (int i = 0; i < soldiers.Count; i++)
                if (soldiers[i].Alive && !soldiers[i].Idle && soldiers[i].Attack > 0) { anyActive = true; break; }
            if (!anyActive) Finished = true;
        }

        /// <summary>
        /// Kule hedefi (kullanıcı kararı 15.11.2026): menzildeki vurulabilir askerlerden önce yakın dövüşçüler, yoksa uzaktan
        /// saldıranlar/uçanlar; aynı grupta canı yüzde olarak en az olan. Eşitlikte en yakın, sonra kimlik (deterministik).
        /// </summary>
        private SimSoldier PickTowerTarget(SimStructure t, TowerDef def, SimSoldier exclude = null)
        {
            long range = (long)def.RangeMilli * t.RangePct / 100;
            long r2 = range * range;
            SimSoldier best = null; int bestCls = int.MaxValue; long bestPct = long.MaxValue, bestD = long.MaxValue;
            for (int j = 0; j < soldiers.Count; j++)
            {
                var s = soldiers[j];
                if (!s.Alive || s == exclude) continue;
                if (s.Flying && !def.CanHitAir) continue;
                long d = CombatMath.DistSq(t.CenterX, t.CenterY, s.X, s.Y);
                if (d > r2) continue;
                int cls = s.Type == SoldierType.Shieldbearer ? -1 : IsMelee(s) ? 0 : 1; // Kalkanlı kule ateşini üstüne çeker
                long pct = (long)s.Hp * 1000 / Math.Max(1, s.MaxHp);
                bool better = cls < bestCls || (cls == bestCls && (pct < bestPct || (pct == bestPct && (d < bestD || (d == bestD && best != null && s.Id < best.Id)))));
                if (best == null || better) { best = s; bestCls = cls; bestPct = pct; bestD = d; }
            }
            return best;
        }

        /// <summary>Kulenin şu anki hedefi (istemcide atış görseli için; simülasyonla aynı kural).</summary>
        public SimSoldier TowerTargetOf(SimStructure t)
        {
            if (t == null || t.Kind != StructKind.Tower || t.Dormant) return null;
            return PickTowerTarget(t, ContentCatalog.TowerFor(t.TowerType, t.Element, t.Science));
        }

        /// <summary>Ok elementinin 2. okunun hedefi: menzildeki başka asker, yoksa ilk hedef (istemci görseli de bunu kullanır).</summary>
        public SimSoldier SecondArrowTarget(SimStructure t, SimSoldier first)
        {
            if (t == null || first == null) return null;
            return PickTowerTarget(t, ContentCatalog.TowerFor(t.TowerType, t.Element, t.Science), first) ?? first;
        }

        private bool Within(int from, int to) => Tick >= from && Tick < to;
        /// <summary>Kuleler şu an susturulmuş mu / hırslı mı (istemci duyurusu).</summary>
        public bool TowersSilent => Roaring || Twist != null && Within(Twist.SilenceFrom, Twist.SilenceTo);
        public bool TowersRaging => Twist != null && Within(Twist.RageFrom, Twist.RageTo);

        private int TwistDamage(int dmg) => TowersRaging ? dmg * BattleTwist.RagePct / 100 : dmg;

        private void StepTowers()
        {
            if (TowersSilent) return;
            for (int i = 0; i < structures.Count; i++)
            {
                var t = structures[i];
                if (!t.Alive || t.Kind != StructKind.Tower || t.Disabled || t.Dormant) continue;
                if (t.Cooldown > 0) { t.Cooldown -= 1000; continue; }
                var def = ContentCatalog.TowerFor(t.TowerType, t.Element, t.Science);
                var cyc = ContentCatalog.CycleElement(t.Element, t.Science);
                if (def.Attack <= 0) continue; // Duvar ateş etmez
                var best = PickTowerTarget(t, def);
                if (best == null) continue;
                for (int arrow = 0; arrow <= def.ExtraArrows; arrow++) // Ok elementi: 2 ok
                {
                    var tgt = arrow == 0 ? best : (PickTowerTarget(t, def, best) ?? best);
                    if (!tgt.Alive) break;
                    int dmg = CombatMods.Apply(CombatMath.TowerDamage(def, t.Level, tgt.Flying, tgt.Mounted, tgt.ArmorPct), setup.Mods.TowerDamage) * t.DamagePct / 100;
                    if (t.Element == TowerElement.Fire) dmg = dmg * (100 - tgt.FireResistPct) / 100;
                    dmg = TwistDamage(dmg * CombatMath.ElementPct(cyc, tgt.DefElement) / 100); // element döngüsü / direnç
                    if (t.Element == TowerElement.Lightning && tgt.FreezeStacks > 0 && Tick < tgt.FreezeUntil) { dmg *= 2; Combos++; } // Kırılgan: donmuşa şimşek 2 kat (approved #172)
                    // Ok: kritik (deterministik: adım/kule/asker kimliğinden)
                    if (def.CritPct > 0 && (Tick * 31 + t.Id * 17 + tgt.Id * 7) % 100 < def.CritPct) dmg = dmg * def.CritMultPct / 100;
                    // Buz: aynı askere 3 sn içinde tekrar vurdukça yığın artar, her yığın +% hasar
                    if (def.FreezeStackPct > 0)
                    {
                        tgt.FreezeStacks = Tick < tgt.FreezeUntil ? Math.Min(def.FreezeMaxStacks, tgt.FreezeStacks + 1) : 1;
                        tgt.FreezeUntil = Tick + 30;
                        dmg = dmg * (100 + def.FreezeStackPct * (tgt.FreezeStacks - 1)) / 100;
                    }
                    dmg = Math.Max(1, dmg);
                    if (def.OneShotKill) dmg = Math.Max(dmg, tgt.Hp * 4); // Balista: hasar azaltıcılardan sonra da öldürsün (approved #121)
                    Hit(tgt, dmg);
                    ApplyOnHit(tgt, def, dmg);
                    if (def.ChainCount > 0) Chain(t, tgt, def, cyc);
                    if (def.SplashMilli > 0)
                    {
                        long sr2 = (long)def.SplashMilli * def.SplashMilli;
                        for (int j = 0; j < soldiers.Count; j++)
                        {
                            var o = soldiers[j];
                            if (o == tgt || !o.Alive) continue;
                            if (o.Flying && !def.CanHitAir) continue;
                            if (CombatMath.DistSq(tgt.X, tgt.Y, o.X, o.Y) <= sr2) { int sd = Math.Max(1, dmg / 2 * CombatMath.ElementPct(cyc, o.DefElement) / CombatMath.ElementPct(cyc, tgt.DefElement)); Hit(o, sd); ApplyOnHit(o, def, sd); }
                        }
                    }
                }
                // aralık mili-tick; artık süre bir sonraki atışa taşınır (geliştirme dalı aralığı kısaltır)
                int interval = Math.Max(1100, def.IntervalTicks * 1000 * (t.Element == TowerElement.Fire ? 100 : t.IntervalPct) / 100); // Ateş hep 7 sn (approved #113)
                t.Cooldown += interval - 1000;
            }
        }

        /// <summary>Vuruş sonrası element etkileri: yavaşlatma, yanma, zehir + zayıflatma.</summary>
        private void ApplyOnHit(SimSoldier s, TowerDef def, int dmg)
        {
            if (!s.Alive) return;
            if (def.SlowTicks > 0) s.SlowUntil = Math.Max(s.SlowUntil, Tick + def.SlowTicks);
            if (def.BurnTicks > 0)
            {
                int per = Math.Max(1, dmg * def.BurnPermille / 1000 * (100 - s.FireResistPct) / 100);
                if (Tick >= s.BurnUntil || per > s.BurnPerTick) s.BurnPerTick = per;
                s.BurnUntil = Math.Max(s.BurnUntil, Tick + def.BurnTicks);
            }
            if (def.PoisonTicks > 0)
            {
                int per = Math.Max(1, dmg * def.PoisonPermille / 1000);
                if (Tick >= s.PoisonUntil || per > s.PoisonPerTick) s.PoisonPerTick = per;
                s.PoisonUntil = Tick + def.PoisonTicks;
                s.WeakUntil = Tick + def.PoisonTicks; s.WeakPct = def.WeakenPct;
            }
        }

        /// <summary>Şimşek sıçraması: son vurulandan 2 hücre içindeki en yakın canlı askere (uzaklık, sonra liste sırası; deterministik).
        /// Hasar her sıçramada vurulan askerin kendi zırhı/elementiyle hesaplanır, %70 (kritik ve buz yığını yalnız ilk hedefte).</summary>
        private void Chain(SimStructure t, SimSoldier from, TowerDef def, TowerElement cyc)
        {
            var hit = new HashSet<int> { from.Id };
            var cur = from;
            for (int n = 0; n < def.ChainCount; n++)
            {
                SimSoldier next = null; long bestD = 2000L * 2000L + 1;
                for (int j = 0; j < soldiers.Count; j++)
                {
                    var o = soldiers[j];
                    if (!o.Alive || hit.Contains(o.Id) || (o.Flying && !def.CanHitAir)) continue;
                    long d = CombatMath.DistSq(cur.X, cur.Y, o.X, o.Y);
                    if (d < bestD) { bestD = d; next = o; }
                }
                if (next == null) return;
                int dmg = CombatMods.Apply(CombatMath.TowerDamage(def, t.Level, next.Flying, next.Mounted, next.ArmorPct), setup.Mods.TowerDamage) * t.DamagePct / 100;
                if (t.Element == TowerElement.Fire) dmg = dmg * (100 - next.FireResistPct) / 100;
                dmg = TwistDamage(dmg * CombatMath.ElementPct(cyc, next.DefElement) / 100 * 70 / 100);
                Hit(next, Math.Max(1, dmg));
                hit.Add(next.Id);
                cur = next;
            }
        }

        private void Hit(SimSoldier s, int dmg)
        {
            if (s.Perks.DmgTakenPermille > 0) dmg = Math.Max(1, dmg * (1000 - s.Perks.DmgTakenPermille) / 1000);
            s.Hp -= dmg;
            if (s.Hp <= 0) { s.Hp = 0; s.Alive = false; ReleaseCell(s); }
        }

        /// <summary>Bir askeri 20 tick içinde en çok kaç Peri iyileştirir (approved #185): sınırsız üst üste binince yalnız Peri ordusu ölmüyordu. Şifacı sayılmaz.</summary>
        public const int MaxFairyHeals = 2;

        private void StepSoldier(SimSoldier s)
        {
            if (!s.Alive) return;
            if (Tick < s.BurnUntil) { Hit(s, s.BurnPerTick); if (!s.Alive) return; }
            if (Tick < s.PoisonUntil) { Hit(s, s.PoisonPerTick); if (!s.Alive) return; }
            // Yetenekler: yenilenme ve şifa (otomatik)
            if (s.Perks.RegenPermille > 0 && Tick % 10 == 0) s.Hp = Math.Min(s.MaxHp, s.Hp + Math.Max(1, s.MaxHp * s.Perks.RegenPermille / 1000));
            if (s.Perks.HealPermille > 0 && Tick >= s.NextHealTick)
            {
                s.NextHealTick = Tick + 20;
                for (int i = 0; i < soldiers.Count; i++)
                {
                    var o = soldiers[i];
                    if (!o.Alive || CombatMath.DistSq(s.X, s.Y, o.X, o.Y) > 2000L * 2000L) continue;
                    if (s.Type == SoldierType.Fairy)
                    {
                        if (Tick >= o.FairyWindowEnd) { o.FairyWindowEnd = Tick + 20; o.FairyHeals = 0; }
                        if (++o.FairyHeals > MaxFairyHeals) continue;
                    }
                    o.Hp = Math.Min(o.MaxHp, o.Hp + Math.Max(1, o.MaxHp * s.Perks.HealPermille / 1000));
                }
            }

            SimStructure target = (s.TargetId >= 0 && structures[s.TargetId].Alive) ? structures[s.TargetId] : null;
            if (target == null)
            {
                target = ChooseTarget(s);
                if (target == null) { s.Idle = true; s.TargetId = -1; return; }
                s.Idle = false;
                s.TargetId = target.Id;
                PlanPath(s, target);
            }

            long r2 = IsMelee(s) ? (long)MeleeReachMilli * MeleeReachMilli : (long)s.RangeMilli * s.RangeMilli;
            if (s.Phase == 1 && CombatMath.DistSq(s.X, s.Y, target.CenterX, target.CenterY) <= r2)
            {
                if (s.Cooldown > 0) { s.Cooldown--; return; }
                AttackStructure(s, target);
                s.Cooldown = Math.Max(0, s.IntervalTicks - 1);
                return;
            }
            Move(s, target);
        }

        private void AttackStructure(SimSoldier s, SimStructure target)
        {
            var pk = s.Perks;
            int pct = 100;
            bool wallHit = target.Kind == StructKind.Tower && target.TowerType == TowerType.Wall;
            if (target.Kind == StructKind.Tower && !wallHit) pct += pk.VsTowerPct;
            if (wallHit) pct += pk.VsWallPct; else if (s.Type == SoldierType.Ram) pct -= 50; // koçbaşı: duvar dışına yarı hasar
            if (target.IsResource) pct += pk.VsResourcePct;
            if (s.Hp * 2 < s.MaxHp) pct += pk.LowHpAtkPct;
            if (Tick < s.WeakUntil) pct -= s.WeakPct; // zehir: zayıflatma
            int dmg = s.Attack * Math.Max(10, pct) / 100;
            s.AttackCount++;
            if (pk.FirstHitMultPct > 0 && s.AttackCount == 1) dmg = dmg * pk.FirstHitMultPct / 100;
            if (pk.EveryN > 0 && s.AttackCount % pk.EveryN == 0) dmg = dmg * pk.EveryMultPct / 100;
            if (dmg <= 0) return; // Şifacı saldırmaz
            Damage(s, target, AgainstDefense(s, target, dmg));
            if (s.SplashMilli > 0)
            {
                long sr2 = (long)s.SplashMilli * s.SplashMilli;
                for (int i = 0; i < structures.Count; i++)
                {
                    var o = structures[i];
                    if (o == target || !o.Alive) continue;
                    if (CombatMath.DistSq(target.CenterX, target.CenterY, o.CenterX, o.CenterY) <= sr2)
                        Damage(s, o, AgainstDefense(s, o, dmg / 2)); // her yapının kendi zırhı ve elementi
                }
            }
            if (s.Type == SoldierType.Bomber) { s.Hp = 0; s.Alive = false; ReleaseCell(s); } // patladı
        }

        /// <summary>Yapının zırhı, sonra element döngüsü / direnci; en az 1.</summary>
        private static int AgainstDefense(SimSoldier s, SimStructure st, int dmg)
        {
            if (st.ArmorPct > 0) dmg = dmg * (100 - st.ArmorPct) / 100;
            return Math.Max(1, dmg * CombatMath.ElementPct(s.AtkElement, st.DefElement) / 100);
        }

        private void Damage(SimSoldier s, SimStructure st, int dmg)
        {
            if (st.Dormant) return;
            DamageByType[(int)s.Type] += Math.Min(dmg, st.Hp);
            st.Hp -= dmg;
            if (st.Hp <= 0) { st.Hp = 0; st.Alive = false; }
        }

        private void Move(SimSoldier s, SimStructure target)
        {
            if (!s.Perks.ImmuneSlow && Tick < s.RootUntil) return; // kapan/buz: yerinde
            int speed = (!s.Perks.ImmuneSlow && Tick < s.SlowUntil) ? s.SpeedMilli / 2 : s.SpeedMilli;
            if (speed < 1) speed = 1;
            if (s.Flying) { MoveToward(s, target.CenterX, target.CenterY, speed); return; }

            if (s.Phase == 0)
            {
                int ex = s.Entrance.X * 1000;
                if (CombatMath.DistSq(s.X, s.Y, ex, 0) <= 1000L * 1000L) TakeLane(s, s.Entrance, new GridPos(s.Entrance.X, -1));
                if (MoveToward(s, ex, 0, speed)) { s.Phase = 1; s.LastCell = s.Entrance; StepOnTraps(s, s.Entrance); }
                return;
            }
            if (s.Path == null) return;
            // hedef iki kare arasında değiştiyse: vuracağı kare az önce çıktığı kare olabilir, ortasına döner (yoksa menzil dışında takılıyordu; approved #135)
            if (s.PathIndex >= s.Path.Count) { MoveToward(s, s.LastCell.X * 1000, s.LastCell.Y * 1000, speed); return; }
            var c = s.Path[s.PathIndex];
            TakeLane(s, c, s.LastCell);
            if (!s.Perks.ImmuneSlow) speed = Math.Max(1, speed * (100 - RoadRules.SlowPct(setup.Layout.GetRoadTier(c))) / 100); // yol malzemesi yavaşlatır
            if (MoveToward(s, c.X * 1000, c.Y * 1000, speed)) { s.LastCell = c; s.PathIndex++; StepOnTraps(s, c); }
        }

        private static bool MoveToward(SimSoldier s, int tx, int ty, int speed)
        {
            long dx = tx - s.X, dy = ty - s.Y;
            long d2 = dx * dx + dy * dy;
            if (d2 <= (long)speed * speed) { s.X = tx; s.Y = ty; return true; }
            int d = CombatMath.ISqrt(d2);
            s.X += (int)(dx * speed / d);
            s.Y += (int)(dy * speed / d);
            return false;
        }

        private readonly HashSet<GridPos> usedTraps = new HashSet<GridPos>();

        private readonly HashSet<GridPos> brokenTraps = new HashSet<GridPos>();

        /// <summary>Yalnızca görsel: bu adımlarda tetiklenen tuzaklar (istemci okuyup boşaltır; simülasyonu etkilemez). Type = None: Suikastçı tuzağı bozdu.</summary>
        public readonly List<(GridPos Cell, TrapType Type)> TrapEvents = new List<(GridPos, TrapType)>();

        /// <summary>Tek seferlik tuzak (Patlayıcı) bu savaşta kullanıldı mı (görsel: modeli gizlemek için).</summary>
        public bool TrapUsed(GridPos cell) => usedTraps.Contains(cell) || brokenTraps.Contains(cell);

        /// <summary>Tuzaktan etkilenmeyenler: uçanlar ve Goblin (kullanıcı kararı 27.11.2026, approved #101).</summary>
        private static bool TrapImmune(SimSoldier o) => o.Flying || o.Type == SoldierType.Goblin;

        /// <summary>Tetik alanı 3x3 (approved #172): asker tuzağın kendi ya da komşu karesine basınca tetikler; her tuzak askeri savaşta bir kez etkiler.</summary>
        private void StepOnTraps(SimSoldier s, GridPos at)
        {
            if (setup.Traps.Count == 0) return;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var c = new GridPos(at.X + dx, at.Y + dy);
                    if (!s.Alive || !setup.Traps.ContainsKey(c) || s.Trapped.Contains(c)) continue;
                    s.Trapped.Add(c);
                    ApplyTrap(s, c);
                }
        }

        /// <summary>Tuzak tetikleme (TrapCatalog). Uçanlar ve Goblin etkilenmez, Suikastçı bozar; yol malzemesi hasarı artırır; Patlayıcı savaş başına bir kez.</summary>
        private void ApplyTrap(SimSoldier s, GridPos cell)
        {
            if (TrapImmune(s) || brokenTraps.Contains(cell) || !setup.Traps.TryGetValue(cell, out var trap)) return;
            var d = TrapCatalog.Get(trap);
            if (d == null || (d.OneShot && usedTraps.Contains(cell))) return;
            if (s.Type == SoldierType.Assassin) // Suikastçı tuzağı etkilenmeden bozar (approved #101)
            {
                brokenTraps.Add(cell);
                if (TrapEvents.Count < 64) TrapEvents.Add((cell, TrapType.None));
                return;
            }
            TrapsSeen |= 1 << (int)trap;
            if (TrapEvents.Count < 64) TrapEvents.Add((cell, trap)); // istemci okumazsa sınırsız büyümesin
            int bonus = RoadRules.TrapBonusPct(setup.Layout.GetRoadTier(cell)) * setup.TrapPowerPct / 100;
            if (d.Damage > 0)
            {
                int dmg = d.Damage * bonus / 100;
                if (d.SplashMilli > 0)
                {
                    long r2 = (long)d.SplashMilli * d.SplashMilli;
                    for (int i = 0; i < soldiers.Count; i++)
                    {
                        var o = soldiers[i];
                        if (o.Alive && !TrapImmune(o) && CombatMath.DistSq(cell.X * 1000, cell.Y * 1000, o.X, o.Y) <= r2) Hit(o, CombatMath.ReduceByArmor(dmg, o.ArmorPct));
                    }
                }
                else Hit(s, CombatMath.ReduceByArmor(dmg, s.ArmorPct));
            }
            if (!s.Perks.ImmuneSlow)
            {
                if (d.RootTicks > 0) s.RootUntil = Math.Max(s.RootUntil, Tick + d.RootTicks);
                if (d.SlowTicks > 0) s.SlowUntil = Math.Max(s.SlowUntil, Tick + d.RootTicks + d.SlowTicks);
            }
            if (d.DotTicks > 0)
            {
                int per = d.DotPerTick * bonus / 100;
                if (d.FireDot) per = per * (100 - s.FireResistPct) / 100;
                per = Math.Max(1, per);
                if (Tick >= s.BurnUntil || per > s.BurnPerTick) s.BurnPerTick = per; // zayıf tuzak güçlü yanmayı ezmesin
                s.BurnUntil = Math.Max(s.BurnUntil, Tick + d.DotTicks);
            }
            if (d.ChainCount > 0)
            {
                var hit = new HashSet<int> { s.Id }; var cur = s;
                for (int n = 0; n < d.ChainCount; n++)
                {
                    SimSoldier next = null; long best = 2000L * 2000L + 1;
                    for (int j = 0; j < soldiers.Count; j++)
                    {
                        var o = soldiers[j];
                        if (!o.Alive || TrapImmune(o) || hit.Contains(o.Id)) continue;
                        long dd = CombatMath.DistSq(cur.X, cur.Y, o.X, o.Y);
                        if (dd < best) { best = dd; next = o; }
                    }
                    if (next == null) break;
                    Hit(next, CombatMath.ReduceByArmor(d.Damage * bonus / 100 * 70 / 100, next.ArmorPct));
                    hit.Add(next.Id); cur = next;
                }
            }
            if (d.OneShot) usedTraps.Add(cell);
        }

        // ---------- Hedef ve yol ----------
        // ---------- Yol şeritleri (üst üste binmeme) ----------
        // Kullanıcı kararı 15.11.2026: askerler üst üste gelmez ama birbirini ENGELLEMEZ (takılma olmasın).
        // Her yol karesi 3 şerit; asker köye girerken en boş şeridi alır ve o şeritte kalır (Dev/Mancınık 2 şerit). Şeritler
        // doluysa bir adım geriye dizilir. Bu yalnızca duruştur (OffX/OffY); yürüyüş, menzil ve hedef X,Y ile hesaplanır.
        public const int RoadLanes = 3;
        private readonly Dictionary<GridPos, int[]> laneUse = new Dictionary<GridPos, int[]>();

        /// <summary>Askerin yolda kapladığı şerit: Dev ve Mancınık 2, diğerleri 1.</summary>
        public static int RoadSlots(SoldierType t) => t == SoldierType.Giant || t == SoldierType.Catapult || t == SoldierType.Ram ? 2 : 1;

        private static readonly int[] LaneOrderFresh = { 1, 0, 2 };

        private void TakeLane(SimSoldier s, GridPos c, GridPos from)
        {
            if (s.HasCell && s.Cell.Equals(c)) return;
            ReleaseCell(s);
            if (!laneUse.TryGetValue(c, out var use)) { use = new int[RoadLanes]; laneUse[c] = use; }
            int best = s.Lane;
            if (best < 0)
            {
                // şerit ve sıra YALNIZCA köye girerken bir kez seçilir, sonra sabit kalır (her karede değişince askerler yana/ileri-geri kayıyordu)
                int bestLoad = int.MaxValue;
                foreach (int l in LaneOrderFresh)
                {
                    if (l + s.Slots > RoadLanes) continue;
                    int load = Load(use, l, s.Slots);
                    if (load < bestLoad) { best = l; bestLoad = load; }
                }
                if (best < 0) best = 0;
                s.Stagger = Math.Min(2, bestLoad);
            }
            for (int i = 0; i < s.Slots; i++) use[best + i]++;
            s.HasCell = true; s.Cell = c; s.Lane = best;
            // duruş: şerit merkezleri -300/0/+300 (2 şeritli asker ikisinin ortası); dolu şeritte 0,3 hücre geride
            int lat = ((best - 1) * 300 + (best + s.Slots - 2) * 300) / 2;
            int back = -s.Stagger * 300;
            int dx = Math.Sign(c.X - from.X), dy = Math.Sign(c.Y - from.Y);
            if (dx != 0) { s.OffX = back * dx; s.OffY = lat; } else { s.OffX = lat; s.OffY = back * (dy != 0 ? dy : 1); }
        }

        private static int Load(int[] use, int lane, int slots)
        {
            int m = 0;
            for (int i = 0; i < slots; i++) m = Math.Max(m, use[lane + i]);
            return m;
        }

        private void ReleaseCell(SimSoldier s)
        {
            if (!s.HasCell) return;
            if (laneUse.TryGetValue(s.Cell, out var use))
                for (int i = 0; i < s.Slots; i++) use[s.Lane + i] = Math.Max(0, use[s.Lane + i] - 1);
            s.HasCell = false;
        }

        /// <summary>Yakın dövüşçü (menzil ≤ 2 hücre, uçmayan): yalnızca yapının sağ/sol/üst/alt yanındaki yoldan saldırır (kullanıcı kararı 15.11.2026).</summary>
        private static bool IsMelee(SimSoldier s) => !s.Flying && s.Type != SoldierType.Archer && s.Type != SoldierType.Mage && s.Type != SoldierType.Catapult
            && s.Type != SoldierType.Crossbowman && s.Type != SoldierType.Healer; // uzaktan: Okçu/Büyücü/Mancınık/Arbaletli; Şifacı geride durur

        /// <summary>Yakın dövüş vuruş mesafesi: yan kare (1 hücre) evet, çapraz (1,41) hayır.</summary>
        private const int MeleeReachMilli = 1050;

        private HashSet<GridPos> AccessCells(SimSoldier s, SimStructure target)
        {
            var goals = new HashSet<GridPos>();
            if (IsMelee(s))
            {
                for (int i = 0; i < 4; i++)
                {
                    var n = new GridPos(target.Pos.X + BfsDx[i], target.Pos.Y + BfsDy[i]);
                    if (roads.Contains(n)) goals.Add(n);
                }
                return goals;
            }
            long r2 = (long)s.RangeMilli * s.RangeMilli;
            foreach (var c in roads)
                if (CombatMath.DistSq(c.X * 1000, c.Y * 1000, target.CenterX, target.CenterY) <= r2) goals.Add(c);
            return goals;
        }

        private int PriorityClass(SimSoldier s, SimStructure st)
        {
            if (s.Type == SoldierType.Ram) return st.Kind == StructKind.Tower && st.TowerType == TowerType.Wall ? -2 : 0; // koçbaşı önce duvar
            // Duvar: yakındaki yer askerlerini üstüne çeker (en yüksek öncelik)
            if (!s.Flying && st.Kind == StructKind.Tower)
            {
                int taunt = ContentCatalog.Tower(st.TowerType).TauntMilli;
                if (taunt > 0 && CombatMath.DistSq(s.X, s.Y, st.CenterX, st.CenterY) <= (long)taunt * taunt) return -1;
            }
            // Uçanlar Duvar'ı yok sayar (approved #42): yalnızca başka yapı kalmazsa
            if (s.Flying && st.Kind == StructKind.Tower && ContentCatalog.TowerFor(st.TowerType, st.Element, st.Science).Attack <= 0) return 9;
            // Hedef öncelikleri (kullanıcı kararı 15.11.2026): Goblin önce kaynak depoları, Atlı önce kuleler, diğer herkes en yakın yapı
            switch (s.Type)
            {
                case SoldierType.Goblin: return st.IsDepot ? 0 : 1;
                case SoldierType.Cavalry: case SoldierType.Assassin: return st.Kind == StructKind.Tower ? 0 : 1;
                default: return 0;
            }
        }

        private SimStructure ChooseTarget(SimSoldier s)
        {
            var cands = new List<SimStructure>();
            for (int i = 0; i < structures.Count; i++) if (structures[i].Alive && !structures[i].Dormant) cands.Add(structures[i]);
            if (cands.Count == 0) return null;

            var keyClass = new Dictionary<int, int>();
            var keyDist = new Dictionary<int, long>();
            foreach (var c in cands)
            {
                keyClass[c.Id] = PriorityClass(s, c);
                keyDist[c.Id] = CombatMath.DistSq(s.X, s.Y, c.CenterX, c.CenterY);
            }
            cands.Sort((a, b) =>
            {
                int r = keyClass[a.Id].CompareTo(keyClass[b.Id]);
                if (r != 0) return r;
                r = keyDist[a.Id].CompareTo(keyDist[b.Id]);
                return r != 0 ? r : a.Id.CompareTo(b.Id);
            });

            if (s.Flying) return cands[0];

            // Tüm yer askerleri: "en yakın" = yol boyunca, yapıya saldırabileceği ilk yol karesine yürüme mesafesi
            // (yakın dövüş: yapının yan karesi; Okçu/Büyücü/Mancınık: menzile girdiği ilk kare). Kullanıcı geri bildirimi 15.11.2026.
            // Eşitlikte kuş uçuşu, sonra kimlik (deterministik).
            GridPos start = s.Phase == 0 ? s.Entrance : s.LastCell;
            var dist = RoadDistances(start, roads);
            var keyPath = new Dictionary<int, int>();
            var reach = new List<SimStructure>();
            foreach (var c in cands)
            {
                // Ulaşılabilir mi? (saldırı menzilindeki yol kareleri)
                int reachD = int.MaxValue;
                foreach (var g in AccessCells(s, c))
                    if (dist.TryGetValue(g, out int d) && d < reachD) reachD = d;
                if (reachD == int.MaxValue) continue;
                keyPath[c.Id] = reachD;
                reach.Add(c);
            }
            if (reach.Count == 0) return null;
            reach.Sort((a, b) =>
            {
                int r = keyClass[a.Id].CompareTo(keyClass[b.Id]);
                if (r != 0) return r;
                r = keyPath[a.Id].CompareTo(keyPath[b.Id]);
                if (r != 0) return r;
                r = keyDist[a.Id].CompareTo(keyDist[b.Id]);
                return r != 0 ? r : a.Id.CompareTo(b.Id);
            });
            return reach[0];
        }

        private static readonly int[] BfsDx = { 0, 1, 0, -1 }, BfsDy = { 1, 0, -1, 0 };

        /// <summary>Başlangıç yol karesinden diğer yol karelerine adım sayısı (4 yönlü, sabit komşu sırası).</summary>
        private Dictionary<GridPos, int> RoadDistances(GridPos start, HashSet<GridPos> usable)
        {
            var d = new Dictionary<GridPos, int>();
            if (!usable.Contains(start)) return d;
            var q = new Queue<GridPos>();
            d[start] = 0; q.Enqueue(start);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                int nd = d[c] + 1;
                for (int i = 0; i < 4; i++)
                {
                    var n = new GridPos(c.X + BfsDx[i], c.Y + BfsDy[i]);
                    if (usable.Contains(n) && !d.ContainsKey(n)) { d[n] = nd; q.Enqueue(n); }
                }
            }
            return d;
        }

        private void PlanPath(SimSoldier s, SimStructure target)
        {
            if (s.Flying) return;
            GridPos start = s.Phase == 0 ? s.Entrance : s.LastCell;
            s.Path = PathFinder.FindPath(size, roads, start, AccessCells(s, target));
            s.PathIndex = 1;
        }

        // ---------- Sonuç ----------
        /// <summary>Savaş bittikten sonra sonuç. defenderResources: savunmacının gerçek kaynakları (yağma hesabı için).</summary>
        public BattleResult Result(ResourceCost defenderResources, ResourceConfig cfg, int defenderLevel)
        {
            var res = new BattleResult { DurationTicks = Tick, Retreated = Retreated };

            for (int i = 0; i < structures.Count; i++)
            {
                var st = structures[i];
                int pct = DamagePct(st);
                res.StructureDamagePcts.Add(pct);
                if (st.Kind == StructKind.Tower)
                {
                    int taken = (st.StartHp - st.Hp) * 100 / st.MaxHp;
                    res.TowerDamages.Add(new TowerDamageRecord(st.Pos, Math.Max(0, taken)));
                }
            }
            res.OverallDamagePct = CombatMath.OverallDamagePct(res.StructureDamagePcts);
            res.Victory = CombatMath.IsVictory(res.OverallDamagePct);
            res.Stars = CombatMath.Stars(res.OverallDamagePct);
            res.Xp = ProgressionRules.BattleXp(res.OverallDamagePct, res.Stars);

            // Asker kayıpları
            foreach (var kv in stock) Add(res.Returned, kv.Key, kv.Value);
            var healthy = new List<SimSoldier>();
            for (int i = 0; i < soldiers.Count; i++)
            {
                var s = soldiers[i];
                if (s.Champion) continue; // Lonca Askeri ordudan sayılmaz
                if (!s.Alive) Add(res.LostDead, s.Type, 1);
                else if (s.Hp * 100 <= s.MaxHp * InjuredHpPct) Add(res.LostInjured, s.Type, 1);
                else healthy.Add(s);
            }
            int sacrificed = 0;
            var sacrificedIdx = new HashSet<int>();
            if (Retreated)
            {
                sacrificed = healthy.Count * RetreatLossPct / 100;
                var order = new List<int>();
                for (int i = 0; i < healthy.Count; i++) order.Add(i);
                for (int i = 0; i < sacrificed; i++)
                {
                    int j = i + rng.Next(order.Count - i);
                    int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
                    sacrificedIdx.Add(order[i]);
                }
            }
            for (int i = 0; i < healthy.Count; i++)
            {
                if (sacrificedIdx.Contains(i)) Add(res.LostSacrificed, healthy[i].Type, 1);
                else Add(res.Returned, healthy[i].Type, 1);
            }

            res.Loot = res.Victory ? ComputeLoot(defenderResources, cfg, defenderLevel) : new ResourceCost(0);
            return res;
        }

        /// <summary>Aşağı yuvarlanır: ayakta kalan yapı %100 sayılmaz (3 yıldız = hepsi yıkıldı; approved #135).</summary>
        private static int DamagePct(SimStructure st) => st.Alive ? (int)((long)(st.MaxHp - st.Hp) * 100 / st.MaxHp) : 100;

        /// <summary>Yağma: kaynağın %70'i × ilgili depo(lar)ın ortalama hasar yüzdesi; yalnızca açık kaynaklar (GDD Bölüm 18).</summary>
        private ResourceCost ComputeLoot(ResourceCost have, ResourceConfig cfg, int level)
        {
            int[] amt = new int[4];
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
            {
                if (!ResourceRules.IsUnlocked(cfg, t, level)) continue;
                long sum = 0; int n = 0;
                for (int i = 0; i < structures.Count; i++)
                {
                    var st = structures[i];
                    if (st.Kind != StructKind.Building || !st.IsDepot || st.Stores != t) continue;
                    sum += DamagePct(st);
                    n++;
                }
                if (n == 0) continue;
                int pct = (int)(sum / n);
                amt[(int)t] = (int)((long)have.Get(t) * LootCapPct * pct / 10000);
            }
            return new ResourceCost(amt[0], amt[1], amt[2], amt[3]);
        }

        private static void Add(Dictionary<SoldierType, int> d, SoldierType t, int n)
        {
            d[t] = (d.TryGetValue(t, out var v) ? v : 0) + n;
        }
    }
}
