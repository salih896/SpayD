# Oyun sunucusu (Aşama 7a, yalnızca yerel)

Plan: `docs/asama7-sunucu-plani.md`. Oyun kuralları `Core/` klasöründen derlenir (istemciyle aynı kod).

## Kurulum (bir kez)
1. .NET 8 SDK ve Docker Desktop.
2. `powershell -File Server/setup-dev.ps1`: rastgele veritabanı parolası (`Server/.env`) ve imza anahtarı
   (`GameServer/appsettings.Development.json`) üretir, PostgreSQL'i 127.0.0.1:5433'te başlatır. Bu iki dosya depoya girmez.

## Çalıştırma ve test
- `dotnet run --project Server/GameServer` (Development ortamı)
- `dotnet test Server` (PostgreSQL açık olmalı)

## Bu bilgisayarı sunucu yapmak (approved #196)
`powershell -ExecutionPolicy Bypass -File Server/pc/baslat.ps1`: veritabanı, sunucu ve 100 bot oyuncu; aynı Wi-Fi'deki telefon ekranda yazan adresle bağlanır.
Bot sayısı: `Server/pc/.env` içine `BOTS=100`. Test APK'sı adresi kendiliğinden bilsin: `Tools/ayna-apk.ps1 -Sunucu http://<adres>:5008`.

## Uçlar
| Uç | İş |
|---|---|
| `POST /v1/auth/guest {name}` | misafir hesap: `playerId`, `secret` (cihazda saklanır), `token` (24 sa) |
| `POST /v1/auth/login {playerId, secret}` | yeni `token` |
| `DELETE /v1/account` | hesap ve tüm verisi kalıcı silinir |
| `GET /v1/save` | sunucudaki kayıt ve sürümü |
| `PUT /v1/save {version, data}` | yalnızca geliştirme/test: kaydı doğrudan yazar (canlıda kapalı) |
| `POST /v1/save/new` | yeni oyunu sunucu kurar (kayıt yoksa) |
| `POST /v1/actions {version, actions:[{t, a}]}` | işlemler (`Core/Game/GameActions.cs` satırları) sunucu saatinde sırayla doğrulanır; biri tutmazsa hiçbiri yazılmaz (422 + sunucu kaydı) |
| `POST /v1/scout {next}` | saldırılacak tek köyü sunucu seçer ve saklar (karar #188): ilk köy ücretsiz, `next` deponun %1'ini öder; gerçek oyuncu yoksa alıştırma köyü |
| `POST /v1/battle/start {difficulty, mode}` | `mode: "scout"` gösterilen köye saldırır (canlıda tek yol; ayrıca `revenge`, `again`); tohumları sunucu seçer, saldıranın kaydını dondurur |
| `POST /v1/battle/{id}/finish {commands}` | komutlar sunucuda tekrar oynatılır; sonuç ve yeni kayıt döner |

## Henüz yok (sıradaki adımlar)
- Lonca savaşı saldırısı.
- İstemci bağlantısı (7b), canlı barındırma ve HTTPS (7d, ücretli, onay gerekir).
