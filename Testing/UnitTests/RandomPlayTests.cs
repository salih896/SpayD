using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;
using NUnit.Framework;

namespace GameCore.Tests
{
    /// <summary>Rastgele oyuncu: geçerli, bozuk ve aşırı değerli komutlarla uzun süre oynar. Çökme, eksi değer ve kayıtta kaybolan bilgi arar.</summary>
    public class RandomPlayTests
    {
        private static readonly string[] Commands =
        {
            "place # @", "up # @ #", "up # @ #", "tup @ #", "road @", "trap @ #", "selem # #", "delem @ #", "elem @ #", "repair @", "collect", "collect", "repairall",
            "train #", "train #", "train #", "untrain #", "research ~", "quest ?", "name Ali #", "spin", "login", "buyspeed #", "buyspeed # # #", "buyboost #", "useboost #",
            "usespeed # job #", "usespeed # res #", "usespeed # queue", "gcreate Ay #", "gjoin #", "gdonate # !", "gtake # !", "gscroll # #", "gleave", "ghero", "gclass #", "gwar",
            "ladder", "explore 0 !", "explore 0 12", "ach #", "title #", "path", "book", "layout n # #|l # @", "layout p @|l # @", "layout a|l # @", "layout e @", "campaign #", "special # # ", "siege #"
        };

