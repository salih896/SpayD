# Elmas satış rehberi (15.12.2026)

Kısa cevap: elması kendi sitenden ya da elden satmazsın. Oyuncu telefonunda "satın al"a basar, parayı Google ya da Apple tahsil eder, payını keser, kalanı her ay banka hesabına yatırır. Dijital oyun parası için iki mağaza da kendi ödeme sistemini ister.

**Bugünkü durum:** paketler ve fiyatlar belli, ödeme bağlı değil. Mağaza paketinde "Elmas al" sekmesi gizli, yani oyun satışsız da yayınlanabilir.

## 1. Fiyatlar (karar #186)

| Paket | Ürün kimliği (mağazaya böyle gir) | Fiyat | 1 dolara düşen elmas | Sana kalan (yaklaşık %15 kesintiyle) |
|---|---|---|---|---|
| 100 elmas | `elmas_100` | 0,99 $ | 101 | 0,84 $ |
| 550 elmas | `elmas_550` | 4,99 $ | 110 | 4,24 $ |
| 1200 elmas | `elmas_1200` | 9,99 $ | 120 | 8,49 $ |
| 2500 elmas | `elmas_2500` | 19,99 $ | 125 | 16,99 $ |
| 6500 elmas | `elmas_6500` | 49,99 $ | 130 | 42,49 $ |
| 14000 elmas | `elmas_14000` | 99,99 $ | 140 | 84,99 $ |

- Büyük paket her zaman daha kârlı. Eski 500'lük paket, beş tane 100'lük almaktan pahalıydı; bu yüzden 550 oldu.
- Dolar fiyatını gir, TL ve öteki para birimlerini mağazaya hesaplat, sonra Türkiye fiyatını elle yuvarla (ör. 49,99 TL gibi). Kur değiştikçe yılda birkaç kez yenile.
- Ürün kimliği bir kez açılınca değiştirilemez ve yeniden kullanılamaz.

### Elmasın oyun içi değeri

| Ne alınır | Eskiden | Şimdi |
|---|---|---|
| Süre kısaltma 1 / 3 / 5 / 10 dk | 1 / 3 / 5 / 9 | 1 / 2 / 3 / 5 |
| Süre kısaltma 1 / 2 / 6 / 12 saat | 45 / 85 / 240 / 450 | 20 / 36 / 96 / 180 |
| Üretim +%100, 1 / 2 / 3 / 6 / 12 / 24 saat | 30 / 57 / 82 / 158 / 295 / 540 | 10 / 19 / 27 / 52 / 98 / 180 |
| Çark (günün ilki ücretsiz) | 20 | 15 |
| Lonca Askeri sınıf değişimi | 100 | 100 |

Neden ucuzladı: eski fiyatla 12 saat beklemeyi geçmek yaklaşık 4,50 $ tutuyordu. Şimdi 1,80 $ (en büyük pakette 1,30 $).
Para vermeyen oyuncu da elmas kazanır: günlük giriş (haftada 30), haftalık görevler (görev başına 10), boss yıldızı (3), sezon yolu (65), başarımlar, çark.
Elmas asker gücü, kule gücü ya da kupa satmaz; yalnız zaman kazandırır.

## 2. Senin yapacakların (sırayla)

1. **Vergi:** Türkiye'de kişi olarak uygulama satanlar için gelir vergisi istisnası var (GVK mükerrer 20/B). Vergi dairesinden istisna belgesi alınır, Türkiye'deki bir bankada bu işe özel hesap açılır, banka gelen paradan %15 keser. Yıllık üst sınır var, 2026 tutarını **mali müşavire veya GİB'e sor**; ben doğrulayamadım.
2. **Google Play Console hesabı** aç (tek seferlik ücret, kimlik doğrulama). Sonra "Ödeme profili / satıcı hesabı" bölümüne banka hesabını gir.
3. **Apple Developer Program** üyeliği al (yıllık ücret). App Store Connect > Business bölümünde "Paid Apps" sözleşmesini onayla, banka ve vergi formlarını doldur. Bu sözleşme etkin olmadan iPhone'da satış çalışmaz.
4. **Apple Small Business Program**'a başvur: kesinti %30 yerine %15 olur. Başvurmazsan kendiliğinden inmez.
5. Yukarıdaki 6 ürünü iki mağazada da **tüketilebilir (consumable)** ürün olarak aç.
6. Kimlikleri aynen kullandığını bana yaz; gerisi bende (bölüm 3).

