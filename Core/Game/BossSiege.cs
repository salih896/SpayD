using System;
using System.Collections.Generic;
using GameCore.Combat;

namespace GameCore.Game
{
    /// <summary>
    /// Boss Kuşatması (approved #177): 12 bölümlük kule savunması. Boss ve dalgaları oyuncunun kendi köyüne yürür; oyuncu kuleleri, duvarları,
    /// tuzakları ve üç köy gücüyle savunur. Köy zarar görmez. 1 yıldız: boss öldü, 2: hasar %50'den az, 3: hasar %20'den az.
    /// Sunucuda tek satır: "siege bölüm komutlar" (savaş baştan oynatılır).
    /// </summary>
    public static class BossSiege
    {
        public sealed class Chapter
        {
            public string Boss, Story, Power; public SoldierType Type; public int Level, HpPct, AtkPct = 150, Armor, Force = 100;
            public TowerElement Element; public SoldierType Minion; public int Minions;
            public SoldierType Summon; public int SummonCount, SummonEvery, RoarEvery;
            public WheelPrize[] Prize;
        }

        private static WheelPrize S(int i) => new WheelPrize { Kind = WheelKind.Speed, Value = i };
        private static WheelPrize D(int v) => new WheelPrize { Kind = WheelKind.Diamonds, Value = v };

