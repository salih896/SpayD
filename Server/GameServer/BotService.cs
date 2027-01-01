using System.Security.Cryptography;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using Npgsql;

namespace GameServer;

/// <summary>
/// Bot oyuncular (approved #196), yalnız Bots:Count ayarı verilen sunucuda. Her bot veritabanında gerçek bir hesap ve köydür; geçmişte bir gün
/// başlamış gibi açılır, o günden bugüne kendi saatlerinde oynatılır, sonra da gerçek zamanda oynamayı sürdürür. players.bot_next = sonraki girişi.
/// Sunucu kapalıyken geçen girişler açılışta sırayla oynanır.
/// </summary>
public sealed class BotService : BackgroundService
{
    private readonly Db db; private readonly TimeProvider time; private readonly IConfiguration cfg; private readonly ILogger<BotService> log;
    public BotService(Db db, TimeProvider time, IConfiguration cfg, ILogger<BotService> log) { this.db = db; this.time = time; this.cfg = cfg; this.log = log; }

    public const int OldestDays = 120; // Sv30'a aktif oyuncu ~120 günde çıkar (docs/balance-report.txt)
    public static readonly TimeSpan PlayerRest = TimeSpan.FromHours(12); // botlar aynı gerçek oyuncuya bu sürede en çok bir kez saldırır

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        int want = cfg.GetValue("Bots:Count", 0);
        if (want <= 0) return;
        bool made = false;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (!made) { await Create(want); made = true; }
                int n = await Tick(stop);
                if (n > 1) log.LogInformation("{Count} bot oynadı", n);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Bot turu yarım kaldı"); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch (OperationCanceledException) { }
        }
    }

    private static readonly string[] First = { "Kara", "Demir", "Altın", "Kızıl", "Gök", "Boz", "Ak", "Yıldız", "Fırtına", "Gölge", "Dağ", "Deniz", "Çelik", "Ateş", "Buz", "Sessiz", "Deli", "Yaman", "Şimşek", "Orman" };
    private static readonly string[] Last = { "Kurt", "Kartal", "Kale", "Okçu", "Kalkan", "Ejder", "Pençe", "Kılıç", "Aslan", "Usta", "Bey", "Şahin", "Reis", "Avcı", "Tilki", "Balta", "Muhafız", "Ozan", "Doğan", "Yiğit" };
    /// <summary>400'e kadar benzersiz ad.</summary>
    public static string NameOf(int i) => First[i % 20] + Last[(i * 7 + i / 20) % 20];

    public static int SeedOf(Guid id) => BitConverter.ToInt32(id.ToByteArray(), 0);

    /// <summary>Eksik botları ekler: kimi dün, kimi aylar önce başlamış (yenisi çok, eskisi az).</summary>
    public async Task Create(int want, int oldest = OldestDays)
    {
        await using var count = db.Source.CreateCommand("SELECT count(*) FROM players WHERE bot_next IS NOT NULL");
        for (int i = (int)(long)await count.ExecuteScalarAsync(); i < want; i++)
        {
            double f = (i + 0.5) / want;
            var start = time.GetUtcNow() - TimeSpan.FromDays(0.5 + oldest * f * f);
            var g = GameState.NewGame();
            g.Advance(0, GameLogic.DayIndex(start));
            if (!g.TrySetPlayerName(NameOf(i), out var err)) throw new InvalidOperationException("Bot adı " + NameOf(i) + ": " + err);
            // anahtarı kimse bilmez: bot hesabına giriş yapılamaz
            await using var c = db.Source.CreateCommand(@"WITH p AS (INSERT INTO players(id, secret_hash, name, created, bot_next) VALUES ($1,$2,$3,$4,$4) RETURNING id)
                INSERT INTO saves(player_id, version, data, updated, name) SELECT id, 1, $5, $4, $3 FROM p");
            c.Parameters.AddWithValue(Guid.NewGuid()); c.Parameters.AddWithValue(Tokens.Hash(Tokens.NewSecret())); c.Parameters.AddWithValue(g.PlayerName);
            c.Parameters.AddWithValue(start); c.Parameters.AddWithValue(GameLogic.Store(g, start));
            await c.ExecuteNonQueryAsync();
        }
    }

    /// <summary>Giriş zamanı gelen botları oynatır. Dönen: oynayan bot sayısı.</summary>
    public async Task<int> Tick(CancellationToken stop = default)
    {
        var due = new List<Guid>();
        // köyü o sırada saldırı altında olan bot bekler
        await using (var c = db.Source.CreateCommand(@"SELECT id FROM players p WHERE bot_next <= $1 AND NOT EXISTS (SELECT 1 FROM battles b WHERE b.defender = p.id AND b.finished IS NULL AND b.started >= $2) ORDER BY created DESC"))
        {
            c.Parameters.AddWithValue(time.GetUtcNow()); c.Parameters.AddWithValue(time.GetUtcNow() - GameLogic.BattleWindow);
            await using var r = await c.ExecuteReaderAsync(stop);
            while (await r.ReadAsync(stop)) due.Add(r.GetGuid(0));
        }
        int done = 0;
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = stop }, async (id, _) =>
        {
            try { await Play(id); Interlocked.Increment(ref done); }
            catch (Exception e) { log.LogError(e, "Bot {Id} oynayamadı", id); }
        });
        // botların kendi aralarındaki eski savaşlar birikmesin
        await using (var c = db.Source.CreateCommand("DELETE FROM battles b USING players a, players d WHERE a.id = b.attacker AND d.id = b.defender AND a.bot_next IS NOT NULL AND d.bot_next IS NOT NULL AND b.started < $1"))
        { c.Parameters.AddWithValue(time.GetUtcNow() - TimeSpan.FromDays(3)); await c.ExecuteNonQueryAsync(stop); }
        return done;
    }

    private async Task Play(Guid id)
    {
        long now = time.GetUtcNow().ToUnixTimeSeconds();
        await using var conn = await db.Source.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        string data; long next;
        await using (var c = new NpgsqlCommand("SELECT s.data, p.bot_next FROM saves s JOIN players p ON p.id = s.player_id WHERE s.player_id = $1 FOR UPDATE OF s", conn, tx))
        {
            c.Parameters.AddWithValue(id);
            await using var r = await c.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return;
            data = r.GetString(0); next = r.GetFieldValue<DateTimeOffset>(1).ToUnixTimeSeconds();
        }
        var g = GameSave.Load(data, ResourceConfig.CreateDefault(), out long at) ?? throw new InvalidOperationException("Kayıt bozuk");
        var bot = new BotPlayer(SeedOf(id));
        while (next <= now)
        {
            long t = Math.Max(at, next); // arada saldırıya uğradıysa kayıt daha yenidir
            g.Advance((int)Math.Min(t - at, GameState.MaxOfflineSeconds), (int)(t / 86400));
            at = t;
            // geçmiş girişlerde üretilmiş köylere, şimdiki girişte öteki botlara ve gerçek oyunculara saldırır
            g = await bot.Play(g, at, now - at < 600 ? me => Attack(conn, tx, id, me, at) : null);
            next = bot.Next(at);
        }
        await Program.WriteSave(conn, tx, id, GameSave.Save(g, at), DateTimeOffset.FromUnixTimeSeconds(at));
        await using (var c = new NpgsqlCommand("UPDATE players SET bot_next = $2 WHERE id = $1", conn, tx))
        { c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(DateTimeOffset.FromUnixTimeSeconds(next)); await c.ExecuteNonQueryAsync(); }
        await tx.CommitAsync();
    }

    /// <summary>Oyuncularla aynı eşleştirme ve aynı sonuç yolu. Uygun köy yoksa null.</summary>
    private static async Task<GameState> Attack(NpgsqlConnection conn, NpgsqlTransaction tx, Guid id, GameState g, long at)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(at);
        if (await Program.FindRival(conn, tx, id, g, null, now, scout: true) is not (Guid foe, TargetInfo t)) return null;
        if (!await Program.IsBot(conn, tx, foe))
        {
            await using var q = new NpgsqlCommand("SELECT 1 FROM battles b JOIN players p ON p.id = b.attacker WHERE b.defender = $1 AND p.bot_next IS NOT NULL AND b.started > $2 LIMIT 1", conn, tx);
            q.Parameters.AddWithValue(foe); q.Parameters.AddWithValue(now - PlayerRest);
            if (await q.ExecuteScalarAsync() != null) return null;
        }
        var b = new GameLogic.Battle(Guid.NewGuid(), g.Level, 1, 0, RandomNumberGenerator.GetInt32(int.MaxValue), GameLogic.Store(g, now), now, foe, BattleCode.WriteTarget(t), 0);
        var defense = BattleCode.ReadTarget(b.Target, "").Defense;
        var sim = GameLogic.LoadAt(b.Snapshot, now)?.StartAttack(defense, b.Seed, out _);
        if (sim == null) return null;
        BotBattle.DeployAll(sim, defense.Layout.Size);
        string commands = sim.CommandsText();
        var v = GameLogic.Replay(b, commands, now, out _);
        if (v == null) return null;
        await using (var c = new NpgsqlCommand("INSERT INTO battles(id, attacker, target_level, difficulty, target_seed, seed, snapshot, started, finished, commands, result, defender, target) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$8,$9,$10,$11,$12)", conn, tx))
        {
            c.Parameters.AddWithValue(b.Id); c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(b.TargetLevel); c.Parameters.AddWithValue(b.Difficulty); c.Parameters.AddWithValue(b.TargetSeed);
            c.Parameters.AddWithValue(b.Seed); c.Parameters.AddWithValue(b.Snapshot); c.Parameters.AddWithValue(now); c.Parameters.AddWithValue(commands);
            c.Parameters.AddWithValue(Program.ResultText(v)); c.Parameters.AddWithValue(foe); c.Parameters.AddWithValue(b.Target);
            await c.ExecuteNonQueryAsync();
        }
        if (v.DamagePct > 0) await Program.HitDefender(conn, tx, foe, v, g.PlayerName + " (bot)", now);
        return GameLogic.LoadAt(v.Save, now);
    }
}
