using System;
using System.Data;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;

namespace ReportingApp.Services
{
    /// <summary>
    /// Auto Backup and Data Archival service.
    /// </summary>
    public static class BackupService
    {
        public class BackupConfig
        {
            public string BackupFolderPath { get; set; } = "";
            public bool AutoBackupEnabled { get; set; }
            public string BackupTime { get; set; } = "02:00"; // 24-hour format
            public int RetentionDays { get; set; } = 30;
            public bool ArchiveOldData { get; set; }
            public int ArchiveAfterDays { get; set; } = 90;
            public DateTime LastBackupTime { get; set; } = DateTime.MinValue;
        }

        private static BackupConfig _config = new();
        private static DateTime _lastBackupCheck = DateTime.MinValue;

        public static void Configure(BackupConfig config) => _config = config;
        public static BackupConfig GetConfig() => _config;

        /// <summary>
        /// Creates a backup of the SQL database to a .bak file.
        /// </summary>
        public static async Task<(bool Success, string Message, string FilePath)> CreateBackupAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_config.BackupFolderPath))
                    return (false, "Backup folder not configured", "");

                string cs = DatabaseService.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    return (false, "Database not configured", "");

                // Ensure backup folder exists
                Directory.CreateDirectory(_config.BackupFolderPath);

                string dbName = Settings.Default.SqlDatabaseName ?? "ReportingDB";
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backupFile = Path.Combine(_config.BackupFolderPath, $"{dbName}_{timestamp}.bak");

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync(cancellationToken);

                // Use BACKUP DATABASE command
                string query = $@"BACKUP DATABASE [{dbName}] TO DISK = @BackupPath
                                  WITH FORMAT, COMPRESSION, NAME = @BackupName";

                using var cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@BackupPath", backupFile);
                cmd.Parameters.AddWithValue("@BackupName", $"{dbName} Backup {timestamp}");
                cmd.CommandTimeout = 600; // 10 minute timeout

                await cmd.ExecuteNonQueryAsync(cancellationToken);

                _config.LastBackupTime = DateTime.Now;
                AppLogger.Success("BackupService", $"Database backup created: {backupFile}");

                // Clean old backups
                await CleanOldBackupsAsync();

                return (true, $"Backup created successfully", backupFile);
            }
            catch (Exception ex)
            {
                AppLogger.Error("BackupService", $"Backup failed: {ex.Message}");
                return (false, $"Backup failed: {ex.Message}", "");
            }
        }

        /// <summary>
        /// Creates a CSV export of all data as a backup alternative.
        /// </summary>
        public static async Task<(bool Success, string Message, string FilePath)> CreateCsvBackupAsync(
            string tableName,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!SecurityHelper.IsValidSqlIdentifier(tableName))
                    return (false, "Invalid table name", "");

                if (string.IsNullOrWhiteSpace(_config.BackupFolderPath))
                    return (false, "Backup folder not configured", "");

                string cs = DatabaseService.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    return (false, "Database not configured", "");

                Directory.CreateDirectory(_config.BackupFolderPath);

                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backupFile = Path.Combine(_config.BackupFolderPath, $"{tableName}_{timestamp}.csv");

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync(cancellationToken);

                string query = $"SELECT * FROM {SecurityHelper.SanitizeSqlIdentifier(tableName)}";
                using var cmd = new SqlCommand(query, conn);
                using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                using var writer = new StreamWriter(backupFile);

                // Write headers
                var headers = new string[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++)
                    headers[i] = reader.GetName(i);
                await writer.WriteLineAsync(string.Join(",", headers));

                // Write data
                while (await reader.ReadAsync(cancellationToken))
                {
                    var values = new string[reader.FieldCount];
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        values[i] = reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()?.Replace(",", ";") ?? "";
                    }
                    await writer.WriteLineAsync(string.Join(",", values));
                }

                _config.LastBackupTime = DateTime.Now;
                AppLogger.Success("BackupService", $"CSV backup created: {backupFile}");

                return (true, $"CSV backup created", backupFile);
            }
            catch (Exception ex)
            {
                AppLogger.Error("BackupService", $"CSV backup failed: {ex.Message}");
                return (false, $"CSV backup failed: {ex.Message}", "");
            }
        }

        /// <summary>
        /// Archives old data by moving it to an archive table and deleting from source.
        /// </summary>
        public static async Task<(bool Success, string Message, int RowsArchived)> ArchiveOldDataAsync(
            string tableName,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!SecurityHelper.IsValidSqlIdentifier(tableName))
                    return (false, "Invalid table name", 0);

                string cs = DatabaseService.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    return (false, "Database not configured", 0);

                DateTime cutoffDate = DateTime.Now.AddDays(-_config.ArchiveAfterDays);
                string archiveTable = $"{tableName}_Archive";

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync(cancellationToken);

                string safeTable = SecurityHelper.SanitizeSqlIdentifier(tableName);
                string safeArchive = SecurityHelper.SanitizeSqlIdentifier(archiveTable);

                // Create archive table if not exists
                string createArchive = $@"
                    IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = '{archiveTable}')
                    BEGIN
                        SELECT * INTO {safeArchive} FROM {safeTable} WHERE 1 = 0
                    END";
                using (var cmd = new SqlCommand(createArchive, conn))
                    await cmd.ExecuteNonQueryAsync(cancellationToken);

                // Find DateTime column
                string? dtCol = null;
                string colQuery = @"SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS
                                     WHERE TABLE_NAME = @TableName
                                     AND (DATA_TYPE = 'datetime' OR DATA_TYPE = 'datetime2' OR DATA_TYPE = 'smalldatetime')
                                     ORDER BY ORDINAL_POSITION";
                using (var cmd = new SqlCommand(colQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@TableName", tableName);
                    using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                    if (await reader.ReadAsync(cancellationToken))
                        dtCol = reader.GetString(0);
                }

                if (dtCol == null)
                    return (false, "No DateTime column found for archiving", 0);

                string safeDtCol = SecurityHelper.SanitizeSqlIdentifier(dtCol);

                // Move old data to archive
                string archiveQuery = $@"
                    INSERT INTO {safeArchive}
                    SELECT * FROM {safeTable} WHERE {safeDtCol} < @CutoffDate";

                int rowsMoved;
                using (var cmd = new SqlCommand(archiveQuery, conn))
                {
                    cmd.Parameters.AddWithValue("@CutoffDate", cutoffDate);
                    rowsMoved = await cmd.ExecuteNonQueryAsync(cancellationToken);
                }

                // Delete archived rows from source
                if (rowsMoved > 0)
                {
                    string deleteQuery = $"DELETE FROM {safeTable} WHERE {safeDtCol} < @CutoffDate";
                    using var cmd = new SqlCommand(deleteQuery, conn);
                    cmd.Parameters.AddWithValue("@CutoffDate", cutoffDate);
                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                }

                AppLogger.Success("BackupService", $"Archived {rowsMoved} rows from {tableName}");
                return (true, $"Archived {rowsMoved} rows before {cutoffDate:dd-MM-yyyy}", rowsMoved);
            }
            catch (Exception ex)
            {
                AppLogger.Error("BackupService", $"Archive failed: {ex.Message}");
                return (false, $"Archive failed: {ex.Message}", 0);
            }
        }

        /// <summary>
        /// Checks if auto backup should run and executes it.
        /// Called periodically from MainWindow or AutoReport timer.
        /// </summary>
        public static async Task CheckAndRunAutoBackupAsync(CancellationToken cancellationToken = default)
        {
            if (!_config.AutoBackupEnabled) return;

            DateTime now = DateTime.Now;
            if ((now - _lastBackupCheck).TotalMinutes < 30) return; // Check every 30 min max
            _lastBackupCheck = now;

            // Parse backup time
            if (TimeSpan.TryParse(_config.BackupTime, out TimeSpan backupTime))
            {
                TimeSpan currentTime = now.TimeOfDay;
                TimeSpan diff = currentTime - backupTime;

                // Run if within 30 minutes of backup time and not already run today
                if (Math.Abs(diff.TotalMinutes) < 30 &&
                    _config.LastBackupTime.Date < now.Date)
                {
                    await CreateBackupAsync(cancellationToken);
                }
            }
        }

        /// <summary>
        /// Cleans old backup files beyond retention period.
        /// </summary>
        private static Task CleanOldBackupsAsync()
        {
            try
            {
                if (!Directory.Exists(_config.BackupFolderPath)) return Task.CompletedTask;

                DateTime cutoff = DateTime.Now.AddDays(-_config.RetentionDays);
                foreach (string file in Directory.GetFiles(_config.BackupFolderPath, "*.bak"))
                {
                    if (File.GetCreationTime(file) < cutoff)
                    {
                        File.Delete(file);
                        AppLogger.Info("BackupService", $"Deleted old backup: {Path.GetFileName(file)}");
                    }
                }
                foreach (string file in Directory.GetFiles(_config.BackupFolderPath, "*.csv"))
                {
                    if (File.GetCreationTime(file) < cutoff)
                    {
                        File.Delete(file);
                        AppLogger.Info("BackupService", $"Deleted old backup: {Path.GetFileName(file)}");
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("BackupService", $"Cleanup error: {ex.Message}");
            }
            return Task.CompletedTask;
        }
    }
}
