using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameServer;

/// <summary>
/// Bir botun huyu ve oyunu (approved #196). Huy botun kimliğinden türetilir ve değişmez: günde kaç kez girdiği, köy planı, sevdiği
/// askerler, neye öncelik verdiği. Oynarken oyuncunun çağırdığı aynı GameState işlemlerini kullanır: kaynak, süre ve seviye kuralları aynıdır.
/// </summary>
public sealed class BotPlayer
{
    private readonly int seed;
    /// <summary>Günde oyuna giriş sayısı ve günün ilk saati (Türkiye saati).</summary>
    public readonly int Visits, WakeHour;
    private readonly int skipDayPct, raids, wallPct, shape, step, phase, mess, economy, defense, army;

    public BotPlayer(int seed)
    {
        this.seed = seed;
        Visits = new[] { 1, 2, 2, 3, 3, 4, 5, 6, 8 }[Pick(1, 9)];
        WakeHour = 7 + Pick(2, 4); skipDayPct = Pick(3, 12); raids = 1 + Pick(4, 2) + (Visits < 3 ? 1 : 0); // hiç saldırmayan bot Sv4'te kalıyordu
        wallPct = Pick(5, 45); shape = Pick(6, 4); step = 2 + Pick(7, 2); phase = Pick(8, step); mess = 15 + Pick(9, 50);
        economy = Pick(10, 5); defense = Pick(11, 5); army = Pick(12, 5);
    }

    private static int Mix(int a, int b)
    {
        unchecked
        {
            uint h = (uint)a * 2654435761u ^ (uint)b * 2246822519u;
            h ^= h >> 15; h *= 3266489917u; h ^= h >> 13; h *= 668265263u; h ^= h >> 16;
            return (int)(h & 0x7fffffff);
        }
    }
    private int Pick(int salt, int max) => Mix(seed, salt) % max;
    private int Noise(GridPos p, int max) => Mix(seed, 1000 + p.Y * 64 + p.X) % max;
    private DeterministicRng Rng(long at) => new(Mix(seed, (int)(at / 60)) | 1);

    /// <summary>Sonraki giriş: güne yayılmış, biraz düzensiz; gece uyur, bazen bir gün hiç girmez.</summary>
    public long Next(long at)
    {
        var r = Rng(at);
        long n = at + 86400L / Visits * (60 + r.Next(81)) / 100;
        if (r.Next(100 * Visits) < skipDayPct) n += 86400;
        int hour = (int)((n + 3 * 3600) / 3600 % 24);
        if (hour < WakeHour) n += (WakeHour - hour) * 3600 - r.Next(1800);
        return n;
    }

    /// <summary>Oyuna bir kez girer: toplar, kurar, yükseltir, araştırır, asker eğitir, saldırır. pvp: başka köye saldırır, yeni durumu döner (köy yoksa null).</summary>
    public async Task<GameState> Play(GameState g, long at, Func<GameState, Task<GameState>> pvp = null)
    {
        var r = Rng(at); int day = (int)(at / 86400);
        g.PendingLevelUps.Clear();
        g.TryCollect(out _, out _);
        g.Shop.TryClaimLogin(day, out _, out _); g.Shop.TrySpin(g, day, out _, out _);
        Claim(g);
        if (g.BattlesFought == 0 && g.Towers.Count == 0) Rebuild(g); // herkes aynı başlangıç planında kalmasın
        g.TryRepairAll(out _);
        Roads(g); Build(g); Towers(g); Roads(g);
        Traps(g, r); Elements(g);
        Research(g, r); Upgrade(g, r);
        Train(g);
        for (int i = 0; i < raids && Ready(g); i++)
        {
            if (pvp != null && await pvp(g) is GameState after) g = after; else RaidVillage(g, r);
            Train(g);
        }
        Claim(g);
        Roads(g);
        if (!g.VillageValid(out _)) Rebuild(g); // yol koyacak yer kalmadı: köyü baştan düzenler
        g.PendingLevelUps.Clear();
        return g;
    }

    private static bool Ready(GameState g) => g.ArmyCapacity > 0 && g.ReadySoldiers > 0 && g.ReadyHousing * 10 >= g.ArmyCapacity * 6;

