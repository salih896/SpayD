using System.Net.Http.Json;
using System.Text.Json;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Village;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace GameServer.Tests;

/// <summary>Bot oyuncular (approved #196).</summary>
public class BotTests : IClassFixture<ApiTests.Factory>
{
    private readonly ApiTests.Factory f;
    public BotTests(ApiTests.Factory f) { this.f = f; }

    [Fact]
    public void Adlar_Benzersiz_ve_Gecerli()
    {
        var names = Enumerable.Range(0, 400).Select(BotService.NameOf).ToList();
        Assert.Equal(400, names.Distinct().Count());
        foreach (var n in names) Assert.True(GameState.NewGame().TrySetPlayerName(n, out var err), n + ": " + err);
    }

    /// <summary>20 günlük oyun: her girişten sonra köy saldırıya açılabilir durumda, seviye ilerliyor, planlar birbirinden farklı, aynı bot aynı sonucu verir.</summary>
    [Fact]
    public async Task Gelisim_HerGiristeGecerliKoy_FarkliPlanlar()
    {
        const long start = 1_790_000_000; const int days = 20;
        async Task<GameState> Live(int seed)
        {
            var b = new BotPlayer(seed); var g = GameState.NewGame(); long at = start;
            g.Advance(0, (int)(at / 86400));
            for (long next = at; next < start + days * 86400L; next = b.Next(at))
            {
                Assert.True(next >= at); g.Advance((int)Math.Min(next - at, GameState.MaxOfflineSeconds), (int)(next / 86400)); at = next;
                g = await b.Play(g, at);
                Assert.True(g.VillageValid(out var err), "bot " + seed + ": " + err);
            }
            Assert.True(g.Level >= 5 && g.Towers.Count >= 3 && g.BattlesFought > 0, "bot " + seed + " Sv" + g.Level);
            return g;
        }
        static string Plan(GameState g) => string.Join(";", g.Layout.CellsOf(CellKind.Road)) + "|" + string.Join(";", g.Layout.CellsOf(CellKind.Building));
        var all = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => Task.Run(() => Live(i * 1_000_003))));
        Assert.Equal(all.Length, all.Select(Plan).Distinct().Count());
        Assert.True(all.Select(g => g.Level).Distinct().Count() >= 3);
        Assert.Equal(GameSave.Save(all[0], 0), GameSave.Save(await Live(1_000_003), 0));
    }

    private static async Task Sql(string cs, string sql) { await using var n = NpgsqlDataSource.Create(cs); await using var c = n.CreateCommand(sql); await c.ExecuteNonQueryAsync(); }
    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>Kendi veritabanında (öteki testlerin rakip aramasına bot karışmasın): kurulum, keşif ve sıralamada bot işareti, bir gün canlı oyun.</summary>
    [Fact]
    public async Task Sunucuda_BotlarGorunur_Gelisir_Saldirir()
    {
        string main = f.Services.GetRequiredService<IConfiguration>().GetConnectionString("Game"), name = "bottest_" + Guid.NewGuid().ToString("N")[..12];
        await Sql(main, "CREATE DATABASE " + name);
        try
        {
            string cs = new NpgsqlConnectionStringBuilder(main) { Database = name }.ConnectionString;
            using var app = new ApiTests.Factory { Database = cs };
            var bots = app.Services.GetRequiredService<BotService>();
            await bots.Create(24, 30); await bots.Create(24, 30); // ikinci çağrı yenisini eklemez
            Assert.Equal(24, await bots.Tick());
            Assert.Equal(0, await bots.Tick()); // herkes sonraki giriş saatini bekliyor
            await using var db = NpgsqlDataSource.Create(cs);
            async Task<List<T>> Read<T>(string sql, Func<NpgsqlDataReader, T> row) { await using var c = db.CreateCommand(sql); await using var r = await c.ExecuteReaderAsync(); var l = new List<T>(); while (await r.ReadAsync()) l.Add(row(r)); return l; }
            Assert.True((await Read("SELECT DISTINCT level FROM saves", r => r.GetInt32(0))).Count >= 5);

            app.Clock.Now += TimeSpan.FromMinutes(11); // az önce oynayanlar da çevrim dışı sayılsın
            var me = await PvpTests.Player(app, PvpTests.Village(app, "Oyuncu", 6, 100, 40), TimeSpan.FromMinutes(20));
            var s = await J(await me.PostAsJsonAsync("/v1/scout", new { }));
            Assert.True(s.GetProperty("bot").GetBoolean()); Assert.Equal(JsonValueKind.String, s.GetProperty("target").ValueKind);
            var top = (await J(await me.GetAsync("/v1/top"))).GetProperty("top").EnumerateArray().ToList();
            Assert.Equal(25, top.Count); Assert.Equal(24, top.Count(x => x.GetProperty("bot").GetBoolean()));
            Assert.False(top.Single(x => x.GetProperty("me").GetBoolean()).GetProperty("bot").GetBoolean());

            var before = (await Read("SELECT sum(level), sum(version) FROM saves", r => (r.GetInt64(0), r.GetInt64(1))))[0];
            for (int h = 0; h < 23; h++)
            {
                // ikinci yarıda bütün botlar kalkanlı: saldırılabilecek tek köy gerçek oyuncununki
                if (h == 12) { await using var c = db.CreateCommand("UPDATE saves SET shield_until = '2100-01-01' WHERE player_id IN (SELECT id FROM players WHERE bot_next IS NOT NULL)"); await c.ExecuteNonQueryAsync(); }
                app.Clock.Now += TimeSpan.FromHours(1); await bots.Tick();
            }
            Assert.Equal(0, (await Read("SELECT count(*) FROM players WHERE bot_next <= '" + app.Clock.Now.ToString("O") + "'", r => r.GetInt64(0)))[0]); // hiçbiri hatada takılmadı
            var after = (await Read("SELECT sum(level), sum(version) FROM saves", r => (r.GetInt64(0), r.GetInt64(1))))[0];
            Assert.True(after.Item1 >= before.Item1 && after.Item2 > before.Item2);
            Assert.True((await Read("SELECT count(*) FROM battles b JOIN players p ON p.id = b.attacker WHERE p.bot_next IS NOT NULL AND b.result IS NOT NULL", r => r.GetInt64(0)))[0] > 0);
            var hits = (await J(await me.GetAsync("/v1/raids"))).GetProperty("raids").EnumerateArray().ToList();
            Assert.InRange(hits.Count, 1, 2); Assert.All(hits, x => Assert.True(x.GetProperty("bot").GetBoolean())); // gerçek oyuncuya 12 saatte en çok bir bot saldırısı
            foreach (var data in await Read("SELECT data FROM saves s JOIN players p ON p.id = s.player_id WHERE p.bot_next IS NOT NULL", r => r.GetString(0)))
                Assert.True(GameSave.Load(data, ResourceConfig.CreateDefault(), out _).VillageValid(out var err), err);
        }
        finally { NpgsqlConnection.ClearAllPools(); await Sql(main, "DROP DATABASE " + name + " WITH (FORCE)"); }
    }
}
