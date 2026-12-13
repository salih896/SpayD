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
            int weekend = 0, festival = 0;
            for (int d = Day; d < Day + 140; d++)
            {
                var e = Calendar.EventOf(d);
                if (e == DayEvent.DoubleLoot) { weekend++; Assert.GreaterOrEqual(Calendar.DayOfWeek(d), 5); }
                if (e == DayEvent.ElementFestival) festival++;
            }
            Assert.AreEqual(40, weekend); Assert.AreEqual(20, festival);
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
            g.Live["boss"] = 3; g.Live["ladder"] = 2;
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

        private static Dictionary<SoldierType, int> Team(int swords) => new Dictionary<SoldierType, int> { { SoldierType.Swordsman, swords } };

        [Test]
        public void Harita_KesifSureliVeSirali()
        {
            var g = Player(4, 30);
            Assert.IsFalse(g.Live.TryExplore(g, Team(30), out _), "Sv 5'te açılır");
            g = Player(6, 60); Fill(g);
            Assert.IsTrue(g.Live.TryExplore(g, Team(30), out var err), err); Assert.IsFalse(g.Live.TryExplore(g, Team(30), out _), "ekip yolda");
            g.Advance(Live.Regions[0].Seconds - 1, Day); Assert.AreEqual(0, g.Live.MapDone);
            g.Advance(1, Day); Assert.AreEqual(1, g.Live.MapDone);
            g.Live["map"] = 3;
            Assert.IsFalse(g.Live.TryExplore(g, Team(57), out _), "4. bölge Sv 11 ister");
            Assert.IsTrue(SpecialBattles.PlaceFound(g, 0)); Assert.IsFalse(SpecialBattles.PlaceFound(g, 1));
        }

        private static void Fill(GameState g) { foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType))) if (ResourceRules.IsUnlocked(g.Config, t, g.Level)) g.Wallet.SetAmount(t, g.CapacityOf(t)); }

        [Test]
        public void Kesif_AskerVeBedelIster_IlkBolgedeYuzdeOnuOlur_KalanDoner()
        {
            // approved #181
            var g = Player(6, 25); g.Inventory.Add(SoldierType.Goblin, 10); Fill(g);
            int wood = g.Wallet.Get(ResourceType.Wood), army = g.ArmySize; var cost = Live.ExploreCost(g, 0);
            Assert.Greater(cost.Wood, 0);
            Assert.IsFalse(g.Live.TryExplore(g, Team(25), out _), "30'dan az asker");
            Assert.IsFalse(g.Live.TryExplore(g, Team(30), out _), "elde 25 kılıç var");
            Assert.IsFalse(g.Live.TryExplore(g, new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 25 }, { SoldierType.Goblin, 10 }, { SoldierType.Archer, -1 } }, out _), "eksi sayı");
            g.Wallet.SetAmount(ResourceType.Wood, cost.Wood - 1);
            var team = new Dictionary<SoldierType, int> { { SoldierType.Swordsman, 25 }, { SoldierType.Goblin, 10 } };
            Assert.IsFalse(g.Live.TryExplore(g, team, out _), "bedel yetmez"); Assert.AreEqual(35, g.ReadySoldiers, "başarısız keşif asker almaz");
            g.Wallet.SetAmount(ResourceType.Wood, wood);
            Assert.IsTrue(GameActions.Apply(g, "explore 0 25 3 10", Day, out var err), err);
            Assert.AreEqual(wood - cost.Wood, g.Wallet.Get(ResourceType.Wood)); Assert.AreEqual(0, g.ReadySoldiers); Assert.AreEqual(army, g.ArmySize, "yoldaki asker yer kaplar");
            g = Reload(g); Assert.AreEqual(25, g.Live.AwayOf(SoldierType.Swordsman));
            g.Advance(Live.Regions[0].Seconds, Day);
            Assert.AreEqual(1, g.Live.MapDone); Assert.AreEqual(32, g.ReadySoldiers, "35 askerin %10'u ölür (3)"); Assert.AreEqual(0, g.Live.AwayHousing);
            foreach (var bad in new[] { "explore", "explore 0", "explore 0 30 0 30", "explore 99 30", "explore 0 2000000000 1 2000000000" }) Assert.IsFalse(GameActions.Apply(Player(6, 60), bad, Day, out _), bad);
            for (int i = 0; i < Live.Regions.Length; i++)
            {
                Assert.AreEqual(10 + 3 * i, Live.ExploreLossPct(i)); Assert.LessOrEqual(Live.RegionLevel(i), GameRules.MaxLevel);
                Assert.Greater(GameRules.ArmyCapacity(GameRules.ExpectedBarracksLevelSum(Live.RegionLevel(i)), Live.RegionLevel(i)), Live.ExploreMin(i), "bölge " + (i + 1) + " için ordu sığmalı");
            }
        }

        [Test]
        public void Gorunum_KaldirildiElmasIadeEdilir()
        {
            var g = Player(6); int d = g.Shop.Diamonds;
            foreach (var k in new[] { "own:army2", "own:ground1", "own:ground2", "own:roof1", "use:army", "use:flag", "decor:3:4", "merch" }) g.Live[k] = 1;
            g.Live["boss"] = 2;
            var h = Reload(g); Assert.AreEqual(d + 200, h.Shop.Diamonds); Assert.AreEqual(2, h.Live["boss"]);
            foreach (var kv in h.Live.All) Assert.IsFalse(kv.Key.Contains(":") && !kv.Key.StartsWith("ach:"), kv.Key);
            Assert.AreEqual(d + 200, Reload(h).Shop.Diamonds, "bir kez iade");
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
            foreach (var bad in new[] { "special", "special 9 0", "special 4 99", "special 4 -1", "special 0 0 bozuk", "special 1 0", "ladder", "trade 0", "ach 0", "cosm 1", "decor 1 1 1", "title 3", "path", "book" })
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
            foreach (var bad in new[] { null, "", "merhaba", "KS2-", "KS2-!!!!", "KS2-AAAA", "KS1-AAAA", "KS2-" + new string('A', 70000) })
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
