using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Game
{
    public sealed class AchievementDef { public string Id, Name, Text; public int[] Tiers; public Func<GameState, int> Value; }
    public sealed class SecretDef { public string Name, Hint, Effect; public Func<GameState, bool> Found; public Action<CombatMods, bool> Apply; }
    public sealed class RegionDef { public string Name, Story; public int Seconds, LootPct, Place; public WheelPrize? Prize; }

    /// <summary>
    /// Uzun soluklu içerik (approved #172): başarımlar, sırlar, sezon yolu, keşif haritası, ganimet sandığı, seriler,
    /// ansiklopedi ve günlük köy olayları. Tüm durum tek sayaç sözlüğünde durur ("n anahtar değer" satırları);
    /// yeni içerik yeni kayıt alanı gerektirmez. Sayılar GEÇİCİ.
    /// </summary>
    public sealed class Live
    {
        private readonly SortedDictionary<string, int> n = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, int> All => n;
        public int this[string key]
        {
            get => n.TryGetValue(key, out var v) ? v : 0;
            set { if (value == 0) n.Remove(key); else n[key] = value; }
        }
        public void Add(string key, int v) => this[key] = (int)Math.Min(int.MaxValue, (long)this[key] + v);
        public void Max(string key, int v) { if (v > this[key]) this[key] = v; }

        private static WheelPrize S(int i) => new WheelPrize { Kind = WheelKind.Speed, Value = i };
        private static WheelPrize T(int i) => new WheelPrize { Kind = WheelKind.TrainSpeed, Value = i };
        private static WheelPrize A(int i) => new WheelPrize { Kind = WheelKind.ResearchSpeed, Value = i };
        private static WheelPrize P(int hour, int pct) => new WheelPrize { Kind = WheelKind.Boost, Value = DiamondShop.BoostIndex(hour, pct) };
        private static WheelPrize D(int v) => new WheelPrize { Kind = WheelKind.Diamonds, Value = v };

        // ---------- Başarımlar ----------
        public static readonly int[] TierDiamonds = { 5, 15, 40 };
        private static AchievementDef A(string id, string name, string text, int a, int b, int c, Func<GameState, int> v) => new AchievementDef { Id = id, Name = name, Text = text, Tiers = new[] { a, b, c }, Value = v };
        public static readonly AchievementDef[] Achievements =
        {
            A("tower", "Kule Avcısı", "Yıkılan kule", 25, 100, 500, g => g.Live["td"]),
            A("perfect", "Kusursuz", "3 yıldızlı zafer", 5, 25, 100, g => g.Live["star3"]),
            A("streak", "Yenilmez", "En uzun zafer serisi", 3, 7, 15, g => g.Live["beststreak"]),
            A("guard", "Kale Muhafızı", "Savunulan baskın", 3, 15, 60, g => g.Live["def"]),
            A("cup", "Şampiyon", "En yüksek kupa", 200, 600, 1500, g => Math.Max(g.Live["bestcup"], g.Trophies)),
            A("boss", "Kara Kale Fatihi", "Yıkılan Kara Kale", 1, 5, 20, g => g.Live["bosses"]),
            A("map", "Kâşif", "Keşfedilen bölge", 3, 6, 12, g => g.Live["map"]),
            A("army", "Büyük Komutan", "Sv 10 asker türü", 3, 8, 16, g => { int c = 0; foreach (var kv in g.SoldierLevels) if (kv.Value >= 10) c++; return c; }),
            A("elem", "Element Ustası", "Açılan kule elementi", 1, 3, 7, g => { int c = 0; for (int e = 1; e <= 7; e++) if (g.ElementUnlocked((TowerElement)e)) c++; return c; }),
            A("book", "Bilge Kâtip", "Ansiklopedi kaydı", 10, 20, BookTotal, g => g.Live.BookCount(g)),
            A("level", "Köy Beyi", "Oyuncu seviyesi", 10, 20, 30, g => g.Level),
        };
        public int AchTier(AchievementDef a) => this["ach:" + a.Id];
        public static bool AchReady(GameState g, AchievementDef a) { int t = g.Live.AchTier(a); return t < 3 && a.Value(g) >= a.Tiers[t]; }

        public bool TryClaimAch(GameState g, int i, out string error)
        {
            error = "Başarım henüz tamamlanmadı";
            if (i < 0 || i >= Achievements.Length || !AchReady(g, Achievements[i])) return false;
            int t = AchTier(Achievements[i]);
            g.Shop.Diamonds += TierDiamonds[t];
            this["ach:" + Achievements[i].Id] = t + 1;
            error = null; return true;
        }

        /// <summary>Unvan: 3. basamağı alınan başarımın adı. 0 = unvan yok.</summary>
        public string Title => this["title"] > 0 && this["title"] <= Achievements.Length ? Achievements[this["title"] - 1].Name : "";
        public bool TrySetTitle(int i, out string error)
        {
            error = null;
            if (i == 0) { this["title"] = 0; return true; }
            if (i < 0 || i > Achievements.Length || AchTier(Achievements[i - 1]) < 3) { error = "Bu unvan için başarımın 3. basamağını al"; return false; }
            this["title"] = i; return true;
        }

        // ---------- Sırlar: koşulu sağlanınca açılan küçük kalıcı bonuslar (CombatMods binde) ----------
        public static readonly SecretDef[] Secrets =
        {
            new SecretDef { Name = "Buz Kırıcı", Hint = "Soğuğun kulelerini 50 kez devir", Effect = "Asker canı +%2", Found = g => g.Live["ti"] >= 50, Apply = (m, atk) => { if (atk) m.SoldierHp += 20; } },
            new SecretDef { Name = "Ejder Yemini", Hint = "Haritada kanatların uyuduğu yeri fethet", Effect = "Asker hasarı +%2", Found = g => g.Live["place:2"] > 0, Apply = (m, atk) => { if (atk) m.SoldierDamage += 20; } },
            new SecretDef { Name = "Eski Temeller", Hint = "Köyün 40 baskına dayansın", Effect = "Kule canı +%2", Found = g => g.Live["def"] >= 40, Apply = (m, atk) => { if (!atk) m.TowerHp += 20; } },
        };
        /// <summary>Araştırma bonuslarına açılmış sırları ekler (m yeni üretilmiş bir kopya olmalı).</summary>
        public static CombatMods WithSecrets(GameState g, CombatMods m, bool attack)
        {
            foreach (var s in Secrets) if (s.Found(g)) s.Apply(m, attack);
            return m;
        }

        // ---------- Sezon ödül yolu (ücretsiz, herkese açık) ----------
        public const int PathStep = 100, PathDaily = 10, PathWeekly = 30, PathWin = 2, PathSpecial = 5;
        public static readonly WheelPrize[] PathPrizes = { S(2), T(2), P(0, 1), D(10), S(4), T(4), P(1, 1), D(15), S(5), D(40) };
        public int PathPoints => this["sp"];
        public int PathClaimed => this["sc"];
        public bool PathReady => PathClaimed < PathPrizes.Length && PathPoints >= (PathClaimed + 1) * PathStep;
        public bool TryClaimPath(GameState g, out WheelPrize prize, out string error)
        {
            prize = default; error = null;
            if (!PathReady) { error = "Sezon puanı yetersiz"; return false; }
            prize = PathPrizes[PathClaimed]; this["sc"] = PathClaimed + 1;
            g.Shop.Grant(prize); return true;
        }

        // ---------- Ganimet sandığı: her zaferde bedava (oranlar ekranda yazar) ----------
        public static readonly int[] ChestPct = { 60, 25, 12, 3 };
        public static readonly WheelPrize[][] ChestPool = { new[] { S(0), T(0) }, new[] { S(1), T(1) }, new[] { P(0, 0), S(2) }, new[] { D(5) } };
        internal WheelPrize OpenChest(GameState g)
        {
            var rng = new DeterministicRng(51787 + g.BattlesWon * 613);
            int roll = rng.Next(100), t = 0;
            while (roll >= ChestPct[t]) roll -= ChestPct[t++];
            var p = ChestPool[t][rng.Next(ChestPool[t].Length)];
            g.Shop.Grant(p); return p;
        }

        // ---------- Keşif haritası ----------
        public static readonly string[] PlaceNames = { "Yıkık Tapınak", "Terk Edilmiş Kule", "Ejderha Yuvası", "Kül Kapısı" };
        public static readonly string[] PlaceRules = { "Yalnızca yakın dövüş askerleri girebilir", "Yalnızca uzaktan vuran askerler girebilir", "Yalnızca uçan askerler girebilir", "Kural yok: en güçlü ordunla gel" };
        private static RegionDef R(string name, string story, int minutes, int loot, WheelPrize? prize = null, int place = -1) => new RegionDef { Name = name, Story = story, Seconds = minutes * 60, LootPct = loot, Prize = prize, Place = place };
        public static readonly RegionDef[] Regions =
        {
            R("Sisli Çayır", "Sisin içinde eski bir araba bulundu. İçinde köyüne yetecek erzak vardı.", 5, 20),
            R("Fısıltı Korusu", "Ağaçlar isimleri fısıldıyor. Biri senin adını söyledi.", 15, 0, S(4)),
            R("Yıkık Tapınak", "Taş kapının ardında nöbet tutan birileri var.", 30, 0, T(4), 0),
            R("Tuz Gölü", "Gölün dibinde batık bir kasa parlıyordu.", 60, 30),
            R("Kuzgun Geçidi", "Kuzgunlar bir haritanın yarısını bıraktı. Öteki yarısı Kül Beyi'nde.", 120, 0, T(5)),
            R("Terk Edilmiş Kule", "Kulenin ışığı her gece yanıyor, ama içeride kimse yok.", 120, 0, A(5), 1),
            R("Çan Vadisi", "Rüzgâr esince gömülü çanlar çalıyor. Köylüler ganimeti taşıdı.", 180, 40),
            R("Cam Çölü", "Yıldırım kumu cama çevirmiş. Camın içinde bir parşömen vardı.", 240, 0, S(6)),
            R("Ejderha Yuvası", "Yuva boş değil. Yalnızca kanatlılar yaklaşabilir.", 240, 0, T(6), 2),
            R("Unutulmuş Liman", "Son gemi yüz yıl önce demir almış, yükünü bırakarak.", 360, 60),
            R("Sessiz Saray", "Tahtın üstünde bir not: Kül Beyi yalnızca bir kukladır.", 360, 0, D(50)),
            R("Kül Kapısı", "Kapının ardında Kül Beyi'ni yöneten el bekliyor.", 480, 0, D(80), 3),
        };
        public int MapDone => this["map"];
        public int ExploreLeft => this["exp"];
        public static int RegionLevel(int i) => 5 + i * 2; // Sv5: ilk 30 askerin sığdığı ordu

        // Keşfe asker gider (approved #181): en az 30 asker, ilk bölgede %10'u ölür; bölge ilerledikçe asker sayısı, kayıp ve bedel artar. Değerler GEÇİCİ.
        public static int ExploreMin(int i) => 30 + 8 * i;
        public static int ExploreLossPct(int i) => 10 + 3 * i;
        /// <summary>Yol bedeli: açık kaynaklardan (demir hariç) deponun %5'i; her iki bölgede bir +%1.</summary>
        public static ResourceCost ExploreCost(GameState g, int i)
        {
            int Part(ResourceType t) => ResourceRules.IsUnlocked(g.Config, t, g.Level) ? (int)((long)g.CapacityOf(t) * (5 + i / 2) / 100) : 0;
            return new ResourceCost(Part(ResourceType.Wood), Part(ResourceType.Stone), Part(ResourceType.Gold));
        }
        private static string TeamKey(int type) => "es" + type;
        /// <summary>Keşifteki askerler (dönene kadar orduda yer kaplar, savaşa giremez).</summary>
        public int AwayOf(SoldierType t) => this[TeamKey((int)t)];
        public int AwayHousing { get { int h = 0; for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) h += AwayOf((SoldierType)i) * GameRules.Housing((SoldierType)i); return h; } }

        /// <summary>Hazır ekip önerisi: en az sayıyı eğitimi en kısa (kaybı en ucuz) askerlerden doldurur.</summary>
        public static Dictionary<SoldierType, int> SuggestTeam(GameState g, int count)
        {
            var types = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (g.Inventory.Get((SoldierType)i) > 0) types.Add((SoldierType)i);
            types.Sort((a, b) => { int c = ContentCatalog.Soldier(a).TrainTime.CompareTo(ContentCatalog.Soldier(b).TrainTime); return c != 0 ? c : a.CompareTo(b); });
            var team = new Dictionary<SoldierType, int>();
            foreach (var t in types) { int n = Math.Min(count, g.Inventory.Get(t)); if (n > 0) { team[t] = n; count -= n; } }
            return team;
        }

        public bool TryExplore(GameState g, Dictionary<SoldierType, int> team, out string error)
        {
            error = null;
            if (ExploreLeft > 0) { error = "Keşif ekibi yolda"; return false; }
            if (MapDone >= Regions.Length) { error = "Tüm harita keşfedildi"; return false; }
            if (g.Level < RegionLevel(MapDone)) { error = "Bu bölge Sv " + ProgressionRules.At(RegionLevel(MapDone)) + " açılır"; return false; }
            long total = 0;
            foreach (var kv in team)
            {
                if (kv.Value < 0 || kv.Value > g.Inventory.Get(kv.Key)) { error = "Bu kadar askerin yok"; return false; }
                total += kv.Value;
            }
            if (total < ExploreMin(MapDone)) { error = "Keşfe en az " + ExploreMin(MapDone) + " asker gerekli"; return false; }
            var cost = ExploreCost(g, MapDone);
            foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
                if (g.Wallet.Get(t) < cost.Get(t)) { error = "Yetersiz " + GameState.ResName(t) + ": " + g.Wallet.Get(t) + " / " + cost.Get(t); return false; }
            g.Wallet.Plunder(cost);
            foreach (var kv in team) { g.Inventory.TryRemove(kv.Key, kv.Value); this[TeamKey((int)kv.Key)] = kv.Value; }
            this["exp"] = Regions[MapDone].Seconds; return true;
        }

        private void AdvanceMap(GameState g, int seconds, List<string> events)
        {
            if (ExploreLeft <= 0) return;
            this["exp"] = Math.Max(0, ExploreLeft - seconds);
            if (ExploreLeft > 0 || MapDone >= Regions.Length) return;
            var r = Regions[MapDone];
            int pct = ExploreLossPct(MapDone), sent = 0, dead = 0;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) // kayıp türlere sırayla dağılır; toplam tam %pct (aşağı yuvarlanır)
            {
                int n = AwayOf((SoldierType)i); if (n <= 0) continue;
                sent += n; int d = sent * pct / 100 - dead; dead += d;
                g.Inventory.Add((SoldierType)i, n - d); this[TeamKey(i)] = 0;
            }
            this["map"] = MapDone + 1;
            if (r.LootPct > 0) GiveResources(g, r.LootPct);
            if (r.Prize.HasValue) g.Grant(r.Prize.Value);
            events.Add("Keşif tamamlandı: " + r.Name);
            if (sent > 0) events.Add("Keşiften dönen asker: " + (sent - dead) + ", ölen: " + dead);
        }

        /// <summary>Açık kaynakların her birinden deponun yüzdesi kadar (sığan kısmı).</summary>
        public static ResourceCost GiveResources(GameState g, int pct)
        {
            var a = new int[4];
            for (int i = 0; i < 4; i++)
                if (ResourceRules.IsUnlocked(g.Config, (ResourceType)i, g.Level)) g.Wallet.TryAdd((ResourceType)i, (int)((long)g.CapacityOf((ResourceType)i) * pct / 100), g.Level, out a[i], out _);
            return new ResourceCost(a[0], a[1], a[2], a[3]);
        }

        // ---------- Ansiklopedi ----------
        public const int BookTotal = 32, BookDiamonds = 50; // 16 asker + 7 element + 8 tuzak + 1 uyum
        public int BookCount(GameState g)
        {
            int c = this["combo"] > 0 ? 1 : 0;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) if (g.SoldierUnlocked((SoldierType)i)) c++;
            for (int i = 1; i <= 7; i++) if (this["se" + i] > 0) c++;
            for (int i = 1; i <= TrapCatalog.Count; i++) if (this["st" + i] > 0) c++;
            return c;
        }
        public bool TryClaimBook(GameState g, out string error)
        {
            error = null;
            if (this["book"] > 0) { error = "Zaten alındı"; return false; }
            if (BookCount(g) < BookTotal) { error = "Ansiklopedi tamamlanmadı"; return false; }
            this["book"] = 1; g.Shop.Diamonds += BookDiamonds; return true;
        }

        /// <summary>Savaşta görülenler: rakip kule elementleri, tetiklenen tuzaklar, element uyumu.</summary>
        public void Witness(BattleSim sim)
        {
            foreach (var st in sim.Structures)
            {
                if (st.Kind != StructKind.Tower) continue;
                if (st.Element != TowerElement.None) this["se" + (int)st.Element] = 1;
                if (st.Science != TowerElement.None) this["se" + (int)st.Science] = 1;
            }
            for (int i = 1; i <= TrapCatalog.Count; i++) if ((sim.TrapsSeen & (1 << i)) != 0) this["st" + i] = 1;
            if (sim.Combos > 0) this["combo"] = 1;
        }

        /// <summary>Kaldırılan Görünüm bölümü (approved #181): elmasla alınmış kozmetiklerin bedeli bir kez iade edilir, eski kayıt anahtarları silinir.</summary>
        internal void RetireLook(GameState g)
        {
            foreach (var key in new List<string>(n.Keys))
            {
                if (key == "own:ground2" || key == "own:ground3") g.Shop.Diamonds += 60;
                else if (key == "own:ground1") g.Shop.Diamonds += 40;
                else if (key.StartsWith("own:", StringComparison.Ordinal)) g.Shop.Diamonds += 50; // çatı ve ordu renkleri
                else if (!key.StartsWith("use:", StringComparison.Ordinal) && !key.StartsWith("decor:", StringComparison.Ordinal) && key != "merch") continue;
                n.Remove(key);
            }
        }

        // ---------- Gün dönümü ----------
        public const int AwayDays = 3;
        internal void Advance(GameState g, int seconds, int day, List<string> events)
        {
            AdvanceMap(g, seconds, events);
            int last = this["day"];
            if (day <= last) return; // gün yalnızca ileri gider
            this["day"] = day;
            if (last == 0) return;   // ilk gün: karşılaştırılacak gün yok
            if (day - last >= AwayDays)
            {
                g.Shop.Grant(S(3)); g.Shop.Grant(T(3)); var r = GiveResources(g, 10);
                events.Add("Hoş geldin geri! Hediyen: 10 dk yapı ve eğitim parşömeni + " + r);
            }
            if (Calendar.Season(day) != Calendar.Season(last))
            {
                int l = Calendar.League(g.Trophies);
                g.Shop.Diamonds += Calendar.LeagueDiamonds[l];
                if (g.Trophies > 500) g.Trophies = 500 + (g.Trophies - 500) / 2; // yumuşak sıfırlama
                this["sp"] = 0; this["sc"] = 0;
                events.Add("Sezon bitti! Ligin: " + Calendar.LeagueNames[l] + ", ödülün: " + Calendar.LeagueDiamonds[l] + " elmas");
            }
            if (g.Level < 2) return;
            switch (new DeterministicRng(day * 53 + 211).Next(5)) // günün küçük köy olayı
            {
                case 0: events.Add("Bir köylü tarlada hazine sandığı buldu: " + GiveResources(g, 5)); break;
                case 1: g.Shop.BoostLeft[0] = Math.Min(DiamondShop.MaxBoostSeconds, g.Shop.BoostLeft[0] + 8 * 3600); events.Add("Köy kuyusu taştı: 8 saat üretim +%10"); break;
                case 2: g.Shop.Grant(T(0)); events.Add("Emekli bir komutan köye uğradı: 1 dk eğitim parşömeni bıraktı"); break;
            }
        }
    }
}
