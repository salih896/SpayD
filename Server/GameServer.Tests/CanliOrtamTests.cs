using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameServer.Tests;

/// <summary>Canlı (Production) ortamda saldırılacak köyü yalnız keşif seçer (approved #188).</summary>
public class CanliOrtamTests
{
    private sealed class Prod : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder b)
        {
            // canlıda geliştirme ayar dosyası okunmaz: veritabanı ve imza anahtarı yerel test ayarından verilir
            var dev = JsonDocument.Parse(File.ReadAllText(DevSettings())).RootElement;
            b.UseEnvironment("Production")
             .UseSetting("ConnectionStrings:Game", dev.GetProperty("ConnectionStrings").GetProperty("Game").GetString())
             .UseSetting("Auth:Key", dev.GetProperty("Auth").GetProperty("Key").GetString());
        }

        private static string DevSettings()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "GameServer", "appsettings.Development.json"))) d = d.Parent;
            return Path.Combine(d?.FullName ?? throw new FileNotFoundException("appsettings.Development.json"), "GameServer", "appsettings.Development.json");
        }
    }

    [Fact]
    public async Task Canlida_DogrudanBotSavasi_ve_SerbestRakip_Kapali_KesifAcik()
    {
        using var f = new Prod();
        var c = f.CreateClient();
        var g = await (await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Canli" + Random.Shared.Next(1000, 9999) })).Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", g.GetProperty("token").GetString());
        foreach (var mode in new[] { "", "pvp" })
        {
            var r = await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode });
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("Önce köy seç", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        }
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/v1/save/new", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/v1/scout", new { })).StatusCode);
    }
}
