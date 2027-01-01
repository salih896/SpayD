using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameServer.Tests;

/// <summary>Gerçek PostgreSQL ile uçtan uca (docker compose up -d gerekir).</summary>
public class ApiTests : IClassFixture<ApiTests.Factory>
{
    public sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        public readonly Clock Clock = new Clock();
        public string Database; // dolu ise bu bağlantı (bot testleri kendi veritabanında)
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder b)
        {
            b.UseSetting("Dev:AllowSaveUpload", "true").ConfigureServices(s => s.AddSingleton<TimeProvider>(Clock));
            if (Database != null) b.UseSetting("ConnectionStrings:Game", Database);
        }
    }

    private readonly Factory f;
    public ApiTests(Factory f) { this.f = f; }

    private async Task<(HttpClient c, string id, string secret)> Guest(string name = "Deneme1")
    {
        var c = f.CreateClient();
        var r = await c.PostAsJsonAsync("/v1/auth/guest", new { name });
        r.EnsureSuccessStatusCode();
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());
        return (c, j.GetProperty("playerId").GetString(), j.GetProperty("secret").GetString());
    }

    private static GameState Army(int swords)
    {
        var g = GameState.NewGame();
        g.Inventory.Add(SoldierType.Swordsman, swords);
        g.Inventory.Add(SoldierType.Archer, swords / 2);
        return g;
    }

    private async Task<int> Upload(HttpClient c, GameState g, int version)
    {
        var r = await c.PutAsJsonAsync("/v1/save", new { version, data = GameSave.Save(g, f.Clock.Now.ToUnixTimeSeconds()) });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32();
    }

    [Fact]
    public async Task Hesap_GirisImza_Silme()
    {
        var (c, id, secret) = await Guest();
        var anon = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/v1/save")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/v1/auth/login", new { playerId = id, secret = secret + "0" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/v1/auth/login", new { playerId = id, secret })).StatusCode);
        string tok = c.DefaultRequestHeaders.Authorization.Parameter;
        anon.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tok[..^1] + (tok[^1] == '0' ? "1" : "0")); // imza bozuk
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/v1/save")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/v1/auth/guest", new { name = "a b" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync("/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/v1/auth/login", new { playerId = id, secret })).StatusCode);
    }

    [Fact]
    public async Task Kayit_SurumKontrolu_BozukReddedilir() // PUT yalnızca geliştirmede açık
    {
        var (c, _, _) = await Guest();
        int v = await Upload(c, Army(4), 0);
        Assert.Equal(1, v);
        Assert.Equal(2, await Upload(c, Army(5), v));
        var stale = await c.PutAsJsonAsync("/v1/save", new { version = 1, data = GameSave.Save(Army(9), 0) });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/v1/save", new { version = 2, data = "çöp" })).StatusCode);
        var got = await (await c.GetAsync("/v1/save")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, got.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Savas_SunucuAyniSonucuHesaplar_HileIslemez()
    {
        var (c, _, _) = await Guest();
        var g = Army(20);
        await Upload(c, g, 0);
        var st = await (await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 1 })).Content.ReadFromJsonAsync<JsonElement>();
        string id = st.GetProperty("battleId").GetString();
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync("/v1/save", new { version = 1, data = GameSave.Save(g, 0) })).StatusCode);

        // istemci: aynı hedef ve tohumla oynar
        var local = GameSave.Load(GameSave.Save(g, f.Clock.Now.ToUnixTimeSeconds()), ResourceConfig.CreateDefault(), out _);
        var target = TargetGenerator.Generate(st.GetProperty("targetLevel").GetInt32(), 1, st.GetProperty("targetSeed").GetInt32());
        var sim = local.StartAttack(target.Defense, st.GetProperty("seed").GetInt32(), out _);
        int size = target.Defense.Layout.Size;
        for (int t = 0; !sim.Finished && t < BattleSim.TimeLimitTicks + 5; t++)
        {
            if (t % 5 == 0) { sim.Deploy(SoldierType.Swordsman, t % size, 1, out _); sim.Deploy(SoldierType.Archer, (t + 3) % size, 2, out _); }
            sim.Step();
        }
        var r = sim.Result(target.Pool, local.Config, target.Level);
        Assert.True(r.OverallDamagePct > 0, "savaş gerçekten oynanmalı");

        // hile denemesi: stokta olmayan 50 ek asker komutu sona eklenir; sunucu bunları gönderemez
        string cmds = sim.CommandsText() + string.Concat(Enumerable.Range(0, 50).Select(i => ";" + sim.Tick + "," + (int)SoldierType.DragonRider + ",0,1"));
        var fin = await c.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = cmds });
        Assert.Equal(HttpStatusCode.OK, fin.StatusCode);
        var v = await fin.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(r.Victory, v.GetProperty("victory").GetBoolean());
        Assert.Equal(r.Stars, v.GetProperty("stars").GetInt32());
        Assert.Equal(r.OverallDamagePct, v.GetProperty("damagePct").GetInt32());
        Assert.Equal(r.Loot.Get(ResourceType.Wood), v.GetProperty("loot")[0].GetInt32());
        var again = await (await c.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = "" })).Content.ReadFromJsonAsync<JsonElement>(); // iki kez işlenmez (7c: güncel kayıt döner)
        Assert.True(again.GetProperty("already").GetBoolean());
        Assert.Equal(v.GetProperty("version").GetInt32(), again.GetProperty("version").GetInt32());
        var saved = GameSave.Load((await (await c.GetAsync("/v1/save")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetString(), ResourceConfig.CreateDefault(), out _);
        Assert.Equal(1, saved.BattlesFought);
    }

    [Fact]
    public async Task Savas_BozukKomut_BaskasininSavasi_SuresiDolan()
    {
        var (a, _, _) = await Guest("Saldiran");
        var (b, _, _) = await Guest("Baskasi");
        await Upload(a, Army(6), 0);
        var st = await (await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 })).Content.ReadFromJsonAsync<JsonElement>();
        string id = st.GetProperty("battleId").GetString();
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = "5,0,1;3,0,0,1" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = "99999,0,0,1" })).StatusCode);
        f.Clock.Now += TimeSpan.FromMinutes(11);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync($"/v1/battle/{id}/finish", new { commands = "" })).StatusCode); // süresi dolmuş: yenilgi yazılmış, güncel kayıt (#147)
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0 })).StatusCode); // eski savaş kapanır
        }
        finally { f.Clock.Now -= TimeSpan.FromMinutes(11); }
    }
}
