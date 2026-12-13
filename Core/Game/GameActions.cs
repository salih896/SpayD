using System;
using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;

namespace GameCore.Game
{
    /// <summary>
    /// Aşama 7: oyuncu işlemleri tek satır metin. İstemci ve sunucu aynı satırı aynı Core metoduyla uygular; sunucu her satırı
    /// kendi kurallarıyla yeniden doğrular (kaynak, seviye, sınır, süre). Satır biçimi: "ad arg1 arg2 ..."; ad/metin argümanı satırın kalanıdır.
    /// Oyuncu saldırıları ayrı yoldan (sunucunun seçtiği hedef ve tohum) gelir; burada yalnızca sabit Sefer savaşı tekrar oynatılır.
    /// </summary>
    public static class GameActions
    {
        public const int MaxLineChars = 64 * 1024; // Köy Düzeni adımları ve savaş komutları uzun olabilir

        public static bool Apply(GameState g, string line, int dayIndex, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(line) || line.Length > MaxLineChars) { error = "Bozuk işlem"; return false; }
            int sp = line.IndexOf(' ');
            string name = sp < 0 ? line : line.Substring(0, sp), rest = sp < 0 ? "" : line.Substring(sp + 1);
            var a = rest.Length == 0 ? new string[0] : rest.Split(' ');
            int I(int k) { if (k >= a.Length || !int.TryParse(a[k], out int v)) throw new FormatException(); return v; }
            GridPos P(int k) => new GridPos(I(k), I(k + 1));
            T E<T>(int k, int count) where T : struct { int v = I(k); if (v < 0 || v >= count) throw new FormatException(); return (T)(object)v; }
            void N(int n) { if (a.Length != n) throw new FormatException(); }
            try
            {
                switch (name)
                {
                    case "up": N(4); return g.TryStartUpgrade(E<JobKind>(0, 5), P(1), E<SoldierType>(3, ContentCatalog.SoldierTypeCount), out error);
                    case "tup": N(3); return g.TryStartTowerUpgrade(P(0), I(2), out error);
                    case "road": N(2); return g.TryUpgradeRoad(P(0), out error);
                    case "trap": N(3); return g.TryToggleTrap(P(0), E<TrapType>(2, 9), out error);
                    case "selem": N(2); return g.TrySetSoldierElement(E<SoldierType>(0, ContentCatalog.SoldierTypeCount), E<TowerElement>(1, ElementCount), out error);
                    case "delem": N(3); return g.TryApplyDefElement(P(0), E<TowerElement>(2, ElementCount), out error);
                    case "elem": N(3); return g.TryApplyElement(P(0), E<TowerElement>(2, ElementCount), out error);
                    case "repair": N(2); return g.TryRepair(P(0), out error);
                    case "alive": N(0); return true; // eski istemciler için (approved #153 kalktı, #155)
                    case "collect": N(0); return g.TryCollect(out _, out error); // üretim binalarındaki kaynak depoya (approved #155)
                    case "repairall": N(0); return g.TryRepairAll(out error);
                    case "train": N(1); return g.TryTrain(E<SoldierType>(0, ContentCatalog.SoldierTypeCount), out error);
                    case "untrain": N(1); return g.TryCancelTrain(I(0), out error);
                    case "research": N(1); return g.TryResearch(a[0], out error);
                    case "quest": N(1); return g.TryClaimQuest(a[0], out _, out error);
                    case "name": return g.TrySetPlayerName(rest, out error);
                    case "layout":
                        {
                            var d = LayoutDraft.FromOps(g, rest, out error);
                            return d != null && g.TryApplyLayout(d, out error);
                        }
                    case "spin": N(0); return g.Shop.TrySpin(g, dayIndex, out _, out error);
                    case "login": N(0); return g.Shop.TryClaimLogin(dayIndex, out _, out error);
                    case "buyspeed": if (a.Length == 2) return g.Shop.TryBuySpeed(I(0), out error, I(1)); N(3); return g.Shop.TryBuySpeed(I(0), out error, I(1), (SpeedKind)I(2));
                    case "buyboost": N(1); return g.Shop.TryBuyBoost(I(0), out error);
                    case "useboost": N(1); return g.Shop.TryUseBoost(I(0), out error);
                    case "usespeed": return UseSpeed(g, a, out error);
                    case "gcreate": return g.TryCreateGuild(rest, out error);
                    case "gjoin":
                        {
                            N(1);
                            var list = Guild.Browse(dayIndex, g.Level, g.Trophies);
                            int i = I(0);
                            if (i < 0 || i >= list.Count) { error = "Lonca yok"; return false; }
                            return g.TryJoinGuild(list[i], out error);
                        }
                    case "gdonate": N(2); return g.TryDonate(E<ResourceType>(0, 4), I(1), out error);
                    case "gtake": N(2); return g.TryTakeFromGuild(E<ResourceType>(0, 4), I(1), out error);
                    case "gscroll": N(2); return g.TryBuyGuildScroll((SpeedKind)I(0), I(1), out error);
                    case "gleave": N(0); return g.TryLeaveGuild(out error);
                    case "ghero": N(0); return g.TryUpgradeGuildHero(out error);
                    case "gclass": N(1); return g.TrySetGuildHeroClass(I(0), out error);
                    case "gwar": N(0); return g.TryStartGuildWar(out error);
                    case "campaign": return Campaign(g, a, out error);
                    // uzun soluklu içerik (approved #172)
                    case "special": return Special(g, a, out error);
                    case "siege": return BossSiege.Replay(g, a, out error);
                    case "ladder": N(0); return SpecialBattles.TryCashLadder(g, out _, out error);
                    case "explore": // explore tür adet tür adet ...
                        {
                            if (a.Length % 2 != 0) throw new FormatException();
                            var team = new Dictionary<SoldierType, int>();
                            for (int k = 0; k < a.Length; k += 2) { var t = E<SoldierType>(k, ContentCatalog.SoldierTypeCount); if (team.ContainsKey(t)) throw new FormatException(); team[t] = I(k + 1); }
                            return g.Live.TryExplore(g, team, out error);
                        }
                    case "ach": N(1); return g.Live.TryClaimAch(g, I(0), out error);
                    case "title": N(1); return g.Live.TrySetTitle(I(0), out error);
                    case "path": N(0); return g.Live.TryClaimPath(g, out _, out error);
                    case "book": N(0); return g.Live.TryClaimBook(g, out error);
                    default: error = "Bilinmeyen işlem"; return false;
                }
            }
            catch (FormatException) { error = "Bozuk işlem"; return false; }
        }

