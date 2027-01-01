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
builder.Services.AddSingleton<Mailer>();
builder.Services.AddSingleton<BotService>();
builder.Services.AddHostedService(s => s.GetRequiredService<BotService>()); // Bots:Count verilmemişse hiçbir şey yapmaz
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1024 * 1024); // kayıt en çok 512 KB
// hesap açma ve giriş: IP başına dakikada 10 (toplu hesap açma / deneme yanılma)
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // kod postası: IP başına saatte 20 (ücretsiz posta hakkı toplu istekle tüketilmesin; adres başına sınır ayrıca EmailAuth'ta)
    o.AddPolicy("mail", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromHours(1) }));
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
// canlıda Caddy (HTTPS) önde durur: gerçek oyuncu IP'si yalnız bu ağdan gelen başlıktan okunur (IP sınırları herkesi tek IP sanmasın)
if (app.Configuration["Proxy:Network"] is string pn)
{
    var fo = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions { ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto };
    var parts = pn.Split('/');
    fo.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(System.Net.IPAddress.Parse(parts[0]), int.Parse(parts[1])));
    app.UseForwardedHeaders(fo);
}
app.UseRateLimiter();
// mağaza sayfaları (gizlilik, koşullar, hesap silme): wwwroot. Başka siteye gömülemez, yalnız kendi betiği çalışır.
app.Use((ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "DENY"; h["Referrer-Policy"] = "no-referrer";
    h["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'";
    return next();
});
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider { Mappings = { [".apk"] = "application/vnd.android.package-archive" } } }); // .apk: ev sunucusundan telefona indirme (Server/pc)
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

// mağazaların istediği destek ve gizlilik adresi; e-posta Support:Email ayarından
app.MapGet("/", (IConfiguration cfg) =>
{
    string mail = System.Net.WebUtility.HtmlEncode(cfg["Support:Email"] ?? "");
    return Results.Content("<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Köy Savunması: Destek / Support</title><style>body{font:17px/1.7 system-ui,sans-serif;max-width:36rem;margin:0 auto;padding:1rem;color:#2b1d12;background:#fbf4e8}</style></head><body><h1>Köy Savunması</h1>"
        + (mail.Length > 0 ? "<p>Destek / Support: <a href=\"mailto:" + mail + "\">" + mail + "</a></p>" : "")
        + "<p><a href=\"/gizlilik.html\">Gizlilik / Privacy</a><br><a href=\"/kosullar.html\">Kullanım koşulları / Terms</a><br><a href=\"/hesap-sil.html\">Hesap silme / Delete account</a></p></body></html>", "text/html; charset=utf-8");
});
app.MapGet("/v1/health", () => Results.Ok(new { ok = true }));

// Oyun açık olduğu sürece istemci yoklar: oyundaki oyuncuya saldırılmaz; sürüm değiştiyse (köy saldırıya uğradı) istemci kaydı yeniden ister.
app.MapGet("/v1/ping", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    await using var c = db.Source.CreateCommand("UPDATE saves SET updated = $2 WHERE player_id = $1 RETURNING version");
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(Now(ctx));
    return Results.Ok(new { version = await c.ExecuteScalarAsync() as int? ?? 0 });
}).RequireRateLimiting("game");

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
    // misafir anahtarı ya da e-posta ile girilen cihazın anahtarı
    await using var c = db.Source.CreateCommand("SELECT COALESCE(email, '') FROM players p WHERE id = $1 AND (secret_hash = $2 OR EXISTS (SELECT 1 FROM logins l WHERE l.player_id = p.id AND l.secret_hash = $2))");
    c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(Tokens.Hash(req.Secret));
    if (await c.ExecuteScalarAsync() is not string email) return Results.Unauthorized();
    return Results.Ok(new { token = tokens.Issue(id, Now(ctx)), email });
}).RequireRateLimiting("auth");

