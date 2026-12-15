# Sunucu barındırma seçenekleri (Aşama 7d, 15.12.2026)

Fiyatlar 15.12.2026'da sağlayıcıların kendi fiyat sayfalarından okundu, KDV hariç. Satın almadan önce sayfada yeniden bak; 2026'da birkaç sağlayıcı zam yaptı.

## Ne gerekiyor
- Oyun sunucusu (ASP.NET Core, .NET 8) ve PostgreSQL veritabanı. Plandaki Redis koda hiç girmedi, gerekmiyor.
- Türkiye'ye yakın bölge: Frankfurt ya da Amsterdam.
- Ödeme olacağı için **veritabanının her gün kendiliğinden yedeklenmesi** şart: elmas ve satın alma kayıtları kaybolmamalı.
- HTTPS sertifikası (ücretsiz) ve bir alan adı (ör. `oyunadi.com`).

## Seçenekler

| | DigitalOcean (önerim) | Render (en ucuz başlangıç) | Tek sunucu, kendi veritabanımız | Hetzner |
|---|---|---|---|---|
| Oyun sunucusu | 2 GB RAM sunucu, 12,00 $ | 512 MB, 7 $ | DigitalOcean 2 GB, 12,00 $ | Şu an sipariş verilemiyor |
| Veritabanı | Yönetilen PostgreSQL (1 GB), 15,15 $ | Yönetilen PostgreSQL (256 MB), 6 $ | Aynı sunucuda, 0 $ | Yönetilen veritabanı yok |
| Yedek | Sunucu yedeği haftalık %20: 2,40 $ | Doğrulanmadı | Günlük yedek %30: 3,60 $ | |
| **Aylık toplam** | **yaklaşık 30 $** | **yaklaşık 13 $** | **yaklaşık 16 $** | |
| Kim bakar | Veritabanını DigitalOcean yönetir, sunucunun güncellemelerini ben ayarlarım | Hepsini Render yönetir | Her şey bizde | |
| Zayıf yanı | En pahalısı | Veritabanı çok küçük; büyüyünce fiyat artar | Sunucu bozulursa veritabanı da gider, yedekten dönmek bizim işimiz | |

Ek giderler, hepsinde aynı:
- Alan adı: yılda yaklaşık 10-20 $ (kayıt firmasına göre değişir).
- HTTPS sertifikası: ücretsiz.
- Fiyatlara ülkene göre KDV eklenir.

## Önerim: DigitalOcean, Frankfurt, aylık yaklaşık 30 $
- Ödeme kayıtlarının tutulduğu veritabanını DigitalOcean yönetir ve yedekler; en güvenilir seçenek bu.
- Fiyat sabittir; ay sonunda sürpriz fatura çıkmaz.
- Oyuncu çoğalınca tek tıkla büyütülür: 4 GB sunucu 24 $.
- Başlangıçta bütçe darsa Render ile 13 $'dan başlanabilir. Taşıma sonradan yapılabilir, ama veritabanı taşıması dikkat ister.
- Hetzner normalde en ucuzu, ama 15.12.2026'da bütün planlar "şu an sipariş verilemiyor" görünüyordu ve yönetilen veritabanı yok.

## Senin yapacakların (onay verirsen)
1. Sağlayıcıda hesap aç ve kartını kendin gir. Kart ve parola bilgilerini bana yazma.
2. Bir alan adı al.
3. Sunucuya nasıl erişeceğimi o aşamada birlikte kurarız. Senin onayın olmadan anahtar üretmem, sunucuya bağlanmam.

## Benim yapacaklarım
- Sunucuyu kurmak: Docker, HTTPS, güvenlik duvarı, kendiliğinden güncelleme.
- `docs/guvenlik-durumu.md` içindeki "7d öncesi" listesini tamamlamak: HTTPS zorunlu, gizli anahtarlar ortam değişkeninde, canlı ortam ayarı, günlük kayıtlar.
- İstemcinin sunucu adresini gerçek alan adına çevirmek.
- Satın alma doğrulamasını eklemek (`docs/store/ELMAS-SATIS-REHBERI.md`).

## Kaynaklar
- https://www.digitalocean.com/pricing/droplets
- https://www.digitalocean.com/pricing/managed-databases
- https://render.com/pricing
- https://www.hetzner.com/cloud/regular-performance
- https://www.hetzner.com/cloud/cost-optimized
