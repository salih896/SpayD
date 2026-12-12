using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;
using NUnit.Framework;

namespace GameCore.Tests
{
    /// <summary>Uzun soluklu içerik ve özel savaşlar (approved #172).</summary>
    public class LiveTests
    {
        private const int Day = 20800;

        private static GameState Player(int level, int swords = 0, int day = Day)
        {
            var g = GameState.NewGame();
            for (int l = 1; l < level; l++) g.TotalXp += ProgressionRules.XpToNextLevel(l);
            g.AddTowerDirect(new GridPos(6, 5), TowerType.Archer, 1);
            g.RecomputeCapacity();
            g.LastRaidDay = day + 1000; // bu testlerde günlük baskın araya girmesin
            g.Advance(0, day);
            if (swords > 0) g.Inventory.Add(SoldierType.Swordsman, swords);
            return g;
        }

        private static GameState Reload(GameState g) => GameSave.Load(GameSave.Save(g, 1), ResourceConfig.CreateDefault(), out _);

        private static BattleSim PlayAll(BattleSim sim, int size) { BotBattle.DeployAll(sim, size); for (int i = 0; i <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; i++) sim.Step(); return sim; }

        // ---------- Takvim ----------
        [Test]
        public void Takvim_HaftaSonuVeFestival()
        {
            Assert.AreEqual(3, Calendar.DayOfWeek(0), "1 Ocak 1970 perşembe");
            int weekend = 0, festival = 0; var seen = new HashSet<Weather>();
            for (int d = Day; d < Day + 140; d++)
            {
                var e = Calendar.EventOf(d);
                if (e == DayEvent.DoubleLoot) { weekend++; Assert.GreaterOrEqual(Calendar.DayOfWeek(d), 5); }
                if (e == DayEvent.ElementFestival) festival++;
                seen.Add(Calendar.WeatherOf(d));
            }
            Assert.AreEqual(40, weekend); Assert.AreEqual(20, festival); Assert.AreEqual(5, seen.Count);
        }

        [Test]
        public void Lig_EsikleriSirali()
        {
            Assert.AreEqual(0, Calendar.League(0)); Assert.AreEqual(0, Calendar.League(199)); Assert.AreEqual(1, Calendar.League(200));
            Assert.AreEqual(Calendar.LeagueNames.Length - 1, Calendar.League(99999));
        }

        // ---------- Kayıt ----------
        [Test]
        public void Kayit_SayaclarVeHaftalikGorevKorunur()
        {
            var g = Player(6);
            g.Live["boss"] = 3; g.Live["use:flag"] = 2;
            g.Wallet.SetAmount(ResourceType.Wood, 1000);
            Assert.IsTrue(g.Live.TryDecor(g, new GridPos(9, 9), 2, out var err), err);
            var h = Reload(g);
            foreach (var kv in g.Live.All) Assert.AreEqual(kv.Value, h.Live[kv.Key], kv.Key);
            Assert.AreEqual(g.Quests.WeeklyWeek, h.Quests.WeeklyWeek);
            CollectionAssert.AreEqual(g.Quests.WeeklyIds, h.Quests.WeeklyIds);
            Assert.AreEqual(GameSave.Save(g, 5), GameSave.Save(h, 5));
        }

        [Test]
        public void HaftalikGorev_YeniHaftadaYenilenir_OduluVerir()
        {
            var g = Player(8);
            int count = 0; QuestDef q = null;
            foreach (var x in g.Quests.Visible(g.Level)) if (x.Kind == QuestKind.Weekly) { count++; q = x; }
            Assert.Greater(count, 0);
            g.Quests.Report(q.Event, q.Target, g.Level);
            int diamonds = g.Shop.Diamonds, points = g.Live.PathPoints;
            Assert.IsTrue(g.TryClaimQuest(q.Id, out _, out var err), err);
            Assert.GreaterOrEqual(g.Shop.Diamonds, diamonds + GameState.WeeklyQuestDiamonds);
            Assert.AreEqual(points + Live.PathWeekly, g.Live.PathPoints);
            int w = g.Quests.WeeklyWeek;
            g.Advance(0, Day + 7);
            Assert.AreEqual(w + 1, g.Quests.WeeklyWeek);
        }

