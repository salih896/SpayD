using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;

namespace GameCore.Game
{
    public sealed class GuildMember
    {
        public string Name;
        public int Level, Trophies, Contribution;
        public bool IsPlayer;
    }

    /// <summary>Katılınabilir lonca (lonca listesi; sunucu yokken yapay).</summary>
    public sealed class GuildListing
    {
        public string Name;
        public int Level, Members, MinTrophies, Seed;
        public int Capacity => Guild.CapacityOf(Level);
        public int HeroClass => Seed % Guild.HeroNames.Length; // lideri seçmiş
    }

    /// <summary>
    /// Lonca (kullanıcı kararları 30.11.2026, approved #115, #116): Sv1'de 12 üye, her lonca seviyesinde +2, Sv7'de 24 üye.
    /// Bağış → lonca deposu (üyeler lonca parasıyla alır) + lonca parası + hazine (Lonca Askeri'ni geliştirir) + lonca XP (approved #182).
    /// Lonca savaşı: 24 saat, 3 saldırı, yıldızlar puan olur.
    /// shortcut: sunucu yokken diğer üyeler, lonca listesi ve rakip loncalar yapaydır; Aşama 7 sunucusu gelince gerçek oyuncularla değişir.
    /// Değerler GEÇİCİ.
    /// </summary>
    public sealed class Guild
    {
        public const int UnlockLevel = 3, MaxLevel = 7, JoinSeconds = 7200, MaxNews = 12;
        public const int MaxHeroLevel = 10, WarSeconds = 86400, WarAttacks = 3, WarWinCoins = 250, WarLoseCoins = 60, WarWinXp = 150;
        /// <summary>Seviyeye ulaşmak için gereken toplam lonca XP'si (dizin = seviye).</summary>
        public static readonly int[] LevelXp = { 0, 0, 200, 500, 1000, 1800, 3000, 4500 };

        public static readonly string[] BotNames =
        {
            "KaraŞövalye", "DemirYumruk", "AltınOk", "SessizHançer", "KızılEjder", "BoraBey", "AyYıldız", "KuleKıran", "GeceKartalı", "TaşKalp",
            "ŞahinGöz", "ÇelikBilek", "YıldırımAli", "GölgeAvcı", "KartalYuva", "BuzKraliçe", "AteşKılıç", "KöyAğası", "DağKurdu", "ZeytinDalı",
            "DemirKale", "RüzgarOk", "KurtYürek", "GümüşKalkan"
        };

        public static readonly string[] GuildNames =
        {
            "Demir Kurtlar", "Altın Kartallar", "Gece Muhafızları", "Kızıl Kalkan", "Bozkır Atlıları", "Taş Kale", "Yıldız Okçuları", "Fırtına Birliği",
            "Ejder Yuvası", "Gümüş Mızrak", "Kuzey Rüzgarı", "Ulu Çınar"
        };

        public string Name;
        public int Xp, Seed;
        public long JoinAcc, HourAcc; // saniye biriktiricileri (çevrimdışı süre de sayılır)
        public bool IsLeader = true;
        public int Treasury, Coins, HeroLevel = 1, HeroClass; // hazine (Lonca Askeri), oyuncunun lonca parası
        public bool HeroPicked;                               // lider sınıfı bir kez seçti mi (ilk seçim ücretsiz)
        public readonly int[] Stock = new int[4];             // lonca deposu: bağışlanan kaynaklar
        public int WarWins, WarLosses;
        /// <summary>Oyuncunun depo kapasiteleri (açılmamış kaynak 0): yapay üyelerin bağışı ve savaş ödülü buna göre. GameState yazar, kayda girmez.</summary>
        public int[] Depot = new int[4];
        // lonca savaşı
        public bool WarActive;
        public long WarRemaining;
        public int OurStarsMilli, RivalStarsMilli, WarAttacksLeft, RivalPower;
        public string RivalName = "";

        public readonly List<GuildMember> Members = new List<GuildMember>();
        public readonly List<string> News = new List<string>();

        public int Level { get { int l = 1; while (l < MaxLevel && Xp >= LevelXp[l + 1]) l++; return l; } }
        public static int CapacityOf(int level) => 12 + 2 * (Math.Max(1, Math.Min(MaxLevel, level)) - 1);
        public int Capacity => CapacityOf(Level);
        /// <summary>Sonraki seviye için gereken toplam XP; en üst seviyede -1.</summary>
        public int NextLevelXp => Level >= MaxLevel ? -1 : LevelXp[Level + 1];
        /// <summary>Lider: oyuncu ya da ilk yapay üye.</summary>
        public GuildMember Leader => IsLeader ? Player : Members.Count > 0 ? Members[0] : null;
        public GuildMember Player { get { foreach (var m in Members) if (m.IsPlayer) return m; return null; } }

