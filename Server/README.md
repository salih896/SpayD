# Oyun sunucusu (Aşama 7a, yalnızca yerel)

Plan: `docs/asama7-sunucu-plani.md`. Oyun kuralları `Core/` klasöründen derlenir (istemciyle aynı kod).

## Kurulum (bir kez)
1. .NET 8 SDK ve Docker Desktop.
2. `powershell -File Server/setup-dev.ps1`: rastgele veritabanı parolası (`Server/.env`) ve imza anahtarı
   (`GameServer/appsettings.Development.json`) üretir, PostgreSQL'i 127.0.0.1:5433'te başlatır. Bu iki dosya depoya girmez.

## Çalıştırma ve test
- `dotnet run --project Server/GameServer` (Development ortamı)
- `dotnet test Server` (PostgreSQL açık olmalı)

## Uçlar
| Uç | İş |
|---|---|
| `POST /v1/auth/guest {name}` | misafir hesap: `playerId`, `secret` (cihazda saklanır), `token` (24 sa) |
| `POST /v1/auth/login {playerId, secret}` | yeni `token` |
| `DELETE /v1/account` | hesap ve tüm verisi kalıcı silinir |
| `GET/PUT /v1/save {version, data}` | bulut kayıt, sürüm kontrolü (eski sürümle yazma 409) |
| `POST /v1/battle/start {difficulty}` | hedef ve tohumları sunucu seçer, saldıranın kaydını dondurur |
| `POST /v1/battle/{id}/finish {commands}` | komutlar sunucuda tekrar oynatılır; sonuç ve yeni kayıt döner |

## Henüz yok (sıradaki adımlar)
- İşlemlerin tek tek sunucuda doğrulanması (şimdilik kayıt içeriğine güveniliyor), gerçek oyunculara saldırı ve eşleştirme, Redis.
- İstemci bağlantısı (7b), canlı barındırma ve HTTPS (7d, ücretli, onay gerekir).
