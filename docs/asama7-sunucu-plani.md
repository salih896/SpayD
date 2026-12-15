# Aşama 7 – Çevrim içi altyapı planı (ONAY BEKLİYOR)

Hazırlayan: Claude, 04.12.2026. CLAUDE.md: "Sunucu otoritedir (ASP.NET Core + PostgreSQL + Redis, Aşama 7'de onaya sunulur)."
Bu belge yalnızca öneridir; onay gelmeden sunucu kodu yazılmaz, ücretli hizmet alınmaz.

## Neden şimdi kolay
- `Core/` (39 dosya) Unity'ye bağlı değil, `float` yok: sunucu aynı kodu derler, aynı sonucu verir.
- Savaş zaten "girdi + komut listesi" ile tekrar oynatılabiliyor (#137 Tekrar İzle). Sunucu, istemcinin gönderdiği asker gönderme komutlarını kendi tarafında tekrar oynatıp sonucu kendisi hesaplar. İstemci sonucu söyleyemez.
- 100 bot turnuvası her seferinde 6.960 savaşı tekrar oynatıp aynı sonucu doğruluyor; aynı denetim sunucuda da çalıştırılır.

## Kapsam (ilk sürüm)
1. **Hesap:** misafir hesap (cihazda gizli anahtar) → sonra Google / Apple girişi. Hesap silme (mağaza şartı).
2. **Bulut kayıt:** köy, kaynak, asker, araştırma sunucuda; telefon değişince ilerleme kaybolmaz.
3. **Sunucu otoritesi:** inşa, yükseltme, eğitim, araştırma, hızlandırma, ödül alma istek olarak gider; sunucu aynı `GameState` kuralıyla doğrular, süreyi kendi saatiyle sayar. Telefonun saatini değiştirmek işe yaramaz.
4. **Asenkron PvP:** gerçek oyuncuların köylerine saldırı. Sunucu savaş başında hedef köyün kopyasını ve tohumu verir, savaş sonunda komutları alır, tekrar oynatır, yağma/kupa/kaybı iki tarafa yazar.
5. **Eşleştirme + kupa + koruma:** kupaya yakın rakip; savunana 3 sa normal koruma (#14). Yeterli gerçek oyuncu yoksa şimdiki yapay rakipler yedek kalır.
6. **Sonra (Aşama 8-9):** rank savaşları, lonca, sohbet, asker bağışı. Elmas satın alma doğrulaması (mağaza fişi) mağaza hesapları açılınca.

## Mimari
- **Sunucu:** ASP.NET Core (.NET 8 LTS), `Core/` dosyaları doğrudan projeye bağlanır (kopya yok).
- **Veritabanı:** PostgreSQL. Tablolar: `players`, `villages` (kayıt metni + sürüm), `battles` (tohum, savunma kopyası, komutlar, sonuç), `trophies`, `guilds` (sonra).
- **Redis:** eşleştirme havuzu, saldırı altındaki köy kilidi, istek sınırı.
- **İstemci:** her işlem önce yerelde (anında görünür), sonra sunucuya; sunucu reddederse sunucunun kaydına döner. İnternet yoksa yalnızca Sefer ve test saldırısı.
- **Güvenlik:** kısa ömürlü oturum anahtarı, her istekte tekrar kimliği (aynı istek iki kez işlenmez), istek sınırı, sürümü eski istemci reddi, savaşta süre ve komut sınırı (≤300 asker, 180 sn). Güncel durum ve 7d kontrol listesi: `docs/guvenlik-durumu.md`.

## Adımlar
| Adım | İş | Maliyet |
|---|---|---|
| 7a ✔ (#143-144) | Sunucu bu bilgisayarda (Docker: PostgreSQL + Redis). Hesap, kayıt, işlem doğrulama, savaş tekrarı. Unity ile aynı sonucu veren determinizm testi. | Ücretsiz (.NET SDK kurulumu gerekir) |
| 7b ◐ (#145, editörde) | İstemci bağlantısı: giriş, bulut kayıt, işlemler, gerçek PvP. İnternet yokken çevrimdışı mod. | Ücretsiz |
| 7c ✔ (#146) | Hile ve kopma testleri: sahte sonuç, tekrarlanan istek, saat oynatma, savaş ortasında kopma. | Ücretsiz |
| 7d | İnternete açma: sunucu kiralama + alan adı + HTTPS. | **Ücretli, ayrı onay.** Seçenekler ve fiyatlar: `docs/sunucu-barindirma-secenekleri.md` (15.12.2026). |

## Senden gerekenler
- **Şimdi:** 7a-7c'ye başlama onayı (ücretsiz, yalnızca bu bilgisayarda).
- **7d'de:** barındırma seçimi ve ödeme (senin hesabın), alan adı. Google/Apple girişi için geliştirici hesapları (mağaza hesaplarıyla aynı).

## Riskler
- Mevcut yerel kayıtlar ilk girişte buluta taşınır; taşıma testsiz yapılmaz, eski kayıt yedeklenir.
- Unity (IL2CPP) ile .NET aynı tamsayı sonucunu vermeli; 7a'daki çapraz test bunu kanıtlamadan gerçek PvP açılmaz.
- Kişisel veri: yalnızca oyuncu kimliği, takma ad ve oyun verisi; e-posta/konum toplanmaz. Gizlilik metni sunucuya göre güncellenir.
