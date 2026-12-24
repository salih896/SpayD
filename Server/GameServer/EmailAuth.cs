using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Npgsql;

namespace GameServer;

/// <summary>Giriş kodunu gönderir (Brevo HTTPS arayüzü: DigitalOcean posta kapılarını kapatır). Testler Send'i değiştirir.</summary>
public class Mailer
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly string key, from; private readonly bool dev; private readonly ILogger log;
    public Mailer(IConfiguration c, IHostEnvironment env, ILogger<Mailer> log) { key = c["Mail:Key"]; from = c["Mail:From"]; dev = env.IsDevelopment(); this.log = log; }

    public virtual bool Ready => dev || !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(from);

    public virtual async Task<bool> Send(string to, string subject, string body)
    {
        if (string.IsNullOrEmpty(key)) { log.LogInformation("Geliştirme: posta gönderilmedi. {Body}", body); return dev; }
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        { Content = JsonContent.Create(new { sender = new { name = "Köy Savunması", email = from }, to = new[] { new { email = to } }, subject, textContent = body }) };
        req.Headers.Add("api-key", key);
        try
        {
            using var r = await Http.SendAsync(req);
            if (!r.IsSuccessStatusCode) log.LogWarning("Posta hizmeti {Code} döndü", (int)r.StatusCode); // adres günlüğe yazılmaz
            return r.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { log.LogWarning("Posta hizmetine ulaşılamadı: {Error}", e.GetType().Name); return false; }
    }
}

/// <summary>
/// E-posta ile giriş (approved #195): parola yok, 6 haneli tek kullanımlık kod. Kod 10 dk geçerli, 5 deneme; adres başına dakikada 1, saatte 5 posta.
/// Yanıt, adresin kayıtlı olup olmadığını kod doğrulanmadan söylemez.
/// </summary>
public static class EmailAuth
{
    private static readonly Regex Rule = new(@"^[^\s@<>,;:""\\()\[\]]+@[^\s@<>,;:""\\()\[\]]+\.[^\s@<>,;:""\\()\[\]]{2,}$");
    private static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(10);

