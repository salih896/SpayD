using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using Xunit;

namespace GameServer.Tests;

/// <summary>Aşama 7c: tekrarlanan istek, eşzamanlı istek, savaş ortasında kopma, saat ve silinen hesap.</summary>
public class HileTests : IClassFixture<ApiTests.Factory>
{
    private readonly ApiTests.Factory f;
    public HileTests(ApiTests.Factory f) { this.f = f; }

    private long Now => f.Clock.Now.ToUnixTimeSeconds();

    private async Task<(HttpClient c, int version)> Player(int swords = 0)
    {
        var c = f.CreateClient();
        var j = await (await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Hile1" })).Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());
        if (swords == 0)
            return (c, (await (await c.PostAsync("/v1/save/new", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());
        var g = GameState.NewGame(); g.Advance(0, (int)(Now / 86400));
        g.Inventory.Add(SoldierType.Swordsman, swords);
        g.Trophies = 100;
        var r = await c.PutAsJsonAsync("/v1/save", new { version = 0, data = GameSave.Save(g, Now) });
        return (c, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());
    }

    private static Task<HttpResponseMessage> Send(HttpClient c, int version, string? id, params (long t, string a)[] acts) =>
        c.PostAsJsonAsync("/v1/actions", new { version, id, actions = acts.Select(x => new { t = x.t, a = x.a }) });

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Tekrar_YanitiKaybolanPaket_BirKezIslenir()
    {
        var (c, v) = await Player();
        string id = Guid.NewGuid().ToString("N");
        var a = await Send(c, v, id, (Now, "login"));
        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        // yanıt kayboldu, istemci aynı paketi aynı kimlikle yeniden yollar: hata değil, ikinci ödül de yok
        var b = await Send(c, v, id, (Now, "login"));
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        var jb = await J(b);
        Assert.True(jb.GetProperty("already").GetBoolean());
        Assert.Equal(v + 1, jb.GetProperty("version").GetInt32());
        Assert.Equal((await J(a)).GetProperty("data").GetString(), jb.GetProperty("data").GetString());
        // kimliksiz ya da yeni kimlikli tekrar: eski sürüm, reddedilir
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, v, null, (Now, "login"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, v, "baska", (Now, "login"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, v, new string('x', 65), (Now, "login"))).StatusCode);
    }

    [Fact]
    public async Task EsZamanli_AyniSurumIkiPaket_YalnizBiriYazilir()
    {
        var (c, v) = await Player();
        var rs = await Task.WhenAll(Send(c, v, "p1", (Now, "login")), Send(c, v, "p2", (Now, "spin")));
        Assert.Single(rs, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(rs, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(v + 1, (await J(await c.GetAsync("/v1/save"))).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task EsZamanli_IkiSavasBaslatma_YalnizBiriAcilir()
    {
        var (c, _) = await Player(10);
        var rs = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 })));
        Assert.Single(rs, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(rs.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Kopma_SavasAcikkenIslemBekler_SonucYanitiKaybolsaDaKayitTutarli()
    {
        var (c, v) = await Player(10);
        var st = await J(await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 }));
        string bid = st.GetProperty("battleId").GetString()!;
        // savaş sürerken köy değişmez (savaş başındaki kopya geçerli kalsın)
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, v, "k1", (Now, "login"))).StatusCode);
        var fin = await c.PostAsJsonAsync($"/v1/battle/{bid}/finish", new { commands = "0,0,0,1;3,0,1,1" });
        Assert.Equal(HttpStatusCode.OK, fin.StatusCode);
        var jf = await J(fin);
        // yanıt kayboldu, istemci yeniden yollar: savaş ikinci kez işlenmez, güncel kayıt döner
        var again = await c.PostAsJsonAsync($"/v1/battle/{bid}/finish", new { commands = "" });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var ja = await J(again);
        Assert.True(ja.GetProperty("already").GetBoolean());
        Assert.Equal(jf.GetProperty("version").GetInt32(), ja.GetProperty("version").GetInt32());
        var g = GameSave.Load(ja.GetProperty("save").GetString(), ResourceConfig.CreateDefault(), out _);
        Assert.Equal(1, g.BattlesFought);
        Assert.Equal(8, g.Inventory.Get(SoldierType.Swordsman)); // gönderilen 2 asker gitti, 8'i kaldı
        // savaş bitince işlemler yeniden açık
        Assert.Equal(HttpStatusCode.OK, (await Send(c, ja.GetProperty("version").GetInt32(), "k2", (Now, "login"))).StatusCode);
    }

    [Fact]
    public async Task Kopma_SavastaUygulamaKapandi_SureDolunca_YenilgiSayilir() // approved #147
    {
        var (c, v) = await Player(10);
        var st = await J(await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 }));
        string bid = st.GetProperty("battleId").GetString()!;
        f.Clock.Now += TimeSpan.FromMinutes(11);
        try
        {
            // kayıt istenince önce savaş komutsuz oynatılır: yenilgi, kupa düşer, gönderilmeyen asker kalır
            var j = await J(await c.GetAsync("/v1/save"));
            Assert.Equal(v + 1, j.GetProperty("version").GetInt32());
            var g = GameSave.Load(j.GetProperty("data").GetString(), ResourceConfig.CreateDefault(), out _);
            Assert.Equal(1, g.BattlesFought);
            Assert.Equal(94, g.Trophies);
            Assert.Equal(10, g.Inventory.Get(SoldierType.Swordsman));
            // geç gelen sonuç savaşı değiştirmez, güncel kayıt döner
            var late = await J(await c.PostAsJsonAsync($"/v1/battle/{bid}/finish", new { commands = "0,0,0,1" }));
            Assert.True(late.GetProperty("already").GetBoolean());
            Assert.Equal(v + 1, late.GetProperty("version").GetInt32());
            // eski sürümle işlem: istemci sunucunun kaydını almalı; yeni sürümle geçer
            Assert.Equal(HttpStatusCode.Conflict, (await Send(c, v, "k3", (Now, "login"))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(c, v + 1, "k4", (Now, "login"))).StatusCode);
            Assert.Equal(94, GameSave.Load((await J(await c.GetAsync("/v1/save"))).GetProperty("data").GetString(), ResourceConfig.CreateDefault(), out _).Trophies); // ikinci kez düşmez
        }
        finally { f.Clock.Now -= TimeSpan.FromMinutes(11); }
    }

    [Fact]
    public async Task Saat_SunucuSaatiHerYanittaGelir_TelefonSaatiIsemez()
    {
        var (c, v) = await Player();
        var r = await c.GetAsync("/v1/save");
        Assert.Equal(Now.ToString(), r.Headers.GetValues("X-Server-Time").Single());
        // telefon saati 1 gün ileri: günlük ödül ertesi güne sayılmaz, işlem reddedilir
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, "s1", (Now + 86400, "login"))).StatusCode);
        // zaman geri gidemez
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(c, v, "s2", (Now, "login"), (Now - 5, "spin"))).StatusCode);
    }

    [Fact]
    public async Task SilinenHesap_EskiAnahtarlaKayitAcamaz()
    {
        var (c, _) = await Player();
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync("/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/v1/save/new", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, 1, "d1", (Now, "login"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 })).StatusCode);
    }
}