        private static readonly int ElementCount = Enum.GetValues(typeof(TowerElement)).Length;

        /// <summary>usespeed i job N | res N | queue: parşömeni süren işe uygular (iş, çalışan işler listesindeki sırasıyla anılır).</summary>
        private static bool UseSpeed(GameState g, string[] a, out string error)
        {
            error = "Bozuk işlem";
            if (a.Length < 2 || !int.TryParse(a[0], out int i)) return false;
            object work;
            if (a[1] == "queue" && a.Length == 2) work = g.Queue;
            else if (a.Length == 3 && int.TryParse(a[2], out int n) && n >= 0)
            {
                if (a[1] == "job" && n < g.Jobs.Count) work = g.Jobs[n];
                else if (a[1] == "res" && n < g.Research.Active.Count) work = g.Research.Active[n];
                else { error = "Bu iş yok"; return false; }
            }
            else return false;
            return g.Shop.TryUseSpeed(g, i, work, out error);
        }

        /// <summary>special tür sıra komutlar: hedefi ve tohumu durum belirler; savaş baştan oynatılır. Komut yoksa asker gönderilmemiş sayılır (yenilgi).</summary>
        private static bool Special(GameState g, string[] a, out string error)
        {
            error = "Bozuk işlem";
            if (a.Length < 2 || a.Length > 3 || !int.TryParse(a[0], out int k) || k < 0 || k > (int)SpecialKind.Place || !int.TryParse(a[1], out int arg)) return false;
            var sim = SpecialBattles.Start(g, (SpecialKind)k, arg, out var t, out error);
            if (sim == null) return false;
            if (!sim.TryLoadCommands(a.Length > 2 ? a[2] : "", out error)) return false;
            for (int i = 0; i <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; i++) sim.Step();
            SpecialBattles.Finish(g, (SpecialKind)k, arg, t, sim, sim.Result(t.Pool, g.Config, t.Level), out _);
            return true;
        }

        /// <summary>Sunucuda baştan oynatılan (pahalı) işlem mi.</summary>
        public static bool IsBattle(string line) => line != null && (line.StartsWith("campaign", StringComparison.Ordinal) || line.StartsWith("special", StringComparison.Ordinal) || line.StartsWith("siege", StringComparison.Ordinal));

        /// <summary>campaign i komutlar: sabit Sefer savaşı (bölüm ordusu, tohum 9100+i) baştan oynatılır, sonucu sunucu hesaplar.</summary>
        private static bool Campaign(GameState g, string[] a, out string error)
        {
            error = null;
            if (a.Length < 1 || a.Length > 2 || !int.TryParse(a[0], out int i) || i < 0 || i >= GameCore.Game.Campaign.Count) { error = "Bozuk işlem"; return false; }
            if (!g.CampaignUnlocked(i)) { error = "Önce önceki bölümü kazan"; return false; }
            var sim = NewCampaignBattle(i, out var target);
            if (!sim.TryLoadCommands(a.Length > 1 ? a[1] : "", out error)) return false;
            for (int t = 0; t <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; t++) sim.Step();
            g.FinishCampaign(i, sim.Result(target.Pool, g.Config, target.Level), out _);
            return true;
        }

        /// <summary>İstemci ve sunucunun aynı kurduğu Sefer savaşı.</summary>
        public static BattleSim NewCampaignBattle(int i, out TargetInfo target)
        {
            var lv = GameCore.Game.Campaign.Levels[i];
            var levels = new Dictionary<SoldierType, int>();
            for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++) levels[(SoldierType)k] = lv.SoldierLevel;
            target = GameCore.Game.Campaign.Target(i);
            return new BattleSim(target.Defense, new Dictionary<SoldierType, int>(lv.Army), levels, 9100 + i);
        }
    }
}