EmailAuth.Map(app, db, tokens, Me, Now);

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
    await using var c = db.Source.CreateCommand("INSERT INTO saves(player_id, version, data, updated) VALUES ($1, 1, $2, $3) ON CONFLICT (player_id) DO NOTHING RETURNING version");
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(GameLogic.Store(g, now)); c.Parameters.AddWithValue(now);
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
    var st = GameLogic.Stats(req.Data);
    await using var c = new NpgsqlCommand(@"INSERT INTO saves(player_id, version, data, level, trophies, name, updated) VALUES ($1, 1, $3, $4, $5, $6, $7)
        ON CONFLICT (player_id) DO UPDATE SET version = saves.version + 1, data = $3, level = $4, trophies = $5, name = $6, updated = $7 WHERE saves.version = $2
        RETURNING version", conn, tx);
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(req.Version); c.Parameters.AddWithValue(req.Data);
    c.Parameters.AddWithValue(st.level); c.Parameters.AddWithValue(st.trophies); c.Parameters.AddWithValue(st.name); c.Parameters.AddWithValue(Now(ctx));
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
    int version = await WriteSave(conn, tx, me, next, now, req.Id);
    await tx.CommitAsync();
    return Results.Ok(new { version, data = next });
}).RequireRateLimiting("game");

