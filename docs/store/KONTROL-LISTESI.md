# Mağaza kontrol listesi (03.12.2026)

## Hazır
- Google Play paketi: `Tools > Android > AAB Olustur (Play)`; hedef API 36, arm64, 16 KB sayfa uyumlu, internet izni yok, test araçları yok.
- iOS Xcode projesi: `Tools > iOS > Xcode Projesi Olustur`; iOS 15+, PrivacyInfo, ITSAppUsesNonExemptEncryption=false, 1024 simge.
- Uygulama içi: gizlilik, koşullar, lisanslar, hesap/veri silme, çark şansları.
- Görseller: `play-icon-512.png`, `play-feature-1024x500.png`.

## Senden gerekenler
1. Oyun adı ve paket kimliği (ilk yayından sonra değişmez).
2. Destek e-postası ve herkese açık gizlilik sayfası adresi: `VillageBootstrap.Menu.cs` içindeki `SupportEmail`, `PrivacyUrl`.
3. Google Play Console ve Apple Developer hesabı (ücretli, kimlik doğrulamalı).
4. İmza anahtarı. Parolayı sen belirle, depoya koyma, yedekle (kaybolursa güncelleme zorlaşır):
   `keytool -genkeypair -v -keystore koy.keystore -alias koy -keyalg RSA -keysize 4096 -validity 10000`
   Sonra KOY_KEYSTORE, KOY_KEYSTORE_PASS, KOY_KEY_ALIAS, KOY_KEY_PASS ortam değişkenleriyle AAB üret.
5. iOS derleme ve yükleme için Mac + Xcode 26 (ya da bulut Mac).
6. Telefon ve tablet ekran görüntüleri (gerçek cihazdan).

## Konsol cevapları (bu sürüm için)
- İzinler (12.12.2026): yerel bildirim için POST_NOTIFICATIONS (Android 13+) ve ilk zafer titreşimi için VIBRATE eklendi. Bildirimler cihazda kurulur, veri göndermez.
- Play Veri güvenliği: veri toplanmıyor, paylaşılmıyor. Apple App Privacy: Data Not Collected.
- Reklam: yok. Uygulama içi satın alma: yok. Hesap: yerel misafir, uygulama içinden silinir.
- İçerik derecelendirme: çizgi film tarzı şiddet. Rastgele ödüllü çark var (gerçek para yok): soruda "evet, rastgele öğe" diye doğru cevapla.
- Hedef kitle: 13+ önerilir. Çocuk seçilirse Aileler politikası da geçerli olur.
- Şifreleme: yalnızca işletim sistemi, muaf.

## Yayından önce eksik kalanlar
- Gerçek cihazda deneme (Android ve iOS). Play yeni kişisel hesaplarda kapalı test şartı koyabilir; konsoldan kontrol et.
- Google/Apple girişi ve bulut kaydı: sunucu (Aşama 7). Google girişi eklenirse iOS'ta Apple ile giriş de gerekir.
- Elmas satışı: Play Billing / StoreKit + sunucu doğrulaması. Açılınca veri güvenliği, gizlilik metni ve derecelendirme yeniden doldurulur.
- Gizlilik ve koşul metinleri taslaktır; yayından önce bir hukukçuya okut.
