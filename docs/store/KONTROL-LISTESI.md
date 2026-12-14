# Mağaza kontrol listesi (15.12.2026)

## Hazır
- Google Play paketi: `Tools > Android > AAB Olustur (Play)`; hedef API 36 (31.08.2026'dan beri zorunlu), arm64, 16 KB sayfa uyumlu, oyun kategorisi, test araçları ve çevrim içi "Oyuncular" sekmesi yok.
- iOS Xcode projesi: `Tools > iOS > Xcode Projesi Olustur`; iOS 15+, PrivacyInfo, ITSAppUsesNonExemptEncryption=false, 1024 simge, 10 dil bildirilir.
- Uygulama içi: gizlilik, koşullar, lisanslar, hesap/veri silme, çark şansları.
- Görseller: `play-icon-512.png`, `play-feature-1024x500.png`, `ekran/` klasöründe mağaza ölçülerinde ekran görüntüleri.
- Gizlilik sayfası: `gizlilik.html` (10 dil, tek dosya). Yayınlanmadı; bir siteye koyup adresini yaz.
- Elmas fiyatları ve satış adımları: `ELMAS-SATIS-REHBERI.md`.

## Senden gerekenler (adım adım: `YAYIN-ADIMLARI.md`)
1. Oyun adı ve paket kimliği (ilk yayından sonra değişmez).
2. Destek e-postası ve herkese açık gizlilik sayfası adresi: `VillageBootstrap.Menu.cs` içindeki `SupportEmail`, `PrivacyUrl`.
3. Google Play Console ve Apple Developer hesabı (ücretli, kimlik doğrulamalı).
4. İmza anahtarı. Parolayı sen belirle, depoya koyma, yedekle (kaybolursa güncelleme zorlaşır):
   `keytool -genkeypair -v -keystore koy.keystore -alias koy -keyalg RSA -keysize 4096 -validity 10000`
   Sonra KOY_KEYSTORE, KOY_KEYSTORE_PASS, KOY_KEY_ALIAS, KOY_KEY_PASS ortam değişkenleriyle AAB üret.
5. iOS derleme ve yükleme için Mac + Xcode 26 (ya da bulut Mac).
6. Google Play: yeni kişisel hesapta 12 kişiyle 14 gün kapalı test şart (kaynak: support.google.com/googleplay/android-developer/answer/14151465). 12 Android kullanıcısını şimdiden bul.

## Konsol cevapları (bu sürüm için)
- İzinler (pakette ölçüldü, 15.12.2026): INTERNET ve ACCESS_NETWORK_STATE de var (Unity ağ kodu ekliyor); mağaza sürümünde çevrim içi mod kapalı olduğu için hiçbir yere bağlanılmaz.
- İzinler (12.12.2026): yerel bildirim için POST_NOTIFICATIONS (Android 13+) ve ilk zafer titreşimi için VIBRATE eklendi. Bildirimler cihazda kurulur, veri göndermez.
- Play Veri güvenliği: veri toplanmıyor, paylaşılmıyor. Apple App Privacy: Data Not Collected.
- Reklam: yok. Uygulama içi satın alma: yok. Hesap: yerel misafir, uygulama içinden silinir.
- İçerik derecelendirme: çizgi film tarzı şiddet. Rastgele ödüllü çark var (gerçek para yok): soruda "evet, rastgele öğe" diye doğru cevapla.
- Hedef kitle: 13+ önerilir. Çocuk seçilirse Aileler politikası da geçerli olur.
- Şifreleme: yalnızca işletim sistemi, muaf.
- Apple yaş soruları (Eylül 2026'dan beri zorunlu): sosyal medya hayır, sohbet hayır, kullanıcı içeriği hayır, konum hayır, reklam hayır, ganimet kutusu hayır (gerçek para yok; elmas satışı açılınca evet olur).

## Yayından önce eksik kalanlar
- Gerçek cihazda deneme (Android ve iOS).
- Google/Apple girişi ve bulut kaydı: sunucu (Aşama 7). Google girişi eklenirse iOS'ta Apple ile giriş de gerekir.
- Elmas satışı: Play Billing / StoreKit + sunucu doğrulaması. Açılınca veri güvenliği, gizlilik metni ve derecelendirme yeniden doldurulur.
- Gizlilik ve koşul metinleri taslaktır; yayından önce bir hukukçuya okut.
