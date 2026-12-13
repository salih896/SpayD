using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Military;
using GameCore.Progression;
using GameCore.Village;

namespace GameCore.Game
{
    /// <summary>
    /// Oyun durumunu düz metne yazar/okur (sürümlü, bağımlılıksız). İstemci yerel kayıt için kullanır;
    /// gerçek oyuncu verisi sunucuda tutulacağında aynı alanlar veritabanına eşlenir.
    /// </summary>
    public static class GameSave
    {
        public const int Version = 1;
        private static int Clamp(int v, int max) => Math.Max(0, Math.Min(max, v));
        private static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        public static string Save(GameState g, long unixSeconds)
        {
            var sb = new StringBuilder();
            sb.AppendLine("v " + Version);
            sb.AppendLine("t " + I(unixSeconds));
            sb.AppendLine("xp " + I(g.TotalXp));
            sb.AppendLine("trophy " + g.Trophies);
            sb.AppendLine("tutorial " + g.TutorialStep);
            sb.AppendLine("camp " + string.Join(" ", g.CampaignStars));
            if (g.MyGuild != null)
            {
                var gu = g.MyGuild;
                sb.AppendLine("guild " + gu.Xp + " " + gu.Seed + " " + gu.JoinAcc + " " + gu.HourAcc + " " + gu.Name);
                foreach (var m in gu.Members) sb.AppendLine("gm " + (m.IsPlayer ? 1 : 0) + " " + m.Level + " " + m.Trophies + " " + m.Contribution + " " + m.Name);
                for (int i = gu.News.Count - 1; i >= 0; i--) sb.AppendLine("gnews " + gu.News[i]);
                sb.AppendLine("gx " + gu.Treasury + " " + gu.Coins + " 1 " + gu.HeroLevel + " " + (gu.IsLeader ? 1 : 0));
                sb.AppendLine("gh " + gu.HeroClass + " " + (gu.HeroPicked ? 1 : 0) + " " + gu.WarWins + " " + gu.WarLosses + " " + string.Join(" ", gu.Stock));
                if (gu.WarActive) sb.AppendLine("gwar " + gu.WarRemaining + " " + gu.OurStarsMilli + " " + gu.RivalStarsMilli + " " + gu.WarAttacksLeft + " " + gu.RivalPower + " " + gu.RivalName);
            }
            sb.AppendLine("w " + g.Wallet.Get(ResourceType.Wood) + " " + g.Wallet.Get(ResourceType.Stone) + " " + g.Wallet.Get(ResourceType.Gold) + " " + g.Wallet.Get(ResourceType.Iron));
            sb.AppendLine("acc " + I(g.ProdAccumMilli[0]) + " " + I(g.ProdAccumMilli[1]) + " " + I(g.ProdAccumMilli[2]) + " " + I(g.ProdAccumMilli[3]));
            sb.AppendLine("unc " + g.Uncollected[0] + " " + g.Uncollected[1] + " " + g.Uncollected[2] + " " + g.Uncollected[3]); // approved #155
            if (g.PlayerId.Length > 0) sb.AppendLine("pid " + g.PlayerId);
            sb.AppendLine("pname " + g.PlayerName);
            sb.AppendLine("dia " + g.Shop.Diamonds);
            if (g.Shop.TrainBank > 0) sb.AppendLine("tbank " + g.Shop.TrainBank);
            sb.AppendLine("login " + g.Shop.LastLoginDay + " " + g.Shop.LoginCount);
            sb.AppendLine("wheel " + g.Shop.LastSpinDay + " " + g.Shop.SpinCount);
            for (int i = 0; i < DiamondShop.SpeedSeconds.Length; i++)
            {
                if (g.Shop.Speed[i] > 0) sb.AppendLine("dspeed " + DiamondShop.SpeedSeconds[i] + " " + g.Shop.Speed[i]);
                if (g.Shop.TrainSpeed[i] > 0) sb.AppendLine("dspeedt " + DiamondShop.SpeedSeconds[i] + " " + g.Shop.TrainSpeed[i]);
                if (g.Shop.ResearchSpeed[i] > 0) sb.AppendLine("dspeedr " + DiamondShop.SpeedSeconds[i] + " " + g.Shop.ResearchSpeed[i]);
            }
            for (int i = 0; i < g.Shop.Boost.Length; i++) if (g.Shop.Boost[i] > 0) sb.AppendLine("dboost " + DiamondShop.BoostHours[i / DiamondShop.BoostPct.Length] + " " + DiamondShop.BoostPct[i % DiamondShop.BoostPct.Length] + " " + g.Shop.Boost[i]);
            for (int i = 0; i < DiamondShop.BoostPct.Length; i++) if (g.Shop.BoostLeft[i] > 0) sb.AppendLine("dleft " + DiamondShop.BoostPct[i] + " " + g.Shop.BoostLeft[i]);
            sb.AppendLine("stats " + g.BattlesFought + " " + g.BattlesWon + " " + g.TotalStars + " " + g.LastRaidDay);
            sb.AppendLine("layout " + g.Layout.Size + " " + g.Layout.RoadLimit + " " + g.Layout.EntranceLimit);
            foreach (var p in g.Layout.CellsOf(CellKind.Road).Concat(g.Layout.WallCells())) sb.AppendLine("road " + p.X + " " + p.Y + " " + (int)g.Layout.GetRoadTier(p));
            foreach (var p in g.Layout.EntrancePositions()) sb.AppendLine("ent " + p.X + " " + p.Y);
            foreach (var kv in g.Towers) sb.AppendLine("tower " + kv.Key.X + " " + kv.Key.Y + " " + (int)kv.Value.Type + " " + kv.Value.Level + " " + (int)kv.Value.Element + " " + kv.Value.BranchA + " " + kv.Value.BranchB + " " + (int)kv.Value.DefElement + " " + kv.Value.BranchC + " " + (int)kv.Value.Science
                + " " + kv.Value.AltLevel + " " + kv.Value.AltA + " " + kv.Value.AltB + " " + kv.Value.AltC + " " + (int)kv.Value.AltElement + " " + (int)kv.Value.AltScience + " " + (int)kv.Value.AltDef);
            foreach (var kv in g.SoldierElements) sb.AppendLine("sel " + (int)kv.Key + " " + (int)kv.Value.atk + " " + (int)kv.Value.def);
            foreach (var kv in g.Buildings) sb.AppendLine("build " + kv.Key.X + " " + kv.Key.Y + " " + (int)kv.Value.Type + " " + kv.Value.Level);
            foreach (var kv in g.Traps) sb.AppendLine("trap " + kv.Key.X + " " + kv.Key.Y + " " + (int)kv.Value);
            foreach (var kv in g.Wears) sb.AppendLine("wear " + kv.Key.X + " " + kv.Key.Y + " " + kv.Value.PermanentDamagePct + " " + kv.Value.AttackCount);
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
            {
                var t = (SoldierType)i;
                if (g.Inventory.Get(t) > 0) sb.AppendLine("inv " + i + " " + g.Inventory.Get(t));
                if (g.SoldierLevel(t) > 1) sb.AppendLine("slv " + i + " " + g.SoldierLevel(t));
            }
            foreach (var it in g.Queue.Items)
                sb.AppendLine("q " + (int)it.Type + " " + it.RemainingSeconds + " " + (it.Started ? 1 : 0) + " " + it.Cost.Wood + " " + it.Cost.Stone + " " + it.Cost.Gold + " " + it.Cost.Iron);
            sb.AppendLine("rv " + ResearchCatalogVersion);
            foreach (var id in g.Research.Done) sb.AppendLine("rdone " + id);
            foreach (var a in g.Research.Active) sb.AppendLine("ract " + a.Id + " " + a.RemainingSeconds);
            foreach (var kv in g.Quests.Progress) sb.AppendLine("qp " + kv.Key + " " + kv.Value + " " + (g.Quests.IsClaimed(kv.Key) ? 1 : 0));
            sb.AppendLine("qd " + g.Quests.DailyDay + " " + string.Join(",", g.Quests.DailyIds));
            sb.AppendLine("qw " + g.Quests.WeeklyWeek + " " + string.Join(",", g.Quests.WeeklyIds));
            foreach (var kv in g.Live.All) sb.AppendLine("n " + kv.Key + " " + I(kv.Value)); // uzun soluklu içerik sayaçları (approved #172)
            if (g.LastRaid != null && g.LastRaid.Result != null)
            {
                var rr = g.LastRaid; var lo = rr.LootLost;
                sb.AppendLine("raid " + rr.Day + " " + (rr.Result.Victory ? 1 : 0) + " " + rr.Result.Stars + " " + rr.Result.OverallDamagePct + " "
                    + lo.Wood + " " + lo.Stone + " " + lo.Gold + " " + lo.Iron + " " + rr.TowersDamaged);
                if (rr.By != null) sb.AppendLine("raidby " + rr.By);
            }
            foreach (var j in g.Jobs) sb.AppendLine("job " + (int)j.Kind + " " + j.Pos.X + " " + j.Pos.Y + " " + (int)j.Soldier + " " + j.TargetLevel + " " + j.RemainingSeconds + " " + j.Branch + " " + j.TotalSeconds);
            return sb.ToString();
        }