        // ---------- Başarım, sezon, harita ----------
        [Test]
        public void Basarim_BasamakBirKezAlinir_UnvanSonBasamakta()
        {
            var g = Player(3);
            int i = System.Array.FindIndex(Live.Achievements, a => a.Id == "tower");
            Assert.IsFalse(g.Live.TryClaimAch(g, i, out _));
            g.Live["td"] = 25;
            int d = g.Shop.Diamonds;
            Assert.IsTrue(g.Live.TryClaimAch(g, i, out _)); Assert.AreEqual(d + 5, g.Shop.Diamonds);
            Assert.IsFalse(g.Live.TryClaimAch(g, i, out _), "aynı basamak iki kez alınmaz");
            Assert.IsFalse(g.Live.TrySetTitle(i + 1, out _));
            g.Live["td"] = 500;
            Assert.IsTrue(g.Live.TryClaimAch(g, i, out _)); Assert.IsTrue(g.Live.TryClaimAch(g, i, out _)); Assert.IsFalse(g.Live.TryClaimAch(g, i, out _));
            Assert.IsTrue(g.Live.TrySetTitle(i + 1, out _)); Assert.AreEqual("Kule Avcısı", g.Live.Title);
            Assert.IsFalse(g.Live.TryClaimAch(g, -1, out _)); Assert.IsFalse(g.Live.TryClaimAch(g, 99, out _));
        }

        [Test]
        public void Sezon_BitinceOdulVeYumusakSifirlama()
        {
            int lastDay = Calendar.SeasonDays * 700 - 1;
            var g = Player(6, 0, lastDay);
            g.Trophies = 900; g.Live["sp"] = 250; g.Live["sc"] = 1;
            Assert.IsTrue(g.Live.TryClaimPath(g, out _, out _)); Assert.IsFalse(g.Live.TryClaimPath(g, out _, out _), "250 puan = 2 basamak");
            int d = g.Shop.Diamonds;
            g.Advance(0, lastDay + 1);
            Assert.AreEqual(700, g.Trophies); Assert.AreEqual(0, g.Live.PathPoints); Assert.AreEqual(0, g.Live.PathClaimed);
            Assert.AreEqual(d + Calendar.LeagueDiamonds[3], g.Shop.Diamonds);
        }

        [Test]
        public void Harita_KesifSureliVeSirali()
        {
            var g = Player(1);
            Assert.IsFalse(g.Live.TryExplore(g, out _), "Sv 2'de açılır");
            g = Player(6);
            Assert.IsTrue(g.Live.TryExplore(g, out _)); Assert.IsFalse(g.Live.TryExplore(g, out _), "ekip yolda");
            g.Advance(Live.Regions[0].Seconds - 1, Day); Assert.AreEqual(0, g.Live.MapDone);
            g.Advance(1, Day); Assert.AreEqual(1, g.Live.MapDone);
            g.Live["map"] = 3;
            Assert.IsFalse(g.Live.TryExplore(g, out _), "4. bölge Sv 8 ister");
            Assert.IsTrue(SpecialBattles.PlaceFound(g, 0)); Assert.IsFalse(SpecialBattles.PlaceFound(g, 1));
        }

        [Test]
        public void UzunAra_HosGeldinPaketi_GunIkiKezIslenmez()
        {
            var g = Player(1);
            int s = g.Shop.Speed[3];
            g.Advance(0, Day + 2); Assert.AreEqual(s, g.Shop.Speed[3]);
            g.Advance(0, Day + 5); Assert.AreEqual(s + 1, g.Shop.Speed[3]);
            g.Advance(0, Day + 5); g.Advance(0, Day); Assert.AreEqual(s + 1, g.Shop.Speed[3]);
            Assert.AreEqual(Day + 5, g.Today);
        }

        [Test]
        public void Tuccar_GundeBirTakas()
        {
            var g = Player(6);
            g.Wallet.SetAmount(ResourceType.Wood, g.CapacityOf(ResourceType.Wood));
            int wood = g.Wallet.Get(ResourceType.Wood);
            Assert.IsTrue(g.Live.TryTrade(g, Day, 0, out var err), err);
            Assert.AreEqual(wood - g.CapacityOf(ResourceType.Wood) / 5, g.Wallet.Get(ResourceType.Wood), 1);
            Assert.IsFalse(g.Live.TryTrade(g, Day, 0, out _));
            Assert.IsFalse(g.Live.TryTrade(g, Day + 1, 7, out _));
        }