// ---------- Savaş ----------
// Mode: boş = üretilen köy, "pvp" = kupaca yakın gerçek oyuncu, "revenge" = BattleId savunmasında saldıran oyuncu (24 saat içinde bir kez, +%50 yağma).
app.MapPost("/v1/battle/start", async (StartReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    if (req == null || req.Difficulty < 0 || req.Difficulty > 2) return Results.BadRequest(new { error = "Zorluk 0-2" });
    if (req.Mode is not (null or "" or "pvp" or "revenge" or "again" or "scout")) return Results.BadRequest(new { error = "Bilinmeyen savaş türü" });
    // canlıda saldırılacak köyü yalnız keşif seçer (karar #188); doğrudan üretilmiş köy ve serbest rakip yalnız geliştirme testleri için
    if (!app.Environment.IsDevelopment() && req.Mode is null or "" or "pvp") return Results.BadRequest(new { error = "Önce köy seç" });
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    if (save == null) return Results.BadRequest(new { error = "Önce kayıt yükle" });
    if (await OpenBattle(conn, me, now) != null) return Results.Conflict(new { error = "Süren savaş var" });
    var g = GameLogic.LoadAt(save.Value.data, now);
    if (g == null) return Results.BadRequest(new { error = "Kayıt bozuk" });
    if (g.ReadySoldiers <= 0) return Results.BadRequest(new { error = "Saldırmak için asker eğit" });
    (Guid id, TargetInfo t)? rival = null; int extra = 0;
    int targetLevel = g.Level, difficulty = req.Difficulty, targetSeed = RandomNumberGenerator.GetInt32(int.MaxValue), seed = RandomNumberGenerator.GetInt32(int.MaxValue);
    if (req.Mode == "again") // az farkla kaybedilen köye yeniden: yalnızca son savaş, yenilgi, yapay hedef, 30 dk içinde
    {
        await using var c = new NpgsqlCommand("SELECT target_level, difficulty, target_seed, result, defender IS NULL FROM battles WHERE attacker = $1 AND finished > $2 ORDER BY finished DESC LIMIT 1", conn, tx);
        c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - TimeSpan.FromMinutes(30));
        await using var r = await c.ExecuteReaderAsync();
        if (!await r.ReadAsync() || !r.GetString(3).StartsWith("loss") || !r.GetBoolean(4)) return Results.BadRequest(new { error = "Tekrar saldırılacak köy yok" });
        targetLevel = r.GetInt32(0); difficulty = r.GetInt32(1); targetSeed = r.GetInt32(2);
    }
    else if (req.Mode == "scout") // keşifte gösterilen köy (karar #188): istemci rakibi kendisi seçemez
    {
        await using var c = new NpgsqlCommand("DELETE FROM scouts WHERE player_id = $1 RETURNING rival, target_level, target_seed", conn, tx);
        c.Parameters.AddWithValue(me);
        Guid? who = null; bool found;
        await using (var r = await c.ExecuteReaderAsync())
            if (found = await r.ReadAsync()) { who = r.IsDBNull(0) ? null : r.GetGuid(0); targetLevel = r.GetInt32(1); targetSeed = r.GetInt32(2); difficulty = 1; }
        if (!found) return Results.BadRequest(new { error = "Önce köy seç" });
        if (who != null && (rival = await FindRival(conn, tx, me, g, who, now, scout: true)) == null)
        {   // köy bu arada kalkan aldı ya da oyuna girdi: teklif silinir, sıradaki köy ücretsiz
            await tx.CommitAsync();
            return Results.Conflict(new { error = "Bu köy artık saldırıya açık değil, yeni köy gösteriliyor" });
        }
    }
    else if (!string.IsNullOrEmpty(req.Mode))
    {
        Guid? who = null;
        if (req.Mode == "revenge")
        {
            await using var c = new NpgsqlCommand("UPDATE battles SET avenged = true WHERE id = $1 AND defender = $2 AND finished > $3 AND NOT avenged RETURNING attacker", conn, tx);
            c.Parameters.AddWithValue(req.BattleId ?? Guid.Empty); c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - TimeSpan.FromHours(24));
            who = await c.ExecuteScalarAsync() as Guid?;
            if (who == null) return Results.BadRequest(new { error = "İntikam hakkı yok" });
            extra = SpecialBattles.RevengeLootPct;
        }
        rival = await FindRival(conn, tx, me, g, who, now);
        if (rival == null) return Results.NotFound(new { error = who != null ? "Rakip şu an oyunda, biraz sonra dene" : "Uygun gerçek rakip bulunamadı" }); // işlem geri alınır: intikam hakkı yanmaz
    }
    var id = Guid.NewGuid();
    string target = rival == null ? null : BattleCode.WriteTarget(rival.Value.t);
    await using (var c = new NpgsqlCommand("INSERT INTO battles(id, attacker, target_level, difficulty, target_seed, seed, snapshot, started, defender, target, extra_loot) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", conn, tx))
    {
        c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(targetLevel); c.Parameters.AddWithValue(difficulty);
        c.Parameters.AddWithValue(targetSeed); c.Parameters.AddWithValue(seed); c.Parameters.AddWithValue(GameLogic.Store(g, now)); c.Parameters.AddWithValue(now);
        c.Parameters.AddWithValue((object)rival?.id ?? DBNull.Value); c.Parameters.AddWithValue((object)target ?? DBNull.Value); c.Parameters.AddWithValue(extra);
        await c.ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
    return Results.Ok(new { battleId = id, targetLevel, difficulty, targetSeed, seed, target, name = rival?.t.PlayerName, extraLoot = extra });
}).RequireRateLimiting("game");

