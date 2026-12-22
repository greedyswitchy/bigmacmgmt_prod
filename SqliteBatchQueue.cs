using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace ArmDeviceAgent;

public sealed record StoredBatch(
    long RowId,
    string BatchId,
    string PayloadJson,
    int Attempts = 0,
    string LastError = ""
);

public sealed class SqliteBatchQueue
{
    private const int MaxQueuedBatches = 5000;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _dbLock = new(1, 1);

    public SqliteBatchQueue(IOptions<AgentOptions> options)
    {
        string dbPath = Path.IsPathRooted(options.Value.SqliteDbPath)
            ? options.Value.SqliteDbPath
            : Path.Combine(AppContext.BaseDirectory, options.Value.SqliteDbPath);

        string? dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

        _connectionString = $"Data Source={dbPath};Cache=Shared;Mode=ReadWriteCreate";
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA busy_timeout = 5000;
                """;
            pragma.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS pending_batches (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    batch_id TEXT NOT NULL,
                    payload_json TEXT NOT NULL,
                    created_at TEXT NOT NULL,
                    attempts INTEGER NOT NULL DEFAULT 0,
                    next_retry_at TEXT NOT NULL DEFAULT '',
                    last_error TEXT NOT NULL DEFAULT ''
                );
                """;
            cmd.ExecuteNonQuery();
        }

        // Безопасная миграция, если база осталась от старой версии
        EnsureColumn(conn, "pending_batches", "attempts", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(conn, "pending_batches", "next_retry_at", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "pending_batches", "last_error", "TEXT NOT NULL DEFAULT ''");

        using var idx = conn.CreateCommand();
        idx.CommandText = "CREATE INDEX IF NOT EXISTS idx_pending_retry ON pending_batches(next_retry_at, id);";
        idx.ExecuteNonQuery();
    }

    private static void EnsureColumn(SqliteConnection conn, string table, string column, string definition)
    {
        using var check = conn.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table});";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (reader.GetString(1).Equals(column, StringComparison.OrdinalIgnoreCase))
                return;
        }

        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }

    public async Task EnqueueAsync(Guid batchId, string json, CancellationToken ct)
    {
        await _dbLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO pending_batches (batch_id, payload_json, created_at, attempts, next_retry_at, last_error)
                    VALUES ($bid, $json, $ts, 0, '', '');
                    """;
                cmd.Parameters.AddWithValue("$bid", batchId.ToString());
                cmd.Parameters.AddWithValue("$json", json);
                cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToString("O"));
                await cmd.ExecuteNonQueryAsync(ct);
            }

            // Ограничиваем размер очереди, чтобы не забить диск в долгом офлайне
            await using var prune = conn.CreateCommand();
            prune.CommandText = """
                DELETE FROM pending_batches
                WHERE id NOT IN (
                    SELECT id FROM pending_batches ORDER BY id DESC LIMIT $max
                );
                """;
            prune.Parameters.AddWithValue("$max", MaxQueuedBatches);
            await prune.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public Task<List<StoredBatch>> PeekOldestAsync(int limit, CancellationToken ct) =>
        PeekReadyAsync(limit, ct);

    public async Task<List<StoredBatch>> PeekReadyAsync(int limit, CancellationToken ct)
    {
        await _dbLock.WaitAsync(ct);
        try
        {
            var result = new List<StoredBatch>();
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, batch_id, payload_json, attempts, last_error
                FROM pending_batches
                WHERE next_retry_at = '' OR next_retry_at <= $now
                ORDER BY id ASC
                LIMIT $lim;
                """;
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$lim", limit);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                result.Add(new StoredBatch(
                    RowId: reader.GetInt64(0),
                    BatchId: reader.GetString(1),
                    PayloadJson: reader.GetString(2),
                    Attempts: reader.GetInt32(3),
                    LastError: reader.GetString(4)
                ));
            }
            return result;
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task MarkFailedAsync(long rowId, string error, TimeSpan? overrideBackoff = null, CancellationToken ct = default)
    {
        await _dbLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);

            int attempts = 0;
            await using (var get = conn.CreateCommand())
            {
                get.CommandText = "SELECT attempts FROM pending_batches WHERE id = $id;";
                get.Parameters.AddWithValue("$id", rowId);
                var obj = await get.ExecuteScalarAsync(ct);
                if (obj == null) return;
                attempts = Convert.ToInt32(obj) + 1;
            }

            // Экспоненциальный backoff: 5с, 10с, 20с, 40с ... максимум 10 минут
            var delay = overrideBackoff ?? TimeSpan.FromSeconds(Math.Min(600, 5 * Math.Pow(2, Math.Min(attempts - 1, 7))));
            var nextRetry = DateTimeOffset.UtcNow.Add(delay).ToString("O");
            string shortErr = error.Length > 300 ? error[..300] : error;

            await using var upd = conn.CreateCommand();
            upd.CommandText = """
                UPDATE pending_batches
                SET attempts = $att, next_retry_at = $next, last_error = $err
                WHERE id = $id;
                """;
            upd.Parameters.AddWithValue("$att", attempts);
            upd.Parameters.AddWithValue("$next", nextRetry);
            upd.Parameters.AddWithValue("$err", shortErr);
            upd.Parameters.AddWithValue("$id", rowId);
            await upd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task DeleteAsync(long rowId, CancellationToken ct)
    {
        await _dbLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM pending_batches WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", rowId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task<int> GetPendingCountAsync(CancellationToken ct = default)
    {
        await _dbLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM pending_batches;";
            var obj = await cmd.ExecuteScalarAsync(ct);
            return obj == null ? 0 : Convert.ToInt32(obj);
        }
        finally
        {
            _dbLock.Release();
        }
    }
}