        [Test]
        public void Dekor_SinirVeDoluKare()
        {
            var g = Player(6);
            g.Wallet.SetAmount(ResourceType.Wood, 100000);
            Assert.IsFalse(g.Live.TryDecor(g, new GridPos(5, 3), 1, out _), "yol dolu");
            Assert.IsFalse(g.Live.TryDecor(g, new GridPos(-1, 3), 1, out _));
            int placed = 0;
            for (int x = 0; x < 11 && placed < Live.MaxDecor; x++) for (int y = 0; y < 11 && placed < Live.MaxDecor; y++) if (g.Live.TryDecor(g, new GridPos(x, y), 1, out _)) placed++;
            Assert.AreEqual(Live.MaxDecor, placed);
            Assert.IsFalse(g.Live.TryDecor(g, new GridPos(10, 10), 1, out _), "sınır dolu");
            var first = g.Live.Decors(g)[0].Key;
            Assert.IsTrue(g.Live.TryDecor(g, first, 0, out _)); Assert.AreEqual(Live.MaxDecor - 1, g.Live.Decors(g).Count);
        }

        [Test]
        public void Kozmetik_BirKezOdenir_KosulluSatilmaz()
        {
            var g = Player(6); g.Shop.Diamonds = 60;
            int snow = System.Array.FindIndex(Live.Cosmetics, c => c.Id == "ground2"), gold = System.Array.FindIndex(Live.Cosmetics, c => c.Id == "army3");
            Assert.IsTrue(g.Live.TryCosmetic(g, snow, out _)); Assert.AreEqual(0, g.Shop.Diamonds); Assert.AreEqual(2, g.Live.Wearing("ground"));
            Assert.IsTrue(g.Live.TryCosmetic(g, snow - 2, out _)); Assert.IsTrue(g.Live.TryCosmetic(g, snow, out _), "sahip olunan yeniden seçilir");
            Assert.IsFalse(g.Live.TryCosmetic(g, gold, out _), "Sv 20 ister");
        }

        // ---------- Özel savaşlar ----------
        [Test]
        public void OzelSavas_IslemSatiriAyniSonucuVerir()
        {
            foreach (SpecialKind k in new[] { SpecialKind.Boss, SpecialKind.Ladder, SpecialKind.Bet })
            {
                var a = Player(7, 60); a.Wallet.SetAmount(ResourceType.Gold, a.CapacityOf(ResourceType.Gold)); a.Wallet.SetAmount(ResourceType.Wood, a.CapacityOf(ResourceType.Wood));
                var b = Reload(a);
                var sim = SpecialBattles.Start(a, k, 0, out var t, out var err);
                Assert.IsNotNull(sim, k + ": " + err);
                PlayAll(sim, t.Defense.Layout.Size);
                SpecialBattles.Finish(a, k, 0, t, sim, sim.Result(t.Pool, a.Config, t.Level), out _);
                Assert.IsTrue(GameActions.Apply(b, "special " + (int)k + " 0 " + sim.CommandsText(), Day, out err), k + ": " + err);
                Assert.AreEqual(GameSave.Save(a, 9), GameSave.Save(b, 9), k.ToString());
            }
        }

        [Test]
        public void OzelSavas_KomutsuzSatirYenilgidir_MerdivenSifirlanir()
        {
            var g = Player(6, 20);
            g.Live["ladder"] = 3;
            Assert.IsTrue(GameActions.Apply(g, "special 2 0", Day, out var err), err);
            Assert.AreEqual(0, g.Live["ladder"]); Assert.AreEqual(20, g.Inventory.Get(SoldierType.Swordsman), "gönderilmeyen asker döner");
            Assert.IsFalse(GameActions.Apply(g, "special 2 0", Day, out _), "merdiven günde bir");
            foreach (var bad in new[] { "special", "special 9 0", "special 4 99", "special 4 -1", "special 0 0 bozuk", "special 1 0", "ladder", "trade 5", "ach 0", "cosm 999", "decor 1 1 9", "title 3", "path", "book" })
                Assert.IsFalse(GameActions.Apply(Player(6, 20), bad, Day, out _), bad);
            Assert.IsTrue(GameActions.IsBattle("special 0 0")); Assert.IsTrue(GameActions.IsBattle("campaign 0")); Assert.IsFalse(GameActions.IsBattle("login")); Assert.IsFalse(GameActions.IsBattle(null));
        }

        [Test]
        public void Merdiven_CikincaBasamakOdulu()
        {
            var g = Player(6); g.Live["ladder"] = 2;
            int s = g.Shop.Speed[3];
            Assert.IsTrue(SpecialBattles.TryCashLadder(g, out var won, out _)); Assert.AreEqual(1, won.Length); Assert.AreEqual(s + 1, g.Shop.Speed[3]);
            Assert.IsFalse(SpecialBattles.TryCashLadder(g, out _, out _));
        }

