using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using UnityEngine;
using UnityEngine.Networking;

namespace GameClient
{
    /// <summary>
    /// Aşama 7b: çevrim içi deneme modu (Ayarlar → Test). Her işlem önce yerelde uygulanır, aynı satır (GameActions biçimi)
    /// kuyruğa girip sunucuya gider; sunucu kendi kurallarıyla yeniden doğrular. Reddederse ya da kayıt başka yerde değiştiyse
    /// sunucunun kaydı yüklenir. Oyuncu saldırısında hedefi ve tohumu sunucu seçer, sonucu sunucu hesaplar.
    /// Çevrim içi köy ayrı dosyadadır (save-online.txt): yerel köy hiç değişmez.
    /// </summary>
    public sealed partial class VillageBootstrap
    {
        private static bool online; // açılışta PlayerPrefs'ten okunur; değişince oyun yeniden yüklenir
        private const string DefaultServerUrl = "http://127.0.0.1:5007"; // test sürümü; mağaza sürümü StoreServerUrl kullanır
#if STORE_BUILD
        private static string ServerUrl => StoreServerUrl;
#else
        // Resources/sunucu.txt (depoya girmez): evdeki bilgisayar sunucusu için derlenen test APK'sı adresi yazmadan bağlanır
        private static string HomeServer { get { var t = Resources.Load<TextAsset>("sunucu"); return t != null ? t.text.Trim() : ""; } }
        private static string ServerUrl => PlayerPrefs.GetString("srv_url", DefaultServerUrl).TrimEnd('/');
#endif
        private string srvUrlEdit; // test araçlarında sunucu adresi (telefon → bilgisayardaki deneme sunucusu)

        [Serializable] private class SrvAct { public long t; public string a; }
        [Serializable] private class SrvActs { public int version; public string id; public SrvAct[] actions; }
        [Serializable]
        private class SrvResp
        {
            public string error, playerId, secret, token, data, battleId, save;
            public int version, failedAt, targetLevel, difficulty, targetSeed, seed, stars, damagePct;
            public bool victory, already, bot;
            public string target, name, code, email; public int extraLoot, count, rank, level; public bool linked;
            public SrvTop[] top; public SrvRaid[] raids;
        }
        [Serializable] private class SrvTop { public string name; public int level, trophies; public bool me, bot; }
        [Serializable] private class SrvRaid { public string id, name, result; public int level; public long at; public bool revenge, bot; }

        private string srvToken;
        private int srvVersion;
        private readonly List<SrvAct> pending = new List<SrvAct>();
        private bool srvBusy, srvReady;
        private string srvStatus = "";
        private float srvNextFlush;
        private string onlineBattleId;
        private static long srvClockOffset; // sunucu saati - telefon saati (sn), her yanıtta güncellenir
        private string inflightId; private int inflightN; // bağlantı koptuysa aynı paket aynı kimlikle yeniden gider (sunucu ikinci kez işlemez)
        private SrvResp pendingAdopt; // köy düzeni ya da savaş açıkken gelen sunucu kaydı: kapanınca yüklenir
        private float srvNextConnect; // bağlantı yoksa 5 sn'de bir yeniden dener

        /// <summary>Gönderilmemiş işlemler diske: uygulama kapanıp açılınca (Android arka planda kapatabilir) kaybolmasın.</summary>
        private void SaveQueue()
        {
            PlayerPrefs.SetString("srv_queue", JsonUtility.ToJson(new SrvActs { version = srvVersion, id = inflightId, actions = pending.ToArray() }));
            PlayerPrefs.SetInt("srv_qn", inflightN);
            PlayerPrefs.Save();
        }