// Keşif (karar #188): saldırıdan önce tek köy gösterilir. İlk köy ücretsiz; next = altın öde, başka köy. Gerçek oyuncu yoksa (yalnız o zaman) üretilmiş köy.
// Teklif sunucuda tutulur: pencereyi kapatıp açmak bedava yeni köy vermez, istemci rakip seçemez.
app.MapPost("/v1/scout", async (ScoutReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    if (save == null) return Results.BadRequest(new { error = "Önce kayıt yükle" });
    var g = GameLogic.LoadAt(save.Value.data, now);
    if (g == null) return Results.BadRequest(new { error = "Kayıt bozuk" });
    Guid? old = null; bool had; int level = g.Level, seed = RandomNumberGenerator.GetInt32(int.MaxValue);
    await using (var c = new NpgsqlCommand("SELECT rival, target_level, target_seed FROM scouts WHERE player_id = $1", conn, tx))
    {
        c.Parameters.AddWithValue(me);
        await using var r = await c.ExecuteReaderAsync();
        if (had = await r.ReadAsync()) { old = r.IsDBNull(0) ? null : r.GetGuid(0); if (old == null) { level = r.GetInt32(1); seed = r.GetInt32(2); } }
    }
    bool next = had && req?.Next == true;
    int version = save.Value.version; string data = null;
    if (next)
    {
        if (!g.PayScout(out var err)) return Results.BadRequest(new { error = err });
        data = GameLogic.Store(g, now); version = await WriteSave(conn, tx, me, data, now);
        level = g.Level; seed = RandomNumberGenerator.GetInt32(int.MaxValue);
    }
    (Guid id, TargetInfo t)? rival = null;
    if (had && !next && old != null) rival = await FindRival(conn, tx, me, g, old, now, scout: true); // aynı köy hâlâ açıksa o
    if (rival == null && (next || !had || old != null)) rival = await FindRival(conn, tx, me, g, null, now, scout: true, except: old);
    await using (var c = new NpgsqlCommand(@"INSERT INTO scouts(player_id, rival, target_level, target_seed, made) VALUES ($1,$2,$3,$4,$5)
        ON CONFLICT (player_id) DO UPDATE SET rival = $2, target_level = $3, target_seed = $4, made = $5", conn, tx))
    {
        c.Parameters.AddWithValue(me); c.Parameters.Add(new NpgsqlParameter { Value = (object)rival?.id ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid });
        c.Parameters.AddWithValue(level); c.Parameters.AddWithValue(seed); c.Parameters.AddWithValue(now);
        await c.ExecuteNonQueryAsync();
    }
    bool bot = rival != null && await IsBot(conn, tx, rival.Value.id);
    await tx.CommitAsync();
    return Results.Ok(new { target = rival == null ? null : BattleCode.WriteTarget(rival.Value.t), name = rival?.t.PlayerName, bot, targetLevel = level, targetSeed = seed, difficulty = 1, fee = g.ScoutFee, version, save = data });
}).RequireRateLimiting("game");

app.MapPost("/v1/battle/{id:guid}/finish", async (Guid id, FinishReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    GameLogic.Battle b;
    await using (var c = new NpgsqlCommand(BattleSelect + " WHERE id = $1 AND attacker = $2 AND finished IS NULL FOR UPDATE", conn, tx))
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
        b = ReadBattle(r);
    }
    if (now - b.Started > GameLogic.BattleWindow) return Results.BadRequest(new { error = "Savaş süresi doldu" });
    var v = GameLogic.Replay(b, req?.Commands ?? "", now, out string err);
    if (v == null) return Results.BadRequest(new { error = err });
    await using (var c = new NpgsqlCommand("UPDATE battles SET finished = $2, commands = $3, result = $4 WHERE id = $1", conn, tx))
    {
        c.Parameters.AddWithValue(id); c.Parameters.AddWithValue(now); c.Parameters.AddWithValue(req?.Commands ?? "");
        c.Parameters.AddWithValue(ResultText(v));
        await c.ExecuteNonQueryAsync();
    }
    int version = await WriteSave(conn, tx, me, v.Save, now);
    if (b.Defender is Guid foe && v.DamagePct > 0) await HitDefender(conn, tx, foe, v, GameLogic.Stats(v.Save).name, now);
    await tx.CommitAsync();
    return Results.Ok(new { v.Victory, v.Stars, v.DamagePct, v.Xp, v.Loot, v.Trophies, version, save = v.Save });
}).RequireRateLimiting("game");

// ---------- Savunma kaydı, sıralama, davet (approved #172) ----------
app.MapGet("/v1/raids", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    await using var c = db.Source.CreateCommand(@"SELECT b.id, s.name, s.level, b.result, b.finished, b.avenged, p.bot_next IS NOT NULL FROM battles b JOIN saves s ON s.player_id = b.attacker JOIN players p ON p.id = b.attacker
        WHERE b.defender = $1 AND b.finished IS NOT NULL AND b.result NOT LIKE 'expired%' ORDER BY b.finished DESC LIMIT 10");
    c.Parameters.AddWithValue(me);
    var list = new List<object>();
    await using var r = await c.ExecuteReaderAsync();
    while (await r.ReadAsync())
    {
        var at = r.GetFieldValue<DateTimeOffset>(4);
        list.Add(new { id = r.GetGuid(0), name = r.IsDBNull(1) ? "?" : r.GetString(1), level = r.GetInt32(2), result = r.GetString(3), bot = r.GetBoolean(6), at = at.ToUnixTimeSeconds(), revenge = !r.GetBoolean(5) && Now(ctx) - at < TimeSpan.FromHours(24) });
    }
    return Results.Ok(new { raids = list });
}).RequireRateLimiting("game");

app.MapGet("/v1/top", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var list = new List<object>(); long rank = 0;
    await using (var c = db.Source.CreateCommand("SELECT s.name, level, trophies, player_id = $1, p.bot_next IS NOT NULL FROM saves s JOIN players p ON p.id = s.player_id WHERE s.name IS NOT NULL ORDER BY trophies DESC, level DESC, player_id LIMIT 150"))
    {
        c.Parameters.AddWithValue(me);
        await using var r = await c.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new { name = r.GetString(0), level = r.GetInt32(1), trophies = r.GetInt32(2), me = r.GetBoolean(3), bot = r.GetBoolean(4) });
    }
    await using (var c = db.Source.CreateCommand("SELECT 1 + count(*) FROM saves o, saves m WHERE m.player_id = $1 AND o.name IS NOT NULL AND o.trophies > m.trophies"))
    {
        c.Parameters.AddWithValue(me);
        rank = (long)(await c.ExecuteScalarAsync() ?? 0L);
    }
    return Results.Ok(new { top = list, rank });
}).RequireRateLimiting("game");

