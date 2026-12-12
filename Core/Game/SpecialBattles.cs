using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;

namespace GameCore.Game
{
    public enum SpecialKind { Boss, Revenge, Ladder, Bet, Place }

    /// <summary>
    /// Özel savaşlar (approved #172): haftalık Kara Kale, intikam, 5 basamaklı Merdiven, bahisli meydan okuma, haritadaki gizemli yerler.
    /// Hepsi oyuncunun kendi ordusuyla; hedef ve tohum durumdan hesaplanır (istemci seçemez). Sunucuda tek satır: "special tür sıra komutlar".
    /// </summary>
    public static class SpecialBattles
    {
        public const int LadderSteps = 5, BetPct = 15, RevengeLootPct = 50;
        private static WheelPrize S(int i) => new WheelPrize { Kind = WheelKind.Speed, Value = i };
        private static WheelPrize D(int v) => new WheelPrize { Kind = WheelKind.Diamonds, Value = v };
        /// <summary>Merdiven: o basamakta çıkılırsa verilen ödül (önceki basamakların ödülü eklenmez).</summary>
        public static readonly WheelPrize[][] LadderPrizes = { new[] { S(1) }, new[] { S(3) }, new[] { S(4) }, new[] { S(4), D(10) }, new[] { S(5), D(25) } };
        public static readonly WheelPrize[] BossPrizes = { S(4), D(15) };
        public static readonly WheelPrize[][] PlacePrizes = { new[] { S(3), D(5) }, new[] { S(4), D(10) }, new[] { S(4), D(15) }, new[] { S(5), D(30) } };

        /// <summary>null = oynanabilir; yoksa neden.</summary>
        public static string Block(GameState g, SpecialKind k, int arg)
        {
            var L = g.Live;
            if (g.ReadySoldiers <= 0) return "Saldırmak için asker eğit";
            switch (k)
            {
                case SpecialKind.Boss:
                    if (g.Level < 5) return "Kara Kale Sv 5'te açılır";
                    return L["bossweek"] >= Calendar.Week(g.Today) ? "Bu haftanın Kara Kale'si yıkıldı" : null;
                case SpecialKind.Revenge: return L["revenge"] > 0 && g.Today - L["revenge"] <= 1 ? null : "İntikam alınacak baskın yok";
                case SpecialKind.Ladder:
                    if (g.Level < 4) return "Merdiven Sv 4'te açılır";
                    return L["ladder"] == 0 && L["ladderday"] >= g.Today ? "Merdiven yarın yeniden açılır" : null;
                case SpecialKind.Bet:
                    if (g.Level < 6) return "Meydan okuma Sv 6'da açılır";
                    var t = BetResource(g); int need = BetCost(g), have = g.Wallet.Get(t);
                    return have < need ? "Yetersiz " + GameState.ResName(t) + ": " + have + " / " + need : null;
                default:
                    if (arg < 0 || arg >= Live.PlaceNames.Length || !PlaceFound(g, arg)) return "Bu yer henüz keşfedilmedi";
                    if (L["place:" + arg] > 0) return "Burası fethedildi";
                    foreach (var kv in g.Inventory.ToStock()) if (kv.Value > 0 && Allowed(k, arg, kv.Key)) return null;
                    return Live.PlaceRules[arg];
            }
        }

        public static bool PlaceFound(GameState g, int place)
        {
            for (int i = 0; i < g.Live.MapDone && i < Live.Regions.Length; i++) if (Live.Regions[i].Place == place) return true;
            return false;
        }

        /// <summary>Altın kapasitesinin %15'i (GDD Rank); altın açılmadan odun.</summary>
        public static ResourceType BetResource(GameState g) => ResourceRules.IsUnlocked(g.Config, ResourceType.Gold, g.Level) ? ResourceType.Gold : ResourceType.Wood;
        public static int BetCost(GameState g) => (int)((long)g.CapacityOf(BetResource(g)) * BetPct / 100);

        /// <summary>Gizemli yer kuralı: 0 yakın dövüş, 1 uzaktan vuran, 2 uçan, 3 serbest.</summary>
        public static bool Allowed(SpecialKind k, int arg, SoldierType t)
        {
            if (k != SpecialKind.Place || arg >= 3) return true;
            var d = ContentCatalog.Soldier(t);
            if (arg == 2) return d.Flying;
            bool ranged = d.Flying || d.RangeMilli > 1500;
            return arg == 1 ? ranged : !ranged;
        }

