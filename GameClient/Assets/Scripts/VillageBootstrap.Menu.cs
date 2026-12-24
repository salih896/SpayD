using System;
using System.IO;
using System.Text;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Progression;
using UnityEngine;

namespace GameClient
{
    /// <summary>Başlangıç ekranı + Ayarlar (approved #130): Genel / Hesap / Yasal; test araçları mağaza sürümünde (STORE_BUILD) yoktur.</summary>
    public sealed partial class VillageBootstrap
    {
        // shortcut: yayıncı bilgileri kullanıcıdan gelecek; boşken ilgili düğme görünmez, mağaza derlemesi uyarır.
        // StoreServerUrl: canlı sunucu (ör. "https://api.alanadin.com"). Boşken mağaza sürümü çevrim dışıdır ve hesap açılamaz.
        public static readonly string StoreServerUrl = "", SupportEmail = "";
        public static string PrivacyUrl => StoreServerUrl.Length > 0 ? StoreServerUrl + "/gizlilik.html" : "";

        // ---------- Başlangıç ekranı ----------
        private bool showTitle = true;

        private void DrawTitle(float w, float h)
        {
            uiRects.Add(new Rect(0, 0, w, h));
            GUI.DrawTexture(new Rect(-500f, -500f, w + 1000f, h + 1000f), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0.22f, 0.14f, 0.08f, 0.30f), 0f, 0f);
            GUI.color = new Color(0.22f, 0.14f, 0.08f, 0.85f); // ortada yumuşak karartma: köy görünür, yazı yine okunur
            GUI.DrawTexture(new Rect(w * 0.5f - h * 0.95f, -h * 0.35f, h * 1.9f, h * 1.7f), FxKit.Glow, ScaleMode.StretchToFill, true);
            GUI.color = Color.white;
            float s = Mathf.Min(h * 0.72f, w * 0.34f), bob = Mathf.Sin(Time.unscaledTime * 1.6f) * 5f;
            for (int k = 0; k < 2; k++)
            {
                var t = k == 0 ? SoldierType.Swordsman : SoldierType.Archer;
                var tex = PreviewIcons.BattleFace(t, g.SoldierLevel(t), g.SoldierAtkElement(t));
                if (tex != null) GUI.DrawTextureWithTexCoords(new Rect(k == 0 ? 0f : w - s, h - s + 6f + (k == 0 ? bob : -bob), s, s), tex, k == 0 ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f), true);
            }
            var st = new GUIStyle(UiTheme.Title) { fontSize = 66, alignment = TextAnchor.MiddleCenter, wordWrap = false, normal = { textColor = new Color(0.30f, 0.12f, 0.02f) } };
            float ty = h * 0.13f + bob * 0.5f;
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; GUI.Label(new Rect(Mathf.Cos(a) * 4f, ty + Mathf.Sin(a) * 4f + 2f, w, 90f), "KÖY SAVUNMASI", st); } // kalın dış çizgi
            st.normal.textColor = new Color(1f, 0.82f, 0.28f);
            GUI.Label(new Rect(0f, ty, w, 90f), "KÖY SAVUNMASI", st);
            GUI.Label(new Rect(0f, h * 0.13f + 92f, w, 30f), "<size=17>" + Lang.Raw(g.PlayerName) + "   Sv " + g.Level + "</size>", UiTheme.Center);
            float bw = 280f, x = (w - bw) * 0.5f, y = h * 0.46f;
            if (PressBtn(new Rect(x, y, bw, 72f), "<size=26><b>OYNA</b></size>", UiTheme.BtnUpgrade)) { showTitle = false; if (IntroDue) StartIntro(); }
            Shine(new Rect(x, y, bw, 72f));
            if (online && SrvEmail.Length == 0) { if (PressBtn(new Rect(x, y + 84f, bw, 46f), "<size=17><b>E-posta ile giriş</b></size>", UiTheme.BtnGreen)) OpenMenu(1); y += 54f; }
            if (PressBtn(new Rect(x, y + 88f, bw, 50f), "<size=18>Ayarlar</size>", GUI.skin.button)) OpenMenu(0);
            if (PressBtn(new Rect(x, y + 148f, bw, 42f), "<size=15>Gizlilik ve koşullar</size>", GUI.skin.button)) OpenMenu(2);
            if (PressBtn(new Rect(w - 196f, 12f, 180f, 40f), "<size=15>" + Lang.Name + "  ></size>", GUI.skin.button)) showLang = true;
            GUI.Label(new Rect(0f, h - 44f, w, 40f), "<size=12><color=#c8d4e8>Sürüm " + Application.version + "\nOynayarak kullanım koşullarını kabul edersin.</color></size>", UiTheme.Center);
        }

        // ---------- Dil seçimi (approved #134): ilk açılışta kendiliğinden; sonra başlangıç ekranından ya da Ayarlar'dan ----------
        private bool showLang;

        private void DrawLanguagePicker(float w, float h)
        {
            uiRects.Add(new Rect(0, 0, w, h));
            GUI.DrawTexture(new Rect(-500f, -500f, w + 1000f, h + 1000f), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0.14f, 0.09f, 0.05f, 0.82f), 0f, 0f);
            UiTheme.UseFont(true); // bütün alfabeler tek ekranda
            GUI.Label(new Rect(0f, 14f, w, 44f), "<size=28>Dil / Language</size>", UiTheme.Title);
            int rows = (Lang.Codes.Length + 1) / 2;
            float bw = Mathf.Min(300f, (w - 60f) * 0.5f), step = Mathf.Min(70f, (h - 150f) / rows), x = w * 0.5f - bw - 8f;
            for (int i = 0; i < Lang.Codes.Length; i++)
                if (PressBtn(new Rect(x + i % 2 * (bw + 16f), 76f + i / 2 * step, bw, step - 8f), "<size=19>" + Lang.Names[i] + "</size>", Lang.Codes[i] == Lang.Code ? UiTheme.BtnOn : GUI.skin.button))
                { Lang.Choose(Lang.Codes[i]); showLang = false; }
            if (Lang.Chosen && PressBtn(new Rect((w - 180f) * 0.5f, 84f + rows * step, 180f, 44f), "<size=16>Geri</size>", GUI.skin.button)) showLang = false;
        }

        private void OpenMenu(int page) { showTitle = false; tab = Tab.Menu; menuPage = page; legalDoc = null; menuScroll = Vector2.zero; }

        // ---------- Ayarlar ----------
        private int menuPage;
        private string legalDoc, nameInput;
        private bool confirmDelete;

        private void DrawMenu(float w, float h)
        {
            var r = ModalRect(w, h);
            Modal(r, "AYARLAR");
            var area = new Rect(r.x + 14, r.y + 34, r.width - 28, r.height - 44);
            if (showElementInfo)
            {
                if (Btn(new Rect(area.x, area.y, 140, 36), "< Geri")) showElementInfo = false;
                DrawElementInfo(new Rect(area.x, area.y + 44, area.width, area.height - 44));
                return;
            }
#if STORE_BUILD
            string[] pages = { "Genel", "Hesap", "Yasal" };
#else
            string[] pages = { "Genel", "Hesap", "Yasal", "Test" };
#endif
            float tw = (area.width - (pages.Length - 1) * 6f) / pages.Length;
            for (int i = 0; i < pages.Length; i++)
                if (SelBtn(new Rect(area.x + i * (tw + 6f), area.y, tw, 38f), "<size=15>" + pages[i] + "</size>", menuPage == i)) { menuPage = i; legalDoc = null; confirmDelete = false; menuScroll = Vector2.zero; }
            area.yMin += 48f;
            float cw = area.width - 20f; // kaydırma çubuğu payı
            DragScroll(area, ref menuScroll);
            GUILayout.BeginArea(area);
            menuScroll = GUILayout.BeginScrollView(menuScroll);
            float bw = Mathf.Max(150f, (cw - 40f) / 3f);
            GUILayoutOption H = GUILayout.Height(44), W = GUILayout.Width(bw);
            if (menuPage == 1) DrawAccount(cw, W, H);
            else if (menuPage == 2) DrawLegal(cw, W, H);
#if !STORE_BUILD
            else if (menuPage == 3) DrawTestTools(cw, W, H);
#endif
            else DrawGeneral(cw, W, H);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawGeneral(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            UiTheme.SectionHeaderLayout("GÖRÜNTÜ VE SES", cw);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Grafik: " + (GraphicsFx.High ? "Yüksek" : "Düşük"), W, H)) { GraphicsFx.High = !GraphicsFx.High; dirty = true; if (envRoot != null) { Destroy(envRoot.gameObject); envRoot = null; } }
            // dokundukça Tam → Orta → Kısık → Kapalı → Tam; yeni düzey kısa bir sesle duyulur
            if (GUILayout.Button("Ses: " + Sfx.LevelNames[Sfx.SfxLevel], Sfx.On ? UiTheme.BtnOn : GUI.skin.button, W, H)) { Sfx.SfxLevel = (Sfx.SfxLevel + 3) % 4; Sfx.Play(Sfx.Id.Click); }
            if (GUILayout.Button("Müzik: " + Sfx.LevelNames[Sfx.MusicLevel], Sfx.MusicOn ? UiTheme.BtnOn : GUI.skin.button, W, H)) Sfx.MusicLevel = (Sfx.MusicLevel + 3) % 4;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Gün/Gece: " + new[] { "Büyülü gece", "Gerçek saat", "Hep gündüz" }[DayCycle.Mode], W, H)) DayCycle.Mode = (DayCycle.Mode + 1) % 3;
            if (GUILayout.Button("Kaydet", W, H)) { LastSave(); Toast("Kaydedildi"); }
            if (GUILayout.Button("Başlangıç ekranı", W, H)) { LastSave(); tab = Tab.Village; showTitle = true; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dil / Language: " + Lang.Name, UiTheme.BtnOn, W, H)) showLang = true;
            if (GUILayout.Button("Bildirimler: " + (Notify.On ? "Açık" : "Kapalı"), Notify.On ? UiTheme.BtnOn : GUI.skin.button, W, H)) Notify.On = !Notify.On;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Titreşim: " + (VibrateOn ? "Açık" : "Kapalı"), VibrateOn ? UiTheme.BtnOn : GUI.skin.button, W, H)) VibrateOn = !VibrateOn;
            if (GUILayout.Button("Element adı: " + (ElementTags ? "Açık" : "Kapalı"), ElementTags ? UiTheme.BtnOn : GUI.skin.button, W, H)) ElementTags = !ElementTags;
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            UiTheme.SectionHeaderLayout("OYUN", cw);
            GUILayout.Label("<size=14>Savaşlar <b>" + g.BattlesFought + "</b>    Zafer <b>" + g.BattlesWon + "</b>    Yıldız <b>" + g.TotalStars + "</b>    Araştırma <b>" + g.Research.Done.Count + "/" + ResearchCatalog.All.Count + "</b></size>", UiTheme.Card, GUILayout.Width(cw), GUILayout.Height(36));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Kendi köyüne saldır", UiTheme.BtnRed, W, H)) { if (TestArmyCount() == 0) FillTestArmy(); tab = Tab.TestArmy; scrollPos = Vector2.zero; }
            if (GUILayout.Button("Element bilgisi", W, H)) showElementInfo = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=12><color=#c8d4e8>Savunmanı dene: askerleri sen seç, ödül yok, ordun harcanmaz. Lonca üyeleri bilgisayar tarafından yönetilir.</color></size>", GUILayout.Width(cw));
            GUILayout.Space(8);
            UiTheme.SectionHeaderLayout("SON OLAYLAR", cw);
            var sb = new StringBuilder();
            foreach (var l in log) sb.Append("• ").Append(l).Append('\n');
            GUILayout.Label("<size=13>" + (sb.Length > 0 ? sb.ToString().TrimEnd('\n') : "Henüz olay yok") + "</size>", UiTheme.Card, GUILayout.Width(cw));
        }

        private string MyId => online ? PlayerPrefs.GetString("srv_id", "") : g.PlayerId; // destek için; giriş anahtarı değildir

        private void DrawAccount(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            UiTheme.SectionHeaderLayout(online && SrvEmail.Length > 0 ? "HESAP" : "MİSAFİR HESAP", cw);
            GUILayout.Label("<size=14><b>" + Lang.Raw(g.PlayerName) + "</b>    Sv " + g.Level + "    Kupa " + g.Trophies + "\n<size=12>Oyuncu kimliği: " + MyId + "</size></size>", UiTheme.Card, GUILayout.Width(cw), GUILayout.Height(56));
            GUILayout.BeginHorizontal();
            nameInput = GUILayout.TextField(nameInput ?? g.PlayerName, GameState.MaxNameLength, W, H);
            if (GUILayout.Button("Adı değiştir", UiTheme.BtnGreen, W, H)) { if (g.TrySetPlayerName(nameInput, out var err)) { Sync("name " + nameInput); nameInput = g.PlayerName; LastSave(); Toast("Adın: " + g.PlayerName); } else Notice(err); }
            if (GUILayout.Button("Kimliği kopyala", W, H)) { GUIUtility.systemCopyBuffer = MyId; Toast("Oyuncu kimliği kopyalandı"); }
            GUILayout.EndHorizontal();
            if (online) DrawEmail(cw, W, H);
            else GUILayout.Label("<size=12><color=#c8d4e8>İlerlemen yalnızca bu cihazda saklanır. Oyunu silersen ya da cihaz değiştirirsen ilerleme kaybolur.</color></size>", GUILayout.Width(cw));
            GUILayout.Space(10);
            UiTheme.SectionHeaderLayout("HESAP SİLME", cw);
            GUILayout.Label("<size=13>" + (online ? "Köyün, adın, savaş kayıtların ve e-postan sunucudan, tüm ayarların bu cihazdan kalıcı olarak silinir. Geri alınamaz." : "Oyuncu adın, kimliğin, köyün, elmasların ve tüm ayarların bu cihazdan kalıcı olarak silinir. Geri alınamaz.") + "</size>", GUILayout.Width(cw));
            if (!confirmDelete) { if (GUILayout.Button("Hesabımı ve verilerimi sil", UiTheme.BtnRed, GUILayout.Width(Mathf.Min(cw, 420f)), H)) confirmDelete = true; return; }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Vazgeç", UiTheme.BtnGreen, W, H)) confirmDelete = false;
            if (GUILayout.Button("EVET, HER ŞEYİ SİL", UiTheme.BtnRed, W, H)) { confirmDelete = false; if (online) StartCoroutine(DeleteServerAccount()); else DeleteAccount(); }
            GUILayout.EndHorizontal();
        }

        /// <summary>Tüm kayıt dosyaları (yedek ve bozuk kopyalar dahil) ve ayarlar silinir, yeni kimlikle baştan başlanır.</summary>
        private void DeleteAccount()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Application.persistentDataPath, "save*.txt*")) File.Delete(f);
                string url = PlayerPrefs.GetString("srv_url", "");
                PlayerPrefs.DeleteAll();
                // çevrim içi mod ve sunucu adresi kalır: yeni misafir hesapla bağlanılır (kullanıcı testi 09.12.2026)
                if (url != "") PlayerPrefs.SetString("srv_url", url);
                if (online) PlayerPrefs.SetInt("online", 1);
                srvReady = false; srvToken = null; pending.Clear(); inflightId = null; srvNextConnect = 0; mailInput = codeInput = ""; codeSent = false; mailFound = null;
                PlayerPrefs.Save();
                Lang.Reset();
            }
            catch (Exception e) { Debug.LogException(e); Notice("Silme tamamlanamadı, tekrar dene"); return; }
            nameInput = null; spinSlot = -1; speedJob = null; shopWork = null; questSeen.Clear(); questSeenInit = false;
            NewGameConfirmed();
            popups.Clear();
            popups.Add("Verilerin silindi.\nBu cihazda yeni bir köyle baştan başlıyorsun.");
            tab = Tab.Village; showTitle = true;
        }

        private static readonly string[] LegalNames = { "Gizlilik politikası", "Kullanım koşulları", "Açık kaynak ve lisanslar" };
        private static readonly string[] LegalFiles = { "Legal/privacy", "Legal/terms", "Legal/licenses" };

        private void DrawLegal(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            UiTheme.SectionHeaderLayout("YASAL", cw);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < LegalNames.Length; i++)
                if (GUILayout.Button(LegalNames[i], legalDoc == LegalFiles[i] ? UiTheme.BtnOn : GUI.skin.button, W, H)) { legalDoc = LegalFiles[i]; menuScroll = Vector2.zero; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (PrivacyUrl.Length > 0 && GUILayout.Button("Gizlilik (web)", W, H)) Application.OpenURL(PrivacyUrl);
            if (SupportEmail.Length > 0 && GUILayout.Button("Destek", W, H)) Application.OpenURL("mailto:" + SupportEmail);
            GUILayout.EndHorizontal();
            string legalPath = legalDoc ?? LegalFiles[0];
            var doc = Lang.Code != "tr" ? Resources.Load<TextAsset>(legalPath + "_" + Lang.Code) : null;
            if (doc == null) doc = Resources.Load<TextAsset>(legalPath);
            GUILayout.Label("<size=13>" + (doc != null ? doc.text : "Belge bulunamadı") + "</size>", UiTheme.Card, GUILayout.Width(cw));
            GUILayout.Label("<size=12><color=#c8d4e8>Sürüm " + Application.version + "</color></size>", GUILayout.Width(cw));
        }