app.MapGet("/v1/invite", async (HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    // karışan harfler yok (0/O, 1/I); çakışırsa benzersizlik kısıtı hata verir, istemci yeniden ister
    const string abc = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    await using var c = db.Source.CreateCommand("UPDATE players SET invite_code = COALESCE(invite_code, $2) WHERE id = $1 RETURNING invite_code, (SELECT count(*) FROM players p WHERE p.invited_by = $1)");
    c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(RandomNumberGenerator.GetString(abc, 8));
    await using var r = await c.ExecuteReaderAsync();
    if (!await r.ReadAsync()) return Results.Unauthorized();
    return Results.Ok(new { code = r.GetString(0), count = r.GetInt64(1) });
}).RequireRateLimiting("game");

// Davet kodu: hesap başına bir kez, Sv3'ten sonra; davet eden en çok 10 ödül alır. Ödül parşömen (elmas değil).
app.MapPost("/v1/invite", async (InviteReq req, HttpContext ctx) =>
{
    if (Me(ctx) is not Guid me) return Results.Unauthorized();
    var now = Now(ctx);
    await using var conn = await db.Source.OpenConnectionAsync();
    await using var tx = await conn.BeginTransactionAsync();
    var save = await LockedSave(conn, tx, me, now);
    if (save == null) return Results.BadRequest(new { error = "Önce yeni oyun aç" });
    if (await OpenBattle(conn, me, now) != null) return Results.Conflict(new { error = "Süren savaş var" });
    if (GameLogic.Stats(save.Value.data).level < 3) return Results.BadRequest(new { error = "Davet kodu Sv 3'te kullanılır" });
    Guid? host;
    await using (var c = new NpgsqlCommand("SELECT id FROM players WHERE invite_code = $1", conn, tx))
    {
        c.Parameters.AddWithValue((req?.Code ?? "").Trim().ToUpperInvariant());
        host = await c.ExecuteScalarAsync() as Guid?;
    }
    if (host == null || host == me) return Results.BadRequest(new { error = "Davet kodu geçersiz" });
    await using (var c = new NpgsqlCommand("UPDATE players SET invited_by = $2 WHERE id = $1 AND invited_by IS NULL", conn, tx))
    {
        c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(host.Value);
        if (await c.ExecuteNonQueryAsync() == 0) return Results.BadRequest(new { error = "Davet kodunu zaten kullandın" });
    }
    long used;
    await using (var c = new NpgsqlCommand("SELECT count(*) FROM players WHERE invited_by = $1", conn, tx)) { c.Parameters.AddWithValue(host.Value); used = (long)await c.ExecuteScalarAsync(); }
    var mine = await Gift(conn, tx, me, now);
    if (used <= 10) await Gift(conn, tx, host.Value, now);
    await tx.CommitAsync();
    return Results.Ok(new { version = mine.version, data = mine.data });
}).RequireRateLimiting("auth");

