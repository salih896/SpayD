using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace GameServer.Tests;

/// <summary>Gerçek rakip, intikam, koruma, sıralama ve davet (approved #172).</summary>
public class PvpTests : IClassFixture<ApiTests.Factory>
{
    private readonly ApiTests.Factory f;
    public PvpTests(ApiTests.Factory f) { this.f = f; }

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    private static GameState Load(string data) => GameSave.Load(data, ResourceConfig.CreateDefault(), out _);

    /// <summary>Başlangıç köyü + iki Okçu Kulesi.</summary>
    internal static GameState Village(ApiTests.Factory f, string name, int level, int trophies, int swords)
    {
        var g = GameState.NewGame();
        g.Advance(0, (int)(f.Clock.Now.ToUnixTimeSeconds() / 86400));
        for (int l = 1; l < level; l++) g.TotalXp += GameCore.Progression.ProgressionRules.XpToNextLevel(l);
        g.AddTowerDirect(new GameCore.Grid.GridPos(6, 5), TowerType.Archer, 2); g.AddTowerDirect(new GameCore.Grid.GridPos(4, 8), TowerType.Archer, 2);
        g.RecomputeCapacity();
        g.PlayerName = name; g.Trophies = trophies;
        g.Wallet.SetAmount(ResourceType.Wood, 400); g.Wallet.SetAmount(ResourceType.Stone, 400);
        g.Inventory.Add(SoldierType.Swordsman, swords);
        return g;
    }

