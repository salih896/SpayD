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

    public const int MaxActions = 500, MaxCampaignsPerBatch = 3;
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public sealed class Act { public long T { get; set; } public string A { get; set; } }

    /// <summary>
    /// İşlemleri sırayla, her birinin anına kadar köyü ilerleterek uygular (istemcideki kapalı kalma sınırı gibi her aralık en çok
    /// 24 sa sayılır). Zaman geri gidemez, sunucu saatini geçemez. Bir işlem tutmazsa hiçbiri yazılmaz: failedAt o işlemin sırası.
    /// </summary>
    public static string ApplyActions(string save, IReadOnlyList<Act> acts, DateTimeOffset now, out int failedAt, out string error)
    {
        failedAt = -1; error = null;
        if (acts == null || acts.Count == 0 || acts.Count > MaxActions) { error = "1-" + MaxActions + " işlem gönderilmeli"; return null; }
        // savaş tekrarı pahalı: pakette en çok 3 Sefer savaşı (sunucuyu meşgul etme)
        if (acts.Count(x => x?.A != null && x.A.StartsWith("campaign")) > MaxCampaignsPerBatch) { error = "Pakette en çok " + MaxCampaignsPerBatch + " Sefer savaşı"; return null; }
        var g = GameSave.Load(save, ResourceConfig.CreateDefault(), out long cur);
        if (g == null) { error = "Kayıt bozuk"; return null; }
        long limit = (now + ClockSkew).ToUnixTimeSeconds();
        for (int i = 0; i < acts.Count; i++)
        {
            failedAt = i;
            long t = acts[i]?.T ?? 0;
            if (t < cur || t > limit) { error = "İşlem zamanı geçersiz"; return null; }
            t = Math.Min(t, now.ToUnixTimeSeconds());
            if (t < cur) t = cur;
            int day = (int)(t / 86400);
            g.Advance((int)Math.Min(t - cur, GameState.MaxOfflineSeconds), day);
            cur = t;
            bool ok;
            try { ok = GameActions.Apply(g, acts[i].A, day, out error); }
            catch (Exception) { ok = false; error = "Bozuk işlem"; } // güvenilmeyen girdi sunucuyu düşürmesin
            if (!ok) { error ??= "İşlem geçersiz"; return null; }
        }
        failedAt = -1;
        var text = GameSave.Save(g, cur);
        if (text.Length > MaxSaveChars) { error = "Kayıt çok büyüdü"; return null; } // açılamayan kayıt yazılmasın
        return text;
    }

    public sealed class Verdict
    {
        public bool Victory; public int Stars, DamagePct, Xp, Trophies;
        public int[] Loot; // odun, taş, altın, demir
        public string Save;
    }

    /// <summary>Savaşı komutlarla sunucuda baştan oynatır ve sonucu saldırana işler. Hata metni ya da sonuç.</summary>
    public static Verdict Replay(string snapshot, int targetLevel, int difficulty, int targetSeed, int seed, string commands, DateTimeOffset now, out string error)
    {
        try { return ReplayCore(snapshot, targetLevel, difficulty, targetSeed, seed, commands, now, out error); }
        catch (Exception) { error = "Savaş oynatılamadı"; return null; } // Core hatası hesabı kilitlemesin (süresi dolan savaş her istekte oynatılır)
    }

    private static Verdict ReplayCore(string snapshot, int targetLevel, int difficulty, int targetSeed, int seed, string commands, DateTimeOffset now, out string error)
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