Kart, banka ve parola bilgilerini bana yazma, konsola kendin gir.

## 3. Benim yapacaklarım (senin onayından sonra)

1. Unity In-App Purchasing paketini ekle (Google'ın istediği Billing Library 8 ve üstünü içeren 5.x sürümü).
2. "Elmas al" ekranında fiyatı mağazadan gelen yerel fiyatla yaz ("49,99 TL").
3. **Makbuz kontrolü sunucuda:** telefon "ödedim" derse inanılmaz. Sunucu makbuzu Google/Apple'a sorar, onay gelirse elması verir, aynı makbuzu ikinci kez kabul etmez. Bu yüzden satıştan önce internette çalışan sunucu gerekir (Aşama 7d, aylık ücretli, ayrı onay).
4. Yarım kalan ödeme, iade ve "ödedim ama elmas gelmedi" durumlarını ele al.
5. Gizlilik metnini ve mağaza formlarını "satın alma var" diye güncelle.

## 4. Satış açılmadan önce verilecek karar: çark

Elmas parayla satılınca, elmasla dönen çark bazı ülkelerde "ganimet kutusu" sayılır.
- Şansların ekranda yazması iki mağazada da şart; oyunda zaten yazıyor.
- Apple, Avustralya'da ganimet kutulu oyunlara 16+ veriyor. Belçika gibi bazı ülkelerde yasak olabilir.
- **Önerim:** satış açılınca parayla alınan elmasla çark çevirme kapansın, yalnız günlük ücretsiz çevirme kalsın. Böylece bu konu tamamen kapanır.

## 5. Deneme ve açılış

1. Google: "Lisans testi" listesine kendi hesabını ekle, kapalı testte satın al (para çekilmez).
2. Apple: "Sandbox" test hesabı aç, TestFlight sürümünde dene.
3. Her paketi bir kez al, elmasın geldiğini, uygulamayı kapatıp açınca kaybolmadığını gör.
4. İlk hafta yalnız 3 küçük paketi aç; sorun yoksa kalanları ekle.

## 6. Satışı artıran ama oyuncuyu kızdırmayan şeyler

- İlk alışverişe bir kereliğine 2 kat elmas.
- 1,99 $'lık başlangıç paketi (300 elmas + 5 saatlik parşömen), hesap başına bir kez.
- Aylık kart: 4,99 $, 30 gün boyunca günde 30 elmas. Oyuncuyu her gün geri getirir.
- Yapma: savaşta kaybedince elmas penceresi açmak, sahte geri sayım, gizli fiyat.

Bunlar öneri, oyunda yok.

## Kaynaklar
- Google hizmet bedeli: https://support.google.com/googleplay/android-developer/answer/112622 (ABD, AEA ve Birleşik Krallık'ta 30.06.2026'dan beri ilk 1 milyon dolarda %10 + %5 ödeme bedeli; öteki ülkelere sırayla geliyor)
- Apple küçük işletme programı: https://developer.apple.com/app-store/small-business-program/
- Google Billing Library: https://developer.android.com/google/play/billing/deprecation-faq
- Unity IAP: https://docs.unity.com/en-us/iap/upgrade-to-iap-v5
- Türkiye vergi istisnası: https://www.alomaliye.com/2026/02/21/sosyal-icerik-ureticilerine-yapilan-odemelerden-gelir-vergisi-ve-kdv-uygulamasi/
