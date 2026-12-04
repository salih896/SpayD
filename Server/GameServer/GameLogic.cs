using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;

namespace GameServer;

/// <summary>Sunucu tarafı oyun kuralları: istemciyle aynı Core sınıfları, sunucunun saati.</summary>
public static class GameLogic
{
    public const int MaxSaveChars = 512 * 1024;
    public static readonly TimeSpan BattleWindow = TimeSpan.FromMinutes(10); // 3 dk savaş + bağlantı payı

    public static int DayIndex(DateTimeOffset now) => (int)(now.ToUnixTimeSeconds() / 86400);

    /// <summary>Kaydı açar ve sunucu saatine kadar ilerletir (üretim, işler, günlük olaylar). Bozuksa null.</summary>
    public static GameState LoadAt(string text, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxSaveChars) return null;
        var g = GameSave.Load(text, ResourceConfig.CreateDefault(), out long ts);
        if (g == null) return null;
        long away = now.ToUnixTimeSeconds() - ts;
        g.Advance((int)Math.Clamp(away, 0, GameState.MaxOfflineSeconds), DayIndex(now));
        return g;
    }

    public static string Store(GameState g, DateTimeOffset now) => GameSave.Save(g, now.ToUnixTimeSeconds());

    public sealed class Verdict
    {
        public bool Victory; public int Stars, DamagePct, Xp, Trophies;
        public int[] Loot; // odun, taş, altın, demir
        public string Save;
    }

    /// <summary>Savaşı komutlarla sunucuda baştan oynatır ve sonucu saldırana işler. Hata metni ya da sonuç.</summary>
    public static Verdict Replay(string snapshot, int targetLevel, int difficulty, int targetSeed, int seed, string commands, DateTimeOffset now, out string error)
    {
        error = null;
        var g = LoadAt(snapshot, now);
        if (g == null) { error = "Kayıt bozuk"; return null; }
        var target = TargetGenerator.Generate(targetLevel, difficulty, targetSeed);
        var sim = g.StartAttack(target.Defense, seed, out error);
        if (sim == null) return null;
        if (!sim.TryLoadCommands(commands, out error)) return null;
        for (int i = 0; i <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; i++) sim.Step();
        var r = sim.Result(target.Pool, g.Config, target.Level);
        g.FinishAttack(sim, r, target.Level);
        return new Verdict
        {
            Victory = r.Victory, Stars = r.Stars, DamagePct = r.OverallDamagePct, Xp = r.Xp, Trophies = g.Trophies,
            Loot = new[] { r.Loot.Get(ResourceType.Wood), r.Loot.Get(ResourceType.Stone), r.Loot.Get(ResourceType.Gold), r.Loot.Get(ResourceType.Iron) },
            Save = Store(g, now)
        };
    }
}