    private static void RaidVillage(GameState g, DeterministicRng r)
    {
        var t = TargetGenerator.Listed(g.Level, r.Next(10) < 7 ? 1 : 0, r.Next(int.MaxValue));
        var sim = g.StartAttack(t.Defense, r.Next(int.MaxValue), out _);
        if (sim == null) return;
        BotBattle.Play(sim, t.Defense.Layout.Size);
        g.FinishAttack(sim, sim.Result(t.Pool, g.Config, t.Level), t.Level);
    }

    private static void Claim(GameState g)
    {
        foreach (var q in QuestCatalog.All)
            if (g.Quests.IsActive(q, g.Level) && !g.Quests.IsClaimed(q.Id) && g.Quests.IsComplete(q)) g.TryClaimQuest(q.Id, out _, out _);
    }

    // ---------- Köy planı ----------
    private enum Cell { Empty, Path, Other }
    private static readonly GridPos[] Around = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) }; // ilk dördü kenar komşusu

    private static (int side, int all) Paths(Func<GridPos, Cell> at, GridPos p)
    {
        int s = 0, n = 0;
        for (int i = 0; i < 8; i++) if (at(new GridPos(p.X + Around[i].X, p.Y + Around[i].Y)) == Cell.Path) { n++; if (i < 4) s++; }
        return (s, n);
    }

    /// <summary>Yolun o hücreye ne kadar az yakıştığı: küme ve halka yerine dallanan yol, botun planına göre.</summary>
    private int RoadScore(Func<GridPos, Cell> at, GridPos p, int size)
    {
        var (side, all) = Paths(at, p);
        int plan = shape switch
        {
            0 => p.Y % step == phase ? 0 : 45,                                                   // yatay sokaklar
            1 => p.X % step == phase ? 0 : 45,                                                   // dikey sokaklar
            2 => Math.Abs(Math.Max(Math.Abs(p.X - size / 2), Math.Abs(p.Y - size / 2)) - size / 3) * 14, // meydanı çevreleyen yol
            _ => 0                                                                               // gelişigüzel
        };
        return (side - 1) * 60 + all * 6 + plan + Noise(p, mess);
    }

    private static GridPos? Best(int size, int fromY, Func<GridPos, bool> ok, Func<GridPos, int> score)
    {
        GridPos? best = null; int low = int.MaxValue;
        for (int y = fromY; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new GridPos(x, y);
                if (!ok(p)) continue;
                int s = score(p);
                if (s < low) { low = s; best = p; }
            }
        return best;
    }

    private GridPos? RoadSpot(Func<GridPos, Cell> at, int size) => Best(size, 1, p => at(p) == Cell.Empty && Paths(at, p).side > 0, p => RoadScore(at, p, size));

    /// <summary>Bina yola komşu ama yolun uzamak istemediği yere; kule yolun çoğunu görecek yere.</summary>
    private GridPos? Spot(Func<GridPos, Cell> at, int size, bool tower) => Best(size, 1, p => at(p) == Cell.Empty && Paths(at, p).side > 0, p =>
    {
        int s = Noise(p, 40) - RoadScore(at, p, size) / 2;
        if (!tower) return s + (defense > 2 ? (size - p.Y) * 3 : 0); // savunmacı binaları arkaya saklar
        for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) if (at(new GridPos(p.X + dx, p.Y + dy)) == Cell.Path) s -= 7;
        return s;
    });

    private GridPos? OnRoad(int size, Func<GridPos, bool> free, int salt) => Best(size, 1, free, p => Mix(salt, Noise(p, 1 << 20)) % 60 + p.Y * 2);

    private static Func<GridPos, Cell> CellsOf(GameState g) => p => g.Layout.IsPath(p) ? Cell.Path : g.Layout.Get(p) == CellKind.Empty ? Cell.Empty : Cell.Other;

    private void Roads(GameState g)
    {
        int want = 1 + (g.Level >= 7 ? Pick(13, 2) : 0) + (g.Level >= 14 ? Pick(14, 2) : 0);
        while (g.Layout.RoadCount < g.Layout.RoadLimit)
        {
            var at = CellsOf(g); int size = g.Layout.Size;
            if (g.Layout.EntranceCount < want)
            {
                var doors = g.Layout.EntrancePositions(); GridPos? door = null;
                for (int x = 0; x < size && door == null; x++)
                    if (g.Layout.Get(new GridPos(x, 0)) == CellKind.Empty && at(new GridPos(x, 1)) == Cell.Path && doors.TrueForAll(e => Math.Abs(e.X - x) >= 3)) door = new GridPos(x, 0);
                if (door is GridPos d && g.TryToggleEntrance(d, out _)) continue;
            }
            if (RoadSpot(at, size) is not GridPos p || !g.TryPlaceRoad(p, out _)) return;
        }
    }

    private void Build(GameState g)
    {
        // önce oduncu ve depo, sonra açılan her tür (hak kadar); parası yetmeyen sonraki girişe kalır
        foreach (var t in Enum.GetValues<BuildingType>().OrderBy(t => t == BuildingType.LumberDepot ? -1 : Pick(40 + (int)t, 100)))
            while (g.Level >= ContentCatalog.Building(t).UnlockLevel && g.CountBuildings(t) < g.MaxCountOf(t)
                   && Spot(CellsOf(g), g.Layout.Size, false) is GridPos p && g.TryPlaceBuilding(p, t, out _)) { }
    }

    private void Towers(GameState g)
    {
        while (g.Towers.Count < g.MaxTowers)
        {
            bool wall = g.Towers.Count > 0 && Mix(seed, 60 + g.Towers.Count) % 100 < wallPct && g.Level >= ContentCatalog.Tower(TowerType.Wall).UnlockLevel;
            var spot = wall ? OnRoad(g.Layout.Size, p => g.Layout.Get(p) == CellKind.Road && !g.Traps.ContainsKey(p), seed) : Spot(CellsOf(g), g.Layout.Size, true);
            if (spot is not GridPos at || !g.TryPlaceTower(at, wall ? TowerType.Wall : TowerType.Archer, out _)) return;
        }
    }

    private void Traps(GameState g, DeterministicRng r)
    {
        var open = new List<TrapType>();
        for (int k = 1; k <= TrapCatalog.Count; k++) if (TrapCatalog.Get((TrapType)k).UnlockLevel <= g.Level) open.Add((TrapType)k);
        while (open.Count > 0 && g.Traps.Count < g.MaxTraps)
            if (OnRoad(g.Layout.Size, p => g.Layout.Get(p) == CellKind.Road && !g.Traps.ContainsKey(p), seed + 7) is not GridPos at || !g.TryToggleTrap(at, open[r.Next(open.Count)], out _)) return;
    }

    /// <summary>Köyü Köy Düzeni kurallarıyla baştan dizer: önce yollar, sonra binalar, kuleler, duvarlar, tuzaklar.</summary>
    private void Rebuild(GameState g)
    {
        var d = new LayoutDraft(g); int size = d.Size;
        d.PickUpAll(); d.SyncRoadLimit();
        if (d.Cells.Count > 0) return; // geliştirilen yol taşınamaz: bitince denenir
        Cell At(GridPos p) => !d.Cells.TryGetValue(p, out var c) ? Cell.Empty : c.Kind == DraftKind.Road ? Cell.Path : Cell.Other;
        var items = new List<DraftItem>(d.Inventory);
        int door = 2 + Pick(15, size - 4), n = 0;
        foreach (var it in items.Where(i => i.Kind == DraftKind.Road))
        {
            var p = n < 2 ? new GridPos(door, n) : RoadSpot(At, size);
            if (p is not GridPos at || !d.Place(it, at, out _)) return;
            if (n++ == 0) d.ToggleEntrance(at, out _);
        }
        bool FreeRoad(GridPos p) => At(p) == Cell.Path && !d.Walls.ContainsKey(p) && !d.Traps.ContainsKey(p);
        foreach (var it in items.Where(i => i.Kind != DraftKind.Road).OrderBy(i => i.Kind))
        {
            bool wall = it.Kind == DraftKind.Tower && it.Tower == TowerType.Wall;
            var p = wall || it.Kind == DraftKind.Trap ? OnRoad(size, FreeRoad, seed + (wall ? 0 : 7)) : Spot(At, size, it.Kind == DraftKind.Tower);
            if (p is not GridPos at || !d.Place(it, at, out _)) return;
        }
        g.TryApplyLayout(d, out _);
    }

    // ---------- Gelişim ----------
    private static readonly TowerElement[] Core3 = { TowerElement.Fire, TowerElement.Ice, TowerElement.Poison };

    private void Elements(GameState g)
    {
        var tower = Enum.GetValues<TowerElement>().Where(e => e != TowerElement.None && g.ElementUnlocked(e)).OrderBy(e => Pick(70 + (int)e, 100)).Take(2).ToList();
        var guard = Core3.Where(e => g.Unlocked(ResearchStat.TowerDefenseElement, e)).OrderBy(e => Pick(80 + (int)e, 100)).ToList();
        foreach (var (p, t) in g.Towers.OrderBy(k => k.Key.Y * 64 + k.Key.X).ToList())
            if (t.Type == TowerType.Wall) { if (guard.Count > 0 && t.DefElement == TowerElement.None) g.TryApplyDefElement(p, guard[0], out _); }
            else if (tower.Count > 0 && t.Element == TowerElement.None && t.Science == TowerElement.None) g.TryApplyElement(p, tower[Noise(p, tower.Count)], out _);
        var blades = Core3.Where(g.SoldierElementUnlocked).ToList();
        if (blades.Count > 0) foreach (var s in Troops(g)) g.TrySetSoldierElement(s, blades[Pick(90 + (int)s, blades.Count)], out _);
    }

    private void Research(GameState g, DeterministicRng r)
    {
        while (g.UniversityLevel > 0 && g.Research.Active.Count < g.Research.Slots)
        {
            ResearchDef pick = null; int low = int.MaxValue;
            foreach (var d in ResearchCatalog.All)
            {
                if (g.Research.LockReason(d, g.Level, g.UniversityLevel) != null) continue;
                if (!g.Wallet.CanAfford(g.Research.CostFor(d, g.Config, g.Level), g.Level, SpendArea.Research, out _)) continue;
                int s = d.Level * 4 + Pick(100 + (int)d.Tree, 24) + r.Next(6); // sevdiği ağaçta önden gider
                if (s < low) { low = s; pick = d; }
            }
            if (pick == null || !g.TryResearch(pick.Id, out _)) return;
        }
    }

    private void Upgrade(GameState g, DeterministicRng r)
    {
        while (g.FreeBuilders > 0)
        {
            Func<bool> go = null; int low = int.MaxValue;
            void See(JobKind k, GridPos p, SoldierType s, int liking)
            {
                var info = g.PreviewUpgrade(k, p, s);
                if (info.Block != null || !g.Wallet.CanAfford(info.Cost, g.Level, SpendArea.Upgrade, out _)) return;
                int key = info.TargetLevel * 10 - liking * 5 + r.Next(12);
                if (key >= low) return;
                low = key; go = () => k == JobKind.Tower ? g.TryStartTowerUpgrade(p, 0, out _) : g.TryStartUpgrade(k, p, s, out _);
            }
            foreach (var (p, b) in g.Buildings) See(JobKind.Building, p, default, b.Type == BuildingType.Barracks ? army : b.Type == BuildingType.University ? 4 : economy);
            foreach (var (p, _) in g.Towers) See(JobKind.Tower, p, default, defense);
            foreach (var s in Troops(g)) See(JobKind.Soldier, default, s, army);
            if (go == null || !go()) break;
        }
        for (int i = 0; i < 2 && g.FreeBuilders > 0; i++) // artan köylü yol geliştirir
            if (OnRoad(g.Layout.Size, p => g.Layout.Get(p) == CellKind.Road && !g.IsUpgrading(JobKind.Road, p, default) && !RoadRules.IsMax(g.Layout.GetRoadTier(p)), seed + 3) is not GridPos at || !g.TryUpgradeRoad(at, out _)) return;
    }

    /// <summary>Sevdiği üç asker: yenileri açıldıkça ordusu değişir.</summary>
    private List<SoldierType> Troops(GameState g) => Enumerable.Range(0, ContentCatalog.SoldierTypeCount).Select(i => (SoldierType)i).Where(g.SoldierUnlocked)
        .OrderBy(s => Pick(120 + (int)s, 1000) + (s == SoldierType.Healer ? 400 : 0)).Take(3).ToList();

    private void Train(GameState g)
    {
        var like = Troops(g);
        for (int k = 0, fails = 0; like.Count > 0 && fails < like.Count && g.ArmySize < g.ArmyCapacity; k++)
            fails = g.TryTrain(like[k % like.Count], out _) ? 0 : fails + 1;
    }
}
