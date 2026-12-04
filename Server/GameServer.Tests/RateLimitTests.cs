using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameServer.Tests;

/// <summary>Ayrı uygulama örneği: sınır sayacı diğer testlerle paylaşılmaz.</summary>
public class RateLimitTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> f;
    public RateLimitTests(WebApplicationFactory<Program> f) { this.f = f; }

    [Fact]
    public async Task HesapAcma_DakikadaOnla_Sinirli()
    {
        var c = f.CreateClient();
        var codes = new List<HttpStatusCode>();
        for (int i = 0; i < 11; i++) codes.Add((await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Sinir" + i })).StatusCode);
        Assert.Equal(10, codes.Count(x => x == HttpStatusCode.OK));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[10]);
    }
}