    private static string Clean(string email)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        return email.Length <= 254 && Rule.IsMatch(email) ? email : null;
    }

    public static void Map(WebApplication app, Db db, Tokens tokens, Func<HttpContext, Guid?> me, Func<HttpContext, DateTimeOffset> now)
    {
        app.MapPost("/v1/auth/email/start", async (EmailReq req, HttpContext ctx, Mailer mail) =>
        {
            if (Clean(req?.Email) is not string email) return Results.BadRequest(new { error = "E-posta adresi geçersiz" });
            if (!mail.Ready) return Results.Json(new { error = "E-posta ile giriş henüz açık değil" }, statusCode: 503);
            var t = now(ctx);
            string code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
            await using (var old = db.Source.CreateCommand("DELETE FROM email_codes WHERE sent < $1")) // doğrulanmamış adres bir günden fazla tutulmaz
            { old.Parameters.AddWithValue(t - TimeSpan.FromDays(1)); await old.ExecuteNonQueryAsync(); }
            await using (var c = db.Source.CreateCommand(@"INSERT INTO email_codes(email, code_hash, expires, sent, hour, sends) VALUES ($1, $2, $3, $4, $4, 1)
                ON CONFLICT (email) DO UPDATE SET code_hash = $2, expires = $3, attempts = 0, sent = $4,
                  sends = CASE WHEN email_codes.hour < $6 THEN 1 ELSE email_codes.sends + 1 END, hour = CASE WHEN email_codes.hour < $6 THEN $4 ELSE email_codes.hour END
                WHERE email_codes.sent <= $5 AND (email_codes.hour < $6 OR email_codes.sends < 5) RETURNING sends"))
            {
                c.Parameters.AddWithValue(email); c.Parameters.AddWithValue(tokens.CodeHash(email, code)); c.Parameters.AddWithValue(t + CodeLife);
                c.Parameters.AddWithValue(t); c.Parameters.AddWithValue(t - TimeSpan.FromMinutes(1)); c.Parameters.AddWithValue(t - TimeSpan.FromHours(1));
                if (await c.ExecuteScalarAsync() == null) return Results.Json(new { error = "Çok sık denendi, biraz sonra dene" }, statusCode: 429);
            }
            var (subject, body) = MailTexts.For(req.Lang);
            if (!await mail.Send(email, subject, body.Replace("{0}", code))) return Results.Json(new { error = "E-posta gönderilemedi, biraz sonra dene" }, statusCode: 502);
            return Results.Ok(new { sent = true });
        }).RequireRateLimiting("mail");

        // Oturum açıksa (misafir) adres o köye bağlanır; adres başka köye bağlıysa o köyün girişi döner. OnlyExisting: silme sayfası yeni hesap açmaz.
        app.MapPost("/v1/auth/email/verify", async (VerifyReq req, HttpContext ctx) =>
        {
            if (Clean(req?.Email) is not string email) return Results.BadRequest(new { error = "E-posta adresi geçersiz" });
            var t = now(ctx);
            if (ctx.Request.Headers.ContainsKey("Authorization") && me(ctx) == null) return Results.Unauthorized(); // oturumu dolan misafir tanınmayıp boş köye bağlanmasın; kod harcanmaz
            string code = (req.Code ?? "").Trim();
            byte[] want;
            await using (var c = db.Source.CreateCommand("UPDATE email_codes SET attempts = attempts + 1 WHERE email = $1 AND expires > $2 AND attempts < 5 RETURNING code_hash"))
            { c.Parameters.AddWithValue(email); c.Parameters.AddWithValue(t); want = await c.ExecuteScalarAsync() as byte[]; }
            if (want == null || !CryptographicOperations.FixedTimeEquals(want, tokens.CodeHash(email, code))) return Results.BadRequest(new { error = "Kod yanlış ya da süresi doldu" });

            await using var conn = await db.Source.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await using (var c = new NpgsqlCommand("DELETE FROM email_codes WHERE email = $1 AND code_hash = $2", conn, tx)) // tek kullanımlık
            { c.Parameters.AddWithValue(email); c.Parameters.AddWithValue(want); if (await c.ExecuteNonQueryAsync() == 0) return Results.BadRequest(new { error = "Kod yanlış ya da süresi doldu" }); }
            Guid? who = null; bool linked = false;
            await using (var c = new NpgsqlCommand("SELECT id FROM players WHERE email = $1", conn, tx)) { c.Parameters.AddWithValue(email); who = await c.ExecuteScalarAsync() as Guid?; }
            try
            {
                if (who == null && req.OnlyExisting) { await tx.CommitAsync(); return Results.NotFound(new { error = "Bu e-postayla kayıtlı köy yok" }); }
                if (who == null && me(ctx) is Guid guest)
                {
                    await using var c = new NpgsqlCommand("UPDATE players SET email = $2 WHERE id = $1 AND email IS NULL", conn, tx);
                    c.Parameters.AddWithValue(guest); c.Parameters.AddWithValue(email);
                    if (await c.ExecuteNonQueryAsync() == 0) return Results.Conflict(new { error = "Bu köy zaten başka bir e-postaya bağlı" });
                    who = guest; linked = true;
                }
                if (who == null)
                {
                    who = Guid.NewGuid();
                    await using var c = new NpgsqlCommand("INSERT INTO players(id, secret_hash, name, email) VALUES ($1, $2, 'Oyuncu', $3)", conn, tx);
                    c.Parameters.AddWithValue(who.Value); c.Parameters.AddWithValue(Tokens.Hash(Tokens.NewSecret())); c.Parameters.AddWithValue(email);
                    await c.ExecuteNonQueryAsync();
                }
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation) { return Results.Conflict(new { error = "Kod yanlış ya da süresi doldu" }); }
            string secret = Tokens.NewSecret(); // bu cihazın anahtarı; diğer cihazların girişi bozulmaz (en çok 10 cihaz)
            await using (var c = new NpgsqlCommand("INSERT INTO logins(secret_hash, player_id, made) VALUES ($1, $2, $3)", conn, tx))
            { c.Parameters.AddWithValue(Tokens.Hash(secret)); c.Parameters.AddWithValue(who.Value); c.Parameters.AddWithValue(t); await c.ExecuteNonQueryAsync(); }
            await using (var c = new NpgsqlCommand("DELETE FROM logins WHERE player_id = $1 AND secret_hash NOT IN (SELECT secret_hash FROM logins WHERE player_id = $1 ORDER BY made DESC LIMIT 10)", conn, tx))
            { c.Parameters.AddWithValue(who.Value); await c.ExecuteNonQueryAsync(); }
            string name = null; int level = 0;
            await using (var c = new NpgsqlCommand("SELECT name, level FROM saves WHERE player_id = $1", conn, tx))
            {
                c.Parameters.AddWithValue(who.Value);
                await using var r = await c.ExecuteReaderAsync();
                if (await r.ReadAsync()) { name = r.IsDBNull(0) ? null : r.GetString(0); level = r.GetInt32(1); }
            }
            await tx.CommitAsync();
            return Results.Ok(new { playerId = who, secret, token = tokens.Issue(who.Value, t), email, linked, name, level });
        }).RequireRateLimiting("auth");
    }
}

/// <summary>Kod postasının metni, oyunun 10 dilinde.</summary>
public static class MailTexts
{
    private static readonly Dictionary<string, (string, string)> All = new()
    {
        ["tr"] = ("Köy Savunması giriş kodun", "Giriş kodun: {0}\n\nKod 10 dakika geçerli. Bu isteği sen yapmadıysan bu e-postayı yok say; kodu kimseyle paylaşma."),
        ["en"] = ("Your Köy Savunması sign-in code", "Your sign-in code: {0}\n\nThe code is valid for 10 minutes. If you did not request it, ignore this email. Never share the code."),
        ["de"] = ("Dein Köy-Savunması-Anmeldecode", "Dein Anmeldecode: {0}\n\nDer Code gilt 10 Minuten. Falls du ihn nicht angefordert hast, ignoriere diese E-Mail. Gib den Code nie weiter."),
        ["fr"] = ("Ton code de connexion Köy Savunması", "Ton code de connexion : {0}\n\nLe code est valable 10 minutes. Si tu ne l'as pas demandé, ignore cet e-mail. Ne partage jamais ce code."),
        ["es"] = ("Tu código de acceso a Köy Savunması", "Tu código de acceso: {0}\n\nEl código es válido durante 10 minutos. Si no lo pediste, ignora este correo. No compartas el código."),
        ["ru"] = ("Код входа в Köy Savunması", "Твой код входа: {0}\n\nКод действует 10 минут. Если ты его не запрашивал, просто проигнорируй письмо. Никому не сообщай код."),
        ["uk"] = ("Код входу в Köy Savunması", "Твій код входу: {0}\n\nКод діє 10 хвилин. Якщо ти його не запитував, просто проігноруй лист. Нікому не повідомляй код."),
        ["ar"] = ("رمز الدخول إلى Köy Savunması", "رمز الدخول: {0}\n\nالرمز صالح لمدة 10 دقائق. إذا لم تطلبه فتجاهل هذه الرسالة. لا تشارك الرمز مع أحد."),
        ["ja"] = ("Köy Savunması ログインコード", "ログインコード: {0}\n\nコードの有効期限は10分です。心当たりがない場合はこのメールを無視してください。コードは誰にも教えないでください。"),
        ["zh"] = ("Köy Savunması 登录验证码", "你的登录验证码：{0}\n\n验证码 10 分钟内有效。如果不是你本人操作，请忽略此邮件。请勿将验证码告诉任何人。"),
    };
    public static (string subject, string body) For(string lang) => All.TryGetValue(lang ?? "", out var t) ? t : All["en"];
}

public record EmailReq(string Email, string Lang = null);
public record VerifyReq(string Email, string Code, bool OnlyExisting = false);