        public static TargetInfo Target(GameState g, SpecialKind k, int arg)
        {
            int lv = g.Level; TargetInfo t;
            switch (k)
            {
                case SpecialKind.Boss:
                    int week = Calendar.Week(g.Today);
                    t = TargetGenerator.Generate(lv, 1, 88000 + week);
                    var arch = new List<GridPos>();
                    foreach (var kv in t.Defense.Towers) if (kv.Value.Type == TowerType.Archer) arch.Add(kv.Key);
                    arch.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
                    if (arch.Count > 0)
                    {
                        var keep = t.Defense.Towers[arch[0]]; // dev element kulesi
                        keep.Level += 3;
                        if (lv >= 8) { keep.Science = TowerElement.None; keep.Element = new[] { TowerElement.Ice, TowerElement.Fire, TowerElement.Magic, TowerElement.Lightning }[week % 4]; }
                    }
                    for (int i = 1; i < arch.Count && i <= 2; i++) t.Defense.Dormant.Add(arch[i]); // ikinci aşamada uyananlar
                    t.Name = "Kara Kale"; break;
                case SpecialKind.Revenge: t = TargetGenerator.Generate(lv, 1, 61000 + g.Live["revenge"]); t.Name = "İntikam"; break;
                case SpecialKind.Ladder:
                    int step = Math.Min(LadderSteps - 1, g.Live["ladder"]);
                    t = TargetGenerator.Generate(lv, step < 2 ? 0 : step < 4 ? 1 : 2, 72000 + g.Today * 7 + step); t.Name = "Merdiven " + (step + 1) + "/" + LadderSteps; break;
                case SpecialKind.Bet: t = TargetGenerator.Generate(lv, 1, 93000 + g.Live["sbn"]); t.Name = "Meydan Okuma"; break;
                default: t = TargetGenerator.Generate(lv, arg < 3 ? 0 : 2, 41000 + arg); t.Name = Live.PlaceNames[arg]; break;
            }
            return t;
        }

        public static BattleSim Start(GameState g, SpecialKind k, int arg, out TargetInfo t, out string error)
        {
            t = null; error = Block(g, k, arg);
            if (error != null) return null;
            t = Target(g, k, arg);
            int n = g.Live["sbn"];
            var sim = g.StartAttack(t.Defense, 7001 + n * 911, out error, s => Allowed(k, arg, s));
            if (sim == null) return null;
            g.Live["sbn"] = n + 1;
            if (k == SpecialKind.Bet) { var r = BetResource(g); g.Wallet.SetAmount(r, g.Wallet.Get(r) - BetCost(g)); }
            if (k == SpecialKind.Ladder) g.Live["ladderday"] = g.Today;
            if (k == SpecialKind.Revenge) g.Live["revenge"] = 0; // tek hak
            return sim;
        }

        /// <summary>Sonucu işler; won: verilen ek ödüller (kaynak ve kupa dışında).</summary>
        public static AttackOutcome Finish(GameState g, SpecialKind k, int arg, TargetInfo t, BattleSim sim, BattleResult r, out WheelPrize[] won)
        {
            var L = g.Live; won = new WheelPrize[0];
            int cups = g.Trophies;
            var o = g.FinishAttack(sim, r, t.Level, k == SpecialKind.Revenge ? RevengeLootPct : k == SpecialKind.Bet ? 100 : 0);
            if (r.Victory) L.Add("sp", Live.PathSpecial);
            switch (k)
            {
                case SpecialKind.Boss: if (r.Victory) { L["bossweek"] = Calendar.Week(g.Today); L.Add("bosses", 1); won = BossPrizes; } break;
                case SpecialKind.Bet: if (r.Victory) g.Trophies += g.Trophies - cups; break; // 2 kat kupa
                case SpecialKind.Place: if (r.Victory) { L["place:" + arg] = 1; won = PlacePrizes[arg]; } break;
                case SpecialKind.Ladder:
                    L["ladder"] = r.Victory ? L["ladder"] + 1 : 0; // yenilgide birikmiş ödül kaybolur
                    if (L["ladder"] >= LadderSteps) TryCashLadder(g, out won, out _);
                    return o;
            }
            foreach (var p in won) g.Shop.Grant(p);
            return o;
        }

        /// <summary>Merdivenden çık: ulaşılan basamağın ödülünü al.</summary>
        public static bool TryCashLadder(GameState g, out WheelPrize[] won, out string error)
        {
            won = new WheelPrize[0]; error = null;
            int s = g.Live["ladder"];
            if (s <= 0) { error = "Alınacak merdiven ödülü yok"; return false; }
            won = LadderPrizes[Math.Min(LadderSteps, s) - 1];
            foreach (var p in won) g.Shop.Grant(p);
            g.Live["ladder"] = 0; return true;
        }
    }
}