app.Run();

public record GuestReq(string Name);
public record LoginReq(string PlayerId, string Secret);
public record SaveReq(int Version, string Data);
public record ScoutReq(bool Next = false);
public record StartReq(int Difficulty, string Mode = null, Guid? BattleId = null);
public record InviteReq(string Code);
public record FinishReq(string Commands);
public record ActionsReq(int Version, List<GameLogic.Act> Actions, string Id = null); // Id: istemcinin paket kimliği (tekrar gönderimde aynı)
public partial class Program
{
    const string BattleSelect = "SELECT id, target_level, difficulty, target_seed, seed, snapshot, started, defender, target, extra_loot FROM battles";

    /// <summary>
    /// Oyuncunun kaydını kilitler. Süresi dolan savaşı (uygulama savaşta kapandı) önce komutsuz oynatıp yenilgi olarak yazar
    /// (approved #147): savaş başlatıp çıkarak rakip seçmek bedava olmasın. Savaş açıkken kayıt değişmediği için kopya = kayıt.
    /// </summary>
    internal static async Task<(int version, string data, string lastBatch)?> LockedSave(NpgsqlConnection conn, NpgsqlTransaction tx, Guid me, DateTimeOffset now)
    {
        (int version, string data, string lastBatch) save;
        await using (var c = new NpgsqlCommand("SELECT version, data, last_batch FROM saves WHERE player_id = $1 FOR UPDATE", conn, tx))
        {
            c.Parameters.AddWithValue(me);
            await using var r = await c.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            save = (r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
        }
        var expired = new List<GameLogic.Battle>();
        await using (var c = new NpgsqlCommand(BattleSelect + " WHERE attacker = $1 AND finished IS NULL AND started < $2 ORDER BY started FOR UPDATE", conn, tx))
        {
            c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - GameLogic.BattleWindow);
            await using var r = await c.ExecuteReaderAsync();
            while (await r.ReadAsync()) expired.Add(ReadBattle(r));
        }
        foreach (var b in expired)
        {
            var v = GameLogic.Replay(b, "", now, out _);
            await using (var c = new NpgsqlCommand("UPDATE battles SET finished = $2, commands = '', result = $3 WHERE id = $1", conn, tx))
            {
                c.Parameters.AddWithValue(b.Id); c.Parameters.AddWithValue(now);
                c.Parameters.AddWithValue(v == null ? "expired" : "expired " + ResultText(v));
                await c.ExecuteNonQueryAsync();
            }
            if (v == null) continue;
            save = (await WriteSave(conn, tx, me, v.Save, now, save.lastBatch), v.Save, save.lastBatch);
        }
        return save;
    }

    /// <summary>Kaydı yazar; sıralama ve eşleştirme sütunları (seviye, kupa, ad) aynı anda güncellenir.</summary>
    internal static async Task<int> WriteSave(NpgsqlConnection conn, NpgsqlTransaction tx, Guid who, string data, DateTimeOffset now, string batch = null)
    {
        var st = GameLogic.Stats(data);
        await using var c = new NpgsqlCommand("UPDATE saves SET version = version + 1, data = $2, last_batch = $3, level = $4, trophies = $5, name = $6, updated = $7 WHERE player_id = $1 RETURNING version", conn, tx);
        c.Parameters.AddWithValue(who); c.Parameters.AddWithValue(data); c.Parameters.AddWithValue((object)batch ?? DBNull.Value);
        c.Parameters.AddWithValue(st.level); c.Parameters.AddWithValue(st.trophies); c.Parameters.AddWithValue(st.name); c.Parameters.AddWithValue(now);
        return (int)await c.ExecuteScalarAsync();
    }

