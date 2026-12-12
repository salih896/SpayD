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

    /// <summary>Sıralama ve eşleştirme sütunları için kayıttan okunan özet.</summary>
    public static (int level, int trophies, string name) Stats(string save)
    {
        long xp = 0; int cups = 0; string name = "Oyuncu";
        foreach (var raw in save.Split('\n'))
        {
            var l = raw.TrimEnd();
            if (l.StartsWith("xp ")) long.TryParse(l.AsSpan(3), out xp);
            else if (l.StartsWith("trophy ")) int.TryParse(l.AsSpan(7), out cups);
            else if (l.StartsWith("pname ")) name = l.Substring(6);
        }
        return (GameCore.Progression.ProgressionRules.LevelFromTotalXp(xp, out _), cups, name);
    }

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
        if (acts.Count(x => GameActions.IsBattle(x?.A)) > MaxCampaignsPerBatch) { error = "Pakette en çok " + MaxCampaignsPerBatch + " savaş"; return null; }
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
        [System.Text.Json.Serialization.JsonIgnore] public GameCore.Combat.BattleResult Result;
    }

    /// <summary>Savaşı komutlarla sunucuda baştan oynatır ve sonucu saldırana işler. Hata metni ya da sonuç.</summary>
    public static Verdict Replay(Battle b, string commands, DateTimeOffset now, out string error)
    {
        try { return ReplayCore(b, commands, now, out error); }
        catch (Exception) { error = "Savaş oynatılamadı"; return null; } // Core hatası hesabı kilitlemesin (süresi dolan savaş her istekte oynatılır)
    }

    /// <summary>Savaş satırı. Target doluysa gerçek oyuncu köyü (BattleCode.WriteTarget), yoksa tohumdan üretilen köy.</summary>
    public sealed record Battle(Guid Id, int TargetLevel, int Difficulty, int TargetSeed, int Seed, string Snapshot, DateTimeOffset Started, Guid? Defender, string Target, int ExtraLoot);

    private static Verdict ReplayCore(Battle b, string commands, DateTimeOffset now, out string error)
    {
        error = null;
        // savaş, başladığı andaki orduyla, araştırmayla ve havayla oynanır; aradaki süre sonuçtan önce ilerletilir
        var g = LoadAt(b.Snapshot, b.Started);
        if (g == null) { error = "Kayıt bozuk"; return null; }
        var target = b.Target != null ? BattleCode.ReadTarget(b.Target, "") : TargetGenerator.Listed(b.TargetLevel, b.Difficulty, b.TargetSeed);
        var sim = g.StartAttack(target.Defense, b.Seed, out error);
        if (sim == null) return null;
        if (!sim.TryLoadCommands(commands, out error)) return null;
        for (int i = 0; i <= BattleSim.TimeLimitTicks + 1 && !sim.Finished; i++) sim.Step();
        var r = sim.Result(target.Pool, g.Config, target.Level);
        g.Advance((int)Math.Clamp((now - b.Started).TotalSeconds, 0, GameState.MaxOfflineSeconds), DayIndex(now));
        g.FinishAttack(sim, r, target.Level, b.ExtraLoot);
        return new Verdict
        {
            Victory = r.Victory, Stars = r.Stars, DamagePct = r.OverallDamagePct, Xp = r.Xp, Trophies = g.Trophies,
            Loot = new[] { r.Loot.Get(ResourceType.Wood), r.Loot.Get(ResourceType.Stone), r.Loot.Get(ResourceType.Gold), r.Loot.Get(ResourceType.Iron) },
            Save = Store(g, now), Result = r
        };
    }
}