        /// <summary>Kaydı okur. Bozuk/boş içerikte null döner (istemci yeni oyun başlatır). unixSeconds: kaydın alındığı an.</summary>
        public static GameState Load(string text, ResourceConfig cfg, out long unixSeconds)
        {
            unixSeconds = 0;
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var g = new GameState(cfg);
                g.TutorialStep = Tutorial.Done; // satırı olmayan eski kayıt: rehber bitmiş sayılır
                var lines = text.Split('\n');
                VillageLayout layout = null;
                var roadRows = new List<int[]>();
                var entRows = new List<int[]>();
                var towerRows = new List<int[]>();
                var doneRows = new List<string>(); int researchVersion = 1;
                var activeRows = new List<KeyValuePair<string, int>>();
                bool oldRoadResearch = false, oldTrapResearch = false; // 27.11.2026 öncesi tek araştırmalar → ağaçtaki yeni araştırmalar
                var buildRows = new List<int[]>();
                var daily = new List<string>(); var weekly = new List<string>();
                int dailyDay = -1, weeklyWeek = -1;
                var qpRows = new List<string[]>();
                bool versionOk = false;
                foreach (var raw in lines)
                {
                    var l = raw.Trim();
                    if (l.Length == 0) continue;
                    var p = l.Split(' ');
                    switch (p[0])
                    {
                        case "v": versionOk = int.Parse(p[1]) == Version; break;
                        case "t": unixSeconds = long.Parse(p[1], CultureInfo.InvariantCulture); break;
                        case "xp": g.TotalXp = long.Parse(p[1], CultureInfo.InvariantCulture); break;
                        case "trophy": g.Trophies = int.Parse(p[1]); break;
                        case "tutorial": g.TutorialStep = System.Math.Min(Tutorial.Done, System.Math.Max(0, int.Parse(p[1]))); break;
                        case "camp": for (int ci = 1; ci < p.Length && ci <= Campaign.Count; ci++) g.CampaignStars[ci - 1] = int.Parse(p[ci]); break;
                        case "guild":
                            g.MyGuild = new Guild { Xp = int.Parse(p[1]), Seed = int.Parse(p[2]), JoinAcc = long.Parse(p[3], CultureInfo.InvariantCulture), HourAcc = long.Parse(p[4], CultureInfo.InvariantCulture), Name = string.Join(" ", p, 5, p.Length - 5) };
                            break;
                        case "gm":
                            g.MyGuild?.Members.Add(new GuildMember { IsPlayer = p[1] == "1", Level = int.Parse(p[2]), Trophies = int.Parse(p[3]), Contribution = int.Parse(p[4]), Name = string.Join(" ", p, 5, p.Length - 5) });
                            break;
                        case "tbank": g.Shop.TrainBank = Math.Max(0, int.Parse(p[1])); break;
                        case "gnews": g.MyGuild?.Note(l.Substring(6)); break;
                        case "gx":
                            if (g.MyGuild != null) { g.MyGuild.Treasury = int.Parse(p[1]); g.MyGuild.Coins = int.Parse(p[2]); g.MyGuild.HeroLevel = int.Parse(p[4]); g.MyGuild.IsLeader = p[5] == "1";
                                // kaldırılan Lonca Kulesi'ne (approved #182) harcanan hazine geri verilir
                                for (int tl = g.MyGuild.IsLeader ? 1 : g.MyGuild.Level; tl < int.Parse(p[3]) && tl < 10; tl++) g.MyGuild.Treasury += Guild.HeroUpgradeCost(tl); }
                            break;
                        case "gh":
                            if (g.MyGuild != null) { g.MyGuild.HeroClass = Math.Max(0, Math.Min(Guild.HeroNames.Length - 1, int.Parse(p[1]))); g.MyGuild.HeroPicked = p[2] == "1"; g.MyGuild.WarWins = int.Parse(p[3]); g.MyGuild.WarLosses = int.Parse(p[4]); for (int i = 0; i < 4; i++) g.MyGuild.Stock[i] = Math.Max(0, int.Parse(p[5 + i])); }
                            break;
                        case "gwar":
                            if (g.MyGuild != null)
                            {
                                var gw = g.MyGuild;
                                gw.WarActive = true; gw.WarRemaining = long.Parse(p[1], CultureInfo.InvariantCulture); gw.OurStarsMilli = int.Parse(p[2]); gw.RivalStarsMilli = int.Parse(p[3]);
                                gw.WarAttacksLeft = int.Parse(p[4]); gw.RivalPower = int.Parse(p[5]); gw.RivalName = string.Join(" ", p, 6, p.Length - 6);
                            }
                            break;
                        case "w":
                            g.Wallet.SetAmount(ResourceType.Wood, int.Parse(p[1])); g.Wallet.SetAmount(ResourceType.Stone, int.Parse(p[2]));
                            g.Wallet.SetAmount(ResourceType.Gold, int.Parse(p[3])); g.Wallet.SetAmount(ResourceType.Iron, int.Parse(p[4])); break;
                        case "acc": for (int i = 0; i < 4; i++) g.ProdAccumMilli[i] = long.Parse(p[i + 1], CultureInfo.InvariantCulture); break;
                        case "unc": for (int i = 0; i < 4; i++) g.Uncollected[i] = Math.Max(0, int.Parse(p[i + 1])); break; // eski kayıtta yok: boş başlar
                        case "stats": g.BattlesFought = int.Parse(p[1]); g.BattlesWon = int.Parse(p[2]); g.TotalStars = int.Parse(p[3]); g.LastRaidDay = int.Parse(p[4]); break;
                        case "wheel": g.Shop.LastSpinDay = int.Parse(p[1]); if (p.Length > 2) g.Shop.SpinCount = Math.Max(0, int.Parse(p[2])); break;
                        case "login": g.Shop.LastLoginDay = int.Parse(p[1]); g.Shop.LoginCount = Math.Max(0, int.Parse(p[2])); break;
                        case "pid": g.PlayerId = p[1]; break;
                        case "pname": g.TrySetPlayerName(l.Substring(5), out _); break;
                        case "dia": g.Shop.Diamonds = Math.Max(0, int.Parse(p[1])); break;
                        case "dspeed": case "dspeedt": case "dspeedr":
                            {
                                int si = Array.IndexOf(DiamondShop.SpeedSeconds, int.Parse(p[1]));
                                var bag = g.Shop.Bag(p[0] == "dspeedt" ? SpeedKind.Train : p[0] == "dspeedr" ? SpeedKind.Research : SpeedKind.Build);
                                if (si >= 0) bag[si] = Clamp(int.Parse(p[2]), DiamondShop.MaxCount);
                                break;
                            }
                        case "dboost": { int hi = Array.IndexOf(DiamondShop.BoostHours, int.Parse(p[1])), bi = Array.IndexOf(DiamondShop.BoostPct, int.Parse(p[2])); if (hi >= 0 && bi >= 0) g.Shop.Boost[hi * DiamondShop.BoostPct.Length + bi] = Clamp(int.Parse(p[3]), DiamondShop.MaxCount); break; }
                        case "dleft": { int bi = Array.IndexOf(DiamondShop.BoostPct, int.Parse(p[1])); if (bi >= 0) g.Shop.BoostLeft[bi] = Clamp(int.Parse(p[2]), DiamondShop.MaxBoostSeconds); break; }
                        case "layout": layout = new VillageLayout(int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3])); break;
                        case "road": roadRows.Add(new[] { int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]) }); break;
                        case "ent": entRows.Add(new[] { int.Parse(p[1]), int.Parse(p[2]) }); break;
                        case "tower": towerRows.Add(new[] { int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), p.Length > 5 ? int.Parse(p[5]) : 0, p.Length > 6 ? int.Parse(p[6]) : 0, p.Length > 7 ? int.Parse(p[7]) : 0, p.Length > 8 ? int.Parse(p[8]) : 0, p.Length > 9 ? int.Parse(p[9]) : 0, p.Length > 10 ? int.Parse(p[10]) : 0,
                            p.Length > 11 ? int.Parse(p[11]) : 1, p.Length > 12 ? int.Parse(p[12]) : 0, p.Length > 13 ? int.Parse(p[13]) : 0, p.Length > 14 ? int.Parse(p[14]) : 0,
                            p.Length > 15 ? int.Parse(p[15]) : 0, p.Length > 16 ? int.Parse(p[16]) : 0, p.Length > 17 ? int.Parse(p[17]) : 0 }); break;
                        case "sel": { var se = (TowerElement)int.Parse(p[2]); if (se == TowerElement.None) se = (TowerElement)int.Parse(p[3]); g.SoldierElements[(SoldierType)int.Parse(p[1])] = (se, se); break; } // tek element (approved #121)
                        case "build": buildRows.Add(new[] { int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]) }); break;
                        case "trap": g.Traps[new GridPos(int.Parse(p[1]), int.Parse(p[2]))] = (TrapType)int.Parse(p[3]); break;
                        case "wear": g.Wears[new GridPos(int.Parse(p[1]), int.Parse(p[2]))] = new TowerWear(int.Parse(p[3]), int.Parse(p[4])); break;
                        case "inv": g.Inventory.Add((SoldierType)int.Parse(p[1]), int.Parse(p[2])); break;
                        case "slv": g.SoldierLevels[(SoldierType)int.Parse(p[1])] = int.Parse(p[2]); break;
                        case "q":
                            g.Queue.RestoreItem(new ProductionItem
                            {
                                Type = (SoldierType)int.Parse(p[1]), RemainingSeconds = int.Parse(p[2]), Started = p[3] == "1",
                                Cost = new ResourceCost(int.Parse(p[4]), int.Parse(p[5]), int.Parse(p[6]), int.Parse(p[7]))
                            }); break;
                        case "rv": researchVersion = int.Parse(p[1]); break;
                        case "rdone": doneRows.Add(p[1]); break;
                        case "ract": activeRows.Add(new KeyValuePair<string, int>(p[1], int.Parse(p[2]))); break;
                        case "qp": qpRows.Add(p); break;
                        case "qd":
                            dailyDay = int.Parse(p[1]);
                            if (p.Length > 2 && p[2].Length > 0) daily.AddRange(p[2].Split(','));
                            break;
                        case "qw":
                            weeklyWeek = int.Parse(p[1]);
                            if (p.Length > 2 && p[2].Length > 0) weekly.AddRange(p[2].Split(','));
                            break;
                        case "n": g.Live[p[1]] = int.Parse(p[2]); break;
                        case "raid": // yalnızca rapor özeti saklanır (ayrıntılı savaş kaydı sunucu aşamasında)
                            g.LastRaid = new RaidReport
                            {
                                Day = int.Parse(p[1]),
                                Result = new BattleResult { Victory = p[2] == "1", Stars = int.Parse(p[3]), OverallDamagePct = int.Parse(p[4]) },
                                LootLost = new ResourceCost(int.Parse(p[5]), int.Parse(p[6]), int.Parse(p[7]), int.Parse(p[8])),
                                TowersDamaged = int.Parse(p[9])
                            };
                            break;
                        case "raidby": if (g.LastRaid != null && l.Length > 7) g.LastRaid.By = l.Substring(7); break;
                        case "aq": { var rid = LegacyAcademyResearch(p[1]); if (rid != null) foreach (var nid in MapResearch(2, rid)) g.Research.ForceComplete(nid); } break; // eski görev kaydı → aynı hakkı veren araştırma
                        case "rr": oldRoadResearch = p[1] == "1" || int.Parse(p[2]) > 0; break;   // yapılmış ya da süren (ödenmiş) eski araştırma
                        case "trr": oldTrapResearch = p[1] == "1" || int.Parse(p[2]) > 0; break;
                        case "job":
                            g.Jobs.Add(new UpgradeJob { Kind = (JobKind)int.Parse(p[1]), Pos = new GridPos(int.Parse(p[2]), int.Parse(p[3])), Soldier = (SoldierType)int.Parse(p[4]), TargetLevel = int.Parse(p[5]), RemainingSeconds = p.Length > 8 ? int.Parse(p[8]) : int.Parse(p[6]), Branch = p.Length > 7 ? int.Parse(p[7]) : 0 });
                            g.Jobs[g.Jobs.Count - 1].RemainingSeconds = int.Parse(p[6]); // önce toplam süre, sonra kalan
                            break;
                    }
                }
                if (!versionOk || layout == null) return null;
                string e;
                foreach (var r in roadRows) layout.TryPlace(new GridPos(r[0], r[1]), CellKind.Road, out e, (RoadTier)r[2]);
                foreach (var r in entRows) layout.ToggleEntrance(new GridPos(r[0], r[1]), out e);
                // araştırmalar: güncel katalog kimlikleri olduğu gibi; eski katalogda (sürüm 1) yalnızca özel araştırmalar eşlenir
                foreach (var id in doneRows)
                    foreach (var nid in MapResearch(researchVersion, id))
                        if (GameCore.Progression.ResearchCatalog.Get(nid) != null) g.Research.ForceComplete(nid);
                foreach (var a in activeRows)
                {
                    var ids = MapResearch(researchVersion, a.Key);
                    foreach (var nid in ids.Length > 0 ? ids : new[] { a.Key })
                        if (!g.Research.IsDone(nid) && GameCore.Progression.ResearchCatalog.Get(nid) != null) { g.Research.ForceActive(nid, a.Value); break; }
                }
                // eski Yol geliştirme / Tuzak Ustalığı: tüm yol basamağı ve tuzak hakkı araştırmaları tamamlanmış sayılır
                foreach (var d in GameCore.Progression.ResearchCatalog.All)
                    if ((oldRoadResearch && d.Stat == GameCore.Progression.ResearchStat.RoadTier) || (oldTrapResearch && d.Stat == GameCore.Progression.ResearchStat.TrapSlot)) g.Research.ForceComplete(d.Id);
                foreach (var r in towerRows)
                {
                    var pos = new GridPos(r[0], r[1]);
                    var type = (TowerType)r[2];
                    bool placed = type == TowerType.Wall && layout.Get(pos) == CellKind.Road ? layout.PlaceWallOnRoad(pos, out e) : layout.TryPlace(pos, CellKind.Tower, out e, RoadTier.Wood, false);
                    if (!placed) continue;
                    var elem = (TowerElement)r[4];
                    // 25.11.2026: kaldırılan kule türleri → Okçu Kulesi + karşılık gelen element
                    if (type != TowerType.Archer && type != TowerType.Wall) { elem = ContentCatalog.LegacyElement(type); type = TowerType.Archer; }
                    var sci = (TowerElement)r[9];
                    if (ContentCatalog.IsScience(elem)) { sci = elem; elem = TowerElement.None; } // 30.11.2026: Ok/Zehir/Balista artık Bilim yuvasında
                    g.Towers[pos] = new TowerSpec(type, r[3], 0) { AltLevel = Math.Max(1, r[10]), AltA = r[11], AltB = r[12], AltC = r[13], AltElement = (TowerElement)r[14], AltScience = r[14] != 0 ? TowerElement.None : (TowerElement)r[15], AltDef = (TowerElement)r[16],
                        Element = elem, Science = type == TowerType.Archer && elem == TowerElement.None ? sci : TowerElement.None, /* ya element ya bilim (approved #121) */ BranchA = r[5], BranchB = r[6], BranchC = type == TowerType.Wall ? 0 : r[8], DefElement = type == TowerType.Wall ? (TowerElement)r[7] : TowerElement.None }; // savunma elementi yalnızca Duvarda (27.11.2026)
                }
                foreach (var r in buildRows) { var pos = new GridPos(r[0], r[1]); if (layout.TryPlace(pos, CellKind.Building, out e)) g.Buildings[pos] = new BuildingSpec((BuildingType)r[2], r[3]); }
                g.Layout = layout;
                foreach (var kv in new List<GridPos>(g.Towers.Keys)) if (!g.Wears.ContainsKey(kv)) g.Wears[kv] = new TowerWear();
                foreach (var row in qpRows) g.Quests.Restore(row[1], int.Parse(row[2]), row[3] == "1");
                g.Quests.RestoreDaily(dailyDay, daily);
                g.Quests.RestoreWeekly(weeklyWeek, weekly);
                g.Live.RetireLook(g);
                g.RecomputeCapacity();
                return g;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Eski "Akademi görevi" kimliği → aynı hakkı veren Köy Gelişimi 4. sütun araştırması (kazanılmış hak kaybolmasın).</summary>
        internal static string LegacyAcademyResearch(string id)
        {
            switch (id)
            {
                case "a_house1": return "4-01-2";
                case "a_house2": return "4-03-2";
                case "a_tower1": return "1-06-2";
                case "a_tower2": return "1-15-2";
                default: return null;
            }
        }

        /// <summary>Araştırma kataloğu sürümü (25.11.2026: düşük değerli araştırmalar kaldırıldı, 257 araştırma = 2).</summary>
        public const int ResearchCatalogVersion = 6; // 6: element sırası Buz → Ateş → Zehir → Büyü → Şimşek (12.12.2026); 3: 30.11.2026 ağaç düzeni (Bilim kilitleri, ayrı depo araştırması, Mimarlık yapım hızı); 4: Ok Bilim'e; 5: kule elementleri geç (#149)

        /// <summary>Kayıttaki araştırma kimliği → güncel kimlik(ler). Sürüm 1: önce LegacyResearch; sürüm 2: V2Map (ada göre üretildi).</summary>
        internal static string[] MapResearch(int version, string id)
        {
            if (version >= ResearchCatalogVersion && GameCore.Progression.ResearchCatalog.Get(id) != null) return new[] { id };
            string[] v3;
            if (version >= 3) v3 = new[] { id };
            else
            {
                string v2 = version == 2 ? id : LegacyResearch(id); // eski özel araştırma kimliği
                if (v2 == null) return new string[0];
                v3 = V2Map.TryGetValue(v2, out var m) ? m : new[] { v2 };
            }
            var res = new List<string>();
            foreach (var x in v3) { if (version < 4 && V3Map.TryGetValue(x, out var m3)) res.AddRange(m3); else res.Add(x); }
            for (int i = 0; i < res.Count; i++) if (V4Map.TryGetValue(res[i], out var m4)) res[i] = m4;
            if (version < 6) for (int i = 0; i < res.Count; i++) if (V5Map.TryGetValue(res[i], out var m5)) res[i] = m5;
            return res.ToArray();
        }

        /// <summary>Sürüm 5 → 6: element sırası Buz → Ateş → Zehir → Büyü → Şimşek (kullanıcı kararı 12.12.2026); araştırılmış olan kaybolmaz.</summary>
        private static readonly Dictionary<string, string> V5Map = new Dictionary<string, string>
        {
            { "6-09-2", "6-05-2" }, { "6-14-4", "6-06-4" }, { "6-11-3", "6-07-3" }, { "6-19-4", "6-08-4" }, // Buz: kule, silah, kalkan, zırh
            { "6-07-2", "6-10-2" }, { "6-07-4", "6-11-4" }, { "6-05-3", "6-12-3" }, { "6-10-4", "6-13-4" }, // Ateş
            { "5-09-4", "5-15-4" }, { "6-20-4", "6-16-4" }, { "6-16-3", "6-17-3" }, { "6-25-4", "6-18-4" }, // Zehir
            { "6-13-2", "6-20-2" }, { "6-17-2", "6-23-2" },                                                   // Büyü, Şimşek
        };

        /// <summary>Sürüm 4 → 5: kule elementleri daha geç seviyeye taşındı (approved #149); araştırılmış olan kaybolmaz.</summary>
        private static readonly Dictionary<string, string> V4Map = new Dictionary<string, string>
        {
            { "5-01-4", "5-07-4" }, // Ok
            { "6-03-2", "6-07-2" }, // Ateş
            { "6-06-2", "6-09-2" }, // Buz
        };

        private static readonly Dictionary<string, string[]> V3Map = new Dictionary<string, string[]>
        {
            { "6-01-2", new[] { "5-01-4" } }, // Ok: Element → Bilim (approved #111)
        };

        private static readonly Dictionary<string, string[]> V2Map = new Dictionary<string, string[]>
        {
            { "0-08-2", new[] { "0-08-2", "0-10-3" } },
            { "0-14-2", new[] { "0-14-2", "0-16-3" } },
            { "0-20-2", new[] { "0-20-2", "0-22-3" } },
            { "0-27-2", new[] { "0-27-2", "0-29-3" } },
            { "2-04-2", new[] { "2-19-2" } },
            { "2-09-2", new[] { "2-04-2" } },
            { "2-19-2", new[] { "5-19-4" } },
            { "2-24-2", new[] { "2-09-2" } },
            { "3-01-1", new[] { "4-01-1" } },
            { "3-03-1", new[] { "4-03-1" } },
            { "3-05-1", new[] { "4-05-1" } },
            { "3-07-1", new[] { "4-07-1" } },
            { "3-09-1", new[] { "4-09-1" } },
            { "3-11-1", new[] { "4-11-1" } },
            { "3-13-1", new[] { "4-13-1" } },
            { "3-15-1", new[] { "4-15-1" } },
            { "3-17-1", new[] { "4-17-1" } },
            { "3-19-1", new[] { "4-19-1" } },
            { "3-21-1", new[] { "4-21-1" } },
            { "3-23-1", new[] { "4-23-1" } },
            { "3-25-1", new[] { "4-25-1" } },
            { "3-27-1", new[] { "4-27-1" } },
            { "3-29-1", new[] { "4-29-1" } },
            { "4-01-1", new[] { "3-01-1" } },
            { "4-03-1", new[] { "3-03-1" } },
            { "4-03-2", new[] { "4-14-2" } },
            { "4-05-1", new[] { "3-05-1" } },
            { "4-07-1", new[] { "3-07-1" } },
            { "4-09-1", new[] { "3-09-1" } },
            { "4-11-1", new[] { "3-11-1" } },
            { "4-13-1", new[] { "3-13-1" } },
            { "4-15-1", new[] { "3-15-1" } },
            { "4-17-1", new[] { "3-17-1" } },
            { "4-19-1", new[] { "3-19-1" } },
            { "4-21-1", new[] { "3-21-1" } },
            { "4-23-1", new[] { "3-23-1" } },
            { "4-25-1", new[] { "3-25-1" } },
            { "4-27-1", new[] { "3-27-1" } },
            { "4-29-1", new[] { "3-29-1" } },
            { "6-09-2", new[] { "5-09-4" } },
            { "6-22-2", new[] { "5-22-4" } },
        };

        /// <summary>Eski katalogdaki özel araştırma → yeni kimlik (bonus araştırmaları taşınmaz).</summary>
        internal static string LegacyResearch(string id)
        {
            switch (id)
            {
                case "4-01-4": return "4-01-2"; case "4-03-4": return "4-03-2"; case "4-08-4": return "4-08-2"; case "4-12-4": return "4-12-2"; case "4-18-4": return "4-18-2";
                case "4-03-5": return "1-03-2"; case "4-06-5": case "4-06-4": return "1-06-2"; case "4-10-5": return "1-10-2"; case "4-15-5": case "4-15-4": return "1-15-2"; case "4-20-5": return "1-20-2";
                case "6-01-1": return "6-03-2"; case "6-01-2": return "6-06-2"; case "6-01-3": return "6-09-2"; case "6-01-4": return "6-01-2"; case "6-01-5": return "6-13-2"; case "6-01-6": return "6-17-2";
                default: return null;
            }
        }
    }
}
