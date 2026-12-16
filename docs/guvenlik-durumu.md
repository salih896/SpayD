# Güvenlik ve hile durumu (08.12.2026, inceleme geçişi)

## Korunan
- **Kaynak, asker, araştırma, süre:** her işlem sunucuda aynı Core kuralıyla yeniden uygulanır; kural dışı işlem (parasız yapı, kilitli asker, sınır aşımı) reddedilir. Sunucunun kabul ettiği işlem listesinde test/hile komutu yok ("+1 gün", "Yeni oyun", elmas ekleme istemcide engelli, sunucuda hiç yok).
- **Saat:** zaman damgası sunucu saatine göre doğrulanır (en çok 30 sn ileri, geri gidemez). Telefon saatini değiştirmek işe yaramaz.
- **Savaş sonucu:** istemci sonucu söyleyemez; sunucu komutları savaş başındaki kayıt kopyasıyla baştan oynatır. Stokta olmayan asker ve gönderim alanı dışı komut düşer, en çok 2000 komut.
- **Tekrar ve eşzamanlılık:** aynı paket iki kez işlenmez (paket kimliği), aynı sürüme iki paket yazılamaz, aynı anda iki savaş açılamaz (testli, `HileTests`).
- **Savaşı yarıda bırakma:** 10 dk içinde bitmeyen savaş yenilgi yazılır (#147).
- **Hesap:** 256 bit gizli anahtar, HMAC imzalı 24 saatlik oturum, sabit zamanlı karşılaştırma; tüm SQL parametreli; hesap silinince eski anahtar kayıt açamaz.
- **Sınırlar:** istek gövdesi 1 MB, kayıt 512 KB, işlem satırı 64 KB, pakette 500 işlem / 3 Sefer savaşı.

## Bu geçişte düzeltilen
1. **İstek sınırı oyuncu başına:** oyun uçları IP yerine imzası doğrulanmış oyuncu kimliğiyle sayılır. Sunucu internete açılıp bir vekil sunucunun arkasına girince herkes aynı IP'den görüneceği için eski sınır tüm oyunu dakikada 120 isteğe kilitlerdi. Sahte anahtarla başkasının hakkı tüketilemez (`OyuncuSinirTests`).
2. **Savaş tekrarında Core hatası hesabı kilitlemez:** süresi dolan savaş her istekte oynatıldığı için tek bir hata o oyuncunun bütün isteklerini 500'e düşürürdü; artık savaş "oynatılamadı" diye kapanır.
3. **Kayıt büyüme sınırı:** 512 KB'ı geçecek kayıt yazılmaz (yazılsaydı bir daha açılamazdı).
4. **Lonca adı:** yalnızca harf, rakam ve tek boşluk (oyuncu adıyla aynı kural). Önceden denetim karakteri kabul ediliyordu; kayıt satır tabanlı olduğu için risk.
5. **Kayıt yükleme ucu (PUT /v1/save):** yalnızca geliştirme ortamı VE `Dev:AllowSaveUpload=true` ayarıyla açılır. Canlıda yanlışlıkla Development ortamı seçilse bile istemci kendi kaydını yazamaz.
6. **Aynı köye aynı anda iki saldırı (17.12.2026):** iki saldırgan aynı köye aynı anda başlarsa ikisi de "saldırı altında değil" denetiminden geçebiliyordu (tek köyden çift yağma). Eşleştirme artık seçtiği köyü işlem bitene kadar kilitler, kilitli köyü atlar ve kilitten sonra süren savaşı yeniden denetler. Test: `PvpKilitTests`.

## Bilinen sınırlar (karar/ileri aşama)
- **Savaş öncesi hesaplama:** hedef köy ve tohum savaş başında istemciye gider (istemci savaşı canlı göstermek için gerekir). Hileli bir istemci 10 dk içinde en iyi asker dizilimini kendi bilgisayarında arayıp gönderebilir. Sonuç yine kurallara uygun bir savaştır (fazla asker, fazla güç yok); bu tür eşzamansız savaş oyunlarında kabul edilen bir sınır.
- **Çevrimdışı mod:** yerel kayıt (save.txt) düz metindir, düzenlenebilir. Çevrimdışı ilerleme sunucuya hiç yüklenmez (çevrim içi kayıt ayrıdır), bu yüzden çevrim içi oyunu etkilemez. Plan belgesindeki "yerel kayıt buluta taşınır" maddesi doğrulamasız yapılmamalı.
- **Sefer tekrarı işlemci harcar:** oyuncu başına dakikada en çok 120 paket × 3 savaş. Çok sayıda misafir hesapla yük bindirilebilir; 7d'de izlenmeli, gerekirse Sefer için ayrı sınır.

## 7d (internete açma) öncesi yapılacaklar
- HTTPS zorunlu; istemcinin varsayılan adresi `http://127.0.0.1:5007`'den gerçek alan adına.
- Vekil sunucu varsa yalnızca o sunucunun IP'sine güvenen `ForwardedHeaders` ayarı (hesap açma sınırı IP'ye bağlı).
- `Auth:Key` ve veritabanı parolası ortam değişkeni / gizli kasada; `ASPNETCORE_ENVIRONMENT=Production`.
- Veritabanı yedeği ve sunucu günlükleri.
- Elmas satın alma: mağaza fişi sunucuda doğrulanmadan elmas verilmez (şu an satın alma yok).

## 15.12.2026 rastgele oyuncu denemesi
- 600 oyuncu, yaklaşık 900 bin rastgele ve bozuk komut; 1500 oynanmış savaş kodu. Çökme, eksi kaynak ve kayıtta kaybolan bilgi arandı.
- **Bulunan ve düzeltilen:** Köy Düzeni paketinde olmayan bir bina/kule numarası sunucu hatasına (500) yol açıyordu; artık "Bozuk düzenleme" diye reddedilir. Küçük hali her testte çalışır (`RandomPlayTests`).
