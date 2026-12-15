# Canlı sunucu kurulumu: DigitalOcean (karar #187)

Bu klasördeki paket bu bilgisayarda denendi: HTTPS çalışıyor, düz HTTP HTTPS'e yönleniyor, sahte IP başlığıyla hesap açma sınırı aşılamıyor.

## Senin adımların (hepsi DigitalOcean sitesinde, bölge hep **Frankfurt (FRA1)**)
1. **Hesap aç**, kartını kendin gir ve **iki adımlı girişi aç**. Kart, parola ve kodları bana yazma.
2. **Veritabanı:** Databases > Create > PostgreSQL 16 > Basic, 1 GB RAM (aylık 15,15 $). Adı: `koy-db`.
3. **Sunucu:** Droplets > Create > Ubuntu 24.04 > Basic, Regular, 2 GB (aylık 12 $). "Backups" açık, haftalık. Giriş yöntemi olarak parola değil **SSH key** seç (aşağıdaki 6. madde).
4. **Veritabanına yalnız sunucu bağlansın:** koy-db > Settings > Trusted sources > yalnız oluşturduğun sunucuyu ekle.
5. **Alan adı:** bir alan adı al. DNS ayarına `api` adında bir **A kaydı** ekle, değeri sunucunun IP adresi olsun. Sonuç: `api.alanadin.com`. Cloudflare kullanırsan kaydın bulutu **gri (DNS only)** olmalı; turuncu olursa oyuncu IP'leri görünmez ve saldırı sınırları yanlış çalışır.
6. **Kurulum (seçilen yol: konsol, 15.12.2026):** Droplets > sunucun > Console. Açılan pencereye şu tek satırı yapıştır ve Enter'a bas:

   `curl -fsSL https://raw.githubusercontent.com/salih896/SpayD/feature/combat-prototype/Server/deploy/kur.sh | bash`

   Betik alan adını, veritabanı adresini ve parolasını sorar (parola ekranda görünmez, yalnız sunucuda kalır). Sonunda "HAZIR" yazmalı. Ekranın son satırlarını bana gönder.
7. **Güncelleme (sonraki sürümlerde):** aynı konsolda `cd /opt/koy && git pull && cd Server/deploy && docker compose up -d --build`

## Betiğin yaptıkları (`kur.sh`)
1. Sistem güncellemesi, Docker, kendiliğinden güvenlik güncellemesi.
2. Güvenlik duvarı: yalnız 22, 80 ve 443.
3. Kodu GitHub'dan alır, `.env` dosyasını sorduğu bilgilerle kurar; oturum imza anahtarını sunucuda rastgele üretir.
4. Sunucuyu başlatır ve `https://alanadın/v1/health` adresini dener.

## Sonra benim yapacaklarım
1. İstemcide sunucu adresini bu adrese çevirip yeni APK vermek.

## Aylık maliyet
Yaklaşık 30 $ + KDV: sunucu 12 $, veritabanı 15,15 $, sunucu yedeği 2,40 $. Alan adı ayrıca yılda yaklaşık 10-20 $. Ayrıntı: `docs/sunucu-barindirma-secenekleri.md`.
