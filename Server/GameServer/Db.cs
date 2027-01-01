using Npgsql;

namespace GameServer;

/// <summary>PostgreSQL erişimi. Şema başlangıçta kurulur (IF NOT EXISTS); tüm sorgular parametreli.</summary>
public sealed class Db
{
    public readonly NpgsqlDataSource Source;
    public Db(string connection) { Source = NpgsqlDataSource.Create(connection); }

    public async Task Migrate()
    {
        // her satır kendi başına çalışır (çok tablolu kilit, çalışan sunucuyla kilitlenme yapar); aynı anda açılan iki sunucu sıraya girer
        await using var conn = await Source.OpenConnectionAsync();
        await Run(conn, "SELECT pg_advisory_lock(172)");
        try { foreach (var s in Schema.Split(';')) await Run(conn, s); }
        finally { await Run(conn, "SELECT pg_advisory_unlock(172)"); }
    }

    private static async Task Run(NpgsqlConnection conn, string sql)
    {
        await using var c = new NpgsqlCommand(sql, conn);
        await c.ExecuteNonQueryAsync();
    }

    private const string Schema = @"
CREATE TABLE IF NOT EXISTS players (
  id uuid PRIMARY KEY, secret_hash bytea NOT NULL, name text NOT NULL, created timestamptz NOT NULL DEFAULT now());
CREATE TABLE IF NOT EXISTS saves (
  player_id uuid PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE, version int NOT NULL, data text NOT NULL,
  updated timestamptz NOT NULL DEFAULT now());
CREATE TABLE IF NOT EXISTS battles (
  id uuid PRIMARY KEY, attacker uuid NOT NULL REFERENCES players(id) ON DELETE CASCADE,
  target_level int NOT NULL, difficulty int NOT NULL, target_seed int NOT NULL, seed int NOT NULL,
  snapshot text NOT NULL, started timestamptz NOT NULL DEFAULT now(), finished timestamptz, commands text, result text);
CREATE TABLE IF NOT EXISTS scouts (player_id uuid PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE, rival uuid, target_level int NOT NULL, target_seed int NOT NULL, made timestamptz NOT NULL);
CREATE INDEX IF NOT EXISTS battles_open ON battles(attacker) WHERE finished IS NULL;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS last_batch text;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS level int NOT NULL DEFAULT 1;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS trophies int NOT NULL DEFAULT 0;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS name text;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS shield_until timestamptz;
CREATE INDEX IF NOT EXISTS saves_trophies ON saves(trophies DESC);
ALTER TABLE battles ADD COLUMN IF NOT EXISTS defender uuid REFERENCES players(id) ON DELETE SET NULL;
ALTER TABLE battles ADD COLUMN IF NOT EXISTS target text;
ALTER TABLE battles ADD COLUMN IF NOT EXISTS extra_loot int NOT NULL DEFAULT 0;
ALTER TABLE battles ADD COLUMN IF NOT EXISTS avenged boolean NOT NULL DEFAULT false;
CREATE INDEX IF NOT EXISTS battles_defender ON battles(defender, finished DESC) WHERE defender IS NOT NULL;
ALTER TABLE players ADD COLUMN IF NOT EXISTS invite_code text UNIQUE;
ALTER TABLE players ADD COLUMN IF NOT EXISTS invited_by uuid;
ALTER TABLE players ADD COLUMN IF NOT EXISTS email text UNIQUE;
ALTER TABLE players ADD COLUMN IF NOT EXISTS bot_next timestamptz;
CREATE TABLE IF NOT EXISTS logins (secret_hash bytea PRIMARY KEY, player_id uuid NOT NULL REFERENCES players(id) ON DELETE CASCADE, made timestamptz NOT NULL);
CREATE INDEX IF NOT EXISTS logins_player ON logins(player_id);
CREATE TABLE IF NOT EXISTS email_codes (email text PRIMARY KEY, code_hash bytea NOT NULL, expires timestamptz NOT NULL, attempts int NOT NULL DEFAULT 0,
  sent timestamptz NOT NULL, hour timestamptz NOT NULL, sends int NOT NULL)"; // last_batch: yanıtı kaybolup yeniden gönderilen paket ikinci kez işlenmez; bot_next: dolu ise bot (approved #196), sonraki giriş zamanı
}
