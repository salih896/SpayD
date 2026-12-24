#!/bin/bash
# DigitalOcean sunucusunda, tarayıcı konsolunda root olarak bir kez çalıştırılır (KURULUM.md).
# Sorulan veritabanı parolası yalnız bu sunucudaki .env dosyasına yazılır; ekrana basılmaz, depoya girmez.
set -euo pipefail
REPO=https://github.com/salih896/SpayD.git
BRANCH=feature/combat-prototype
DIR=/opt/koy

echo "== 1/5 Sistem güncellemesi ve Docker (Ubuntu paketleri)"
export DEBIAN_FRONTEND=noninteractive
apt-get update -q && apt-get upgrade -yq
apt-get install -yq git ufw unattended-upgrades docker.io docker-compose-v2 openssl curl
systemctl enable --now docker
dpkg-reconfigure -f noninteractive unattended-upgrades   # güvenlik güncellemeleri kendiliğinden

echo "== 2/5 Güvenlik duvarı: yalnız SSH, 80 ve 443"
ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443/tcp && ufw --force enable

echo "== 3/5 Oyun sunucusunun kodu"
if [ -d "$DIR/.git" ]; then git -C "$DIR" pull -q; else git clone -q --branch "$BRANCH" "$REPO" "$DIR"; fi
cd "$DIR/Server/deploy"

echo "== 4/5 Ayarlar"
if [ ! -f .env ]; then
  read -rp "Alan adı (ör. api.alanadin.com): " DOMAIN </dev/tty
  read -rp "Veritabanı host (DigitalOcean > koy-db > Connection details): " DBHOST </dev/tty
  read -rsp "Veritabanı parolası (ekranda görünmez): " DBPASS </dev/tty; echo
  umask 077
  printf 'DOMAIN=%s\nGAME_DB=Host=%s;Port=25060;Database=defaultdb;Username=doadmin;Password=%s;SSL Mode=Require\nAUTH_KEY=%s\n' \
    "$DOMAIN" "$DBHOST" "$DBPASS" "$(openssl rand -hex 32)" > .env
fi
# e-posta ile giriş (Brevo) ve destek adresi; boş bırakılırsa e-posta girişi kapalı kalır, betik yeniden çalıştırılınca sorar
if ! grep -q '^MAIL_KEY=.' .env; then
  read -rp "Destek e-postası (web sayfasında görünür): " SUPPORT </dev/tty
  read -rp "Giriş kodunu gönderen adres (ör. giris@alanadin.com): " MAILFROM </dev/tty
  read -rsp "Brevo API anahtarı (ekranda görünmez, yoksa boş geç): " MAILKEY </dev/tty; echo
  sed -i '/^SUPPORT_EMAIL=/d;/^MAIL_FROM=/d;/^MAIL_KEY=/d' .env
  printf 'SUPPORT_EMAIL=%s\nMAIL_FROM=%s\nMAIL_KEY=%s\n' "$SUPPORT" "$MAILFROM" "$MAILKEY" >> .env
fi
DOMAIN=$(grep '^DOMAIN=' .env | cut -d= -f2)

echo "== 5/5 Başlatma"
docker compose up -d --build
for i in $(seq 1 60); do curl -fsS "https://$DOMAIN/v1/health" >/dev/null 2>&1 && break; sleep 5; done
if curl -fsS "https://$DOMAIN/v1/health"; then echo; echo "HAZIR: https://$DOMAIN"
else echo "Sağlık denetimi geçmedi. Alan adının A kaydı bu sunucuyu gösteriyor mu? Günlük: docker compose logs --tail 50"; exit 1; fi
