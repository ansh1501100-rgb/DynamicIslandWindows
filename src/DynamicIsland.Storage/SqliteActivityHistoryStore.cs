using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Data.Sqlite;

namespace DynamicIsland.Storage;

/// <summary>
/// SQLite-backed local history store for completed activities, notifications, and downloads.
/// </summary>
public sealed class SqliteActivityHistoryStore : IActivityHistoryStore
{
    private readonly string _dbPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;
    private bool _disposed;

    public SqliteActivityHistoryStore(string? dbPath = null)
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DynamicIslandWindows");
        _dbPath = dbPath ?? Path.Combine(baseDir, "history.db");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized) return;

            var dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using var conn = CreateConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode = WAL;
                CREATE TABLE IF NOT EXISTS activity_history (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    activity_id TEXT NOT NULL,
                    activity_type TEXT NOT NULL,
                    title TEXT NOT NULL,
                    subtitle TEXT NOT NULL,
                    status TEXT NOT NULL,
                    recorded_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_activity_history_recorded_at ON activity_history(recorded_at DESC);
                """;
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecordAsync(ActivityModel activity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO activity_history (activity_id, activity_type, title, subtitle, status, recorded_at)
                VALUES ($activityId, $activityType, $title, $subtitle, $status, $recordedAt);
                """;
            cmd.Parameters.AddWithValue("$activityId", activity.Id);
            cmd.Parameters.AddWithValue("$activityType", activity.Type.ToString());
            cmd.Parameters.AddWithValue("$title", activity.Title);
            cmd.Parameters.AddWithValue("$subtitle", activity.Subtitle);
            cmd.Parameters.AddWithValue("$status", activity.Status.ToString());
            cmd.Parameters.AddWithValue("$recordedAt", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<ActivityHistoryEntry>> GetRecentAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var results = new List<ActivityHistoryEntry>();
            await using var conn = CreateConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, activity_id, activity_type, title, subtitle, status, recorded_at
                FROM activity_history
                ORDER BY id DESC
                LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                Enum.TryParse<ActivityType>(reader.GetString(2), out var type);
                Enum.TryParse<ActivityStatus>(reader.GetString(5), out var status);
                DateTimeOffset.TryParse(reader.GetString(6), out var recordedAt);

                results.Add(new ActivityHistoryEntry(
                    RowId: reader.GetInt64(0),
                    ActivityId: reader.GetString(1),
                    Type: type,
                    Title: reader.GetString(3),
                    Subtitle: reader.GetString(4),
                    Status: status,
                    RecordedAt: recordedAt));
            }

            return results;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PurgeExpiredAsync(int retentionDays, CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }

        var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, retentionDays)).ToString("O");
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM activity_history WHERE recorded_at < $cutoff;";
            cmd.Parameters.AddWithValue("$cutoff", cutoff);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM activity_history;";
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private SqliteConnection CreateConnection()
    {
        return new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Pooling = false
        }.ToString());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gate.Dispose();
    }
}
