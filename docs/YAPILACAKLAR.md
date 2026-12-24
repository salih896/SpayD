# Yapılacaklar: oyunu yayına çıkarmak için senin işlerin (25.12.2026)

**Kısa cevap:** oyun bugün herkese açık yayınlanamaz, ama bugün **Google Play kapalı testine** başlayabilir. Google, yeni kişisel hesaplardan önce 12 kişiyle kesintisiz 14 gün test istiyor. Bugün başlarsan herkese açık yayın en erken **ocak ortası** olur.

**Kural:** kart, parola, doğrulama kodu ve API anahtarını hiçbir yere, bana da yazma.

## Bugün (sırayla)

### 1. Bana 4 cevap yaz
- [ ] **"Gönder"**: gece yaptıklarımı GitHub'a göndereyim. Sunucu kodu oradan indiği için ilk iş bu.
- [ ] **Oyunun adı.** Şu an "Köy Savunması". Önce mağazalarda aynı adda oyun var mı diye ara.
- [ ] **Paket kimliği.** Şu an `com.gamestudio.koysavunmasi`. İlk yüklemeden sonra bir daha değişmez.
- [ ] **Destek e-postası.** Mağazada herkes görür; kişisel adresini değil, oyun için yeni bir adres aç.

### 2. Google Play hesabı aç
- [ ] https://play.google.com/console → "Kişisel" hesap, tek seferlik ücret (yaklaşık 25 $), kimlik doğrulama. Doğrulama zaman alabilir, o yüzden erken başla.

### 3. 12 test kullanıcısı bul
- [ ] Android telefonu ve Gmail adresi olan **en az 12 kişi** (15 kişi bulursan daha güvenli). Gmail adreslerini bir listeye yaz. Bu kişiler 14 gün boyunca testten çıkmamalı.

### 4. Alan adı al (yılda yaklaşık 10-20 $)
- [ ] Cloudflare ya da Namecheap'ten oyunun adına uygun bir alan adı.

### 5. Sunucuyu aç (aylık yaklaşık 30 $ + KDV)
- [ ] https://www.digitalocean.com → hesap, kart, iki adımlı giriş.
- [ ] **Veritabanı:** PostgreSQL 16, bölge **Frankfurt**, Basic 1 GB, adı `koy-db`.
- [ ] **Sunucu:** Droplet, bölge **Frankfurt**, Ubuntu 24.04, Basic 2 GB, "Backups" açık.
- [ ] koy-db > Settings > Trusted sources → yalnız bu sunucuyu ekle.
- [ ] Alan adının DNS ayarına kayıt ekle: tür **A**, ad **api**, değer sunucunun IP adresi. Cloudflare'de bulut **gri** olsun.

### 6. E-posta kodları için Brevo hesabı aç (ücretsiz, günde 300 posta)
- [ ] https://www.brevo.com → hesap aç, alan adını ekle, gösterdiği DNS kayıtlarını alan adına yaz, "doğrula".
- [ ] SMTP & API bölümünde bir API anahtarı oluştur. 7. adımda sunucuya yapıştıracaksın.

### 7. Sunucuyu kur
- [ ] DigitalOcean > Droplets > sunucun > **Console**. Şunu yapıştır, Enter:

  `curl -fsSL https://raw.githubusercontent.com/salih896/SpayD/feature/combat-prototype/Server/deploy/kur.sh | bash`

- [ ] Sırayla sorar: alan adı (`api.alanadin.com`), veritabanı adresi, veritabanı parolası, destek e-postası, gönderen adres (`giris@alanadin.com`), Brevo anahtarı. Parola ve anahtar ekranda görünmez.
- [ ] Sonda **"HAZIR: https://..."** yazar. O satırı bana gönder.

**Sonra ben:** sunucu adresini ve destek e-postasını oyuna yazarım, yeni APK veririm. Sen telefonunda e-posta girişini denersin.

## Yayın dosyası ve test

### 8. İmzalı dosyayı üret
- [ ] PowerShell'de:

  `powershell -ExecutionPolicy Bypass -File C:\Users\salih\Documents\GameStudio-repo\Tools\magaza-aab.ps1`

- [ ] İlk seferde bir parola belirlersin (en az 12 karakter, parola yöneticine kaydet). Betik anahtarı `Belgeler\KoyImza` klasörüne koyar. **Bu klasörü iki ayrı yere yedekle.**

### 9. Play Console'a yükle
- [ ] Uygulama oluştur → Kapalı test → çıkan `.aab` dosyasını yükle → test kullanıcılarının listesini ekle → bağlantıyı onlara gönder.
- [ ] Mağaza sayfası: yazılar `docs/store/MAGAZA-METNI.md`, resimler `docs/store/ekran/play-tr` ve `play-en`, simge ve afiş `docs/store/play-*.png`.
- [ ] Formlar (veri güvenliği, yaş, gizlilik adresi, hesap silme adresi): cevapları `docs/store/KONTROL-LISTESI.md` içinde, aynen işaretle.

### 10. 14 gün sonra
- [ ] Play Console'da "Üretim erişimi" iste. Google genelde 7 gün içinde yanıtlar. Onaydan sonra "Yayınla".

## iPhone (App Store)
12 kişi şartı yok, ama Mac gerekiyor.
- [ ] https://developer.apple.com/programs → üyelik (yılda 99 $).
- [ ] Mac ve Xcode 26. Mac'in yoksa aylık kiralık bulut Mac olur; bana yaz, adımlarını çıkarayım.
- [ ] Önce TestFlight ile kendi iPhone'unda dene, sonra incelemeye gönder. Cevaplar yine `KONTROL-LISTESI.md` içinde, resimler `ekran/iphone-*` ve `ekran/ipad-*`.

## Herkese açmadan önce
- [ ] Kendi telefonunda bir saat oyna: ısınma, pil, dokunma, bildirim, kapatıp açınca köyün duruyor mu.
- [ ] Gizlilik ve kullanım koşullarını bir hukukçuya okut. Metinleri ben yazdım, hukuki onayı yok.
- [ ] Elmas satışı şimdilik kapalı. Açmak istersen `docs/store/ELMAS-SATIS-REHBERI.md`; vergi kısmı için bir muhasebeciye sor.

## Toplam masraf
| Ne | Ne kadar |
|---|---|
| Google Play | bir kez yaklaşık 25 $ |
| Sunucu ve veritabanı | ayda yaklaşık 30 $ + KDV |
| Alan adı | yılda yaklaşık 10-20 $ |
| Brevo | ücretsiz (günde 300 postaya kadar) |
| Apple (istersen) | yılda 99 $, ayrıca Mac |

Kesin fiyatı satın alma sayfasında gör.