        private void LoadQueue()
        {
            pending.Clear(); inflightId = null;
            var q = JsonUtility.FromJson<SrvActs>(PlayerPrefs.GetString("srv_queue", "{}"));
            if (q?.actions == null || q.actions.Length == 0) return;
            pending.AddRange(q.actions); srvVersion = q.version;
            inflightId = string.IsNullOrEmpty(q.id) ? null : q.id; inflightN = Math.Min(PlayerPrefs.GetInt("srv_qn", 0), pending.Count);
            if (inflightN <= 0) inflightId = null;
        }

#if STORE_BUILD
        private static void ReadOnlineFlag() { online = StoreServerUrl.Length > 0; } // adres yoksa çevrim dışı sürüm: oyun "BAĞLANTI YOK" ekranında kilitlenmesin
#else
        private static void ReadOnlineFlag()
        {
            // yeni ev sunucusu adresi bir kez uygulanır: telefonda kalmış eski deneme adresi onu ezmesin, sonradan elle değiştirilebilsin
            if (HomeServer.Length > 0 && PlayerPrefs.GetString("srv_home", "") != HomeServer)
            {
                PlayerPrefs.SetString("srv_home", HomeServer); PlayerPrefs.SetString("srv_url", HomeServer); PlayerPrefs.SetInt("online", 1); PlayerPrefs.Save();
            }
            online = PlayerPrefs.GetInt("online", 0) == 1;
        }
#endif

        /// <summary>Başarılı yerel işlemin satırını sunucu kuyruğuna ekler (çevrimdışı modda hiçbir şey yapmaz).</summary>
        private void Sync(string line)
        {
            if (!online) return;
            pending.Add(new SrvAct { t = NowUnix, a = line });
            SaveQueue();
            srvNextFlush = Mathf.Min(srvNextFlush, Time.unscaledTime + 1f);
        }

        private static string Pos(GameCore.Grid.GridPos p) => p.X + " " + p.Y;

        /// <summary>Hızlandırma parşömeninin işi: çalışan işler listesindeki sırasıyla anılır.</summary>
        private string SpeedLine(int i, object work)
        {
            if (ReferenceEquals(work, g.Queue)) return "usespeed " + i + " queue";
            if (work is UpgradeJob j) return "usespeed " + i + " job " + g.Jobs.IndexOf(j);
            for (int k = 0; k < g.Research.Active.Count; k++) if (ReferenceEquals(g.Research.Active[k], work)) return "usespeed " + i + " res " + k;
            return "usespeed " + i + " ?";
        }

        private void OnlineStart() { if (!online) return; LoadQueue(); StartCoroutine(Connect()); }

        /// <summary>Her karede: bekleyen işlemleri birkaç saniyede bir gönderir; savaşta ve köy düzeninde bekler.</summary>
        private void OnlineTick()
        {
            if (!online) return;
            var reach = Application.internetReachability;
            bool noNet = reach == NetworkReachability.NotReachable;
            if (reach != lastReach) { lastReach = reach; srvNextConnect = 0f; srvNextPing = 0f; } // Wi-Fi/mobil değişti: hemen dene
            if (srvReady && noNet) { srvReady = false; srvStatus = "İnternet bağlantısı yok"; } // oyun hemen kilitlenir (approved #151)
            if (srvBusy) return;
            if (!srvReady) { if (!noNet && Time.unscaledTime >= srvNextConnect) StartCoroutine(Connect()); return; }
            if (pendingAdopt != null && sim == null && draft == null) { var r = pendingAdopt; pendingAdopt = null; Adopt(r.data, r.version); }
            if (pending.Count > 0 && sim == null && Time.unscaledTime >= srvNextFlush) StartCoroutine(Flush());
            else if (pending.Count == 0 && Time.unscaledTime >= srvNextPing) StartCoroutine(Ping());
        }

        /// <summary>Çevrim içi modda sunucu bağlantısı yoksa oyun oynanmaz (approved #151: çevrim dışı oyun yok).</summary>
        private bool Locked => online && !srvReady;
        private float srvNextPing;
        private NetworkReachability lastReach;

        /// <summary>Boştayken 10 sn'de bir sunucu yoklanır: sunucu düşerse oyun kilitlenir.</summary>
        private IEnumerator Ping()
        {
            srvBusy = true; srvNextPing = Time.unscaledTime + 10f;
            long code = 0;
            SrvResp r = null;
            yield return Send("GET", "/v1/ping", null, (c, x) => { code = c; r = x; }, 5);
            if (code == 200 && r.version != srvVersion && pending.Count == 0 && sim == null) // köy sunucuda değişti (saldırı, davet ödülü): yeni kayıt alınır
            {
                yield return Send("GET", "/v1/save", null, (c, x) => { code = c; r = x; }, 8);
                if (code == 200 && pending.Count == 0 && !string.IsNullOrEmpty(r.data)) Adopt(r.data, r.version);
            }
            srvBusy = false;
            if (code == 401) { srvReady = false; srvNextConnect = 0f; }
            else if (code != 200 && online) { srvReady = false; srvStatus = "Sunucuya ulaşılamadı"; srvNextConnect = 0f; }
        }

