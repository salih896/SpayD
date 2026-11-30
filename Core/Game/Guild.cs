using System;
using System.Collections.Generic;

namespace GameCore.Game
{
    public sealed class GuildMember
    {
        public string Name;
        public int Level, Trophies, Contribution;
        public bool IsPlayer;
    }

    /// <summary>
    /// Lonca (kullanıcı kararı 30.11.2026, approved #115): Sv1'de 12 üye, her lonca seviyesinde +2, Sv7'de 24 üye.
    /// Lonca seviyesi üyelerin katkısıyla (lonca XP) artar.
    /// shortcut: sunucu yokken diğer üyeler yapay oyunculardır (zamanla katılır, saatlik katkı verir); Aşama 7 sunucusu gelince gerçek oyuncularla değişir.
    /// Değerler GEÇİCİ.
    /// </summary>
    public sealed class Guild
    {
        public const int UnlockLevel = 3, MaxLevel = 7, JoinSeconds = 7200, MaxNews = 12;
        /// <summary>Seviyeye ulaşmak için gereken toplam lonca XP'si (dizin = seviye).</summary>
        public static readonly int[] LevelXp = { 0, 0, 200, 500, 1000, 1800, 3000, 4500 };

        public static readonly string[] BotNames =
        {
            "KaraŞövalye", "DemirYumruk", "AltınOk", "SessizHançer", "KızılEjder", "BoraBey", "AyYıldız", "KuleKıran", "GeceKartalı", "TaşKalp",
            "ŞahinGöz", "ÇelikBilek", "YıldırımAli", "GölgeAvcı", "KartalYuva", "BuzKraliçe", "AteşKılıç", "KöyAğası", "DağKurdu", "ZeytinDalı",
            "DemirKale", "RüzgarOk", "KurtYürek", "GümüşKalkan"
        };

        public string Name;
        public int Xp, Seed;
        public long JoinAcc, HourAcc; // saniye biriktiricileri (çevrimdışı süre de sayılır)
        public readonly List<GuildMember> Members = new List<GuildMember>();
        public readonly List<string> News = new List<string>();

        public int Level { get { int l = 1; while (l < MaxLevel && Xp >= LevelXp[l + 1]) l++; return l; } }
        public static int CapacityOf(int level) => 12 + 2 * (Math.Max(1, Math.Min(MaxLevel, level)) - 1);
        public int Capacity => CapacityOf(Level);
        /// <summary>Sonraki seviye için gereken toplam XP; en üst seviyede -1.</summary>
        public int NextLevelXp => Level >= MaxLevel ? -1 : LevelXp[Level + 1];
        public GuildMember Player { get { foreach (var m in Members) if (m.IsPlayer) return m; return null; } }

        public static Guild Create(string name, int seed, int playerLevel, int playerTrophies)
        {
            var g = new Guild { Name = name, Seed = seed };
            g.Members.Add(new GuildMember { Name = "Sen (lider)", IsPlayer = true, Level = playerLevel, Trophies = playerTrophies });
            g.Note(name + " loncası kuruldu");
            return g;
        }

        /// <summary>Oyuncunun katkısı (zafer, sefer, görev): lonca XP'si ve oyuncunun katkı puanı artar.</summary>
        public List<string> AddPlayerXp(int xp)
        {
            var p = Player;
            if (p != null) p.Contribution += xp;
            return AddXp(xp);
        }

        /// <summary>Zaman ilerler: yapay üyeler 2 saatte bir katılır (yer varsa), her yapay üye saatte 1-3 XP katar.</summary>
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
                int add = 0;
                foreach (var m in Members)
                {
                    if (m.IsPlayer) continue;
                    int perHour = 1 + Math.Abs(Hash(m.Name) % 3);
                    int x = (int)Math.Min(int.MaxValue / 4, hours * perHour);
                    m.Contribution += x; add += x;
                }
                if (add > 0) ev.AddRange(AddXp(add));
            }
            return ev;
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
                Trophies = Math.Max(0, playerTrophies + rng.Next(-60, 61))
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
