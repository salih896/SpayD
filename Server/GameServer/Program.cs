using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Text.RegularExpressions;
using GameCore.Game;
using GameServer;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var db = new Db(builder.Configuration.GetConnectionString("Game") ?? throw new InvalidOperationException("ConnectionStrings:Game yok"));
var tokens = new Tokens(builder.Configuration["Auth:Key"]);
builder.Services.AddSingleton(db);
builder.Services.AddSingleton(tokens);
builder.Services.AddSingleton(TimeProvider.System);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1024 * 1024); // kayıt en çok 512 KB
// hesap açma ve giriş: IP başına dakikada 10 (toplu hesap açma / deneme yanılma)
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // oyun uçları: IP başına dakikada 120 (normal oyun birkaç saniyede bir paket gönderir)
    // oyuncu başına sayılır: vekil sunucu arkasında herkes aynı IP'den görünür
    o.AddPolicy("game", ctx => RateLimitPartition.GetFixedWindowLimiter(PlayerKey(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
});
// imzası geçerli anahtar → oyuncu kimliği; yoksa IP (başkasının kimliğiyle onun sınırı tüketilemesin)
string PlayerKey(HttpContext ctx)
{
    string h = ctx.Request.Headers.Authorization;
    var id = h != null && h.StartsWith("Bearer ") ? tokens.Verify(h.Substring(7), ctx.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow()) : null;
    return id is Guid g ? "p:" + g : "ip:" + (ctx.Connection.RemoteIpAddress?.ToString() ?? "?");
}
var app = builder.Build();
app.UseRateLimiter();
// istemci işlem zamanını telefon saatiyle değil sunucu saatiyle damgalar (saati ileri/geri telefonda işlemler reddedilmesin)
app.Use((ctx, next) => { ctx.Response.Headers["X-Server-Time"] = Now(ctx).ToUnixTimeSeconds().ToString(); return next(); });
await db.Migrate();

var nameRule = new Regex("^[\\p{L}\\p{N}]{3,16}$");
Guid? Me(HttpContext ctx)
{
    string h = ctx.Request.Headers.Authorization;
    return h != null && h.StartsWith("Bearer ") ? tokens.Verify(h.Substring(7), ctx.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow()) : null;
}
DateTimeOffset Now(HttpContext ctx) => ctx.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();

app.MapGet("/v1/health", () => Results.Ok(new { ok = true }));

// ---------- Hesap ----------
app.MapPost("/v1/auth/guest", async (GuestReq req, HttpContext ctx) =>
{
    if (req?.Name == null || !nameRule.IsMatch(req.Name)) return Results.BadRequest(new { error = "Ad 3-16 harf/rakam olmalı" });
    var id = Guid.NewGuid(); string secret = Tokens.NewSecret();
    await using var c = db.Source.CreateCommand("INSERT INTO players(id, secret_hash, name) VALUES ($1, $2, $3)");
    c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(Tokens.Hash(secret)); c.Parameters.AddWithValue(req.Name);
    await c.ExecuteNonQueryAsync();
    return Results.Ok(new { playerId = id, secret, token = tokens.Issue(id, Now(ctx)) });
}).RequireRateLimiting("auth");

app.MapPost("/v1/auth/login", async (LoginReq req, HttpContext ctx) =>
{
    if (req == null || !Guid.TryParse(req.PlayerId, out var id)) return Results.Unauthorized();
    await using var c = db.Source.CreateCommand("SELECT secret_hash FROM players WHERE id = $1");
    c.Parameters.AddWithValue(id);
    var hash = await c.ExecuteScalarAsync() as byte[];
    if (hash == null || !CryptographicOperations.FixedTimeEquals(hash, Tokens.Hash(req.Secret))) return Results.Unauthorized();
    return Results.Ok(new { token = tokens.Issue(id, Now(ctx)) });
}).RequireRateLimiting("auth");

// Hesap silme (mağaza şartı): oyuncu, kaydı ve savaşları kalıcı silinir
app.MapDelete("/v1/account", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    await using var c = db.Source.CreateCommand("DELETE FROM players WHERE id = $1");
    c.Parameters.AddWithValue(me);
    await c.ExecuteNonQueryAsync();
    return Results.NoContent();
});

