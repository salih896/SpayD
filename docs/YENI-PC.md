# Projeyi başka bir bilgisayarda çalıştırma

Yeni bilgisayarda yalnızca Claude uygulaması olması yeterli. Gerisini kurulum betiği yapar: `Tools/yeni-pc-kur.ps1`.

## 1. Yeni bilgisayarda yapacakların (sırayla)
1. Bilgisayarı prize tak. Unity indirmesi birkaç GB; internet hızına göre 20-60 dakika sürer.
2. Claude uygulamasını aç, **Code** sekmesine geç, klasör olarak **Belgeler** (Documents) klasörünü seç.
3. Şu mesajı yapıştırıp gönder:

   > Bu kurulum betiğini oku, sonra PowerShell'de çalıştır ve sonunda ne yazdığını bana anlat: `irm https://raw.githubusercontent.com/salih896/SpayD/feature/combat-prototype/Tools/yeni-pc-kur.ps1 | iex`

4. Kurulum sırasında Windows birkaç kez "Bu uygulamanın cihazınızda değişiklik yapmasına izin vermek istiyor musunuz?" diye sorar (Git, GitHub CLI, .NET, Unity Hub, Docker). Her birinde **Evet** de. Bu pencereyi yalnızca sen onaylayabilirsin; bilgisayarın başında ol.
5. Betik bitince ekranda **KURULUM BITTI** ve şu üç adım yazar (bunları yalnız sen yapabilirsin):
   - **Unity girişi:** Unity Hub'ı aç, Unity hesabınla gir (ücretsiz "Personal" lisans). Lisans olmadan oyun derlenmez, testler çalışmaz.
   - **GitHub girişi:** Başlat menüsünden PowerShell aç, `gh auth login` yaz. Sırayla GitHub.com → HTTPS → "Yes" (Git için) → "Login with a web browser" seç; tarayıcıda çıkan kodu gir. Bu olmadan Claude değişiklikleri GitHub'a gönderemez ve APK bağlantısını güncelleyemez.
   - **Docker (isteğe bağlı):** Yalnızca sunucu testleri için. Docker Desktop'ı bir kez aç, şartları kabul et; yeniden başlatma isterse yeniden başlat. Sonra Claude'a "Server\setup-dev.ps1'i çalıştır" de.
6. Claude'da yeni bir oturum aç, klasör olarak **Belgeler\GameStudio-repo** klasörünü seç. Artık her zamanki gibi yazabilirsin.

Betik yarıda kalırsa ya da hata verirse aynı mesajı tekrar gönder; kurulu olanları atlar.

## 2. Telefondaki oyun (APK imzası)
Deneme APK'ları bilgisayara özel bir "hata ayıklama anahtarı" ile imzalanır. Yeni bilgisayarın anahtarı farklı olacağı için oradan gelen APK telefonda eskisinin üstüne kurulmaz ("Uygulama yüklenmedi" der). İki yol var:
- **Önerilen:** eski bilgisayardaki `C:\Users\salih\.android\debug.keystore` dosyasını USB bellekle yeni bilgisayarda aynı yere (`C:\Users\<kullanıcı adın>\.android\`) kopyala. Klasör yoksa oluştur. Böylece imza aynı kalır.
- Ya da telefondaki oyunu silip yenisini kur. Bu durumda telefondaki çevrim dışı ilerleme silinir.

## 3. İki bilgisayar arasında geçiş
Kod GitHub'da buluşur. Bir bilgisayarda işi bitirince Claude'a **"gönder"** de. Diğer bilgisayarda başlarken **"son hâli çek"** de. Aynı anda iki bilgisayarda değişiklik yapma; yoksa çakışma çıkar.

## 4. Claude için notlar (yeni oturum önce burayı okusun)
- Kurallar: `CLAUDE.md` ve `docs/approved-mechanics.md`. Cevaplar Türkçe ve sade; kullanıcı çoğu zaman telefondan takip eder.
- **Unity testleri:** `powershell -ExecutionPolicy Bypass -File Tools\ayna-test.ps1` (Editör açıkken de çalışır, `%TEMP%\ksm` aynasını kullanır). Editör kapalıysa `Tools\run-tests.ps1` da olur.
- **APK:** `powershell -ExecutionPolicy Bypass -File Tools\ayna-apk.ps1` → `GameClient\Builds\Android\`.
- **"No valid Unity Editor license" / çıkış kodu 198:** çevrim dışı lisans süresi dolmuştur. Unity Hub'ı aç (gerekirse giriş yap), açık kalsın, komutu yeniden çalıştır.
- **Bilgisayarı oyun sunucusu yapma (100 bot):** `powershell -ExecutionPolicy Bypass -File Server\pc\baslat.ps1`; ayrıntı `Server/README.md`.
- **APK teslimi:** APK'yı geçmişten bağımsız, tek dosyalık bir commit ile yalnızca `apk-builds` dalına it (Git Bash):
  ```
  blob=$(git hash-object -w GameClient/Builds/Android/KoySavunmasi-0.1.0-1.apk)
  tree=$(printf '100644 blob %s\tKoySavunmasi-0.1.0-1.apk\n' "$blob" | git mktree)
  c=$(git commit-tree "$tree" -m "APK: <özet>")
  git push -f origin "$c:refs/heads/apk-builds"
  ```
  Kullanıcıya bağlantı: https://github.com/salih896/SpayD/raw/apk-builds/KoySavunmasi-0.1.0-1.apk
- **Sunucu testleri:** Docker Desktop açıkken `Server\setup-dev.ps1`, sonra `dotnet test Server\GameServer.Tests`. İş bitince açtığın Docker'ı kapat.
- **Ayrı onay isteyenler** (geniş izin verilse bile): ücretli hizmet/barındırma, mağaza yayını, gerçek parayla satın alma, `main`'e birleştirme, gerçek oyuncu verisi silme. Özellik dalına göndermeden önce sor.
- Kullanıcı bazen "şarj %20'ye düşünce / kullanım hakkı dolmadan bilgisayarı kapat" der: önce APK'yı teslim et, sonra kapat.
