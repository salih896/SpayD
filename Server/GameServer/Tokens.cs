using System.Security.Cryptography;
using System.Text;

namespace GameServer;

/// <summary>Durumsuz oturum anahtarı: "oyuncuId.bitiş.imza" (HMAC-SHA256). Sunucu anahtarı yapılandırmadan gelir.</summary>
public sealed class Tokens
{
    private readonly byte[] key;
    public static readonly TimeSpan Life = TimeSpan.FromHours(24);

    public Tokens(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length < 32) throw new InvalidOperationException("Auth:Key en az 32 karakter olmalı");
        this.key = Encoding.UTF8.GetBytes(key);
    }

    public string Issue(Guid player, DateTimeOffset now)
    {
        string body = player.ToString("N") + "." + (now + Life).ToUnixTimeSeconds();
        return body + "." + Sign(body);
    }

    public Guid? Verify(string token, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var p = token.Split('.');
        if (p.Length != 3 || !Guid.TryParseExact(p[0], "N", out var id) || !long.TryParse(p[1], out long exp)) return null;
        var want = Encoding.ASCII.GetBytes(Sign(p[0] + "." + p[1]));
        if (!CryptographicOperations.FixedTimeEquals(want, Encoding.ASCII.GetBytes(p[2]))) return null;
        return now.ToUnixTimeSeconds() < exp ? id : null;
    }

    private string Sign(string body) => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(body)));

    /// <summary>6 haneli kodun özeti anahtarlıdır: veritabanı sızsa bile kod denenerek bulunamaz.</summary>
    public byte[] CodeHash(string email, string code) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("code|" + email + "|" + code));

    public static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret ?? ""));
}