// ---------- Kayıt ----------
// Yeni oyunu sunucu kurar; sonrası yalnızca /v1/actions ve savaş uçlarıyla değişir.
app.MapPost("/v1/save/new", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var now = Now(ctx);
    var g = GameState.NewGame();
    g.Advance(0, GameLogic.DayIndex(now));
    await using var c = db.Source.CreateCommand("INSERT INTO saves(player_id, version, data) VALUES ($1, 1, $2) ON CONFLICT (player_id) DO NOTHING RETURNING version");
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(GameLogic.Store(g, now));
    object v;
    try { v = await c.ExecuteScalarAsync(); }
    catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ForeignKeyViolation) { return Results.Unauthorized(); } // hesap silinmiş, anahtar henüz geçerli
    if (v == null) return Results.Conflict(new { error = "Kayıt zaten var" });
    return Results.Ok(new { version = 1, data = GameLogic.Store(g, now) });
});

app.MapGet("/v1/save", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, Now(ctx)); // süresi dolan savaş varsa önce sonucu yazılır
    await tx.CommitAsync();
    if (save == null) return Results.Ok(new { version = 0, data = (string)null });
    return Results.Ok(new { version = save.Value.version, data = save.Value.data });
});

// Yalnızca geliştirme ve testler: istemcinin kaydı doğrudan yazması canlıda kapalıdır (içeriğe güvenilemez).
if (app.Environment.IsDevelopment() && app.Configuration["Dev:AllowSaveUpload"] == "true")
app.MapPut("/v1/save", async (SaveReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    if (req?.Data == null || GameLogic.LoadAt(req.Data, Now(ctx)) == null) return Results.BadRequest(new { error = "Kayıt bozuk" });
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    if (await OpenBattle(conn, me, Now(ctx)) != null) return Results.Conflict(new { error = "Süren savaş var" });
    // sürüm kontrolü: başka cihazın yazdığı kaydın üstüne körlemesine yazılmaz
    await using var c = new NpgsqlCommand(@"INSERT INTO saves(player_id, version, data) VALUES ($1, 1, $3)
        ON CONFLICT (player_id) DO UPDATE SET version = saves.version + 1, data = $3, updated = now() WHERE saves.version = $2
        RETURNING version", conn, tx);
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(req.Version); c.Parameters.AddWithValue(req.Data);
    var v = await c.ExecuteScalarAsync();
    if (v == null) return Results.Conflict(new { error = "Kayıt başka yerde değişti" });
    await tx.CommitAsync();
    return Results.Ok(new { version = (int)v });
});

// ---------- İşlemler ----------
app.MapPost("/v1/actions", async (ActionsReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    if (req?.Id is { Length: > 64 }) return Results.BadRequest(new { error = "Paket kimliği en çok 64 karakter" });
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    if (save == null) return Results.BadRequest(new { error = "Önce yeni oyun aç" });
    if (req?.Id != null && req.Id == save.Value.lastBatch) return Results.Ok(new { version = save.Value.version, data = save.Value.data, already = true });
    // istemci eski kayıt üzerinde çalıştıysa işlemleri sunucunun güncel kaydıyla yeniden kurması gerekir
    if (req == null || req.Version != save.Value.version) return Results.Conflict(new { error = "Kayıt başka yerde değişti", version = save.Value.version, data = save.Value.data });
    if (await OpenBattle(conn, me, now) != null) return Results.Conflict(new { error = "Süren savaş var", version = save.Value.version, data = save.Value.data });
    var next = GameLogic.ApplyActions(save.Value.data, req.Actions, now, out int failedAt, out string err);
    if (next == null)
    {
        // istemciyle sunucunun ayrıştığı yer: yalnızca işlem adları günlüğe (içerik/kişisel veri yok)
        string Name(GameLogic.Act x) => x?.A == null ? "?" : x.A.Split(' ')[0];
        app.Logger.LogWarning("İşlem reddedildi {Player}: {At}/{Count} {Name} → {Error} (paket: {Names})", me, failedAt, req.Actions?.Count ?? 0,
            failedAt >= 0 && failedAt < (req.Actions?.Count ?? 0) ? Name(req.Actions[failedAt]) : "-", err, string.Join(",", req.Actions?.Select(Name) ?? Array.Empty<string>()));
        return Results.UnprocessableEntity(new { error = err, failedAt, version = save.Value.version, data = save.Value.data });
    }
    await using var c = new NpgsqlCommand("UPDATE saves SET version = version + 1, data = $2, last_batch = $3, updated = now() WHERE player_id = $1 RETURNING version", conn, tx);
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(next); c.Parameters.AddWithValue((object)req.Id ?? DBNull.Value);
    int version = (int)await c.ExecuteScalarAsync();
    await tx.CommitAsync();
    return Results.Ok(new { version, data = next });
}).RequireRateLimiting("game");

// ---------- Savaş (üretilen hedefler) ----------
app.MapPost("/v1/battle/start", async (StartReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    if (req == null || req.Difficulty < 0 || req.Difficulty > 2) return Results.BadRequest(new { error = "Zorluk 0-2" });
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    if (save == null) return Results.BadRequest(new { error = "Önce kayıt yükle" });
    if (await OpenBattle(conn, me, now) != null) return Results.Conflict(new { error = "Süren savaş var" });
    var g = GameLogic.LoadAt(save.Value.data, now);
    if (g == null) return Results.BadRequest(new { error = "Kayıt bozuk" });
    if (g.ReadySoldiers <= 0) return Results.BadRequest(new { error = "Saldırmak için asker eğit" });
    int targetSeed = RandomNumberGenerator.GetInt32(int.MaxValue), seed = RandomNumberGenerator.GetInt32(int.MaxValue);
    var id = Guid.NewGuid();
    await using (var c = new NpgsqlCommand("INSERT INTO battles(id, attacker, target_level, difficulty, target_seed, seed, snapshot, started) VALUES ($1,$2,$3,$4,$5,$6,$7,$8)", conn, tx))
    {
        c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(g.Level); c.Parameters.AddWithValue(req.Difficulty);
        c.Parameters.AddWithValue(targetSeed); c.Parameters.AddWithValue(seed); c.Parameters.AddWithValue(save.Value.data); c.Parameters.AddWithValue(now);
        await c.ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
    return Results.Ok(new { battleId = id, targetLevel = g.Level, difficulty = req.Difficulty, targetSeed, seed });
}).RequireRateLimiting("game");

app.MapPost("/v1/battle/{id:guid}/finish", async (Guid id, FinishReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    int tl, diff, ts, seed; string snapshot; DateTimeOffset started;
    await using (var c = new NpgsqlCommand("SELECT target_level, difficulty, target_seed, seed, snapshot, started FROM battles WHERE id = $1 AND attacker = $2 AND finished IS NULL FOR UPDATE", conn, tx))
    {
        c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(me);
        await using var r = await c.ExecuteReaderAsync();
        if (!await r.ReadAsync())
        {
            await r.CloseAsync();
            // sonuç yanıtı kaybolup yeniden gönderildi: savaş zaten yazıldı, güncel kayıt döner
            await using var done = new NpgsqlCommand("SELECT 1 FROM battles WHERE id = $1 AND attacker = $2", conn, tx);
            done.Parameters.AddWithValue(id); done.Parameters.AddWithValue(me);
            if (save == null || await done.ExecuteScalarAsync() == null) return Results.NotFound(new { error = "Savaş yok" });
            return Results.Ok(new { already = true, version = save.Value.version, save = save.Value.data });
        }
        tl = r.GetInt32(0); diff = r.GetInt32(1); ts = r.GetInt32(2); seed = r.GetInt32(3); snapshot = r.GetString(4); started = r.GetFieldValue<DateTimeOffset>(5);
    }
    if (now - started > GameLogic.BattleWindow) return Results.BadRequest(new { error = "Savaş süresi doldu" });
    var v = GameLogic.Replay(snapshot, tl, diff, ts, seed, req?.Commands ?? "", now, out string err);
    if (v == null) return Results.BadRequest(new { error = err });
    await using (var c = new NpgsqlCommand("UPDATE battles SET finished = $2, commands = $3, result = $4 WHERE id = $1", conn, tx))
    {
        c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(now); c.Parameters.AddWithValue(req?.Commands ?? "");
        c.Parameters.AddWithValue((v.Victory ? "win " : "loss ") + v.DamagePct + "% " + v.Stars + "*");
        await c.ExecuteNonQueryAsync();
    }
    int version;
    await using (var c = new NpgsqlCommand("UPDATE saves SET version = version + 1, data = $2, updated = now() WHERE player_id = $1 RETURNING version", conn, tx))
    {
        c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(v.Save);
        version = (int)await c.ExecuteScalarAsync();
    }
    await tx.CommitAsync();
    return Results.Ok(new { v.Victory, v.Stars, v.DamagePct, v.Xp, v.Loot, v.Trophies, version, save = v.Save });
}).RequireRateLimiting("game");

app.Run();

/// <summary>
/// Oyuncunun kaydını kilitler. Süresi dolan savaşı (uygulama savaşta kapandı) önce komutsuz oynatıp yenilgi olarak yazar
/// (approved #147): savaş başlatıp çıkarak rakip seçmek bedava olmasın. Savaş açıkken kayıt değişmediği için kopya = kayıt.
/// </summary>
static async Task<(int version, string data, string lastBatch)?> LockedSave(NpgsqlConnection conn, NpgsqlTransaction tx, Guid me, DateTimeOffset now)
{
    (int version, string data, string lastBatch) save;
    await using (var c = new NpgsqlCommand("SELECT version, data, last_batch FROM saves WHERE player_id = $1 FOR UPDATE", conn, tx))
    {
        c.Parameters.AddWithValue(me);
        await using var r = await c.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        save = (r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
    }
    var expired = new List<(Guid id, int tl, int diff, int ts, int seed, string snap)>();
    await using (var c = new NpgsqlCommand("SELECT id, target_level, difficulty, target_seed, seed, snapshot FROM battles WHERE attacker = $1 AND finished IS NULL AND started < $2 ORDER BY started FOR UPDATE", conn, tx))
    {
        c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - GameLogic.BattleWindow);
        await using var r = await c.ExecuteReaderAsync();
        while (await r.ReadAsync()) expired.Add((r.GetGuid(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetString(5)));
    }
    foreach (var b in expired)
    {
        var v = GameLogic.Replay(b.snap, b.tl, b.diff, b.ts, b.seed, "", now, out _);
        await using (var c = new NpgsqlCommand("UPDATE battles SET finished = $2, commands = '', result = $3 WHERE id = $1", conn, tx))
        {
            c.Parameters.AddWithValue(b.id); c.Parameters.AddWithValue(now);
            c.Parameters.AddWithValue(v == null ? "expired" : "expired " + (v.Victory ? "win " : "loss ") + v.DamagePct + "% " + v.Stars + "*");
            await c.ExecuteNonQueryAsync();
        }
        if (v == null) continue;
        await using (var c = new NpgsqlCommand("UPDATE saves SET version = version + 1, data = $2, updated = now() WHERE player_id = $1 RETURNING version", conn, tx))
        {
            c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(v.Save);
            save = ((int)await c.ExecuteScalarAsync(), v.Save, save.lastBatch);
        }
    }
    return save;
}

static async Task<Guid?> OpenBattle(NpgsqlConnection conn, Guid me, DateTimeOffset now)
{
    await using var c = new NpgsqlCommand("SELECT id FROM battles WHERE attacker = $1 AND finished IS NULL AND started >= $2 LIMIT 1", conn);
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - GameLogic.BattleWindow);
    return await c.ExecuteScalarAsync() as Guid?;
}

public record GuestReq(string Name);
public record LoginReq(string PlayerId, string Secret);
public record SaveReq(int Version, string Data);
public record StartReq(int Difficulty);
public record FinishReq(string Commands);
public record ActionsReq(int Version, List<GameLogic.Act> Actions, string Id = null); // Id: istemcinin paket kimliği (tekrar gönderimde aynı)
public partial class Program { }
