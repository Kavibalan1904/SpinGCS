using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Services;

namespace SpinGCS.Infrastructure.Persistence;

public class SqliteBackupService : IDatabaseBackupService
{
    private readonly SpinGcsDbContext _dbContext;
    private readonly ILogger<SqliteBackupService> _logger;

    public SqliteBackupService(SpinGcsDbContext dbContext, ILogger<SqliteBackupService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<string> BackupDatabaseAsync(string destinationDirectory, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        if (!Directory.Exists(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string backupFileName = $"SpinGCS_Backup_{timestamp}.db";
        string targetPath = Path.Combine(destinationDirectory, backupFileName);

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        // SQLite VACUUM INTO safely creates an immutable, consistent snapshot of the live database
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"VACUUM INTO '{targetPath.Replace("'", "''")}'";
            try
            {
                await cmd.ExecuteNonQueryAsync(ct);
                _logger.LogInformation("Created database backup via VACUUM INTO at {TargetPath}", targetPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "VACUUM INTO failed; attempting file copy fallback");
                // If in-memory or VACUUM INTO not supported on special connections, fallback to file copy if dataSource is a file
                string? dbPath = connection.DataSource;
                if (!string.IsNullOrEmpty(dbPath) && File.Exists(dbPath))
                {
                    File.Copy(dbPath, targetPath, overwrite: true);
                }
                else
                {
                    // For in-memory connection during testing, create a file and copy schema
                    using var destConn = new SqliteConnection($"Data Source={targetPath}");
                    await destConn.OpenAsync(ct);
                    if (connection is SqliteConnection srcSqlite)
                    {
                        srcSqlite.BackupDatabase(destConn);
                    }
                }
            }
        }

        return targetPath;
    }

    public async Task<bool> VerifyIntegrityAsync(CancellationToken ct = default)
    {
        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        var result = await cmd.ExecuteScalarAsync(ct);
        string status = result?.ToString() ?? "";

        bool isOk = string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase);
        _logger.LogInformation("Database integrity check result: {Status}", status);
        return isOk;
    }
}