        [Test]
        public void GizemliYer_AskerKurali()
        {
            Assert.IsTrue(SpecialBattles.Allowed(SpecialKind.Place, 0, SoldierType.Swordsman)); Assert.IsFalse(SpecialBattles.Allowed(SpecialKind.Place, 0, SoldierType.Archer));
            Assert.IsTrue(SpecialBattles.Allowed(SpecialKind.Place, 1, SoldierType.Archer)); Assert.IsFalse(SpecialBattles.Allowed(SpecialKind.Place, 2, SoldierType.Archer));
            Assert.IsTrue(SpecialBattles.Allowed(SpecialKind.Place, 2, SoldierType.DragonRider)); Assert.IsTrue(SpecialBattles.Allowed(SpecialKind.Boss, 0, SoldierType.Archer));
            var g = Player(8, 30); g.Live["map"] = 3; g.Inventory.Add(SoldierType.Archer, 10);
            var sim = SpecialBattles.Start(g, SpecialKind.Place, 0, out _, out var err);
            Assert.IsNotNull(sim, err); Assert.AreEqual(0, sim.StockOf(SoldierType.Archer)); Assert.AreEqual(10, g.Inventory.Get(SoldierType.Archer));
        }

        [Test]
        public void Boss_UyuyanKulelerYariYikimdaUyanir()
        {
            var g = Player(10, 1);
            var t = SpecialBattles.Target(g, SpecialKind.Boss, 0);
            Assert.Greater(t.Defense.Dormant.Count, 0);
            var sim = new BattleSim(t.Defense, new Dictionary<SoldierType, int> { { SoldierType.Giant, 120 } }, new Dictionary<SoldierType, int> { { SoldierType.Giant, 20 } }, 3);
            int awakeAt = -1;
            BotBattle.DeployAll(sim, t.Defense.Layout.Size);
            for (int i = 0; i < BattleSim.TimeLimitTicks && !sim.Finished; i++)
            {
                sim.Step();
                bool dormant = false; int down = 0; foreach (var st in sim.Structures) { dormant |= st.Dormant; if (!st.Alive) down++; }
                if (!dormant && awakeAt < 0) { awakeAt = i; Assert.GreaterOrEqual(down * 2, sim.Structures.Count - t.Defense.Dormant.Count); }
            }
            Assert.GreaterOrEqual(awakeAt, 0, "uyanmalı"); Assert.IsTrue(sim.Result(t.Pool, g.Config, t.Level).Victory);
        }

        // ---------- Nadir köyler, savaş kodu ----------
        [Test]
        public void ListeHedefi_NadirOranlariVeGecerliKoy()
        {
            int rare = 0, hidden = 0;
            for (int s = 0; s < 400; s++)
            {
                var t = TargetGenerator.Listed(12, 1, 1000 + s);
                if (t.Rare != null) rare++;
                if (t.Defense.Hidden.Count > 0) hidden++;
                Assert.Greater(t.Defense.Towers.Count, 0); Assert.IsTrue(t.Defense.Layout.Validate(out var err), err);
                foreach (var kv in t.Defense.Traps) Assert.LessOrEqual(TrapCatalog.Get(kv.Value).UnlockLevel, t.Level);
                foreach (var p in t.Defense.Hidden) Assert.IsTrue(t.Defense.Towers.ContainsKey(p));
            }
            Assert.That(rare, Is.InRange(40, 100)); Assert.That(hidden, Is.InRange(35, 90));
            Assert.IsNull(TargetGenerator.Listed(4, 1, 7).Rare);
        }

        [Test]
        public void SavasKodu_AyniSavasiOynatir_BozukKodReddedilir()
        {
            for (int s = 0; s < 6; s++)
            {
                var g = Player(12, 40); g.Inventory.Add(SoldierType.Archer, 20);
                g.SoldierElements[SoldierType.Swordsman] = (TowerElement.Fire, TowerElement.Ice);
                var t = TargetGenerator.Listed(12, s % 3, 500 + s * 7);
                var sim = g.StartAttack(t.Defense, 77 + s, out _);
                PlayAll(sim, t.Defense.Layout.Size);
                string code = BattleCode.Encode(sim);
                Assert.Less(code.Length, 20000);
                var rep = BattleCode.Decode(code, out var err);
                Assert.IsNotNull(rep, err);
                for (int i = 0; i <= BattleSim.TimeLimitTicks + 1 && !rep.Finished; i++) rep.Step();
                var a = sim.Result(t.Pool, g.Config, 1); var b = rep.Result(t.Pool, g.Config, 1);
                Assert.AreEqual(sim.Tick, rep.Tick); Assert.AreEqual(a.OverallDamagePct, b.OverallDamagePct); Assert.AreEqual(BattleResult.Total(a.Returned), BattleResult.Total(b.Returned));
            }
            foreach (var bad in new[] { null, "", "merhaba", "KS1-", "KS1-!!!!", "KS1-AAAA", "KS9-AAAA", "KS1-" + new string('A', 70000) })
                Assert.IsNull(BattleCode.Decode(bad, out _), bad?.Substring(0, System.Math.Min(10, bad.Length)));
        }