        // Level = önerilen oyuncu seviyesi ve düşman asker seviyesinin temeli; HpPct ve Force (boss ile adamlarının gücü, %) 13.12.2026'da tipik oyuncu köyüne karşı ayarlandı: güç kullanan 100 denemenin 70-80'ini kazanır (approved #180, GEÇİCİ)
        public static readonly Chapter[] All =
        {
            new Chapter { Boss = "Goblin Kral Vızık", Level = 3, Type = SoldierType.Goblin, AtkPct = 400, HpPct = 2340, Force = 80, Minion = SoldierType.Goblin, Minions = 6, Summon = SoldierType.Goblin, SummonCount = 1, SummonEvery = 120,
                Story = "Tepelerden teneke sesleri geliyor. Kendine taç yapmış bir goblin, köyünü ilan ettiği krallığa katmak istiyor.", Power = "Adam çağırır", Prize = new[] { S(2), D(5) } },
            new Chapter { Boss = "Dev Grumm", Level = 4, Type = SoldierType.Giant, HpPct = 170, Force = 84, Minion = SoldierType.Swordsman, Minions = 5,
                Story = "Yer üç kez sarsıldı. Grumm kahvaltısını arıyor ve değirmenin kokusunu aldı.", Power = "Çok dayanıklı", Prize = new[] { S(3), D(5) } },
            new Chapter { Boss = "Demir Boynuz", Level = 5, Type = SoldierType.Ram, HpPct = 200, Minion = SoldierType.Spearman, Minions = 3, Armor = 5,
                Story = "Eski kalenin kapılarını kıran koçbaşı yeniden yürüyor. Bu kez içinde kimse yok.", Power = "Zırhlı, duvarları ezer", Prize = new[] { S(3), D(8) } },
            new Chapter { Boss = "Ayaz Cadı", Level = 6, Type = SoldierType.Mage, AtkPct = 300, HpPct = 2070, Force = 75, Element = TowerElement.Ice, Minion = SoldierType.Archer, Minions = 7, RoarEvery = 180,
                Story = "Kuyular yaz ortasında dondu. Cadı, adını unutan köyleri buza yazıyor.", Power = "Kuleleri 2 sn susturur", Prize = new[] { S(4), D(8) } },
            new Chapter { Boss = "Kızıl Kanat", Level = 7, Type = SoldierType.DragonRider, HpPct = 340, Force = 33, Element = TowerElement.Fire, Minion = SoldierType.Goblin, Minions = 10,
                Story = "Gölgesi tarlaları geçti, sonra güneşi kapattı. Duvarlar ona engel değil.", Power = "Uçar, duvarları aşar", Prize = new[] { S(4), D(10) } },
            new Chapter { Boss = "Bataklık Ana", Level = 8, Type = SoldierType.Giant, HpPct = 310, Force = 50, Element = TowerElement.Poison, Minion = SoldierType.Bomber, Minions = 2, Summon = SoldierType.Goblin, SummonCount = 2, SummonEvery = 120,
                Story = "Batık köyün ahalisi geri döndü. Onlara yol gösteren şey artık insan değil.", Power = "Durmadan adam çağırır", Prize = new[] { S(4), D(12) } },
            new Chapter { Boss = "Taş Muhafız", Level = 10, Type = SoldierType.Giant, HpPct = 425, Force = 95, Armor = 20, Minion = SoldierType.Shieldbearer, Minions = 3,
                Story = "Yıkık kalenin bekçisi yerinden kalktı. Emri veren kral yüz yıl önce öldü.", Power = "Kalın taş zırh", Prize = new[] { S(5), D(12) } },
            new Chapter { Boss = "Kül Beyi", Level = 12, Type = SoldierType.Cavalry, HpPct = 445, Force = 80, Element = TowerElement.Fire, Minion = SoldierType.Cavalry, Minions = 8, RoarEvery = 200,
                Story = "Seferde devirdiğin kukla, ipleri olmadan geri geldi. Bu kez öfkesi kendisine ait.", Power = "Hızlı, kuleleri susturur", Prize = new[] { S(5), D(15) } },
            new Chapter { Boss = "Gece Avcısı", Level = 14, Type = SoldierType.Assassin, AtkPct = 500, HpPct = 5320, Minion = SoldierType.Assassin, Minions = 8, Summon = SoldierType.Assassin, SummonCount = 1, SummonEvery = 100,
                Story = "Nöbetçiler sabaha bir adım sesi bile duymadıklarını yazdı. Yalnızca mumlar sönmüştü.", Power = "Tuzakları bozar, avcı çağırır", Prize = new[] { S(5), D(18) } },
            new Chapter { Boss = "Fırtına Şahı", Level = 16, Type = SoldierType.DragonRider, HpPct = 925, Force = 43, Minion = SoldierType.Fairy, Minions = 8, RoarEvery = 150,
                Story = "Dağın tepesindeki fırtına üç yüz yıldır dinmedi. Şimdi yön değiştirdi.", Power = "Uçar, şimşeğiyle kuleleri susturur", Prize = new[] { S(5), D(20) } },
            new Chapter { Boss = "Gölge Kraliçe", Level = 19, Type = SoldierType.Mage, AtkPct = 250, HpPct = 1000, Element = TowerElement.Poison, Minion = SoldierType.Mage, Minions = 7, Summon = SoldierType.Fairy, SummonCount = 1, SummonEvery = 120, RoarEvery = 200,
                Story = "Seni buraya getiren haberci, son mektubu kendi elleriyle getiriyor: \"Köyün artık benim.\"", Power = "Çağırır, susturur, zehirler", Prize = new[] { S(6), D(25) } },
            new Chapter { Boss = "İlk Ejderha", Level = 22, Type = SoldierType.DragonRider, HpPct = 1690, Armor = 15, Element = TowerElement.Fire, Minion = SoldierType.DragonRider, Minions = 4, Summon = SoldierType.Goblin, SummonCount = 3, SummonEvery = 120, RoarEvery = 160,
                Story = "Haritanın altındaki harita doğruydu. Dağ sandığın şey uyuyordu, artık uyumuyor.", Power = "Uçar, çağırır, kükrer", Prize = new[] { S(6), D(40) } },
        };

        public static int Count => All.Length;
        public static int Stars(GameState g, int i) => g.Live["siege:" + i];
        public static int Cleared(GameState g) { int n = 0; for (int i = 0; i < All.Length; i++) if (Stars(g, i) > 0) n++; return n; }

        /// <summary>null = oynanabilir; yoksa neden.</summary>
        public static string Block(GameState g, int i)
        {
            if (i < 0 || i >= All.Length) return "Bu bölüm yok";
            if (i > 0 && Stars(g, i - 1) == 0) return "Önce önceki bossu yen";
            if (g.Towers.Count == 0) return "Önce bir kule kur";
            return g.VillageValid(out var why) ? null : why;
        }

