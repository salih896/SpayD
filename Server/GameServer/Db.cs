using Npgsql;

namespace GameServer;

/// <summary>PostgreSQL erişimi. Şema başlangıçta kurulur (IF NOT EXISTS); tüm sorgular parametreli.</summary>
public sealed class Db
{
    public readonly NpgsqlDataSource Source;
    public Db(string connection) { Source = NpgsqlDataSource.Create(connection); }

    public async Task Migrate()
    {
        await using var c = Source.CreateCommand(@"
CREATE TABLE IF NOT EXISTS players (
  id uuid PRIMARY KEY, secret_hash bytea NOT NULL, name text NOT NULL, created timestamptz NOT NULL DEFAULT now());
CREATE TABLE IF NOT EXISTS saves (
  player_id uuid PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE, version int NOT NULL, data text NOT NULL,
  updated timestamptz NOT NULL DEFAULT now());
CREATE TABLE IF NOT EXISTS battles (
  id uuid PRIMARY KEY, attacker uuid NOT NULL REFERENCES players(id) ON DELETE CASCADE,
  target_level int NOT NULL, difficulty int NOT NULL, target_seed int NOT NULL, seed int NOT NULL,
  snapshot text NOT NULL, started timestamptz NOT NULL DEFAULT now(), finished timestamptz, commands text, result text);
CREATE INDEX IF NOT EXISTS battles_open ON battles(attacker) WHERE finished IS NULL;
ALTER TABLE saves ADD COLUMN IF NOT EXISTS last_batch text;"); // yanıtı kaybolup yeniden gönderilen paket ikinci kez işlenmez
        await c.ExecuteNonQueryAsync();
    }
}