        // ---------- Lonca Askeri (approved #182) ----------
        public static readonly string[] HeroNames = { "Savaşçı", "Koruyucu", "Nişancı", "Büyücü" };
        public static readonly string[] HeroTexts =
        {
            "Dengeli: canı ve hasarı yüksek, önde dövüşür", "Kalkan: kuleler önce onu vurur, ordun korunur",
            "Yay: uzaktan hızlı atış yapar", "Asa: alan hasarı verir, yan yana yapıları birlikte vurur"
        };
        /// <summary>Sınıfın savaşta davrandığı asker türü.</summary>
        public static readonly SoldierType[] HeroBase = { SoldierType.Swordsman, SoldierType.Shieldbearer, SoldierType.Archer, SoldierType.Mage };
        public const int HeroClassDiamonds = 100;
        /// <summary>Bir sonraki seviyenin hazine bedeli; en üstte -1.</summary>
        public static int HeroUpgradeCost(int current) => current >= MaxHeroLevel ? -1 : 150 * (current + 1) * (current + 1);

        /// <summary>Savaştaki seviyesi: küçük oyuncu büyük loncaya girince lonca askeri ordusunu ezmesin diye oyuncu seviyesiyle sınırlı.</summary>
        public int HeroLevelFor(int playerLevel) => Math.Min(HeroLevel, 1 + playerLevel / 3);
        public int HeroSoldierLevel(int playerLevel) => Math.Min(3 * HeroLevelFor(playerLevel), GameRules.ExpectedStructureLevel(playerLevel) + 2);
        /// <summary>Gücü: 1 yer kaplayan askerin kaç katı (%). Ordunun yaklaşık %6-10'una denk gelir.</summary>
        public int HeroPct(int playerLevel) { int h = HeroLevelFor(playerLevel); return (200 + 25 * h * h) / GameRules.Housing(HeroBase[HeroClass]); }
        public void Equip(BattleSim sim, int playerLevel) { sim.ChampionType = HeroBase[HeroClass]; sim.ChampionLevel = HeroSoldierLevel(playerLevel); sim.ChampionPct = HeroPct(playerLevel); }

        public bool TryUpgradeHero(out string error)
        {
            error = null;
            int cost = HeroUpgradeCost(HeroLevel);
            if (cost < 0) { error = "En üst seviye"; return false; }
            if (Treasury < cost) { error = "Hazine yetmiyor (" + Treasury + "/" + cost + "): bağışla doldur"; return false; }
            Treasury -= cost; HeroLevel++;
            Note("Lonca Askeri Sv " + HeroLevel + " oldu");
            return true;
        }

        // ---------- Lonca deposu (approved #182) ----------
        /// <summary>Kaynağın lonca parası değeri (1 birim). Alış fiyatı budur; bağışlayan bunun ReturnPct kadarını kazanır.</summary>
        public static int ValueOf(ResourceType t) => t == ResourceType.Wood ? 1 : t == ResourceType.Stone ? 2 : t == ResourceType.Gold ? 3 : 4;
        /// <summary>100 birim bağışın lonca parasıyla aynı kaynaktan kaç birim geri alınır (dizin = lonca seviyesi).</summary>
        public static readonly int[] ReturnPct = { 0, 20, 23, 27, 32, 38, 44, 50 };
        public int CoinsFor(ResourceType t, int amount) => (int)Math.Min(int.MaxValue / 4, (long)amount * ValueOf(t) * ReturnPct[Level] / 100);
        internal void AddCoins(long n) => Coins = (int)Math.Min(int.MaxValue / 2, Coins + Math.Max(0, n));
        /// <summary>Lonca savaşı ödülü: kereste deposunun yüzdesi kadar lonca parası, en az taban.</summary>
        public int WarCoins(bool win) => Math.Max(win ? WarWinCoins : WarLoseCoins, (int)((long)Depot[0] * (win ? 100 : 25) / 1000));

        // ---------- Kurma / katılma / liste ----------
        public static Guild Create(string name, int seed, int playerLevel, int playerTrophies)
        {
            var g = new Guild { Name = name, Seed = seed };
            g.Members.Add(new GuildMember { Name = "Sen (lider)", IsPlayer = true, Level = playerLevel, Trophies = playerTrophies });
            g.Note(name + " loncası kuruldu");
            return g;
        }