    internal static async Task<HttpClient> Player(ApiTests.Factory f, GameState g, TimeSpan ago)
    {
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await J(await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Pvp1" }))).GetProperty("token").GetString());
        f.Clock.Now -= ago;
        try { Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/v1/save", new { version = 0, data = GameSave.Save(g, f.Clock.Now.ToUnixTimeSeconds()) })).StatusCode); }
        finally { f.Clock.Now += ago; }
        return c;
    }

    [Fact]
    public async Task AyniKoyeTekrar_YalnizcaSonYenilgiden()
    {
        var c = await Player(f, Village(f, "Inatci", 4, 10, 30), TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 2, mode = "again" })).StatusCode);
        var first = await J(await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 2 }));
        await c.PostAsJsonAsync($"/v1/battle/{first.GetProperty("battleId").GetString()}/finish", new { commands = "" }); // asker gönderilmedi: yenilgi
        var again = await J(await c.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "again" }));
        foreach (var k in new[] { "targetSeed", "targetLevel", "difficulty" }) Assert.Equal(first.GetProperty(k).GetInt32(), again.GetProperty(k).GetInt32());
        Assert.NotEqual(first.GetProperty("seed").GetInt32(), again.GetProperty("seed").GetInt32());
    }

    private static async Task<GameState> Saved(HttpClient c) => Load((await J(await c.GetAsync("/v1/save"))).GetProperty("data").GetString());

    [Fact]
    public async Task Kesif_IlkKoyBedava_AyniKalir_SonrakiAltinOder_SaldiriYalnizGosterilene()
    {
        var v = Village(f, "Kesif", 5, 1_000_000 + Random.Shared.Next(1_000_000) * 100, 60);
        v.Wallet.SetAmount(v.ScoutFeeType, v.CapacityOf(v.ScoutFeeType)); Assert.Equal(ResourceType.Wood, v.ScoutFeeType); // Sv5: altın kilitli, ücret odun
        var a = await Player(f, v, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 1, mode = "scout" })).StatusCode); // köy gösterilmeden yok
        var s1 = await J(await a.PostAsJsonAsync("/v1/scout", new { }));
        Assert.Equal(JsonValueKind.Null, s1.GetProperty("save").ValueKind); // ilk köy ücretsiz
        int fee = s1.GetProperty("fee").GetInt32(); Assert.True(fee >= 10);
        var s1b = await J(await a.PostAsJsonAsync("/v1/scout", new { })); // pencereyi kapatıp açmak yeni köy vermez
        Assert.Equal(s1.GetProperty("name").ToString(), s1b.GetProperty("name").ToString());
        if (s1.GetProperty("name").ValueKind == JsonValueKind.Null) Assert.Equal(s1.GetProperty("targetSeed").GetInt32(), s1b.GetProperty("targetSeed").GetInt32());
        int gold = (await Saved(a)).Wallet.Get(ResourceType.Wood);
        var s2 = await J(await a.PostAsJsonAsync("/v1/scout", new { next = true }));
        Assert.True(s2.TryGetProperty("save", out _), s2.ToString());
        Assert.Equal(gold - fee, Load(s2.GetProperty("save").GetString()).Wallet.Get(ResourceType.Wood));
        Assert.Equal(gold - fee, (await Saved(a)).Wallet.Get(ResourceType.Wood));
        var st = await J(await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "scout" }));
        Assert.Equal(s2.GetProperty("name").ToString(), st.GetProperty("name").ToString());
        if (s2.GetProperty("name").ValueKind == JsonValueKind.Null) { Assert.Equal(s2.GetProperty("targetSeed").GetInt32(), st.GetProperty("targetSeed").GetInt32()); Assert.Equal(1, st.GetProperty("difficulty").GetInt32()); }
        await a.PostAsJsonAsync($"/v1/battle/{st.GetProperty("battleId").GetString()}/finish", new { commands = "" });
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 1, mode = "scout" })).StatusCode); // teklif bir kez kullanılır
    }

    [Fact]
    public async Task GercekRakip_SonucIkiKaydaYazilir_KorumaVeIntikam()
    {
        // benzersiz kupa: başka testlerin oyuncuları daha yakın olmasın
        int cups = 1_000_000 + Random.Shared.Next(1_000_000) * 100;
        string foe = "Savunan" + Random.Shared.Next(10_000, 99_999); // veritabanında önceki çalıştırmaların köyleri durur: ad benzersiz olmalı
        var foeGame = Village(f, foe, 5, cups, 12);
        var d = await Player(f, foeGame, TimeSpan.FromMinutes(20));

        var a = await Player(f, Village(f, "Saldiran", 5, cups, 60), TimeSpan.Zero);
        // sunucu en yakın 10 aday arasından rastgele seçer: kendi savunanımıza denk gelene kadar açılan savaş askersiz bitirilir
        JsonElement st, tgt; int tries = 0;
        while (true)
        {
            st = await J(await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 1, mode = "pvp" }));
            Assert.True(st.TryGetProperty("target", out tgt) && tgt.ValueKind == JsonValueKind.String, st.ToString());
            if (st.GetProperty("name").GetString() == foe || ++tries == 100) break;
            await a.PostAsJsonAsync($"/v1/battle/{st.GetProperty("battleId").GetString()}/finish", new { commands = "" });
        }
        Assert.Equal(foe, st.GetProperty("name").GetString());
        var t = BattleCode.ReadTarget(tgt.GetString(), foe);
        Assert.Equal(foeGame.MakeDefense().Towers.Count, t.Defense.Towers.Count);

        var local = await Saved(a);
        var sim = local.StartAttack(t.Defense, st.GetProperty("seed").GetInt32(), out var err);
        Assert.True(sim != null, err);
        for (int i = 0; !sim.Finished && i < BattleSim.TimeLimitTicks + 5; i++) { sim.Deploy(SoldierType.Swordsman, i % t.Defense.Layout.Size, 1, out _); sim.Step(); }
        var r = sim.Result(t.Pool, local.Config, t.Level);
        Assert.True(r.OverallDamagePct > 0);
        var v = await J(await a.PostAsJsonAsync($"/v1/battle/{st.GetProperty("battleId").GetString()}/finish", new { commands = sim.CommandsText() }));
        Assert.Equal(r.Stars, v.GetProperty("stars").GetInt32());
        Assert.Equal(r.OverallDamagePct, v.GetProperty("damagePct").GetInt32());

        var after = await Saved(d);
        Assert.Equal("Saldiran", after.LastRaid.By);
        Assert.Equal(r.Victory, after.Trophies < cups);
        int wood = after.Wallet.Get(ResourceType.Wood), start = foeGame.Wallet.Get(ResourceType.Wood);
        Assert.True(wood <= start && wood >= start * 70 / 100 - 1, "en çok deponun %30'u gider: " + start + " → " + wood + ", yağma " + after.LastRaid.LootLost);

        var raids = (await J(await d.GetAsync("/v1/raids"))).GetProperty("raids");
        Assert.Equal(1, raids.GetArrayLength());
        Assert.True(raids[0].GetProperty("revenge").GetBoolean());
        string rid = raids[0].GetProperty("id").GetString();
        // intikam başkasının savunmasıyla alınamaz; rakip az önce oynadı: hak yanmaz, 10 dk sonra tek sefer
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "revenge", battleId = rid })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await d.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "revenge", battleId = rid })).StatusCode);
        f.Clock.Now += TimeSpan.FromMinutes(12);
        try
        {
            var rev = await J(await d.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "revenge", battleId = rid }));
            Assert.Equal("Saldiran", rev.GetProperty("name").GetString());
            Assert.Equal(50, rev.GetProperty("extraLoot").GetInt32());
            await d.PostAsJsonAsync($"/v1/battle/{rev.GetProperty("battleId").GetString()}/finish", new { commands = "" });
            Assert.Equal(HttpStatusCode.BadRequest, (await d.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "revenge", battleId = rid })).StatusCode);
        }
        finally { f.Clock.Now -= TimeSpan.FromMinutes(12); }
    }

    [Fact]
    public async Task Siralama_Yoklama_Davet()
    {
        int cups = 2_000_000_000 + Random.Shared.Next(90_000_000); // eski çalışmalardan kalan köylerin üstünde; test sonunda silinir
        var host = await Player(f, Village(f, "Davetci", 5, cups, 1), TimeSpan.Zero);
        var guest = await Player(f, Village(f, "Yeni", 5, 10, 1), TimeSpan.Zero);
        var top = await J(await host.GetAsync("/v1/top"));
        Assert.Contains(top.GetProperty("top").EnumerateArray(), x => x.GetProperty("me").GetBoolean());
        Assert.Equal(1, (await J(await host.GetAsync("/v1/ping"))).GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/v1/ping")).StatusCode);

        string code = (await J(await host.GetAsync("/v1/invite"))).GetProperty("code").GetString();
        Assert.Equal(code, (await J(await host.GetAsync("/v1/invite"))).GetProperty("code").GetString()); // kod sabit
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostAsJsonAsync("/v1/invite", new { code })).StatusCode); // kendi kodu
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync("/v1/invite", new { code = "YOKYOKYO" })).StatusCode);
        int before = (await Saved(guest)).Shop.Speed[4], hostBefore = (await Saved(host)).Shop.Speed[4];
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync("/v1/invite", new { code = code.ToLowerInvariant() })).StatusCode);
        Assert.Equal(before + 1, (await Saved(guest)).Shop.Speed[4]);
        Assert.Equal(hostBefore + 1, (await Saved(host)).Shop.Speed[4]);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync("/v1/invite", new { code })).StatusCode); // bir kez
        Assert.Equal(1, (await J(await host.GetAsync("/v1/invite"))).GetProperty("count").GetInt64());
        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync("/v1/account")).StatusCode); // sıralama test köyleriyle dolmasın
    }
}

