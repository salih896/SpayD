using System.Collections;
using System.Text;
using UnityEngine;

namespace GameClient
{
    /// <summary>E-posta ile giriş (approved #195): parola yok, 6 haneli kod. Misafir köyü adrese bağlanır; adres başka köydeyse o köy açılır.</summary>
    public sealed partial class VillageBootstrap
    {
        private static string SrvEmail { get => PlayerPrefs.GetString("srv_email", ""); set { PlayerPrefs.SetString("srv_email", value ?? ""); PlayerPrefs.Save(); } }
        private string mailInput = "", codeInput = "";
        private bool mailBusy, codeSent, confirmOut;
        private SrvResp mailFound; // adreste başka köy var: oyuncu onaylayınca açılır

        private void DrawEmail(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            UiTheme.SectionHeaderLayout("E-POSTA İLE GİRİŞ", cw);
            if (SrvEmail.Length > 0)
            {
                GUILayout.Label("<size=14><b>" + SrvEmail + "</b></size>", UiTheme.Card, GUILayout.Width(cw), GUILayout.Height(36));
                GUILayout.Label("<size=12><color=#c8d4e8>Köyün sunucuda saklanır. Bu e-postayla başka telefonda da açabilirsin.</color></size>", GUILayout.Width(cw));
                if (GUILayout.Button(confirmOut ? "Emin misin? Çıkmak için tekrar bas" : "Bu telefondan çıkış yap", GUILayout.Width(Mathf.Min(cw, 420f)), H)) { if (confirmOut && !mailBusy) StartCoroutine(SignOut()); confirmOut = !confirmOut; }
                return;
            }
            if (mailFound != null)
            {
                bool empty = string.IsNullOrEmpty(mailFound.name);
                GUILayout.Label("<size=14>Bu e-postada kayıtlı köy: <b>" + (empty ? "Yeni köy" : mailFound.name) + "</b>    Sv " + Mathf.Max(1, mailFound.level) + "</size>", UiTheme.Card, GUILayout.Width(cw), GUILayout.Height(36));
                GUILayout.Label("<size=13><color=#ffb070>O köyü açarsan bu telefondaki bağlanmamış köye (Sv " + g.Level + ") geri dönemezsin.</color></size>", GUILayout.Width(cw));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("O köyü aç", UiTheme.BtnGreen, W, H) && !mailBusy) StartCoroutine(OpenFound());
                if (GUILayout.Button("Vazgeç", W, H)) mailFound = null;
                GUILayout.EndHorizontal();
                return;
            }
            GUILayout.Label("<size=13>E-postanı bağla: telefonun değişse de köyün kaybolmaz. Parola yok, e-postana 6 haneli kod gelir.</size>", GUILayout.Width(cw));
            GUILayout.BeginHorizontal();
            GUI.enabled = !mailBusy;
            mailInput = GUILayout.TextField(mailInput, 254, GUILayout.Width(Mathf.Min(cw * 0.6f, 460f)), H);
            if (GUILayout.Button(codeSent ? "Yeniden gönder" : "Kod gönder", codeSent ? GUI.skin.button : UiTheme.BtnGreen, W, H)) StartCoroutine(EmailStart());
            GUILayout.EndHorizontal();
            if (codeSent)
            {
                GUILayout.BeginHorizontal();
                codeInput = GUILayout.TextField(codeInput, 6, W, H);
                if (GUILayout.Button("Onayla", UiTheme.BtnGreen, W, H)) StartCoroutine(EmailVerify());
                GUILayout.EndHorizontal();
                GUILayout.Label("<size=12><color=#c8d4e8>Kodu e-postandan yaz. Gelmediyse istenmeyen (spam) klasörüne bak.</color></size>", GUILayout.Width(cw));
            }
            GUI.enabled = true;
        }

        private IEnumerator EmailStart()
        {
            string email = mailInput.Trim();
            if (email.IndexOf('@') < 1) { Notice("E-posta adresi geçersiz"); yield break; }
            mailBusy = true; long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/auth/email/start", "{\"email\":" + J(email) + ",\"lang\":" + J(Lang.Code) + "}", (c, x) => { code = c; r = x; });
            mailBusy = false;
            if (code == 200) { codeSent = true; codeInput = ""; Toast("Kod gönderildi, e-postana bak"); }
            else Notice(MailError(code, r));
        }

        private IEnumerator EmailVerify()
        {
            mailBusy = true; long code = 0; SrvResp r = null;
            yield return Send("POST", "/v1/auth/email/verify", "{\"email\":" + J(mailInput.Trim()) + ",\"code\":" + J(codeInput.Trim()) + "}", (c, x) => { code = c; r = x; });
            mailBusy = false;
            if (code == 401) { srvReady = false; srvNextConnect = 0f; Toast("Yeniden bağlanılıyor, sonra tekrar Onayla'ya bas"); yield break; } // oturum dolmuş: oyun yeniden bağlanır, aynı kod tekrar onaylanır
            if (code != 200) { Notice(MailError(code, r)); yield break; }
            codeSent = false; codeInput = "";
            if (r.playerId != PlayerPrefs.GetString("srv_id", "")) { mailFound = r; yield break; }
            KeepLogin(r);
            Toast("E-postan bağlandı, köyün güvende");
        }

        private static string MailError(long code, SrvResp r) => !string.IsNullOrEmpty(r?.error) ? r.error : code == 0 ? "Sunucuya ulaşılamadı" : code == 429 ? "Çok sık denendi, biraz sonra dene" : "Sunucu hatası " + code;

        private static void KeepLogin(SrvResp r) { PlayerPrefs.SetString("srv_id", r.playerId); PlayerPrefs.SetString("srv_secret", r.secret); SrvEmail = r.email; }

        private IEnumerator OpenFound()
        {
            mailBusy = true; while (srvBusy) yield return null;
            KeepLogin(mailFound); mailFound = null; mailBusy = false;
            Reconnect();
        }

        /// <summary>Köy sunucuda kalır; bu telefonda yeni misafir köy açılır. Gönderilmemiş işlem varsa önce gider.</summary>
        private IEnumerator SignOut()
        {
            mailBusy = true; while (srvBusy) yield return null;
            if (srvReady && pending.Count > 0) yield return Flush();
            mailBusy = false;
            if (pending.Count > 0) { Notice("İşlemler gönderilemedi, bağlantını kontrol edip tekrar dene"); yield break; }
            PlayerPrefs.DeleteKey("srv_id"); PlayerPrefs.DeleteKey("srv_secret"); SrvEmail = "";
            Reconnect();
        }

        /// <summary>Bu cihazdaki giriş değişti: eski köyün kuyruğu yeni köye gitmez, sunucudaki köy yeniden yüklenir.</summary>
        private void Reconnect()
        {
            pending.Clear(); inflightId = null; pendingAdopt = null; srvToken = null; srvReady = false; SaveQueue();
            CloseBattle(); nameInput = null; tab = Tab.Village;
            StartCoroutine(Connect());
        }
    }
}