        public static Guild Join(GuildListing l, int playerLevel, int playerTrophies)
        {
            var g = new Guild { Name = l.Name, Seed = l.Seed, Xp = LevelXp[Math.Max(1, Math.Min(MaxLevel, l.Level))], IsLeader = false };
            for (int i = 0; i < l.Members; i++) g.Members.Add(g.MakeBot(i, playerLevel, playerTrophies));
            g.Members.Add(new GuildMember { Name = "Sen", IsPlayer = true, Level = playerLevel, Trophies = playerTrophies });
            g.HeroLevel = l.Level; g.HeroClass = l.HeroClass; g.HeroPicked = true;
            g.Note("Loncaya katıldın: " + l.Name);
            return g;
        }

        /// <summary>Lonca listesi (gün ve oyuncuya göre sabit): 8 lonca, seviye, üye sayısı ve kupa şartı.</summary>
        public static List<GuildListing> Browse(int day, int playerLevel, int playerTrophies)
        {
            var list = new List<GuildListing>();
            var rng = new Random(day * 131 + playerLevel * 7);
            var used = new HashSet<int>();
            for (int i = 0; i < 8; i++)
            {
                int ni; do ni = rng.Next(GuildNames.Length); while (!used.Add(ni));
                int lv = Math.Max(1, Math.Min(MaxLevel, 1 + rng.Next(MaxLevel)));
                int cap = CapacityOf(lv);
                list.Add(new GuildListing
                {
                    Name = GuildNames[ni], Level = lv, Seed = day * 1000 + i + 1,
                    Members = rng.Next(cap / 2, cap + 1), // bazıları dolu
                    MinTrophies = Math.Max(0, playerTrophies + rng.Next(-120, 80)) / 10 * 10
                });
            }
            return list;
        }

        // ---------- Katkı ----------
        /// <summary>Oyuncunun katkısı (zafer, sefer, görev, bağış): lonca XP'si ve oyuncunun katkı puanı artar.</summary>
        public List<string> AddPlayerXp(int xp)
        {
            var p = Player;
            if (p != null) p.Contribution += xp;
            return AddXp(xp);
        }

        /// <summary>Bağış (kaynağı GameState düşer): lonca deposuna girer; lonca parası + hazine (miktar/10) + lonca XP (miktar/100).</summary>
        public void Donated(ResourceType t, int amount)
        {
            AddCoins(CoinsFor(t, amount));
            Stock[(int)t] = (int)Math.Min(int.MaxValue / 2, (long)Stock[(int)t] + amount);
            Treasury = (int)Math.Min(int.MaxValue / 2, (long)Treasury + amount / 10);
            if (amount >= 100) AddPlayerXp(Math.Max(2, amount / 100)); // küçük parçalara bölünmüş bağışla lonca seviyesi kasılmasın
            Note("Sen " + amount + " " + GameState.ResName(t) + " bağışladın");
        }

        // ---------- Savaş ----------
        public bool TryStartWar(out string error)
        {
            error = null;
            if (WarActive) { error = "Savaş sürüyor"; return false; }
            var rng = new Random(unchecked(Seed * 17 + Xp + Treasury));
            string rival; do rival = GuildNames[rng.Next(GuildNames.Length)]; while (rival == Name);
            WarActive = true; WarRemaining = WarSeconds; OurStarsMilli = 0; RivalStarsMilli = 0; WarAttacksLeft = WarAttacks;
            RivalName = rival; RivalPower = Math.Max(1, Level + rng.Next(-1, 2));
            Note(rival + " loncasına savaş açıldı (24 saat)");
            return true;
        }

        /// <summary>Oyuncunun savaş saldırısının yıldızları loncanın puanına eklenir.</summary>
        public void AddWarStars(int stars)
        {
            if (!WarActive) return;
            OurStarsMilli += stars * 1000;
            Note("Savaş saldırın: " + stars + " yıldız");
        }

        public int OurStars => OurStarsMilli / 1000;
        public int RivalStars => RivalStarsMilli / 1000;