/// <summary>Aynı köye aynı anda iki saldırı başlamaz (ayrı sınıf: giriş hız sınırı sayacı PvpTests ile paylaşılmasın).</summary>
[Collection("satir-kilidi")]
public class PvpKilitTests : IClassFixture<ApiTests.Factory>
{
    private readonly ApiTests.Factory f;
    public PvpKilitTests(ApiTests.Factory f) { this.f = f; }

    [Fact]
    public async Task AyniKoyAyniAnda_BaskaSaldiriBaslarkenIkincisiBaslamaz()
    {
        int cups = 1_000_000 + Random.Shared.Next(1_000_000) * 100, tag = Random.Shared.Next(10_000, 99_999);
        string foe = "Hedef" + tag, me = "Akinci" + tag;
        await PvpTests.Player(f, PvpTests.Village(f, foe, 5, cups, 12), TimeSpan.FromMinutes(20));
        var a = await PvpTests.Player(f, PvpTests.Village(f, me, 5, cups, 60), TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsJsonAsync("/v1/scout", new { })).StatusCode);
        await using var conn = new NpgsqlConnection(f.Services.GetRequiredService<IConfiguration>().GetConnectionString("Game"));
        await conn.OpenAsync();
        await using (var c = new NpgsqlCommand("UPDATE scouts SET rival = (SELECT player_id FROM saves WHERE name = $1) WHERE player_id = (SELECT player_id FROM saves WHERE name = $2)", conn))
        {   // eşleştirme 10 aday arasından rastgele seçer: bu köyü veritabanından göster
            c.Parameters.AddWithValue(foe); c.Parameters.AddWithValue(me);
            Assert.Equal(1, await c.ExecuteNonQueryAsync());
        }
        // başka bir oyuncunun bu köye saldırısı tam o anda başlıyor: işlemi köyün satırını kilitli tutuyor
        await using var tx = await conn.BeginTransactionAsync();
        await using (var c = new NpgsqlCommand("SELECT 1 FROM saves WHERE name = $1 FOR UPDATE", conn, tx)) { c.Parameters.AddWithValue(foe); await c.ExecuteScalarAsync(); }
        var r = await a.PostAsJsonAsync("/v1/battle/start", new { difficulty = 0, mode = "scout" });
        await tx.RollbackAsync();
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode); // çift saldırı/çift yağma yok; sonraki köy bedava
    }
}

/// <summary>Kilit testi satırı tutarken sunucuya istek atar; yanında başlayan bir sunucunun ALTER TABLE işlemi ikisini de bekletirdi. Bu yüzden yalnız çalışır.</summary>
[CollectionDefinition("satir-kilidi", DisableParallelization = true)]
public class SatirKilidi { }
