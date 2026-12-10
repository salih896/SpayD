# Ekonomi önerisi: üretim → toplama → depo → harcama (10.12.2026, onaylandı ve uygulandı: approved #155)

Kullanıcı isteği: "clash of clans oyununda ki üretim depo ve harcama sistemini incele ve onu benzer bir sistem üretim depolama ve tüketim sistemi oluştur". Bu belge türün (köy kurma + saldırı) ekonomi düzenini özetler ve bizim oyuna uyarlanmış bir öneri sunar. Yalnızca mekanik alınır, isim/görsel/sayı birebir kopyalanmaz.

## 1. Türde nasıl işliyor (kaynaklar: hayran vikileri ve rehberler, resmî değil)

| Parça | Nasıl çalışır |
|---|---|
| Üretim binası | Saatlik üretir ama ürettiğini **kendi içinde biriktirir**. İç deposu dolunca üretim durur. Düşük seviyede ~2,5 saatte, yüksek seviyede ~1 günde dolar. |
| Toplama | Oyuncu binaya dokunur, birikmiş kaynak ana depoya geçer. Depo doluysa artan binada kalır. |
| Ana depo | Kapasitesi seviyeyle hızla (yaklaşık her seviyede 2 kat) büyür. Birden çok depo kurulabilir; ana bina da bir miktar saklar. |
| Harcama | Yükseltme maliyeti seviyeyle büyür. Maliyet depoya sığmazsa önce depo yükseltilir: depo ilerlemenin kapısıdır. |
| Çevrim dışı | Üretim çevrim dışında da **tam hızla** sürer; sınırı iç depo doldurur. Oyuncuyu düzenli girmeye bu iter, ayrı bir ceza yok. |
| Yağma | Saldıran ana depodaki kaynağın bir yüzdesini alır (erken seviyede ~%20, ilerledikçe azalır, üst sınırı var). Toplanmamış üretimden ayrıca pay alır: sık toplamak korur. |

## 2. Bizde şu an nasıl

- Üretim doğrudan depoya akar, toplama yok.
- Depo dolunca üretim kaybolur.
- Çevrim dışı süre en çok 24 saat işlenir. #153'e göre 10 dakikadan uzun ayrılıkta üretim yarıdır.
- Odun: üretim 450/saat (#152), kurma ve yükseltme maliyeti %80 (#154). Depo 4000'den başlar.
- Sorun: depo, maliyetlerin büyümesine yetişmiyor. Bugün bile Sv3'ten itibaren en pahalı yükseltme depoya sığmıyor (Demir Deposu Sv3 3960 odun, depo Sv2 4550; Sv5 9720, depo Sv4 5950).

## 3. Öneri

1. **İç depolu üretim binaları:** Orman, Taş Ocağı, Altın Madeni ve Demir Madeni ürettiğini kendi içinde biriktirir. İç depo şu kadar saatlik üretim alır: Sv1-4 3 saat, Sv5-9 6 saat, Sv10-19 10 saat, Sv20+ 14 saat. Dolunca üretim durur ve binanın üstünde "dolu" simgesi çıkar.
2. **Toplama:** Binaya dokununca birikmiş kaynak depoya geçer. Ayrıca köy ekranında tek dokunuşla hepsini toplayan bir "Topla" düğmesi olur. Depoya sığmayan kısım binada kalır. Sunucuya yeni işlem olarak gider ("collect").
3. **Çevrim dışı:** Ayrı yarı-üretim cezası kalkar (#153'ün yerine). Çevrim dışında üretim tam hızla sürer, sınırı iç depo koyar. Örneğin Sv1 Orman 3 saatte dolar, sonra durur. Oyun açıkken gönderilen "buradayım" bildirimi de gereksizleşir.
4. **Depo eğrisi:** Depo kapasitesi, bir sonraki seviyenin en pahalı yükseltmesini karşılayacak şekilde yeniden hesaplanır. Bunu bir test sabitler: "depo Sv N, Sv N+1 yükseltmelerinin en pahalısını alır". Depo yine ilerlemenin kapısı olur, ama oyun tıkanmaz.
5. **Yağma:** Mevcut depo yağma yüzdesi korunur. Ek olarak toplanmamış üretimin %50'si yağmalanabilir.
6. **Sayılar:** #152 (odun 450/saat) ve #154 (odun maliyeti %80) korunur. Denge simülasyonu bu sistemle yeniden ölçülür ve rapor edilir. Simülasyondaki oyuncu her girişte toplar.

## 4. Etkisi

- Değişen yerler: Core (üretim, kayıt biçimi, yeni işlem), sunucu (aynı Core), istemci (dolu simgesi, toplama, "Topla" düğmesi), denge simülasyonu, testler.
- Eski kayıtlar: kayıt biçimine iç depo alanı eklenir. Eski kayıtlarda iç depolar boş başlar.
- Bu, onaylı mekaniklerde büyük bir değişiklik (#153 kalkıyor, depo eğrisi değişiyor, toplama ekleniyor), bu yüzden kullanıcı onayı gerekiyor.

Kaynaklar: [Resource Buildings (Clash of Clans Wiki)](https://clashofclans.fandom.com/wiki/Resource_Buildings), [Gold Mine (clasher.us)](https://www.clasher.us/clash-of-clans/unit/Gold_Mine), [Gold Mine breakdown (Pocket Gamer)](https://www.pocketgamer.com/clash-of-clans/gold-mine-breakdown/), [Gold Storage (Clash of Clans Wiki)](https://clashofclans.fandom.com/wiki/Gold_Storage), [Loot calculator (west-games)](https://west-games.com/clash-of-clans-loot-calculator/).