        // ---------- Zaman ----------
        /// <summary>Zaman ilerler: yapay üyeler 2 saatte bir katılır (yer varsa), saatte 1-3 XP, 2 hazine ve depoya kaynak katar; savaş puanları işler, süre bitince sonuç.</summary>
        public List<string> Advance(int seconds, int playerLevel, int playerTrophies)
        {
            var ev = new List<string>();
            if (seconds <= 0) return ev;
            var p = Player;
            if (p != null) { p.Level = playerLevel; p.Trophies = playerTrophies; }
            JoinAcc += seconds;
            int joined = 0;
            while (JoinAcc >= JoinSeconds)
            {
                JoinAcc -= JoinSeconds;
                if (Members.Count >= Capacity) continue;
                var m = MakeBot(Members.Count, playerLevel, playerTrophies);
                Members.Add(m);
                joined++;
                Note(m.Name + " loncaya katıldı");
            }
            if (joined > 0) ev.Add("Loncaya " + joined + " yeni üye katıldı (" + Members.Count + "/" + Capacity + ")");
            HourAcc += seconds;
            long hours = HourAcc / 3600;
            HourAcc %= 3600;
            if (hours > 0)
            {
                int add = 0, bots = 0;
                foreach (var m in Members)
                {
                    if (m.IsPlayer) continue;
                    bots++;
                    int perHour = 1 + Math.Abs(Hash(m.Name) % 3);
                    int x = (int)Math.Min(int.MaxValue / 4, hours * perHour);
                    m.Contribution += x; add += x;
                }
                Treasury = (int)Math.Min(int.MaxValue / 2, Treasury + hours * 2 * bots);
                if (bots > 0) Restock(hours, bots);
                if (add > 0) ev.AddRange(AddXp(add));
            }
            if (WarActive)
            {
                long t = Math.Min(seconds, WarRemaining);
                int bots = Members.Count - 1;
                // yapay üyeler ve rakip saatte üye başına ~0,15 yıldız
                OurStarsMilli = (int)Math.Min(int.MaxValue / 2, OurStarsMilli + Accrued(t, bots * 150));
                RivalStarsMilli = (int)Math.Min(int.MaxValue / 2, RivalStarsMilli + Accrued(t, Math.Max(6, Members.Count) * 165));
                WarRemaining -= seconds;
                if (WarRemaining <= 0) ev.Add(EndWar());
            }
            return ev;
        }

        /// <summary>Yapay üyelerin bağışı: üye başına saatte oyuncunun deposunun binde 1'i, depo kadar dolunca durur.</summary>
        private void Restock(long hours, int bots)
        {
            int last = -1; long gave = 0;
            for (int t = 0; t < 4; t++)
            {
                if (Depot[t] <= 0 || Stock[t] >= Depot[t]) continue;
                long n = Math.Min(Depot[t] - Stock[t], Math.Max(1, hours * bots * Depot[t] / 1000));
                Stock[t] += (int)n; last = t; gave = n;
            }
            if (last < 0) return;
            var bot = Members.FindAll(m => !m.IsPlayer)[(int)((Xp + hours) % bots)];
            Note(bot.Name + " " + Math.Max(1, gave / bots) + " " + GameState.ResName((ResourceType)last) + " bağışladı");
        }

        /// <summary>Saatlik hızın bu süreye düşen payı; savaşın geçen süresinden hesaplanır (saniyelik çağrılarda kesir kaybolmaz; approved #135).</summary>
        private long Accrued(long seconds, long perHour)
        {
            long from = WarSeconds - WarRemaining;
            return (from + seconds) * perHour / 3600 - from * perHour / 3600;
        }

        private string EndWar()
        {
            WarActive = false; WarRemaining = 0;
            bool win = OurStarsMilli >= RivalStarsMilli;
            string s;
            int coins = WarCoins(win); AddCoins(coins); if (win) WarWins++; else WarLosses++;
            if (win) { AddXp(WarWinXp); s = "Lonca savaşı KAZANILDI: " + OurStars + " - " + RivalStars + " (" + RivalName + "), +" + coins + " lonca parası"; }
            else s = "Lonca savaşı kaybedildi: " + OurStars + " - " + RivalStars + " (" + RivalName + "), +" + coins + " lonca parası";
            Note(s);
            return s;
        }

        private List<string> AddXp(int xp)
        {
            var ev = new List<string>();
            int before = Level;
            Xp = (int)Math.Min(int.MaxValue / 2, (long)Xp + Math.Max(0, xp));
            if (Level > before)
            {
                string s = "Lonca seviye " + Level + "! Üye sınırı " + Capacity;
                ev.Add(s); Note(s);
            }
            return ev;
        }

        private GuildMember MakeBot(int n, int playerLevel, int playerTrophies)
        {
            var rng = new Random(Seed * 31 + n * 7919);
            string baseName = BotNames[(Math.Abs(Seed) + n * 7) % BotNames.Length], name = baseName;
            for (int k = 2; Members.Exists(m => m.Name == name); k++) name = baseName + "_" + k;
            return new GuildMember
            {
                Name = name,
                Level = Math.Max(1, Math.Min(30, playerLevel + rng.Next(-3, 4))),
                Trophies = Math.Max(0, playerTrophies + rng.Next(-60, 61)),
                Contribution = 0
            };
        }

        internal void Note(string s)
        {
            News.Insert(0, s);
            if (News.Count > MaxNews) News.RemoveAt(News.Count - 1);
        }

        private static int Hash(string s) { unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h; } }
    }
}
