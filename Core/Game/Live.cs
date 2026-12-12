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
    public sealed class CosmeticDef { public string Id, Slot, Name, Need; public int Price; public Func<GameState, bool> Free; }
    public struct MerchantOffer { public ResourceType Pay; public int PayPct; public WheelPrize Prize; }

    /// <summary>
    /// Uzun soluklu içerik (approved #172): başarımlar, sırlar, sezon yolu, keşif haritası, gezgin tüccar, ganimet sandığı, seriler,
    /// ansiklopedi, kozmetik, dekor ve günlük köy olayları. Tüm durum tek sayaç sözlüğünde durur ("n anahtar değer" satırları);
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
            R("Sisli Çayır", "Sisin içinde eski bir araba bulundu. İçinde köyüne yetecek erzak vardı.", 5, 10),
            R("Fısıltı Korusu", "Ağaçlar isimleri fısıldıyor. Biri senin adını söyledi.", 15, 0, S(2)),
            R("Yıkık Tapınak", "Taş kapının ardında nöbet tutan birileri var.", 30, 0, null, 0),
            R("Tuz Gölü", "Gölün dibinde batık bir kasa parlıyordu.", 60, 15),
            R("Kuzgun Geçidi", "Kuzgunlar bir haritanın yarısını bıraktı. Öteki yarısı Kül Beyi'nde.", 120, 0, T(3)),
            R("Terk Edilmiş Kule", "Kulenin ışığı her gece yanıyor, ama içeride kimse yok.", 120, 0, null, 1),
            R("Çan Vadisi", "Rüzgâr esince gömülü çanlar çalıyor. Köylüler ganimeti taşıdı.", 180, 20),
            R("Cam Çölü", "Yıldırım kumu cama çevirmiş. Camın içinde bir parşömen vardı.", 240, 0, S(4)),
            R("Ejderha Yuvası", "Yuva boş değil. Yalnızca kanatlılar yaklaşabilir.", 240, 0, null, 2),
            R("Unutulmuş Liman", "Son gemi yüz yıl önce demir almış, yükünü bırakarak.", 360, 25),
            R("Sessiz Saray", "Tahtın üstünde bir not: Kül Beyi yalnızca bir kukladır.", 360, 0, D(15)),
            R("Kül Kapısı", "Kapının ardında Kül Beyi'ni yöneten el bekliyor.", 480, 0, null, 3),
        };
        public int MapDone => this["map"];
        public int ExploreLeft => this["exp"];
        public static int RegionLevel(int i) => 2 + i * 2;
        public bool TryExplore(GameState g, out string error)
        {
            error = null;
            if (ExploreLeft > 0) { error = "Keşif ekibi yolda"; return false; }
            if (MapDone >= Regions.Length) { error = "Tüm harita keşfedildi"; return false; }
            if (g.Level < RegionLevel(MapDone)) { error = "Bu bölge Sv " + RegionLevel(MapDone) + "'te açılır"; return false; }
            this["exp"] = Regions[MapDone].Seconds; return true;
        }

        private void AdvanceMap(GameState g, int seconds, List<string> events)
        {
            if (ExploreLeft <= 0) return;
            this["exp"] = Math.Max(0, ExploreLeft - seconds);
            if (ExploreLeft > 0 || MapDone >= Regions.Length) return;
            var r = Regions[MapDone];
            this["map"] = MapDone + 1;
            if (r.LootPct > 0) GiveResources(g, r.LootPct);
            if (r.Prize.HasValue) g.Shop.Grant(r.Prize.Value);
            events.Add("Keşif tamamlandı: " + r.Name);
        }

        /// <summary>Açık kaynakların her birinden deponun yüzdesi kadar (sığan kısmı).</summary>
        public static ResourceCost GiveResources(GameState g, int pct)
        {
            var a = new int[4];
            for (int i = 0; i < 4; i++)
                if (ResourceRules.IsUnlocked(g.Config, (ResourceType)i, g.Level)) g.Wallet.TryAdd((ResourceType)i, (int)((long)g.CapacityOf((ResourceType)i) * pct / 100), g.Level, out a[i], out _);
            return new ResourceCost(a[0], a[1], a[2], a[3]);
        }

        // ---------- Gezgin tüccar: günde bir takas. Saat aralığı yalnızca istemcide gösterilir ----------
        // shortcut: saat denetimi sunucuda yok (işlemlerde yalnızca gün var), gerekirse GameActions'a saat geçirilir
        public static int MerchantHour(int day) => 8 + new DeterministicRng(day * 31 + 77).Next(13);
        public static MerchantOffer[] MerchantOffers(int day)
        {
            var rng = new DeterministicRng(day * 131 + 9);
            return new[]
            {
                new MerchantOffer { Pay = ResourceType.Wood, PayPct = 20, Prize = rng.Next(2) == 0 ? S(3) : T(3) },
                new MerchantOffer { Pay = ResourceType.Stone, PayPct = 35, Prize = rng.Next(2) == 0 ? S(4) : P(1, 1) },
            };
        }
        public static int MerchantPrice(GameState g, MerchantOffer o) => (int)((long)g.CapacityOf(o.Pay) * o.PayPct / 100);
        public bool MerchantOpen(int day) => this["merch"] < day;
        public bool TryTrade(GameState g, int day, int i, out string error)
        {
            error = null;
            var offers = MerchantOffers(day);
            if (i < 0 || i >= offers.Length) { error = "Geçersiz"; return false; }
            if (!MerchantOpen(day)) { error = "Tüccarla bugün zaten takas yaptın"; return false; }
            if (!ResourceRules.IsUnlocked(g.Config, offers[i].Pay, g.Level)) { error = GameState.ResName(offers[i].Pay) + " henüz açılmadı"; return false; }
            int price = MerchantPrice(g, offers[i]), have = g.Wallet.Get(offers[i].Pay);
            if (have < price) { error = "Yetersiz " + GameState.ResName(offers[i].Pay) + ": " + have + " / " + price; return false; }
            g.Wallet.SetAmount(offers[i].Pay, have - price);
            g.Shop.Grant(offers[i].Prize);
            this["merch"] = day; return true;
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

        // ---------- Kozmetik: savaş gücünü değiştirmez ----------
        private static CosmeticDef C(string id, string slot, string name, int price, string need = null, Func<GameState, bool> free = null) => new CosmeticDef { Id = id, Slot = slot, Name = name, Price = price, Need = need, Free = free };
        public static readonly string[] CosmeticSlots = { "flag", "crest", "ground", "roof", "army" };
        public static readonly CosmeticDef[] Cosmetics =
        {
            C("flag0", "flag", "Kırmızı", 0), C("flag1", "flag", "Mavi", 0), C("flag2", "flag", "Yeşil", 0), C("flag3", "flag", "Mor", 0),
            C("flag4", "flag", "Altın", 0, "Altın Lig'e ulaş", g => Math.Max(g.Live["bestcup"], g.Trophies) >= Calendar.LeagueTrophies[2]),
            C("crest0", "crest", "Kılıç", 0), C("crest1", "crest", "Çekiç", 0), C("crest2", "crest", "Mücevher", 0), C("crest3", "crest", "Parşömen", 0),
            C("ground0", "ground", "Mevsim", 0), C("ground1", "ground", "Sonbahar", 40), C("ground2", "ground", "Kar", 60), C("ground3", "ground", "Çöl", 60),
            C("roof0", "roof", "Klasik", 0), C("roof1", "roof", "Gece", 50), C("roof2", "roof", "Zümrüt", 50),
            C("roof3", "roof", "Altın", 0, "7 gün giriş yap", g => g.Shop.LoginCount >= 7),
            C("army0", "army", "Klasik", 0), C("army1", "army", "Kızıl", 50), C("army2", "army", "Safir", 50),
            C("army3", "army", "Altın", 0, "Sv 20'ye ulaş", g => g.Level >= 20),
        };
        public bool Owns(GameState g, CosmeticDef c) => c.Free != null ? c.Free(g) : c.Price == 0 || this["own:" + c.Id] > 0;
        /// <summary>Yuvadaki seçili kozmetiğin sırası (o yuvanın kendi listesinde; 0 = varsayılan).</summary>
        public int Wearing(string slot) => this["use:" + slot];
        public bool TryCosmetic(GameState g, int i, out string error)
        {
            error = null;
            if (i < 0 || i >= Cosmetics.Length) { error = "Geçersiz"; return false; }
            var c = Cosmetics[i];
            if (!Owns(g, c))
            {
                if (c.Free != null) { error = c.Need; return false; }
                if (g.Shop.Diamonds < c.Price) { error = "Yetersiz elmas: " + g.Shop.Diamonds + " / " + c.Price; return false; }
                g.Shop.Diamonds -= c.Price; this["own:" + c.Id] = 1;
            }
            int k = 0; foreach (var o in Cosmetics) { if (o == c) break; if (o.Slot == c.Slot) k++; }
            this["use:" + c.Slot] = k; return true;
        }

        // ---------- Dekor: boş kareye konur, savaşta yoktur; üstüne yapı gelirse kalkar ----------
        public const int MaxDecor = 12;
        public static readonly string[] DecorNames = { "Yok", "Çit", "Heykel", "Çiçek Bahçesi", "Kuyu" };
        public static readonly int[] DecorWood = { 0, 60, 250, 120, 180 };
        private const string DecorPrefix = "decor:";
        private static bool DecorPos(string key, out GridPos p)
        {
            p = default;
            if (!key.StartsWith(DecorPrefix, StringComparison.Ordinal)) return false;
            var q = key.Substring(DecorPrefix.Length).Split(',');
            if (q.Length != 2 || !int.TryParse(q[0], out int x) || !int.TryParse(q[1], out int y)) return false;
            p = new GridPos(x, y); return true;
        }
        public List<KeyValuePair<GridPos, int>> Decors(GameState g)
        {
            var list = new List<KeyValuePair<GridPos, int>>();
            foreach (var kv in n)
                if (DecorPos(kv.Key, out var p) && kv.Value > 0 && kv.Value < DecorNames.Length && g.Layout.InBounds(p) && g.Layout.Get(p) == CellKind.Empty)
                    list.Add(new KeyValuePair<GridPos, int>(p, kv.Value));
            return list;
        }
        public bool TryDecor(GameState g, GridPos p, int kind, out string error)
        {
            error = null;
            string key = DecorPrefix + p.X + "," + p.Y;
            if (kind < 0 || kind >= DecorNames.Length || !g.Layout.InBounds(p)) { error = "Geçersiz"; return false; }
            if (kind == 0) { this[key] = 0; return true; }
            if (g.Layout.Get(p) != CellKind.Empty) { error = "Hücre dolu"; return false; }
            var shown = Decors(g);
            if (this[key] == 0 && shown.Count >= MaxDecor) { error = "Dekor sınırı " + MaxDecor; return false; }
            int have = g.Wallet.Get(ResourceType.Wood);
            if (have < DecorWood[kind]) { error = "Yetersiz Odun: " + have + " / " + DecorWood[kind]; return false; }
            // yapıların altında kalmış eski dekor kayıtları silinir (kayıt sınırsız büyümesin)
            foreach (var k in new List<string>(n.Keys)) if (k.StartsWith(DecorPrefix, StringComparison.Ordinal)) n.Remove(k);
            foreach (var kv in shown) n[DecorPrefix + kv.Key.X + "," + kv.Key.Y] = kv.Value;
            g.Wallet.SetAmount(ResourceType.Wood, have - DecorWood[kind]);
            this[key] = kind; return true;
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
