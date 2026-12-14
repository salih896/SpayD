# Yayın adımları: senin yapacakların (15.12.2026)

Oyun tarafı hazır. Aşağıdakiler kimlik, para ya da parola istediği için yalnız senin yapabileceğin işler. Sıra önemli.

## A. Önce 3 karar (bana yaz, gerisini ben koda koyarım)
1. **Oyunun adı.** Şu an "Köy Savunması" (çalışma adı). Mağazada aynı adda oyun var mı diye ara.
2. **Paket kimliği.** Şu an `com.gamestudio.koysavunmasi`. İlk yayından sonra asla değişmez. Öneri: kendi adın ya da markanla başlasın, ör. `com.markan.koysavunmasi`.
3. **Destek e-postası.** Mağaza sayfasında herkese görünür. Kişisel adresini değil, oyun için yeni bir adres aç.

## B. Google Play (Android)
1. play.google.com/console adresinde geliştirici hesabı aç (tek seferlik ücret, kimlik doğrulama).
2. **12 test kullanıcısı bul.** Yeni kişisel hesapta 12 kişi 14 gün boyunca kapalı testte kalmadan yayın izni verilmiyor. En uzun süren adım bu, ilk iş bunu başlat.
3. Gizlilik sayfasını yayınla: `docs/store/gizlilik.html` tek dosya, 10 dil. Ücretsiz bir siteye (ör. GitHub Pages) koy, adresini bana yaz.
4. İmza anahtarını üret (komut KONTROL-LISTESI'nde). Parolayı kimseye, bana da yazma. Anahtarın yedeğini iki yere koy.
5. Unity'de `Tools > Android > AAB Olustur (Play)`. Çıkan dosyayı konsola yükle.
6. Mağaza sayfası: metinler `MAGAZA-METNI.md`, simge ve afiş `play-*.png`, ekran görüntüleri `ekran/play-tr` ve `ekran/play-en`, tablet için `ekran/ipad-*`.
7. Formlar (veri güvenliği, yaş, hedef kitle): cevaplar `KONTROL-LISTESI.md` içinde hazır.

## C. App Store (iPhone, iPad)
1. developer.apple.com üyeliği al (yıllık ücret).
2. Mac ve Xcode 26 gerekir. Mac yoksa aylık bulut Mac kiralanabilir (ücretli, karar senin).
3. Unity'de `Tools > iOS > Xcode Projesi Olustur`, klasörü Mac'te aç, hesabını seç, Archive > yükle.
4. Ekran görüntüleri: `ekran/iphone-*` (6,9 inç) ve `ekran/ipad-*` (13 inç). Alt başlık ve anahtar kelimeler `MAGAZA-METNI.md` sonunda.
5. Önce TestFlight ile kendi telefonunda dene, sonra incelemeye gönder.

## D. Yayından önce mutlaka
- Gerçek telefonda bir saat oyna: ısınma, pil, dokunma, bildirim, uygulamayı kapatıp açınca kayıt.
- Gizlilik ve kullanım koşullarını bir hukukçuya okut.
- Elmas satışı istiyorsan: `ELMAS-SATIS-REHBERI.md`. Satışsız yayınlamak da mümkün ve daha hızlı; satış sonradan güncellemeyle eklenir.

## Bu sürümde ne yok
Gerçek oyunculara saldırı, sıralama, davet ve elmas satışı mağaza sürümünde kapalı, çünkü hepsi internette çalışan ücretli bir sunucu istiyor (Aşama 7d). Rakip köyler ve lonca üyeleri bilgisayar; oyun bunu kullanım koşullarında yazıyor.
