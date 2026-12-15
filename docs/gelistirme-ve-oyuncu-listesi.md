# Geliştirme ve Oyuncu Listesi (12.12.2026)

**Durum (12.12.2026 akşam):** kullanıcı hepsini onayladı ("bunların hepsinin kurulumunu yap"); yapılanlar `approved-mechanics.md` #172-179'da. Yapılmayanlar: ücretli barındırma (gerçek oyuncular internetten oynasın diye), yazı boyutu ve tek elle düzen, video/GIF paylaşımı, tanıtım videosu, mağaza yayını.

Aşağıdaki metin ilk öneri listesidir. Bir madde onaylanınca `approved-mechanics.md`'ye yazılır ve uygulanır.
Öneriler oyunda şu an olan sistemlere dayanır: köy, yol/giriş, kuleler ve elementler, tuzaklar, 16 asker (Koçbaşı dahil), araştırma ağaçları, 10 bölümlük Sefer, Kolay/Normal/Zor hedefler, günlük baskın, yapay üyeli lonca ve lonca savaşı, çark, parşömenler, elmas mağazası, kupalar, günlük görevler, kilometre taşı görevleri ve 7 günlük giriş ödülü (#138).
Oyunda **henüz olmayanlar**: rozetli başarım ekranı, haftalık görev, sezon, sıralama tablosu, kozmetik, etkinlik, intikam saldırısı, telefon bildirimi ve gerçek oyunculara karşı asenkron PvP (Aşama 7).

---

## 1. Eklenecek / geliştirilecek (öncelik sırasıyla)

### Oynanış
1. **Gerçek oyunculara karşı asenkron PvP** (Aşama 7): sunucunun savaş tekrarı ve hile denetimi hazır. Eksik olanlar eşleştirme, başkasının köyünü saldırı için çekmek ve savunma kaydı.
2. **İntikam saldırısı:** köyüne baskın yapan oyuncuya 24 saat içinde bir kez, ek ödüllü saldırı hakkı.
3. **Başarımlar:** kilometre taşı görevleri var ama rozet/unvan ekranı yok. "100 kule yık", "10 kez 3 yıldız", "Tüm elementleri aç" gibi başarımlar profilde rozet ve unvan olarak görünsün.
4. **Haftalık görevler:** 7 günlük giriş ödülü (#138) zaten var ve kaçırılan gün sırayı bozmuyor. Haftalık görev bunun üstüne eklenir; giriş ödülünün 7. günü daha büyük ve görünür olsun.
5. **Sıralama tablosu ve sezon (30 gün):** kupa ligi (Bronz → Efsane). Sezon sonunda lige göre ödül ve kozmetik verilir. GDD Bölüm 19'daki Rank sistemi buna bağlanabilir.
6. **Kozmetik** (GDD Bölüm 24): köy zemini, kule görünümü, bayrak/arma, asker renkleri. Savaş gücünü değiştirmez.
7. **Etkinlik sistemi** (open-questions #125 açık): hafta sonu 2 kat yağma, element festivali, boss köyü haftası.
8. **Ansiklopedi:** karşılaşılan her asker, kule ve tuzak için kart. Görülmemiş olanlar siluet olarak durur; tamamlanınca ödül verilir.
9. **Savaş tekrarını paylaşma:** tekrar oynatma oyunda zaten var. Eklenecek olan, kısa video/GIF ya da "kodla izle" paylaşımı.
10. **Dekorasyonlar:** savaşta etkisi olmayan çit, heykel, çiçek bahçesi. Köy kurmayı seven oyuncu için.

### Denge ve teknik (bu turdaki simülasyonlardan)
11. **Asker seviyesi kule seviyesinin gerisinde:** tipik oyuncuda yaklaşık 6 seviye fark var; gerçek PvP'de saldırgan dezavantajlı olur. Nedenlerinden biri bulundu: Sv14-24 arasında bazı askerlerin yükseltme bedeli o seviyedeki en büyük depoyu bile aşıyor (open-questions'a yazıldı). Öneri: asker yükseltme bedelini düşürmek ya da depo hesabına katmak.
12. **Tuzakların etkisi hâlâ küçük:** tuzaklı ve tuzaksız köy arasında zafer farkı yalnızca 1-5 puan. Öneri: tuzak hakkını artırmak ya da tetik alanını 1 hücreden 3x3'e çıkarmak.
13. **Günlük baskınlarda oyuncu köyü çok zayıf** (open-questions'ta açık karar).
14. **Kule element değerleri geçici:** gerçek oyun testinden sonra ayarlanmalı.
15. **Koçbaşı modelinin yürüme yönü:** 16.12.2026'da savaş görüntüsünde kontrol edildi: uzun ekseni yürüdüğü yönle aynı hizada (yan yan yürümüyor). Önü ile arkası bu çözünürlükte ayırt edilemedi; telefonda yakından bakılmalı.
16. **Sv5-7 hedefleri hâlâ biraz zor:** Sv3-4 bu turda düzeltildi (Hatalar bölümü). Sv5-7'de tipik oyuncunun Kışla seviyesi hızlı, asker seviyesi yavaş artıyor; tek "tipik seviye" sayısı ikisini birden temsil edemiyor. Gerçek Sv5 oyuncusu Normal hedefe karşı yaklaşık %29 kazanıyor (hedef %45). Çözüm: asker ve Kışla için ayrı "tipik seviye" eğrisi.
17. **Erişilebilirlik:** renk körü modu (elementler yalnız renkle değil simgeyle de ayrılsın), yazı boyutu ayarı, tek elle oynanış.
18. **Telefon bildirimleri** (yerel, sunucu gerektirmez): kışla doldu, yükseltme bitti, baskın sonucu, çark hazır. Ayarlardan kapatılabilir; gece sessiz kalır.

---

## 2. Oyuncunun ilgisini çekmek (ilk 5 dakika, ilk gün)

1. **İlk 30 saniyede aksiyon:** oyun açılır açılmaz köye kısa bir baskın gelir. Kuleler ateş eder, oyuncu ilk askerini gönderir. Ekonomi ekranı bundan sonra gelir.
2. **İlk zafer garantili ve büyük kutlanır:** yıldızlar tek tek düşer, konfeti, ses ve titreşim.
3. **İlk günün hedef çizgisi** görünür bir çubukta durur: "3 bina yükselt → Kışla kur → ilk Sefer bölümü → Akademi".
4. **İlk süreler çok kısa:** ilk yükseltmeler 5-30 saniye sürer, sonra yavaş yavaş uzar. Oyuncu beklemeyi oyunu sevdikten sonra öğrenir.
5. **Her açılışta "senin için hazır" özeti:** toplanacak kaynak, biten işler, gece gelen baskının sonucu.
6. **Sahiplik hissi:** köy adı, bayrak rengi, arma. İlk 2 dakikada seçilir.
7. **Kısa ve net hedefler:** ekranda her an tek bir "sıradaki adım" önerisi durur (rehber bitince de).
8. **Element efektleri ilk gün görünsün:** ilk Sefer bölümünde düşmanın bir buz kulesi olsun. Oyuncu "ben de bunu istiyorum" desin.

## 3. Daha geniş oyuncu kitlesi

1. **Farklı oyuncu tiplerine ayrı yol:**
   - Kurucu: köy düzeni, dekor, kozmetik.
   - Savaşçı: saldırı, kupa, sıralama.
   - Kâşif: keşif, gizli bölgeler, ansiklopedi.
   - Sosyal: lonca, bağış, lonca savaşı.
2. **Kısa oturum:** 2-3 dakikalık tek savaş ya da Sefer bölümü. Otobüste oynanabilir.
3. **Küçük boyut ve zayıf telefon desteği:** APK 32 MB. Mağaza sayfasında "küçük boyut, eski telefonda akıcı" diye vurgulanmalı.
4. **9 dil zaten var:** mağaza sayfası, ekran görüntüleri ve tanıtım videosu da her dilde hazırlanmalı. Arapça sağdan sola destekli.
5. **Çevrimdışı oynanış:** Sefer ve yapay hedefler internetsiz oynanabilsin. İnterneti kısıtlı bölgeler için önemli.
6. **Arkadaş daveti:** davet koduyla gelen ve davet eden ikisi de ödül alır (parşömen ya da kozmetik; elmas değil).
7. **Paylaşılabilir anlar:** "Köyüm 12 baskına dayandı" kartı, 3 yıldızlı savaşın 10 saniyelik klibi.
8. **Mağaza sayfası:** ilk 3 ekran görüntüsünde savaş ve element efektleri olsun. 15 saniyelik tanıtım videosunda ilk 3 saniyede patlama/ejderha görünsün.
9. **Yaş grubu:** çizgi film tarzı ve düşük şiddet PEGI 7 için uygun. Ama paralı çark bazı ülkelerde kısıtlı (open-questions #128).
10. **Yayıncılar için izlenebilirlik:** savaş tekrarı, haftanın en iyi savunması, lonca savaşı izleme.

## 4. Merak ve macera hissi

1. **Sisli dünya haritası:** köyün çevresinde keşfedilecek bölgeler. Zamanlı keşif seferi gönderilir. Dönüşte hikâye kartı gelir: ödül, olay ya da yeni bir hedef.
2. **Haritada gizemli yerler:** harabe, terk edilmiş kule, ejderha yuvası. Her biri kendi kuralı olan özel bir savaş (ör. yalnız uçan askerler).
3. **Sefer'e hikâye:** bölümler arasında kısa çizgi roman paneli, orijinal bir düşman lider ve son bölümde onun kalesi.
4. **Boss köyleri:** haftalık "Kara Kale". Dev element kulesi, iki aşamalı savaş.
5. **Gizli araştırmalar:** ağaçta bazı düğümler "???" olarak durur. Koşulu sağlanınca açılır (ör. 50 buz kulesi yıkınca "Buz Kırıcı").
6. **Nadir hedefler:** hedef üretiminde küçük bir şansla "Hazine Köyü" (çok yağma, az kule) ya da "Element Tapınağı" çıkar.
7. **Gece/gündüz farkı:** gün döngüsü oyunda var. Gece savaşında kulelerin menzili kısalsın, ateş daha parlak görünsün; gece özel bir tüccar gelsin.
8. **Gezgin tüccar:** rastgele saatlerde 1 saatliğine gelir. Kaynakla nadir parşömen takası yapar.
9. **Gizli element uyumları:** ör. Buz + Şimşek = "Kırılgan" (donmuş hedefe şimşek 2 kat). Keşfedilince ansiklopediye yazılır. Mekanik değişikliği olduğu için onay gerekir.
10. **Köyde küçük olaylar:** köylüler oyunda var. "Köylü hazine sandığı buldu", "kuyu taştı, bugün üretim +%10" gibi.
11. **Haber panosu ve mektuplar:** "Komşu köyün lideri sana meydan okudu", "Lonca üyen yardım istiyor".

## 5. Dopamin döngüsü

**Çekirdek döngü:** Topla → Yükselt → Eğit → Saldır → Yağmala → tekrar. Ödüller üç katmanda verilmeli:

1. **Mikro (saniyeler):** kaynak toplama dokunuşu, uçan sayılar, ses, titreşim, kule vuruşu, asker seviye atlaması. Oyunun "juice" katmanı bunu kısmen yapıyor.
2. **Orta (dakikalar):** savaş sonunda yıldızlar tek tek gelir, yağma sayacı dolar, görev tamamlanır.
3. **Makro (saatler/günler):** seviye atlama ve yeni açılımlar, yeni asker, yeni element, lonca savaşı.
4. **Değişken ödül:** savaş sonrası ücretsiz "ganimet sandığı" (oyunda kazanılır, parayla değil). İçinden rastgele parşömen ya da kaynak çıkar; oranlar açıkça gösterilir.
5. **İlerleme hep görünür:** "Sv12'ye 340 XP", "Ateş elementine 2 araştırma kaldı".
6. **"Az kalmıştı" anı:** yenilgide "%71, 2 kule daha!" yazar ve "aynı köye tekrar saldır" düğmesi çıkar.
7. **Seriler:** günlük zafer serisi ve 3 yıldız serisi küçük bonus verir. Seri bozulunca ceza yok, sadece sayaç sıfırlanır.
8. **Koleksiyon tamamlama:** tüm askerleri Sv10 yap, tüm kule elementlerini aç.
9. **Oturumu doğru bitirmek:** kapanışta "3 iş başladı, 2 saatte biter" yazar. Bu, geri dönme nedenidir.

## 6. Risk

Geri çekilmede %25 asker kaybı ve kule aşınması oyunda zaten var. Eklenebilecekler:

1. **Bahisli meydan okuma:** giriş ücreti (GDD Rank: altın kapasitesinin %15'i) karşılığında 2 kat kupa ve yağma.
2. **Zorluk ödülü daha belirgin:** Kolay/Normal/Zor seçiminde ödül çarpanı büyük yazılsın.
3. **"Merdiven" etkinliği:** üst üste 5 savaş kazanılır, her basamakta ödül büyür. Bir yenilgide biriken ödül kaybolur ama oyuncu istediği an ödülü alıp çıkabilir. Giriş ücretsizdir.
4. **Depo riski:** depoda çok kaynak baskın riskini artırır. Bu, oyuncuyu harcamaya ya da kalkan almaya iter.
5. **İntikam riski:** intikam saldırısının ödülü fazladır ama rakip o arada güçlenmiş olabilir.
6. **Gizli element:** keşifte düşman köyün elementi görünmez. Doğru tahmin edip doğru elementli orduyla giren oyuncu bonus alır.
7. **Gizli kule:** bazı köylerde bir kule ilk ateşine kadar görünmez. Mekanik değişikliği, onay gerekir.

## 7. Ters köşe (beklenmedik anlar)

1. **Savaş ortası sürpriz** (küçük şans): düşman köyüne takviye ejderha iner, ya da köylüler isyan eder ve kuleler bir süre susar.
2. **Günün havası:** fırtına günü şimşek kuleleri güçlü, kar günü buz kuleleri güçlü, kuraklıkta ateş güçlü. Keşifte görünür, oyuncu orduyu buna göre kurar.
3. **Tuzaklı köy:** az kule, çok tuzak. Kolay görünür ama değildir; Suikastçıyla çözülür.
4. **Hikâye kırılması:** Sefer sonunda düşman liderin aslında bir başkasının kuklası olduğu ortaya çıkar ve yeni bir sefer zinciri açılır.
5. **Çarkta "Altın dilim":** çok nadir çıkar, büyük kutlama animasyonu oynar.
6. **Savunma ödülü:** günlük baskını savunan oyuncu, baskıncının bıraktığı ganimeti alır.
7. **Boss ikinci aşaması:** boss köyünde %50 hasarda kale "uyanır" ve yeni kuleler çıkar.
8. **Sezon dönüşü:** harita değişir, yeni bir geçit ya da bölge açılır.

## 8. Yeniden kanca (geri getirme)

1. **Telefon bildirimleri:** kışla doldu, yükseltme bitti, "köyüne baskın oldu, intikam al", çark hazır. Günde en çok 2-3 bildirim, gece sessiz, kapatılabilir.
2. **"Hoş geldin geri" paketi:** 3 günden uzun girmeyen oyuncuya ücretsiz parşömen ve kaynak, artı kaçırdıklarının özeti.
3. **7 günlük giriş ödülü (var, #138):** 7. günü özel bir ödül yap (ör. kozmetik), takvimi açılışta otomatik göster.
4. **Haftalık görevler ve sezon ödül yolu:** ücretsiz yol herkese açık.
5. **Lonca sorumluluğu:** lonca savaşı günü katılım ve bağış istekleri. Gerçek oyuncular gelince en güçlü tutma aracı bu olur.
6. **Zamanlı içerik:** hafta sonu etkinliği, aylık element festivali.
7. **Yarım kalan hedef:** kapanışta "bir sonraki açılımına 1 seviye kaldı" yazar.
8. **Ara hedefler:** Sv30 yaklaşık 100 gün sürüyor. Her 5 seviyede büyük ödül ya da kozmetik verilsin ki uzun yol bölünsün.

## 9. Sınırlar (mağaza kuralları ve adil oyun)

1. **Çark ve sandık oranları gösterilmeli:** Google Play rastgele ödüllerde oran açıklaması istiyor. Paralı çark bazı ülkelerde ve yaş gruplarında kısıtlı (open-questions #128).
2. **Çocuk kitlesi hedeflenirse** aile programı kuralları reklam ve satın almayı kısıtlar.
3. **Baskı kurmayan tasarım:** sahte geri sayım yok; seri bozulunca ceza yok; kaybetme korkusuyla satış yok.
4. **Bildirim sınırı:** günde 2-3, gece sessiz.
5. **Parayla güç sınırlı:** elmas yalnız süre ve kozmetik alır (#125'teki yaklaşım korunmalı).

---

## Benim önerdiğim ilk 3 adım

1. **Rozetli başarımlar ve haftalık görevler.** Sunucu gerektirmez, en hızlı tutma kazancı bunlardan gelir.
2. **Telefon bildirimleri** (yerel). Geri getirmenin en ucuz yolu.
3. **Boss köyü ve gizemli harita yerleri.** Merak ve macera hissini en çok bunlar verir.

---

## Bu incelemede bulunan ve giderilen hatalar (12.12.2026)

1. **İlk gün hedefleri kazanılamıyordu:** Sv3-4'te tipik oyuncu formülü asker Sv2 varsayıyordu. Gerçek oyuncu (asker Sv1, 24 yer) Normal hedeflere karşı %8 kazanıyordu, denge botu 0/6. Düzeltildi ve yeniden kalibre edildi: Sv3 %44, Sv4 %52 (hedef %45); bot Sv3'te 3/6.
2. **Depo yükseltmesi kapasiteyi düşürüyordu** (bu turun yeni depo eğrisinde): kereste deposu Sv13→14'te %34, taş deposu Sv19→20'de %44 kapasite kaybettiriyordu. Düzeltildi; her seviye en az %5 artıyor. Bunun için test eklendi.
3. **Kampanya 3. ve 7. bölümü** "Hepsini Gönder" ile kaybediliyordu (yeni denge sonrası). Ordular büyütüldü; artık 10 bölümün hepsi kazanılıyor.
4. **Eski tuzak testleri** yeni tuzak değerleriyle uyuşmuyordu; güncellendi.
5. **Yanıltıcı depo mesajı:** depo zaten en üst seviyedeyken oyun "Önce Kereste Deposu yükselt" diyordu. Artık "depo araştırması yap ya da seviye atla" diyor (9 dilde, testli).
6. **Lonca mağazası:** Kaynak Sandığı ve Altın Kesesi depo doluyken de satılıyordu; lonca parası gidiyor, kaynak eklenmiyordu. Artık "Depo dolu" deyip satmıyor (testli).
7. Kullanılmayan değişken uyarısı (LimitsTests) giderildi.

**Kontrol edilip sorun bulunmayanlar:** sunucu uçları ve hile korumaları; istemcinin gönderdiği tüm işlem adlarının sunucuda karşılığı; koçbaşı hedef seçimi ve tuzak bağışıklığı; zaman ilerletme (üretim, işler, baskın); 1 dk eğitim parşömeni (testli).
**Kontrol edilemeyenler:** Unity editörü bilgisayarda öndeki pencere olduğu için yeni menüler, parşömen animasyonu ve koçbaşının yürüme yönü gözle görülemedi.
