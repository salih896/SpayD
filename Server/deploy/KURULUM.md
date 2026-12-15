# Canlı sunucu kurulumu: DigitalOcean (karar #187)

Bu klasördeki paket bu bilgisayarda denendi: HTTPS çalışıyor, düz HTTP HTTPS'e yönleniyor, sahte IP başlığıyla hesap açma sınırı aşılamıyor.

## Senin adımların (hepsi DigitalOcean sitesinde, bölge hep **Frankfurt (FRA1)**)
1. **Hesap aç**, kartını kendin gir ve **iki adımlı girişi aç**. Kart, parola ve kodları bana yazma.
2. **Veritabanı:** Databases > Create > PostgreSQL 16 > Basic, 1 GB RAM (aylık 15,15 $). Adı: `koy-db`.
3. **Sunucu:** Droplets > Create > Ubuntu 24.04 > Basic, Regular, 2 GB (aylık 12 $). "Backups" açık, haftalık. Giriş yöntemi olarak parola değil **SSH key** seç (aşağıdaki 6. madde).
4. **Veritabanına yalnız sunucu bağlansın:** koy-db > Settings > Trusted sources > yalnız oluşturduğun sunucuyu ekle.
5. **Alan adı:** bir alan adı al. DNS ayarına `api` adında bir **A kaydı** ekle, değeri sunucunun IP adresi olsun. Sonuç: `api.alanadin.com`.
6. **Sunucuya nasıl girileceği**, iki yol var, sen seç:
   - **a)** Komutları ben yazarım, sen DigitalOcean'ın tarayıcıdaki konsolunda çalıştırırsın. En güvenlisi; bilgisayarımda sunucuya erişim anahtarı olmaz.
   - **b)** Bu bilgisayarda bir SSH anahtarı üretmemi onaylarsın; ortak yarısını DigitalOcean'a sen eklersin. Sonraki güncellemeleri ben yaparım.

## Sonra benim yapacaklarım
1. Sunucuya Docker kurmak, güvenlik duvarında yalnız 22, 80 ve 443 numaralı kapıları açmak, kendiliğinden güvenlik güncellemesini açmak.
2. Depoyu sunucuya almak, `Server/deploy/.env` dosyasını doldurmak (örnek: `.env.example`), `docker compose up -d --build`.
3. `https://api.alanadin.com/v1/health` adresinin `{"ok":true}` dönmesini kontrol etmek.
4. İstemcide sunucu adresini bu adrese çevirip yeni APK vermek.

## Aylık maliyet
Yaklaşık 30 $ + KDV: sunucu 12 $, veritabanı 15,15 $, sunucu yedeği 2,40 $. Alan adı ayrıca yılda yaklaşık 10-20 $. Ayrıntı: `docs/sunucu-barindirma-secenekleri.md`.
