namespace SpinGCS.Application.Services;

public interface IDatabaseBackupService
{
    Task<string> BackupDatabaseAsync(string destinationDirectory, CancellationToken ct = default);
    Task<bool> VerifyIntegrityAsync(CancellationToken ct = default);
}
