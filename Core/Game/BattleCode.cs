using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Grid;
using GameCore.Village;

namespace GameCore.Game
{
    /// <summary>
    /// Savunmanın ve savaşın metin hali (approved #172): gerçek oyuncu köyünü saldırana gönderme ve "savaşı kodla paylaş".
    /// Bölümler '|', sayılar boşlukla ayrılır. Okuma güvenilmeyen girdi içindir: bozuk ya da sınır dışı metin null döner.
    /// </summary>
    public static class BattleCode
    {
        /// <summary>Savaş kuralları ya da içerik değişince artırılır: eski kod yanlış oynamasın, "eski sürüm" denilsin.</summary>
        public const string Prefix = "KS1-";
        private const int MaxCode = 60000, MaxText = 400000;

        // ---------- Savunma ----------
        public static string WriteDefense(DefenseSetup d)
        {
            var L = d.Layout; var sb = new StringBuilder();
            void N(params int[] v) { foreach (int x in v) sb.Append(x).Append(' '); }
            N(L.Size, L.RoadLimit, L.EntranceLimit, d.TrapPowerPct); Mods(sb, d.Mods);
            sb.Append('|'); foreach (var p in L.CellsOf(CellKind.Road)) N(p.X, p.Y, (int)L.GetRoadTier(p));
            foreach (var p in L.WallCells()) N(p.X, p.Y, (int)L.GetRoadTier(p));
            sb.Append('|'); foreach (var p in L.EntrancePositions()) N(p.X, p.Y);
            sb.Append('|'); foreach (var kv in d.Towers) { var t = kv.Value; N(kv.Key.X, kv.Key.Y, (int)t.Type, t.Level, t.PermanentDamagePct, (int)t.Element, (int)t.Science, (int)t.DefElement, t.BranchA, t.BranchB, t.BranchC, (d.Dormant.Contains(kv.Key) ? 1 : 0) + (d.Hidden.Contains(kv.Key) ? 2 : 0)); }
            sb.Append('|'); foreach (var kv in d.Buildings) N(kv.Key.X, kv.Key.Y, (int)kv.Value.Type, kv.Value.Level);
            sb.Append('|'); foreach (var kv in d.Traps) N(kv.Key.X, kv.Key.Y, (int)kv.Value);
            return sb.ToString();
        }

        private static DefenseSetup ReadDefense(string[] s, int at)
        {
            var h = Ints(s[at], 11, 11); string e;
            Check(h[0] >= 5 && h[0] <= 60 && h[3] >= 0 && h[3] <= 100000);
            var L = new VillageLayout(h[0], h[1], h[2]);
            var d = new DefenseSetup(L) { TrapPowerPct = h[3], Mods = Mods(h, 4) };
            var r = Ints(s[at + 1], 3); for (int i = 0; i < r.Length; i += 3) L.TryPlace(new GridPos(r[i], r[i + 1]), CellKind.Road, out e, (RoadTier)r[i + 2]);
            r = Ints(s[at + 2], 2); for (int i = 0; i < r.Length; i += 2) L.ToggleEntrance(new GridPos(r[i], r[i + 1]), out e);
            r = Ints(s[at + 3], 12);
            for (int i = 0; i < r.Length; i += 12)
            {
                var p = new GridPos(r[i], r[i + 1]);
                Check(r[i + 2] >= 0 && r[i + 2] < BattleSim.TowerTypeCount && Level(r[i + 3]) && Elem(r[i + 5]) && Elem(r[i + 6]) && Elem(r[i + 7]) && Level(r[i + 8] + 1) && Level(r[i + 9] + 1) && Level(r[i + 10] + 1));
                var type = (TowerType)r[i + 2];
                if (!(type == TowerType.Wall && L.Get(p) == CellKind.Road ? L.PlaceWallOnRoad(p, out e) : L.TryPlace(p, CellKind.Tower, out e, RoadTier.Wood, false))) continue;
                d.Towers[p] = new TowerSpec(type, r[i + 3], r[i + 4]) { Element = (TowerElement)r[i + 5], Science = (TowerElement)r[i + 6], DefElement = (TowerElement)r[i + 7], BranchA = r[i + 8], BranchB = r[i + 9], BranchC = r[i + 10] };
                if ((r[i + 11] & 1) != 0) d.Dormant.Add(p);
                if ((r[i + 11] & 2) != 0) d.Hidden.Add(p);
            }
            r = Ints(s[at + 4], 4);
            for (int i = 0; i < r.Length; i += 4) { Check(r[i + 2] >= 0 && r[i + 2] <= (int)BuildingType.VillagerHouse && Level(r[i + 3])); var p = new GridPos(r[i], r[i + 1]); if (L.TryPlace(p, CellKind.Building, out e, RoadTier.Wood, false)) d.Buildings[p] = new BuildingSpec((BuildingType)r[i + 2], r[i + 3]); }
            r = Ints(s[at + 5], 3);
            for (int i = 0; i < r.Length; i += 3) { Check(r[i + 2] > 0 && r[i + 2] <= TrapCatalog.Count); d.Traps[new GridPos(r[i], r[i + 1])] = (TrapType)r[i + 2]; }
            return d;
        }