#if !STORE_BUILD
        private void DrawTestTools(float cw, GUILayoutOption W, GUILayoutOption H)
        {
            DrawOnlineTools(cw, W, H);
            if (online)
            {
                // hile araçları (XP, kaynak, zaman, hızlı geliştirme) sunucuya gitmez; köy sunucudan ayrışır ve sonraki işlemler reddedilir
                GUILayout.Label("<size=13><color=#ffb070>Çevrim içi modda test araçları kapalı: sunucu bu değişiklikleri kabul etmez. Kullanmak için çevrim içi modu kapat.</color></size>", GUILayout.Width(cw));
                return;
            }
            if (GUILayout.Button((testTowerElements ? "[x]" : "[ ]") + " Kulelere element (test)", testTowerElements ? UiTheme.BtnOn : GUI.skin.button, W, H)) testTowerElements = !testTowerElements;
            UiTheme.SectionHeaderLayout("TEST ARAÇLARI (zaman / kaynak)", cw);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1 dakika", W, H)) Step(60);
            if (GUILayout.Button("+1 saat", W, H)) Step(3600);
            if (GUILayout.Button("+8 saat (çevrimdışı)", W, H)) Step(8 * 3600);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1 gün", W, H) && !online) { g.Advance(86400, DayIndex + 1); FlushLevelUps(); dirty = true; Toast("1 gün geçti (günlük görev/baskın)"); }
            if (GUILayout.Button("+500 XP", W, H)) { AddLevelUpPopups(g.AddXp(500)); dirty = true; }
            if (GUILayout.Button("Kaynak +5000", W, H)) { foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType))) g.Wallet.TryAdd(t, 5000, g.Level, out _, out _); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Sv 30 yap", W, H)) { AddLevelUpPopups(g.AddXp(5000000)); dirty = true; } // 200000 XP yalnızca Sv26'ya yetiyordu
            if (GUILayout.Button("Tüm elementleri aç", W, H))
            {
                int n = 0;
                foreach (var d in ResearchCatalog.All)
                    if ((d.Stat == ResearchStat.TowerAttackElement || d.Stat == ResearchStat.TowerDefenseElement || d.Stat == ResearchStat.SoldierAttackElement || d.Stat == ResearchStat.SoldierDefenseElement) && !g.Research.IsDone(d.Id))
                    { g.Research.ForceComplete(d.Id); n++; }
                LastSave(); Toast(n + " element araştırması açıldı (test)");
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            // hızlı geliştirme: araştırma, yapı, kule, asker seviyeleri ve süren işler tek dokunuşla (kullanıcı isteği 01.12.2026)
            UiTheme.SectionHeaderLayout("HIZLI GELİŞTİRME (test)", cw);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Araştırmalar: hepsi (Sv" + g.Level + "'e kadar)", W, H)) { int n = g.DevFinishResearch(); Dev(n + " araştırma bitti"); }
            if (GUILayout.Button("Araştırmalar +1 seviye", W, H)) { int n = g.DevResearchStep(); Dev(n + " araştırma bitti"); }
            if (GUILayout.Button("Askerler en üst seviye", W, H)) { g.DevSoldiersMax(); Dev("Askerler Sv " + GameRules.MaxStructureLevel(g.Level)); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Yapılar +1 seviye", W, H)) { int n = g.DevBuildingsUp(false); Dev(n + " yapı yükseldi"); }
            if (GUILayout.Button("Yapılar en üst seviye", W, H)) { int n = g.DevBuildingsUp(true); Dev(n + " yapı Sv " + GameRules.MaxStructureLevel(g.Level)); }
            if (GUILayout.Button("Kuleler +1 seviye", W, H)) { int n = g.DevTowersUp(false); Dev(n + " kule yükseldi"); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Kuleler en üst seviye", W, H)) { int n = g.DevTowersUp(true); Dev(n + " kule Sv " + GameRules.MaxStructureLevel(g.Level)); }
            if (GUILayout.Button("Süren işleri bitir", W, H)) { var ev = g.DevFinishAll(DayIndex); FlushLevelUps(); Dev(ev.Count > 0 ? string.Join(", ", ev) : "Süren iş yoktu"); }
            if (GUILayout.Button("Depoları doldur", W, H)) { g.DevFillStorage(); Dev("Depolar dolu"); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Yollar +1 basamak", W, H)) { int n = g.DevRoadsUp(false); Dev(n > 0 ? n + " yol geliştirildi" : "Geliştirilecek yol yok (seviye sınırı)"); }
            if (GUILayout.Button("Yollar en üst basamak", W, H)) { int n = g.DevRoadsUp(true); Dev(n > 0 ? n + " yol en üst basamakta" : "Geliştirilecek yol yok (seviye sınırı)"); }
            if (GUILayout.Button("Elmas +1000", W, H)) { g.Shop.Diamonds = Mathf.Min(1000000, g.Shop.Diamonds + 1000); Dev("Elmas: " + g.Shop.Diamonds); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Lonca en üst seviye", W, H)) { if (g.DevGuildMax()) Dev("Lonca Sv " + Guild.MaxLevel + ", Lonca Askeri Sv " + Guild.MaxHeroLevel + ", +100.000 lonca parası"); else Notice("Önce bir lonca kur ya da katıl"); }
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=12><color=#c8d4e8>Yalnızca deneme için: seviyeler oyuncu seviyesini geçemez (önce \"Sv 30 yap\").</color></size>", GUILayout.Width(cw));
            GUILayout.Space(8);

            if (GUILayout.Button(confirmNew ? "EMİN MİSİN? Tekrar bas: tüm ilerleme silinir" : "Yeni oyun (sil)", UiTheme.BtnRed, GUILayout.Width(Mathf.Min(cw, 420f)), H)) { if (online) Notice("Çevrim içi köy sunucuda: silmek için Hesap → Hesabımı sil"); else if (confirmNew) { confirmNew = false; NewGameConfirmed(); } else confirmNew = true; }
        }
#endif
    }
}
