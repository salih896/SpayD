# Mağaza kontrol listesi ve form cevapları (25.12.2026, çevrim içi sürüm)

Mağazaya giden sürüm internetle oynanır: köy sunucuda saklanır, e-postayla giriş vardır, gerçek oyunculara saldırılır. `ALAN` yerine kendi sunucu adresin gelir, ör. `api.alanadin.com`.

## Koşullar ve durumu

| Mağaza koşulu | Durum |
|---|---|
| Google: hedef API 36, 64 bit, 16 KB sayfa | Hazır |
| Google: imzalı yayın dosyası (AAB) | Senin imza anahtarın gerekiyor |
| Google ve Apple: uygulama içinden hesap silme | Hazır (Ayarlar > Hesap) |
| Google: uygulamayı silmiş kişi için web'den hesap silme | Hazır; sunucu açılınca yayında: `https://ALAN/hesap-sil.html` |
| Gizlilik politikası (web + oyun içi, 10 dil) | Hazır: `https://ALAN/gizlilik.html` |
| Kullanım koşulları (web + oyun içi, 10 dil) | Hazır: `https://ALAN/kosullar.html` |
| Apple: destek sayfası | Hazır: `https://ALAN/` (destek e-postanı kurulum sorar) |
| Apple: gizlilik bildirimi (PrivacyInfo) | Hazır: e-posta, oyuncu kimliği, oyun içeriği; izleme yok |
| Apple 4.8: Apple ile giriş | Gerekmez: yalnız kendi e-posta girişimiz var, Google/Facebook girişi yok |
| Apple 1.2: kullanıcı adları | Hazır: küfür süzgeci (istemci + sunucu), "Uygunsuz ad bildir" düğmesi, destek adresi |
| Çarkın şanslarını gösterme | Hazır (oyun içinde yazıyor) |
| Google: yeni kişisel hesapta 12 kişi, kesintisiz 14 gün kapalı test | **Senin işin, en uzun süren adım** ([kural](https://support.google.com/googleplay/android-developer/answer/14151465)) |

## Play Console: Veri güvenliği formu
- Uygulama kullanıcı verisi topluyor mu? **Evet.** Paylaşıyor mu? **Hayır.** (Kodu gönderen Brevo ile sunucunun durduğu DigitalOcean hizmet sağlayıcıdır; Google bunu paylaşım saymaz.)
- Aktarımda şifreli mi? **Evet** (HTTPS). Kullanıcı verisini sildirebilir mi? **Evet**: `https://ALAN/hesap-sil.html`.
- Toplanan türler (hepsi "toplanıyor"; amaç: **uygulama işlevi** ve **hesap yönetimi**):
  - Kişisel bilgiler > **E-posta adresi**: isteğe bağlı.
  - Kişisel bilgiler > **Ad** (oyuncu takma adı): isteğe bağlı.
  - Kişisel bilgiler > **Kullanıcı kimlikleri** (oyuncu kimliği): zorunlu.
  - Uygulama etkinliği > **Uygulama etkileşimleri** (köy ve savaş kayıtları): zorunlu.
- Konum, kişiler, fotoğraf, cihaz kimliği, reklam kimliği: **Hayır.**

## Play Console: diğer formlar
- Uygulama erişimi: **"Tüm işlevler özel erişim olmadan kullanılabilir"** (oyun misafir olarak açılır; e-posta isteğe bağlı).
- Reklam: **Hayır.** Uygulama içi satın alma: **Hayır** (elmas satışı kapalı).
- Hedef kitle: **13 yaş ve üstü.** Çocuk seçme; Aileler politikası devreye girer.
- İçerik derecelendirme: çizgi film şiddeti **evet**, kan **hayır**, kullanıcılar etkileşir mi **evet** (birbirinin adını ve köyünü görür; sohbet yok), konum paylaşımı **hayır**, rastgele öğe **evet** (gerçek para yok), kumar **hayır**.
- İzinler: internet, bildirim (Android 13+ sorar), titreşim.

## App Store Connect
- "Data Used to Track You": **hiçbiri.**
- "Data Linked to You": **Email Address**, **User ID**, **Gameplay Content**. Amaç: yalnız **App Functionality**.
- Şifreleme: yalnız işletim sisteminin HTTPS'i, muaf (pakette bildiriliyor).
- Yaş soruları: çizgi film şiddeti evet (hafif); sohbet hayır; kullanıcı içeriği yalnız takma ad ve köy düzeni; ganimet kutusu hayır (gerçek para yok); reklam hayır.
- İnceleme notu (yapıştır): `No login is required: the game opens as a guest. E-mail sign-in is optional (Settings > Account) and uses a 6-digit code. Account deletion: Settings > Account > Delete my account and data. An Internet connection is required.`

## Senden gerekenler
Sırayla ve tek listede: [YAPILACAKLAR.md](../YAPILACAKLAR.md).

## Kontrol edilmemiş olanlar
- Gerçek telefonda uzun deneme. iOS'ta hiç çalıştırılmadı (Mac gerekiyor).
- Brevo ile gerçek posta gönderimi (anahtar yok; akış bu bilgisayarda denendi).
- Gizlilik ve koşul metinlerini bir hukukçu okumadı.
