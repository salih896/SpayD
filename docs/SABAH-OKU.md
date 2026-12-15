# Sabah oku: senin yapacakların (16.12.2026)

Bu dosya, oyunun yayına çıkması için senin yapman gerekenleri sırayla toplar. Kart, parola ve doğrulama kodlarını hiçbir yere, bana da yazma.

## 1. Sunucu: DigitalOcean (karar #187, aylık yaklaşık 30 $ + KDV)
Nereden: **https://www.digitalocean.com** → "Sign up". Kart ya da PayPal ister, kimlik doğrulaması isteyebilir.

1. Hesabı aç, kartını gir, iki adımlı girişi aç (Settings > Security).
2. **Veritabanı:** Create > Databases > PostgreSQL 16 > bölge **Frankfurt (FRA1)** > Basic, 1 GB (15,15 $/ay). Adı: `koy-db`.
3. **Sunucu:** Create > Droplets > bölge **Frankfurt (FRA1)** > Ubuntu 24.04 > Basic, Regular, 2 GB (12 $/ay). "Backups" açık (haftalık).
4. **Veritabanı izni:** koy-db > Settings > Trusted sources > yalnız az önce açtığın sunucuyu ekle.

## 2. Alan adı (yılda yaklaşık 10-20 $)
Nereden: **Cloudflare** (dash.cloudflare.com > Domain Registration; alan adını maliyet fiyatına satar) ya da **Namecheap** (namecheap.com). Fiyatı satın alırken sayfada gör.

1. Oyuna uygun bir ad al (ör. `koysavunmasi.com`; oyunun adı kesinleşmediyse ona göre seç).
2. DNS ayarında yeni kayıt: tür **A**, ad **api**, değer **sunucunun IP adresi** (DigitalOcean'da Droplets sayfasında yazar).
3. Cloudflare kullanırsan bu kaydın bulutunu **gri (DNS only)** yap. Turuncu olursa oyuncuların gerçek IP'si görünmez ve saldırı sınırları yanlış çalışır.

## 3. Kurulum (5 dakika)
1. **Önce bana "gönder" yaz:** gece yapılanları GitHub'a göndereyim; sunucu kodu oradan indiriyor. Göndermeden kurarsan sunucu eski sürümle kurulur.
2. DigitalOcean > Droplets > sunucun > **Console**. Açılan pencereye şunu yapıştır, Enter:

   `curl -fsSL https://raw.githubusercontent.com/salih896/SpayD/feature/combat-prototype/Server/deploy/kur.sh | bash`

3. Sorulanlar: alan adı (`api.alanadin.com`), veritabanı adresi (koy-db > Connection details > host), veritabanı parolası (ekranda görünmez, yalnız sunucuda kalır).
4. Sonunda "HAZIR" yazmalı. Son satırları bana gönder; sunucu adresini oyuna yazıp yeni APK veririm.

Ayrıntı: `Server/deploy/KURULUM.md`.

## 4. Mağazalar (kendi hızında; ayrıntı `docs/store/YAYIN-ADIMLARI.md`)
1. **Bana 3 karar yaz:** oyunun adı, paket kimliği (şu an `com.gamestudio.koysavunmasi`, yayından sonra değişmez), destek e-postası.
2. **Google Play:** play.google.com/console hesabı (tek seferlik ücret). **12 test kullanıcısını şimdiden bul:** 14 gün kapalı test şartı en uzun süren iş.
3. Gizlilik sayfasını yayınla (`docs/store/gizlilik.html`), imza anahtarını üret (parolayı kimseye yazma).
4. **App Store:** developer.apple.com üyeliği (yıllık ücret). Mac ve Xcode gerekir.
5. **Elmas satışı:** vergi istisnası, Google ödeme profili ve Apple sözleşmeleri: `docs/store/ELMAS-SATIS-REHBERI.md`.

## 5. Bekleyen kararların
- Çarkın (şans çarkı) kuralı: `docs/open-questions.md`.
- Bu gece eklenen "sonraki köy" ücreti: Sv15'e kadar odun deposunun %1'i, sonra altın deposunun %1'i. Sayılar geçici; az ya da çok gelirse söyle.

## Gece yapılanlar
- **Saldırıda tek köy (karar #188):** Kolay/Normal/Zor üç yapay köy kalktı. Artık bir gerçek oyuncunun köyü gösteriliyor: SALDIR ya da "SONRAKİ KÖY" (ücretli). Gerçek oyuncu yoksa "alıştırma köyü" çıkıyor. Köyü sunucu seçiyor, pencereyi kapatıp açmak bedava yeni köy vermiyor. Köy değişirken bulutlar açılıyor, yeni köy kayarak geliyor.
- **Askerlere yeni diyaloglar (karar #189):** kışlada her askere 2 yeni söz; savaşta her asker türü sahaya ilk inişinde başının üstünde nara atıyor (ör. Dev: "KULE NEREDE?"). 9 dile çevrildi.
- **Görsel ve animasyon:** üretilen kaynak simgeleri binadan kaynak çubuğuna uçuyor, çubuk simgesi zıplıyor; Köy Düzeni'nde yerleştirilen ya da yükseltmesi biten bina/kule yere basılıp esneyerek oturuyor.
- **Sesler:** her sesin gürlüğü ölçülüp dengelendi (kılıç savurma duyulmuyordu, patlama çok gürdü). Ayarlarda ses ve müzik için 4 düzey: Kapalı, Kısık, Orta, Tam. Satın almada para sesi.