    internal static GameLogic.Battle ReadBattle(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetString(5), r.GetFieldValue<DateTimeOffset>(6),
        r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetString(8), r.GetInt32(9));

    /// <summary>Saldırılabilecek gerçek oyuncu: oyunda değil (10 dk işlem yok), savaşta değil, korumasız, köyü geçerli. who doluysa yalnızca o (koruma ve seviye aranmaz).</summary>
    internal static async Task<(Guid, TargetInfo)?> FindRival(NpgsqlConnection conn, NpgsqlTransaction tx, Guid me, GameState g, Guid? who, DateTimeOffset now, bool scout = false, Guid? except = null)
    {
        foreach (int span in who != null ? new[] { 3 } : new[] { 3, 6, 1000 }) // az oyuncu varken arama seviye seviye genişler
            if (await FindRivalIn(conn, tx, me, g, who, now, scout, except, span) is { } f) return f;
        return null;
    }
    internal static async Task<(Guid, TargetInfo)?> FindRivalIn(NpgsqlConnection conn, NpgsqlTransaction tx, Guid me, GameState g, Guid? who, DateTimeOffset now, bool scout, Guid? except, int span)
    {
        var found = new List<(Guid id, string data, string name)>();
        await using (var c = new NpgsqlCommand(@"SELECT s.player_id, s.data, s.name FROM saves s WHERE s.player_id <> $1 AND s.name IS NOT NULL AND s.updated < $2
            AND (s.player_id = $3 OR ($3 IS NULL AND s.level BETWEEN $4 AND $5)) AND ($3 IS NOT NULL AND NOT $9 OR s.shield_until IS NULL OR s.shield_until < $6)
            AND s.player_id IS DISTINCT FROM $10
            AND NOT EXISTS (SELECT 1 FROM battles b WHERE b.finished IS NULL AND b.started >= $7 AND (b.attacker = s.player_id OR b.defender = s.player_id))
            ORDER BY abs(s.trophies - $8) LIMIT 10 FOR UPDATE OF s SKIP LOCKED", conn, tx)) // aynı köyü aynı anda seçen ikinci işlem onu atlar (çift saldırı/çift yağma olmaz)
        {
            c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - TimeSpan.FromMinutes(10));
            c.Parameters.Add(new NpgsqlParameter { Value = (object)who ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid });
            c.Parameters.AddWithValue(Math.Max(3, g.Level - span)); c.Parameters.AddWithValue(g.Level + span); c.Parameters.AddWithValue(now); c.Parameters.AddWithValue(now - GameLogic.BattleWindow); c.Parameters.AddWithValue(g.Trophies);
            c.Parameters.AddWithValue(scout); c.Parameters.Add(new NpgsqlParameter { Value = (object)except ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid });
            await using var r = await c.ExecuteReaderAsync();
            while (await r.ReadAsync()) found.Add((r.GetGuid(0), r.GetString(1), r.GetString(2)));
        }
        while (found.Count > 0)
        {
            int i = RandomNumberGenerator.GetInt32(found.Count); var f = found[i]; found.RemoveAt(i);
            await using (var b = new NpgsqlCommand("SELECT 1 FROM battles WHERE finished IS NULL AND started >= $2 AND (attacker = $1 OR defender = $1)", conn, tx))
            {   // kilit alınmadan hemen önce bitmiş bir işlemin başlattığı savaşı sorgunun anlık görüntüsü görmemiş olabilir
                b.Parameters.AddWithValue(f.id); b.Parameters.AddWithValue(now - GameLogic.BattleWindow);
                if (await b.ExecuteScalarAsync() != null) continue;
            }
            var foe = GameLogic.LoadAt(f.data, now);
            if (foe == null || foe.Towers.Count == 0 || !foe.VillageValid(out _)) continue;
            return (f.id, new TargetInfo { Name = f.name, PlayerName = f.name, Level = foe.Level, Trophies = foe.Trophies, Difficulty = 1, Defense = foe.MakeDefense(), Pool = foe.PvpPool() });
        }
        return null;
    }

    /// <summary>Sonuç savunmacının kaydına: aşınma, kaynak kaybı, kupa, 3 saat koruma.</summary>
    // shortcut: iki kayıt sabit sırayla kilitlenmiyor; süren savaşı olan oyuncu hedef seçilmediği için karşılıklı kilitlenme ancak aynı anda başlatılan iki savaşta olur (biri hata alır)
    internal static async Task HitDefender(NpgsqlConnection conn, NpgsqlTransaction tx, Guid foe, GameLogic.Verdict v, string attacker, DateTimeOffset now)
    {
        var save = await LockedSave(conn, tx, foe, now);
        var g = save == null ? null : GameLogic.LoadAt(save.Value.data, now);
        if (g == null) return; // hesap silinmiş
        g.SufferAttack(v.Result, GameLogic.DayIndex(now), attacker);
        await WriteSave(conn, tx, foe, GameLogic.Store(g, now), now, save.Value.lastBatch);
        await using var c = new NpgsqlCommand("UPDATE saves SET shield_until = $2, updated = $3 WHERE player_id = $1", conn, tx); // updated eski kalır: saldırıya uğramak "oyunda" saydırmaz
        c.Parameters.AddWithValue(foe); c.Parameters.AddWithValue(now + TimeSpan.FromHours(GameState.ShieldHours)); c.Parameters.AddWithValue(now - TimeSpan.FromMinutes(11));
        await c.ExecuteNonQueryAsync();
    }

    /// <summary>Davet ödülü: 1 saatlik yapı ve eğitim parşömeni.</summary>
    internal static async Task<(int version, string data)> Gift(NpgsqlConnection conn, NpgsqlTransaction tx, Guid who, DateTimeOffset now)
    {
        var save = await LockedSave(conn, tx, who, now);
        var g = save == null ? null : GameLogic.LoadAt(save.Value.data, now);
        if (g == null || await OpenBattle(conn, who, now) != null) return (save?.version ?? 0, save?.data);
        g.Shop.Grant(new WheelPrize { Kind = WheelKind.Speed, Value = 4 }); g.Shop.Grant(new WheelPrize { Kind = WheelKind.TrainSpeed, Value = 4 });
        string data = GameLogic.Store(g, now);
        return (await WriteSave(conn, tx, who, data, now, save.Value.lastBatch), data);
    }

    internal static async Task<Guid?> OpenBattle(NpgsqlConnection conn, Guid me, DateTimeOffset now)
    {
        await using var c = new NpgsqlCommand("SELECT id FROM battles WHERE attacker = $1 AND finished IS NULL AND started >= $2 LIMIT 1", conn);
        c.Parameters.AddWithValue(me); c.Parameters.AddWithValue(now - GameLogic.BattleWindow);
        return await c.ExecuteScalarAsync() as Guid?;
    }

    /// <summary>Bot hesabı mı (approved #196): istemci "BOT" diye gösterir, gerçek oyuncu sanılmaz.</summary>
    internal static async Task<bool> IsBot(NpgsqlConnection conn, NpgsqlTransaction tx, Guid who)
    {
        await using var c = new NpgsqlCommand("SELECT 1 FROM players WHERE id = $1 AND bot_next IS NOT NULL", conn, tx);
        c.Parameters.AddWithValue(who);
        return await c.ExecuteScalarAsync() != null;
    }

    internal static string ResultText(GameLogic.Verdict v) => (v.Victory ? "win " : "loss ") + v.DamagePct + "% " + v.Stars + "*";
}
