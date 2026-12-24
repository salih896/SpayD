using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameServer.Tests;

/// <summary>E-posta ile giriş (approved #195): kod, bağlama, ikinci cihaz, sınırlar, silme.</summary>
public class EmailTests
{
    private sealed class FakeMail : Mailer
    {
        public string Code; public bool Works = true, On = true;
        public FakeMail() : base(new ConfigurationBuilder().Build(), new Env(), LoggerFactory.Create(_ => { }).CreateLogger<Mailer>()) { }
        public override bool Ready => On;
        public override Task<bool> Send(string to, string subject, string body) { Code = Regex.Match(body, @"\d{6}").Value; return Task.FromResult(Works); }
        private sealed class Env : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = "Test"; public string ApplicationName { get; set; } = "t"; public string ContentRootPath { get; set; } = "";
            public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
        }
    }

    private sealed class App : WebApplicationFactory<Program>
    {
        public readonly FakeMail Mail = new(); public readonly ApiTests.Clock Clock = new();
        protected override void ConfigureWebHost(IWebHostBuilder b) => b.ConfigureServices(s => { s.AddSingleton<Mailer>(Mail); s.AddSingleton<TimeProvider>(Clock); });
    }

    private static string NewMail() => "test-" + Guid.NewGuid().ToString("N")[..12] + "@example.com";
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    private static void Use(HttpClient c, JsonElement j) => c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", j.GetProperty("token").GetString());

    private static async Task<HttpResponseMessage> Verify(App f, HttpClient c, string email)
    {
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/v1/auth/email/start", new { email, lang = "tr" })).StatusCode);
        return await c.PostAsJsonAsync("/v1/auth/email/verify", new { email, code = f.Mail.Code });
    }

    [Fact]
    public async Task MisafirKoyuBaglanir_IkinciCihazAyniKoyuAcar_SilinceGirisGider()
    {
        using var f = new App(); string email = NewMail();
        var phone1 = f.CreateClient(); var phone2 = f.CreateClient();
        var guest = await Json(await phone1.PostAsJsonAsync("/v1/auth/guest", new { name = "Birinci" })); Use(phone1, guest);
        await phone1.PostAsync("/v1/save/new", null);
        var linked = await Json(await Verify(f, phone1, email.ToUpperInvariant())); // büyük harf aynı adrestir
        Assert.True(linked.GetProperty("linked").GetBoolean());
        Assert.Equal(guest.GetProperty("playerId").GetString(), linked.GetProperty("playerId").GetString());

        f.Clock.Now += TimeSpan.FromMinutes(2);
        var other = await Json(await phone2.PostAsJsonAsync("/v1/auth/guest", new { name = "Ikinci" })); Use(phone2, other); // ikinci telefonda ayrı misafir köy vardı
        var back = await Json(await Verify(f, phone2, email));
        Assert.False(back.GetProperty("linked").GetBoolean());
        Assert.Equal(guest.GetProperty("playerId").GetString(), back.GetProperty("playerId").GetString());
        // iki cihazın anahtarı da çalışır; misafir anahtarı başka köyü açmaz
        foreach (var s in new[] { guest, linked, back })
        {
            var r = await f.CreateClient().PostAsJsonAsync("/v1/auth/login", new { playerId = guest.GetProperty("playerId").GetString(), secret = s.GetProperty("secret").GetString() });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal(email, (await Json(r)).GetProperty("email").GetString());
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().PostAsJsonAsync("/v1/auth/login", new { playerId = guest.GetProperty("playerId").GetString(), secret = other.GetProperty("secret").GetString() })).StatusCode);

        Use(phone2, back);
        Assert.Equal(HttpStatusCode.NoContent, (await phone2.DeleteAsync("/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().PostAsJsonAsync("/v1/auth/login", new { playerId = guest.GetProperty("playerId").GetString(), secret = linked.GetProperty("secret").GetString() })).StatusCode);
        f.Clock.Now += TimeSpan.FromMinutes(2);
        Assert.Equal(HttpStatusCode.OK, (await f.CreateClient().PostAsJsonAsync("/v1/auth/email/start", new { email })).StatusCode); // silme sayfası yeni hesap açmaz
        Assert.Equal(HttpStatusCode.NotFound, (await f.CreateClient().PostAsJsonAsync("/v1/auth/email/verify", new { email, code = f.Mail.Code, onlyExisting = true })).StatusCode);
    }

    [Fact]
    public async Task OturumuDolanMisafir_BosKoyeBaglanmaz_YenidenGirinceAyniKodlaBaglanir()
    {
        using var f = new App(); string email = NewMail(); var c = f.CreateClient();
        var guest = await Json(await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Uyuyan" })); Use(c, guest);
        f.Clock.Now += TimeSpan.FromHours(25);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(f, c, email)).StatusCode);
        Use(c, await Json(await c.PostAsJsonAsync("/v1/auth/login", new { playerId = guest.GetProperty("playerId").GetString(), secret = guest.GetProperty("secret").GetString() })));
        var j = await Json(await c.PostAsJsonAsync("/v1/auth/email/verify", new { email, code = f.Mail.Code }));
        Assert.Equal(guest.GetProperty("playerId").GetString(), j.GetProperty("playerId").GetString());
    }

    [Fact]
    public async Task Kod_TekKullanimlik_SureliVe5Denemelik()
    {
        using var f = new App(); var c = f.CreateClient(); string email = NewMail();
        async Task<HttpStatusCode> Try(string code) => (await c.PostAsJsonAsync("/v1/auth/email/verify", new { email, code })).StatusCode;
        async Task Start() { f.Clock.Now += TimeSpan.FromMinutes(2); Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/v1/auth/email/start", new { email })).StatusCode); }
        await Start(); string bad = f.Mail.Code == "000000" ? "000001" : "000000";
        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, await Try(bad));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(f.Mail.Code)); // 5 yanlıştan sonra doğrusu da geçmez
        await Start(); f.Clock.Now += TimeSpan.FromMinutes(11);
        Assert.Equal(HttpStatusCode.BadRequest, await Try(f.Mail.Code)); // süresi doldu
        await Start();
        Assert.Equal(HttpStatusCode.OK, await Try(f.Mail.Code));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(f.Mail.Code)); // ikinci kez kullanılmaz
    }

    [Fact]
    public async Task Gonderim_AdresBasina_Dakikada1_Saatte5()
    {
        using var f = new App(); var c = f.CreateClient(); string email = NewMail();
        async Task<HttpStatusCode> Start() => (await c.PostAsJsonAsync("/v1/auth/email/start", new { email })).StatusCode;
        Assert.Equal(HttpStatusCode.OK, await Start());
        Assert.Equal(HttpStatusCode.TooManyRequests, await Start());
        for (int i = 0; i < 4; i++) { f.Clock.Now += TimeSpan.FromSeconds(61); Assert.Equal(HttpStatusCode.OK, await Start()); }
        f.Clock.Now += TimeSpan.FromSeconds(61); Assert.Equal(HttpStatusCode.TooManyRequests, await Start());
        f.Clock.Now += TimeSpan.FromHours(1); Assert.Equal(HttpStatusCode.OK, await Start());
    }

    [Fact]
    public async Task GecersizAdres_KapaliPosta_ve_IkinciAdres_Reddedilir()
    {
        using var f = new App(); var c = f.CreateClient();
        foreach (var bad in new[] { null, "", "a", "a@b", "a b@c.com", "a@b.com\r\nBcc: x@y.com", "\"a\"@b.com", "a@b.com,c@d.com", new string('a', 250) + "@b.com" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/v1/auth/email/start", new { email = bad })).StatusCode);
        var g = await Json(await c.PostAsJsonAsync("/v1/auth/guest", new { name = "Ucuncu" })); Use(c, g);
        Assert.Equal(HttpStatusCode.OK, (await Verify(f, c, NewMail())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Verify(f, c, NewMail())).StatusCode); // köy zaten bağlı
        f.Mail.Works = false; Assert.Equal(HttpStatusCode.BadGateway, (await c.PostAsJsonAsync("/v1/auth/email/start", new { email = NewMail() })).StatusCode);
        f.Mail.On = false; Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.PostAsJsonAsync("/v1/auth/email/start", new { email = NewMail() })).StatusCode);
    }

    [Fact]
    public async Task MagazaSayfalari_Acilir_BaskaSiteyeGomulemez()
    {
        using var f = new App(); var c = f.CreateClient();
        foreach (var p in new[] { "/gizlilik.html", "/kosullar.html", "/hesap-sil.html", "/hesap-sil.js" })
        {
            var r = await c.GetAsync(p);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        }
    }
}
