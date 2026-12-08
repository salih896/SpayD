using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameServer.Tests;

/// <summary>Oyun uçlarının sınırı oyuncu başınadır: vekil sunucu arkasında aynı IP'deki oyuncular birbirinin hakkını tüketmez.</summary>
public class OyuncuSinirTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> f;
    public OyuncuSinirTests(WebApplicationFactory<Program> f) { this.f = f; }

    private async Task<HttpClient> Player(string name)
    {
        var c = f.CreateClient();
        var j = await (await c.PostAsJsonAsync("/v1/auth/guest", new { name })).Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());
        return c;
    }

    private static Task<HttpResponseMessage> Hit(HttpClient c) => c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 9 });

    [Fact]
    public async Task AyniIp_IkiOyuncu_AyriSinir_SahteAnahtarIpSayilir()
    {
        var a = await Player("SinirA"); var b = await Player("SinirB");
        for (int i = 0; i < 120; i++) Assert.Equal(HttpStatusCode.BadRequest, (await Hit(a)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Hit(a)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Hit(b)).StatusCode); // B'nin hakkı duruyor
        // imzası bozuk anahtar oyuncu kimliği sayılmaz (başkasının hakkını tüketemez), IP'den sayılır ve reddedilir
        var fake = f.CreateClient();
        fake.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", a.DefaultRequestHeaders.Authorization!.Parameter![..^4] + "0000");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Hit(fake)).StatusCode);
    }
}