        private IEnumerator Send(string method, string path, string json, Action<long, SrvResp> done, int timeout = 15)
        {
            using (var req = new UnityWebRequest(ServerUrl + path, method))
            {
                if (json != null) { req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)); req.SetRequestHeader("Content-Type", "application/json"); }
                req.downloadHandler = new DownloadHandlerBuffer();
                if (srvToken != null) req.SetRequestHeader("Authorization", "Bearer " + srvToken);
                req.timeout = timeout;
                yield return req.SendWebRequest();
                if (long.TryParse(req.GetResponseHeader("X-Server-Time"), out long st)) srvClockOffset = st - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                SrvResp r = null;
                string body = req.downloadHandler.text;
                if (!string.IsNullOrEmpty(body) && body[0] == '{') try { r = JsonUtility.FromJson<SrvResp>(body); } catch (Exception) { }
                done(req.result == UnityWebRequest.Result.ConnectionError ? 0 : req.responseCode, r ?? new SrvResp());
            }
        }

        private static string J(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        /// <summary>Misafir hesap (kimlik + gizli anahtar bu cihazda) → oturum → sunucudaki köy (yoksa yeni köy).</summary>
        private IEnumerator Connect()
        {
            srvBusy = true; srvStatus = "Sunucuya bağlanıyor..."; srvNextConnect = Time.unscaledTime + 3f;
            long code = 0; SrvResp r = null;
            string id = PlayerPrefs.GetString("srv_id", ""), secret = PlayerPrefs.GetString("srv_secret", "");
            if (id.Length > 0)
            {
                yield return Send("POST", "/v1/auth/login", "{\"playerId\":" + J(id) + ",\"secret\":" + J(secret) + "}", (c, x) => { code = c; r = x; }, 5);
                if (code == 200) SrvEmail = r.email;
                if (code == 401) // hesap silinmiş ya da bu cihazın girişi düşmüş: yeni misafir köy; e-postalı köye girişle dönülür
                {
                    id = ""; pending.Clear(); inflightId = null; SaveQueue();
                    if (SrvEmail.Length > 0) popups.Add("Bu telefondaki giriş geçersiz oldu.\nKöyün silinmediyse Ayarlar > Hesap bölümünden e-postanla yeniden girebilirsin.");
                    SrvEmail = "";
                }
            }
            if (id.Length == 0)
            {
                yield return Send("POST", "/v1/auth/guest", "{\"name\":\"Oyuncu\"}", (c, x) => { code = c; r = x; }, 5);
                if (code == 200) { PlayerPrefs.SetString("srv_id", r.playerId); PlayerPrefs.SetString("srv_secret", r.secret); PlayerPrefs.Save(); }
            }
            if (code != 200) { Offline(code, r, "Giriş"); yield break; }
            srvToken = r.token;
            yield return Send("GET", "/v1/save", null, (c, x) => { code = c; r = x; }, 8);
            if (code == 200 && string.IsNullOrEmpty(r.data)) yield return Send("POST", "/v1/save/new", null, (c, x) => { code = c; r = x; });
            if (code != 200) { Offline(code, r, "Kayıt"); yield break; }
            if (pending.Count > 0)
            {
                // gönderilmemiş işlemler önce gider (sürüm tutmazsa sunucu 409 verir, kaydı yüklenir); sunucu kaydı hemen yüklenseydi kaybolurlardı
                srvReady = true; srvBusy = false; srvStatus = "Bekleyen işlemler gönderiliyor (" + pending.Count + ")"; srvNextFlush = 0f;
                yield break;
            }
            int foughtBefore = g.BattlesFought;
            Adopt(r.data, r.version);
            if (g.BattlesFought > foughtBefore) Notice("Yarım kalan saldırın yenilgi sayıldı (uygulama savaşta kapandı).");
            srvReady = true; srvBusy = false; srvStatus = "Çevrim içi";
        }

        private void Offline(long code, SrvResp r, string what)
        {
            srvBusy = false; srvReady = false;
            srvStatus = code == 0 ? "Sunucuya ulaşılamadı" + (pending.Count > 0 ? ", işlemler bekliyor (" + pending.Count + ")" : "") : what + " hatası (" + code + ")" + (r.error != null ? ": " + r.error : "");
            // ayrı bildirim yok: kilit ekranı durumu gösterir (approved #151)
        }

        /// <summary>Bağlantı yokken her şeyin yerine çizilir; oyun oynanmaz.</summary>
        private void DrawLock(float w, float h)
        {
            RD(new Rect(0, 0, w, h), new Color(0.17f, 0.11f, 0.06f, 0.92f), 0f, 0f);
            float bw = Mathf.Min(560f, w - 40f), x = (w - bw) * 0.5f, y = h * 0.28f;
            GUI.Label(new Rect(x, y, bw, 50f), "<size=30><b>BAĞLANTI YOK</b></size>", UiTheme.Title);
            GUI.Label(new Rect(x, y + 56f, bw, 70f), "<size=16>Oyun yalnızca internete bağlıyken oynanır.\n" + (srvStatus ?? "") + "</size>", UiTheme.Center);
            bool noNet = Application.internetReachability == NetworkReachability.NotReachable;
            string btn = srvBusy ? "Bağlanıyor..." : noNet ? "İnterneti aç" : "Yeniden bağlan";
            if (PressBtn(new Rect(x + bw * 0.2f, y + 140f, bw * 0.6f, 60f), "<size=20><b>" + btn + "</b></size>", UiTheme.BtnUpgrade) && !srvBusy && !noNet) StartCoroutine(Connect());
#if !STORE_BUILD // yanlış adreste kalmamak için
            if (PressBtn(new Rect(x + bw * 0.2f, y + 214f, bw * 0.6f, 44f), "Çevrim içi modu kapat (test)", GUI.skin.button)) SetOnline(false);
#endif
        }

        /// <summary>Sunucunun kaydını yükler; kayıttan bu yana geçen süre her zamanki gibi ilerletilir.</summary>
        private void Adopt(string data, int version)
        {
            var ng = GameSave.Load(data, ResourceConfig.CreateDefault(), out long ts);
            if (ng == null) { Notice("Sunucu kaydı okunamadı"); return; }
            if (sim != null || draft != null) { pendingAdopt = new SrvResp { data = data, version = version }; return; }
            srvVersion = version;
            g = ng;
            Tutorial.Advance(g); // rehber adımı yerelde türetilir, sunucu kaydında geride kalabilir
            lastUnix = Math.Min(ts, NowUnix);
            speedJob = null; shopWork = null; selCell = new GameCore.Grid.GridPos(-1, -1);
            view = g.MakeDefense();
            dirty = true;
            LastSave();
        }

        private IEnumerator Flush()
        {
            srvBusy = true;
            if (inflightId == null) { inflightId = Guid.NewGuid().ToString("N"); inflightN = 0; int battles = 0; // sunucu sınırı: 500 işlem, 3 savaş
                while (inflightN < pending.Count && inflightN < 400 && (!GameActions.IsBattle(pending[inflightN].a) || ++battles <= 3)) inflightN++; }
            int n = inflightN;
            var body = new SrvActs { version = srvVersion, id = inflightId, actions = pending.GetRange(0, n).ToArray() };
            long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/actions", JsonUtility.ToJson(body), (c, x) => { code = c; r = x; });
            srvBusy = false;
            if (code != 0) inflightId = null; // yanıt geldi: paket ya işlendi ya reddedildi
            try { FlushResult(code, r, n); } finally { SaveQueue(); }
        }

        private void FlushResult(long code, SrvResp r, int n)
        {
            if (code == 200)
            {
                pending.RemoveRange(0, n);
                srvVersion = r.version; srvStatus = "Çevrim içi";
                if (pending.Count == 0) Adopt(r.data, r.version); // küçük zaman farklarını sunucuya eşitler
            }
            else if ((code == 409 || code == 422) && r.data != null)
            {
                pending.Clear(); inflightId = null;
                Adopt(r.data, r.version);
                Notice("Sunucu işlemi kabul etmedi: " + (r.error ?? "?") + "\nSunucudaki köyün yüklendi.");
            }
            else if (code == 401) { srvReady = false; StartCoroutine(Connect()); }
            else { srvStatus = code == 0 ? "Bağlantı yok, işlemler bekliyor (" + pending.Count + ")" : "Sunucu hatası " + code; srvNextFlush = Time.unscaledTime + 10f; }
        }

        /// <summary>Gerçek saldırı: önce bekleyen işlemler gider, sonra sunucu hedefi ve tohumu seçer.</summary>
        private IEnumerator OnlineAttack(int difficulty, string mode = "", string battleId = null)
        {
            if (!srvReady) { Notice("Çevrim içi: " + srvStatus); yield break; }
            while (srvBusy) yield return null;
            if (pending.Count > 0) { yield return Flush(); if (pending.Count > 0) { Notice("İşlemler gönderilemedi, saldırı başlamadı"); yield break; } }
            srvBusy = true;
            long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/battle/start", "{\"difficulty\":" + difficulty + ",\"mode\":" + J(mode) + (battleId != null ? ",\"battleId\":" + J(battleId) : "") + "}", (c, x) => { code = c; r = x; });
            srvBusy = false;
            if (mode == "scout") scoutT = null; // köy kullanıldı ya da artık açık değil: sunucu yenisini (veya aynısını) gösterir
            if (code != 200) { Notice("Saldırı başlamadı: " + (r.error ?? (code == 0 ? "sunucuya ulaşılamadı" : "hata " + code))); yield break; }
            var t = string.IsNullOrEmpty(r.target) ? TargetGenerator.Listed(r.targetLevel, r.difficulty, r.targetSeed) : BattleCode.ReadTarget(r.target, r.name);
            if (t == null) { Notice("Rakip köy okunamadı"); yield break; }
            StartBattle(t, r.seed);
            if (sim != null) onlineExtraLoot = r.extraLoot;
            if (sim != null) onlineBattleId = r.battleId;
        }

        /// <summary>Saldırı köyünü sunucudan ister (karar #188). next: ücret sunucuda düşer, güncel kayıt gelir.</summary>
        private IEnumerator OnlineScout(bool next)
        {
            if (!srvReady) { scoutError = "Çevrim içi: " + srvStatus; scoutRetryAt = Time.unscaledTime + 5f; yield break; }
            scoutBusy = true;
            while (srvBusy) yield return null;
            if (pending.Count > 0) { yield return Flush(); if (pending.Count > 0) { scoutBusy = false; scoutRetryAt = Time.unscaledTime + 5f; Notice("İşlemler gönderilemedi"); yield break; } }
            srvBusy = true;
            long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/scout", "{\"next\":" + (next ? "true" : "false") + "}", (c, x) => { code = c; r = x; });
            srvBusy = false; scoutBusy = false;
            if (code != 200)
            {
                string err = r?.error ?? (code == 0 ? "sunucuya ulaşılamadı" : "hata " + code);
                if (next) Notice(err); else { scoutError = err; scoutRetryAt = Time.unscaledTime + 5f; }
                yield break;
            }
            if (!string.IsNullOrEmpty(r.save)) { Adopt(r.save, r.version); Sfx.Play(Sfx.Id.Coin, 0.8f); }
            bool real = !string.IsNullOrEmpty(r.target);
            var t = real ? BattleCode.ReadTarget(r.target, r.name) : TargetGenerator.Listed(r.targetLevel, r.difficulty, r.targetSeed);
            if (t == null) { scoutError = "Rakip köy okunamadı"; scoutRetryAt = Time.unscaledTime + 5f; yield break; }
            if (!real) t.PlayerName = OpponentNames[(r.targetSeed & 0x7fffffff) % OpponentNames.Length];
            scoutT = t; scoutReal = real; scoutBot = r.bot; scoutError = null;
        }

        /// <summary>Savaş bitti: komutlar sunucuya gider, sunucu savaşı baştan oynatıp sonucu yazar; köy sunucudakiyle eşitlenir.</summary>
        private int onlineExtraLoot;
        private IEnumerator OnlineFinish(string battleId, string commands, BattleResult local)
        {
            while (srvBusy) yield return null;
            srvBusy = true;
            long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/battle/" + battleId + "/finish", "{\"commands\":" + J(commands) + "}", (c, x) => { code = c; r = x; });
            srvBusy = false;
            if (code != 200)
            {
                // sonuç gitmediyse sunucudaki kayıt esas: savaş ya yazıldı ya 10 dk sonra kapanır
                Notice("Savaş sonucu sunucuya yazılamadı: " + (r.error ?? (code == 0 ? "bağlantı yok" : "hata " + code)) + "\nSunucudaki köyün yükleniyor.");
                yield return Send("GET", "/v1/save", null, (c, x) => { code = c; r = x; });
                if (code == 200 && !string.IsNullOrEmpty(r.data)) Adopt(r.data, r.version);
                yield break;
            }
            if (!r.already && local != null && r.stars != local.Stars || r.damagePct != local.OverallDamagePct)
                Notice("Sunucu sonucu farklı: " + r.stars + " yıldız, %" + r.damagePct + "\nSunucunun sonucu geçerli.");
            Adopt(r.save, r.version);
        }

        /// <summary>Hesap silme (mağaza şartı): sunucu silmeyi onaylamadan cihazdaki kayıt silinmez, "silindi" denmez.</summary>
        private IEnumerator DeleteServerAccount()
        {
            while (srvBusy) yield return null;
            srvBusy = true; long code = 0;
            yield return Send("DELETE", "/v1/account", null, (c, x) => code = c);
            srvBusy = false;
            if (code == 204) DeleteAccount(); else Notice("Silme tamamlanamadı, tekrar dene");
        }

        private void SetOnline(bool on)
        {
            if (on == online) return;
            LastSave(); // çıkılan modun köyü kendi dosyasına
            PlayerPrefs.SetInt("online", on ? 1 : 0); PlayerPrefs.Save();
            online = on;
            pending.Clear(); inflightId = null; srvReady = false; srvToken = null; pendingAdopt = null; srvStatus = "";
            SaveQueue();
            CloseBattle();
            LoadGame();
            view = g.MakeDefense(); dirty = true;
            OnlineStart();
        }

        private void DrawOnlineTools(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            UiTheme.SectionHeaderLayout("ÇEVRİM İÇİ (DENEME)", cw);
            if (GUILayout.Button((online ? "[x]" : "[ ]") + " Çevrim içi mod", online ? UiTheme.BtnOn : GUI.skin.button, W, H)) SetOnline(!online);
            GUILayout.Label("<size=12><color=#c8d4e8>Sunucu: " + ServerUrl + (online ? "   Durum: " + srvStatus + (pending.Count > 0 ? "   Bekleyen: " + pending.Count : "") : "") +
                "\nÇevrim içi köy ayrı saklanır; bu cihazdaki köyün değişmez.</color></size>", GUILayout.Width(cw));
            if (online && !srvReady && !srvBusy && GUILayout.Button("Yeniden bağlan", W, H)) StartCoroutine(Connect());
            srvUrlEdit ??= ServerUrl;
            GUILayout.Label("<size=12><color=#c8d4e8>Sunucu adresi (ör. http://192.168.1.20:5007):</color></size>", GUILayout.Width(cw));
            srvUrlEdit = GUILayout.TextField(srvUrlEdit, 64, W, H);
            if (GUILayout.Button("Adresi kaydet", W, H))
            {
                string u = srvUrlEdit.Trim().TrimEnd('/');
                if (!(u.StartsWith("http://") || u.StartsWith("https://")) || u.Length < 12) Toast("Adres http:// ile başlamalı");
                else
                {
                    PlayerPrefs.SetString("srv_url", u); PlayerPrefs.Save(); srvUrlEdit = u; Toast("Sunucu adresi kaydedildi");
                    if (online && !srvBusy) StartCoroutine(Connect());
                }
            }
        }
    }
}