        private static string Make(DeterministicRng rng)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in Commands[rng.Next(Commands.Length)])
            {
                int odd = rng.Next(40); // arada bir sınır dışı değer
                string n = odd == 0 ? "-1" : odd == 1 ? "2147483647" : odd == 2 ? "-2147483648" : null;
                if (c == '#') sb.Append(n ?? rng.Next(rng.Next(2) == 0 ? 4 : 20).ToString());
                else if (c == '!') sb.Append(n ?? rng.Next(5000).ToString());
                else if (c == '@') sb.Append(n ?? rng.Next(11).ToString()).Append(' ').Append(rng.Next(11));
                else if (c == '~') sb.Append(ResearchCatalog.All[rng.Next(ResearchCatalog.All.Count)].Id);
                else if (c == '?') sb.Append(QuestCatalog.All[rng.Next(QuestCatalog.All.Count)].Id);
                else sb.Append(c);
            }
            return sb.ToString();
        }

        [Test]
        public void RandomCommands_NeverCrash_NeverNegative_SaveKeepsEverything()
        {
            var done = new SortedSet<string>();
            for (int seed = 1; seed <= 24; seed++)
            {
                var rng = new DeterministicRng(7919 * seed);
                var g = GameState.NewGame();
                for (int l = 1; l < 1 + seed; l++) g.TotalXp += ProgressionRules.XpToNextLevel(l);
                g.Shop.Diamonds = seed * 400;
                var free = new Queue<GridPos>(); // yola bitişik boş hücreler
                for (int y = 1; y < 9; y++) for (int x = 1; x < 10; x++)
                        if (g.Layout.Get(new GridPos(x, y)) == CellKind.Empty && (g.Layout.Get(new GridPos(x + 1, y)) == CellKind.Road || g.Layout.Get(new GridPos(x, y + 1)) == CellKind.Road || g.Layout.Get(new GridPos(x - 1, y)) == CellKind.Road || g.Layout.Get(new GridPos(x, y - 1)) == CellKind.Road)) free.Enqueue(new GridPos(x, y));
                foreach (var b in new[] { BuildingType.Barracks, BuildingType.University, BuildingType.LumberDepot, BuildingType.StoneDepot, BuildingType.Barracks })
                    if (free.Count > 0) g.AddBuildingDirect(free.Dequeue(), b, 1 + seed / 2);
                if (free.Count > 0) g.AddTowerDirect(free.Dequeue(), TowerType.Archer, 1 + seed / 2);
                g.Inventory.Add(SoldierType.Swordsman, 30); g.RecomputeCapacity();
                int day = 20800, ok = 0; string last = "";
                g.Advance(0, day);
                for (int i = 0; i < 1500; i++)
                {
                    if (seed % 2 == 0 && i % 50 == 0) g.DevFillStorage(); // yarısı zengin: pahalı işler de denensin
                    last = Make(rng);
                    string where = "tohum " + seed + " adım " + i + ": " + last;
                    try
                    {
                        if (GameActions.Apply(g, last, day, out _)) { ok++; done.Add(last.Split(' ')[0]); }
                        if (rng.Next(6) == 0) { g.Advance(rng.Next(20000), day); if (rng.Next(6) == 0) day++; }
                    }
                    catch (Exception e) { Assert.Fail(where + "\n" + e); }
                    for (int t = 0; t < 4; t++)
                    {
                        Assert.GreaterOrEqual(g.Wallet.Get((ResourceType)t), 0, where);
                        Assert.GreaterOrEqual(g.Uncollected[t], 0, where);
                    }
                    Assert.GreaterOrEqual(g.Shop.Diamonds, 0, where);
                    for (int t = 0; t < ContentCatalog.SoldierTypeCount; t++) Assert.GreaterOrEqual(g.Inventory.Get((SoldierType)t), 0, where);
                    if (i % 60 != 0) continue;
                    string s = GameSave.Save(g, 1);
                    Assert.AreEqual(s, GameSave.Save(GameSave.Load(s, ResourceConfig.CreateDefault(), out _), 1), where + " sonrası kayıt");
                }
                Assert.Greater(ok, 40, "komutların bir kısmı gerçekten işlemeli, tohum " + seed);
            }
            Assert.GreaterOrEqual(done.Count, 28, "işleyen komut türü: " + string.Join(" ", done));
        }

        /// <summary>Savaş kodunu oyuncu dışarıdan yapıştırır: içindeki sayılar oynanmış kod ya reddedilmeli ya da sonuna kadar oynamalı.</summary>
        [Test]
        public void TamperedBattleCode_IsRejectedOrPlaysToTheEnd()
        {
            var rng = new DeterministicRng(4242);
            var g = GameState.NewGame(); for (int l = 1; l < 14; l++) g.TotalXp += ProgressionRules.XpToNextLevel(l);
            g.Inventory.Add(SoldierType.Swordsman, 30); g.Inventory.Add(SoldierType.Archer, 20);
            var t = TargetGenerator.Listed(14, 1, 77); var sim = g.StartAttack(t.Defense, 5, out _);
            for (int x = 1; x < 9; x++) { sim.Deploy(SoldierType.Swordsman, x, 1, out _); sim.Deploy(SoldierType.Archer, x, 0, out _); sim.Step(); }
            string code = BattleCode.Encode(sim), prefix = code.Substring(0, code.IndexOf('-') + 1), text;
            using (var r = new StreamReader(new DeflateStream(new MemoryStream(Convert.FromBase64String(code.Substring(prefix.Length))), CompressionMode.Decompress))) text = r.ReadToEnd();
            var numbers = Regex.Matches(text, "-?[0-9]+"); int played = 0;
            for (int i = 0; i < 1500; i++)
            {
                string bad = text;
                var m = numbers[rng.Next(numbers.Count)]; int kind = rng.Next(5);
                string v = kind == 0 ? "-1" : kind == 1 ? "2147483647" : kind == 2 ? "-2147483648" : kind == 3 ? "0" : rng.Next(100).ToString();
                bad = bad.Substring(0, m.Index) + v + bad.Substring(m.Index + m.Length);
                using (var ms = new MemoryStream())
                {
                    using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) { var raw = System.Text.Encoding.UTF8.GetBytes(bad); z.Write(raw, 0, raw.Length); }
                    var rep = BattleCode.Decode(prefix + Convert.ToBase64String(ms.ToArray()), out _);
                    if (rep == null) continue;
                    played++;
                    try { for (int k = 0; k <= BattleSim.TimeLimitTicks + 1 && !rep.Finished; k++) rep.Step(); }
                    catch (Exception e) { Assert.Fail("sayı " + m.Index + " '" + m.Value + "' -> " + v + " (bölüm " + text.Substring(0, m.Index).Split('|').Length + ")\n" + e); }
                    Assert.IsTrue(rep.Finished, "savaş bitmiyor: " + m.Index + " -> " + v);
                }
            }
            Assert.Greater(played, 100);
        }
    }
}