        // ---------- Gerçek oyuncu köyü (sunucu → saldıran) ----------
        public static string WriteTarget(TargetInfo t) => t.Pool.Wood + " " + t.Pool.Stone + " " + t.Pool.Gold + " " + t.Pool.Iron + " " + t.Level + " " + t.Trophies + "|" + WriteDefense(t.Defense);

        public static TargetInfo ReadTarget(string text, string name)
        {
            try
            {
                var s = text.Split('|'); Check(s.Length == 7);
                var h = Ints(s[0], 6, 6); Check(Level(h[4]));
                return new TargetInfo { Pool = new ResourceCost(h[0], h[1], h[2], h[3]), Level = h[4], Trophies = h[5], Difficulty = 1, Name = name, PlayerName = name, Defense = ReadDefense(s, 1) };
            }
            catch (Exception) { return null; }
        }

        // ---------- Savaş kodu ----------
        public static string Encode(BattleSim sim)
        {
            var sb = new StringBuilder(WriteDefense(sim.Setup));
            sb.Append('|').Append(sim.Seed).Append(' ').Append(sim.ChampionLevel).Append(' ').Append((int)sim.ChampionType);
            sb.Append('|'); foreach (var kv in sim.StartStock) if (kv.Value > 0) sb.Append((int)kv.Key).Append(' ').Append(kv.Value).Append(' ').Append(sim.LevelOf(kv.Key)).Append(' ');
            sb.Append('|'); Mods(sb, sim.AttackerMods);
            sb.Append('|'); if (sim.AttackerElements != null) foreach (var kv in sim.AttackerElements) sb.Append((int)kv.Key).Append(' ').Append((int)kv.Value.atk).Append(' ').Append((int)kv.Value.def).Append(' ');
            var w = sim.Twist ?? new BattleTwist();
            sb.Append('|').Append((int)w.Element).Append(' ').Append(w.ElementPct).Append(' ').Append(w.RangePct).Append(' ').Append(w.SilenceFrom).Append(' ').Append(w.SilenceTo).Append(' ').Append(w.RageFrom).Append(' ').Append(w.RageTo);
            sb.Append('|').Append(sim.CommandsText());
            var raw = Encoding.UTF8.GetBytes(sb.ToString());
            using (var ms = new MemoryStream())
            {
                using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                return Prefix + Convert.ToBase64String(ms.ToArray());
            }
        }