        [Test]
        public void GercekOyuncuKoyu_YaziliSavunmaAyniSavasi()
        {
            var foe = Player(9); foe.Wallet.SetAmount(ResourceType.Wood, 500);
            foe.AddTowerDirect(new GridPos(4, 5), TowerType.Archer, 3); foe.Towers[new GridPos(4, 5)].Element = TowerElement.Ice;
            foe.Traps[new GridPos(5, 4)] = TrapType.Spikes;
            var d = foe.MakeDefense();
            var t = BattleCode.ReadTarget(BattleCode.WriteTarget(new TargetInfo { Defense = d, Pool = foe.PvpPool(), Level = 9, Trophies = 40 }), "Rakip");
            Assert.IsNotNull(t); Assert.AreEqual(215, t.Pool.Wood);
            var stock = new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 30 } };
            var a = PlayAll(new BattleSim(d, new Dictionary<SoldierType, int>(stock), null, 5), 11); var b = PlayAll(new BattleSim(t.Defense, stock, null, 5), 11);
            Assert.AreEqual(a.Tick, b.Tick);
            for (int i = 0; i < a.Structures.Count; i++) Assert.AreEqual(a.Structures[i].Hp, b.Structures[i].Hp);
            Assert.IsNull(BattleCode.ReadTarget("1 2 3|x", "Rakip"));
        }

        // ---------- Saldırı sonucu ----------
        [Test]
        public void Zafer_SeriSandikVeYagmaBonusu()
        {
            var g = Player(5, 80, Day - Calendar.DayOfWeek(Day)); // pazartesi: hafta sonu bonusu yok
            g.Live["streak"] = 2;
            Assert.AreEqual(10, g.LootBonusPct);
            g.Live["streak"] = 40; Assert.AreEqual(25, g.LootBonusPct);
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) g.SoldierLevels[(SoldierType)i] = 10;
            var t = TargetGenerator.Generate(1, 0, 4);
            var sim = PlayAll(g.StartAttack(t.Defense, 1, out _), t.Defense.Layout.Size);
            var o = g.FinishAttack(sim, sim.Result(t.Pool, g.Config, t.Level), t.Level);
            Assert.IsNotNull(o.Chest); Assert.AreEqual(41, g.Live["streak"]);
            int sum = 0; foreach (int p in Live.ChestPct) sum += p; Assert.AreEqual(100, sum);
        }

        [Test]
        public void GizliElement_DogruZirhlaBonus()
        {
            var d = Player(5).MakeDefense();
            foreach (var tw in d.Towers.Values) tw.Element = TowerElement.Ice;
            BattleSim Sim(TowerElement def)
            {
                var s = new BattleSim(d, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 1 } }, null, 1) { AttackerElements = new Dictionary<SoldierType, (TowerElement atk, TowerElement def)> { { SoldierType.Swordsman, (TowerElement.None, def) } } };
                s.Deploy(SoldierType.Swordsman, 5, 1, out _); return s;
            }
            Assert.IsTrue(GameState.GuessedElement(Sim(TowerElement.Ice))); Assert.IsFalse(GameState.GuessedElement(Sim(TowerElement.Fire))); Assert.IsFalse(GameState.GuessedElement(Sim(TowerElement.None)));
        }

        [Test]
        public void Sefer_OnBesBolumHepsiniGonderIleKazanilir()
        {
            Assert.AreEqual(Campaign.Count, Campaign.Levels.Length);
            for (int i = 0; i < Campaign.Count; i++)
            {
                var sim = GameActions.NewCampaignBattle(i, out var t);
                PlayAll(sim, t.Defense.Layout.Size);
                Assert.IsTrue(sim.Result(t.Pool, ResourceConfig.CreateDefault(), t.Level).Victory, "bölüm " + (i + 1));
            }
        }
    }
}