        /// <summary>Boss ve dalgalar yalnızca bölüme bağlıdır; savunan köy oyuncunun o anki köyüdür.</summary>
        public static BattleSim NewSim(DefenseSetup village, int i)
        {
            var c = All[i];
            var siege = new SiegeSpec { Boss = c.Type, Level = Math.Max(1, c.Level / 2), HpPct = c.HpPct, AtkPct = c.AtkPct, ArmorAdd = c.Armor, Element = c.Element, Summon = c.Summon, SummonCount = c.SummonCount, SummonEvery = c.SummonEvery, RoarEvery = c.RoarEvery, SpawnTick = 250 };
            int size = village.Layout.Size;
            for (int w = 0; w < 4; w++) // boss gelmeden iki, gelince iki dalga
                for (int k = 0; k < c.Minions; k++) siege.Waves.Add((10 + w * 160 + k * 4, c.Minion, (k * 3 + w) % size));
            siege.Waves.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            int power = ContentCatalog.DefenseGrowth(GameRules.ExpectedTowerLevel(c.Level)) * c.Force / 10 - 1000; // kuleler seviyeyle daha hızlı büyüyor (approved #180)
            return new BattleSim(village, new Dictionary<SoldierType, int>(), null, 12000 + i) { Siege = siege, AttackerMods = new CombatMods { SoldierDamage = power, SoldierHp = power } };
        }

        /// <summary>Yeni oyuncuya 30 saniyelik tanıtım: hazır köy, zayıf boss; ödül ve kayıt yok (approved #179).</summary>
        public static BattleSim Intro(out DefenseSetup village)
        {
            village = TargetGenerator.Generate(10, 1, 7).Defense;
            var siege = new SiegeSpec { Boss = SoldierType.Goblin, Level = 1, HpPct = 5000, AtkPct = 100, SpawnTick = 70 };
            for (int k = 0; k < 14; k++) siege.Waves.Add((2 + k * 6, SoldierType.Goblin, k * 3 % village.Layout.Size));
            return new BattleSim(village, new Dictionary<SoldierType, int>(), null, 11999) { Siege = siege };
        }

        public static int StarsOf(BattleSim sim, int damagePct) => !sim.BossDead ? 0 : damagePct < 20 ? 3 : damagePct < 50 ? 2 : 1;

        /// <summary>İlk zafer bölüm ödülünü, her yeni yıldız 3 elması verir; Boss Günü'nde günün ilk zaferi ek parşömen getirir.</summary>
        public static int Finish(GameState g, int i, BattleSim sim, BattleResult r, out WheelPrize[] won)
        {
            var list = new List<WheelPrize>(); int s = StarsOf(sim, r.OverallDamagePct), old = Stars(g, i);
            if (s > 0)
            {
                if (old == 0) list.AddRange(All[i].Prize);
                if (s > old) { list.Add(D(3 * (s - old))); g.Live["siege:" + i] = s; }
                if (Calendar.EventOf(g.Today) == DayEvent.BossDay && g.Live["siegeday"] < g.Today) { list.Add(S(3)); g.Live["siegeday"] = g.Today; }
                g.Live.Add("sp", Live.PathSpecial);
            }
            won = list.ToArray();
            foreach (var p in won) g.Shop.Grant(p);
            return s;
        }

        /// <summary>Sunucu: siege bölüm komutlar.</summary>
        public static bool Replay(GameState g, string[] a, out string error)
        {
            error = "Bozuk işlem";
            if (a.Length < 1 || a.Length > 2 || !int.TryParse(a[0], out int i)) return false;
            error = Block(g, i);
            if (error != null) return false;
            var sim = NewSim(g.MakeDefense(), i);
            if (!sim.TryLoadCommands(a.Length > 1 ? a[1] : "", out error)) return false;
            for (int t = 0; t <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; t++) sim.Step();
            Finish(g, i, sim, sim.Result(default, g.Config, g.Level), out _);
            return true;
        }
    }
}
