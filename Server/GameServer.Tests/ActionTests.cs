using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using Xunit;

namespace GameServer.Tests;

/// <summary>/v1/actions: işlemleri sunucu Core kurallarıyla yeniden doğrular; bir işlem tutmazsa hiçbiri yazılmaz.</summary>
public class ActionTests : IClassFixture<ApiTests.Factory>
{
    private readonly ApiTests.Factory f;
    public ActionTests(ApiTests.Factory f) { this.f = f; }

    private long Now => f.Clock.Now.ToUnixTimeSeconds();

    private async Task<(HttpClient c, int version, string data)> NewPlayer()
    {
        var c = f.CreateClient();
        var j = await (await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Islem1" })).Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());
        var s = await c.PostAsync("/v1/save/new", null);
        Assert.Equal(HttpStatusCode.OK, s.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/v1/save/new", null)).StatusCode);
        var sj = await s.Content.ReadFromJsonAsync<JsonElement>();
        return (c, sj.GetProperty("version").GetInt32(), sj.GetProperty("data").GetString());
    }

    private static Task<HttpResponseMessage> Send(HttpClient c, int version, params (long t, string a)[] acts) =>
        c.PostAsJsonAsync("/v1/actions", new { version, actions = acts.Select(x => new { t = x.t, a = x.a }) });

    private static GameState Load(string data) => GameSave.Load(data, ResourceConfig.CreateDefault(), out _);

    [Fact]
    public async Task KoyDuzeni_SunucudaAynenKurulur()
    {
        var (c, v, data) = await NewPlayer();
        // istemci: taslakta depoyu kurar, adımlar kaydedilir
        var local = Load(data);
        var d = new LayoutDraft(local);
        var it = d.AddNew(DraftKind.Building, (int)BuildingType.LumberDepot, out _);
        Assert.True(d.Place(it, new GridPos(6, 3), out var err), err);
        var r = await Send(c, v, (Now, "layout " + d.OpsText));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var g = Load((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetString());
        Assert.Equal(BuildingType.LumberDepot, g.Buildings[new GridPos(6, 3)].Type);
        Assert.Equal(2, g.Level);
    }

    [Fact]
    public async Task Hile_PaketTumdenReddedilir_KayitDegismez()
    {
        var (c, v, data) = await NewPlayer();
        // 1) ödül iki kez alınamaz: ilk işlem geçerli olsa da paket yazılmaz
        var r = await Send(c, v, (Now, "login"), (Now, "login"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, j.GetProperty("failedAt").GetInt32());
        Assert.Equal(v, j.GetProperty("version").GetInt32());
        // 2) elmassız alım, kışlasız eğitim, bilinmeyen/bozuk işlem
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, (Now, "campaign 0"), (Now, "campaign 0"), (Now, "campaign 0"), (Now, "campaign 0"))).StatusCode);
        foreach (var bad in new[] { "buyspeed 0 99", "train 0", "selam", "up 9 0 0 0", "train", "layout x 1", "campaign 1", "usespeed 0 job 99" })
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, (Now, bad))).StatusCode);
        // 3) sahte zaman: gelecekten ya da kayıttan önce
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, (Now + 3600, "login"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, (Now - 3600, "login"))).StatusCode);
        // 4) eski sürüm
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, v + 5, (Now, "login"))).StatusCode);
        // hepsinden sonra kayıt aynı; geçerli tek işlem yazılır
        var ok = await Send(c, v, (Now, "login"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(v + 1, (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Sefer_SunucuSonucuIstemciyleAyni()
    {
        var (c, v, data) = await NewPlayer();
        var sim = GameActions.NewCampaignBattle(0, out var target);
        int size = target.Defense.Layout.Size;
        for (int t = 0; !sim.Finished && t < BattleSim.TimeLimitTicks + 5; t++)
        {
            if (t % 4 == 0) for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++) sim.Deploy((SoldierType)k, (t / 4) % size, 1, out _);
            sim.Step();
        }
        var res = sim.Result(target.Pool, ResourceConfig.CreateDefault(), target.Level);
        Assert.True(res.Victory, "1. bölüm Hepsini Gönder ile kazanılır (#105)");
        var r = await Send(c, v, (Now, "campaign 0 " + sim.CommandsText()));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var g = Load((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetString());
        Assert.Equal(res.Stars, g.CampaignStars[0]);
    }

    [Fact]
    public async Task Zaman_UretimSunucuSaatiyleIsler()
    {
        var (c, v, data) = await NewPlayer();
        int wood0 = Load(data).Wallet.Get(ResourceType.Wood);
        long later = Now + 1800;
        f.Clock.Now += TimeSpan.FromMinutes(30);
        try
        {
            var r = await Send(c, v, (later, "login"));
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var g = Load((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetString());
            Assert.True(g.Uncollected[0] > 0, "30 dk üretim işlendi (binada birikir, approved #155)");
            Assert.Equal(wood0, g.Wallet.Get(ResourceType.Wood));
        }
        finally { f.Clock.Now -= TimeSpan.FromMinutes(30); }
    }
}