        /// <summary>Kodu, komutları yüklenmiş tekrar savaşına çevirir; bozuksa null.</summary>
        public static BattleSim Decode(string code, out string error)
        {
            error = null;
            code = (code ?? "").Trim();
            if (!code.StartsWith("KS", StringComparison.Ordinal) || code.Length > MaxCode) { error = "Bu bir savaş kodu değil"; return null; }
            if (!code.StartsWith(Prefix, StringComparison.Ordinal)) { error = "Bu kod oyunun başka bir sürümünden"; return null; }
            try
            {
                string text;
                using (var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(code.Substring(Prefix.Length))), CompressionMode.Decompress))
                {
                    var buf = new byte[MaxText]; int n = 0, k; // sınırlı okuma: küçük kod belleği dolduramasın
                    while (n < buf.Length && (k = z.Read(buf, n, buf.Length - n)) > 0) n += k;
                    Check(n < buf.Length);
                    text = Encoding.UTF8.GetString(buf, 0, n);
                }
                var s = text.Split('|'); Check(s.Length == 12);
                var h = Ints(s[6], 3, 3); Check(h[1] >= 0 && h[1] <= 60 && h[2] >= 0 && h[2] < ContentCatalog.SoldierTypeCount);
                var stock = new Dictionary<SoldierType, int>(); var levels = new Dictionary<SoldierType, int>(); int total = 0;
                var r = Ints(s[7], 3);
                for (int i = 0; i < r.Length; i += 3) { Check(r[i] >= 0 && r[i] < ContentCatalog.SoldierTypeCount && r[i + 1] > 0 && (total += r[i + 1]) <= 2000 && Level(r[i + 2])); stock[(SoldierType)r[i]] = r[i + 1]; levels[(SoldierType)r[i]] = r[i + 2]; }
                var els = new Dictionary<SoldierType, (TowerElement atk, TowerElement def)>();
                var m = Ints(s[8], 7, 7);
                r = Ints(s[9], 3); for (int i = 0; i < r.Length; i += 3) { Check(r[i] >= 0 && r[i] < ContentCatalog.SoldierTypeCount && Elem(r[i + 1]) && Elem(r[i + 2])); els[(SoldierType)r[i]] = ((TowerElement)r[i + 1], (TowerElement)r[i + 2]); }
                r = Ints(s[10], 7, 7); Check(Elem(r[0]) && r[1] >= 0 && r[1] <= 1000 && r[2] >= 0 && r[2] <= 1000);
                var sim = new BattleSim(ReadDefense(s, 0), stock, levels, h[0])
                {
                    ChampionLevel = h[1], ChampionType = (SoldierType)h[2], AttackerMods = Mods(m, 0), AttackerElements = els,
                    Twist = new BattleTwist { Element = (TowerElement)r[0], ElementPct = r[1], RangePct = r[2], SilenceFrom = r[3], SilenceTo = r[4], RageFrom = r[5], RageTo = r[6] }
                };
                if (sim.TryLoadCommands(s[11], out error)) return sim;
                return null;
            }
            catch (Exception) { error = "Savaş kodu bozuk"; return null; }
        }

        // ---------- Ortak ----------
        private static void Mods(StringBuilder sb, CombatMods m) =>
            sb.Append(m.SoldierDamage).Append(' ').Append(m.SoldierHp).Append(' ').Append(m.TowerDamage).Append(' ').Append(m.TowerHp).Append(' ').Append(m.BuildingHp).Append(' ').Append(m.SoldierArmor).Append(' ').Append(m.TowerArmor);
        private static CombatMods Mods(int[] v, int i)
        {
            for (int k = i; k < i + 7; k++) Check(v[k] >= -1000 && v[k] <= 100000);
            return new CombatMods { SoldierDamage = v[i], SoldierHp = v[i + 1], TowerDamage = v[i + 2], TowerHp = v[i + 3], BuildingHp = v[i + 4], SoldierArmor = v[i + 5], TowerArmor = v[i + 6] };
        }
        private static bool Level(int l) => l >= 1 && l <= 60;
        private static bool Elem(int e) => e >= 0 && e <= (int)TowerElement.Ballista;
        private static void Check(bool ok) { if (!ok) throw new FormatException(); }
        private static int[] Ints(string s, int group, int exact = -1)
        {
            var p = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Check(p.Length % group == 0 && p.Length <= 12000 && (exact < 0 || p.Length == exact));
            var v = new int[p.Length];
            for (int i = 0; i < v.Length; i++) v[i] = int.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            return v;
        }
    }
}
