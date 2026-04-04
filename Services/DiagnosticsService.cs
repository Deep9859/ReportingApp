using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ReportingApp.Services
{
    /// <summary>
    /// System Health Monitor and Diagnostics service.
    /// </summary>
    public static class DiagnosticsService
    {
        public class SystemHealth
        {
            public double CpuUsagePercent { get; set; }
            public double MemoryUsedMB { get; set; }
            public double MemoryTotalMB { get; set; }
            public double MemoryUsagePercent { get; set; }
            public double DiskUsedGB { get; set; }
            public double DiskTotalGB { get; set; }
            public double DiskUsagePercent { get; set; }
            public TimeSpan Uptime { get; set; }
            public string MachineName { get; set; } = "";
            public string OsVersion { get; set; } = "";
            public int ProcessCount { get; set; }
            public double AppMemoryMB { get; set; }
            public DateTime Timestamp { get; set; }
        }

        public class DatabaseDiagnostics
        {
            public bool IsConnected { get; set; }
            public double ConnectionLatencyMs { get; set; }
            public int TableCount { get; set; }
            public long RowCount { get; set; }
            public string DatabaseName { get; set; } = "";
            public string ServerVersion { get; set; } = "";
            public double LastQueryTimeMs { get; set; }
            public string ErrorMessage { get; set; } = "";
        }

        public class LogEntry
        {
            public DateTime Timestamp { get; set; }
            public string Level { get; set; } = "";
            public string Category { get; set; } = "";
            public string Message { get; set; } = "";
        }

        private static readonly List<LogEntry> _diagnosticLogs = new();
        private static readonly object _logLock = new();

        /// <summary>
        /// Gets current system health metrics.
        /// </summary>
        public static SystemHealth GetSystemHealth()
        {
            var health = new SystemHealth
            {
                MachineName = Environment.MachineName,
                OsVersion = Environment.OSVersion.ToString(),
                Timestamp = DateTime.Now
            };

            try
            {
                // Process info
                var process = Process.GetCurrentProcess();
                health.AppMemoryMB = Math.Round(process.WorkingSet64 / (1024.0 * 1024.0), 1);
                health.Uptime = DateTime.Now - process.StartTime;
                health.ProcessCount = Process.GetProcesses().Length;

                // Memory
                var gcMemory = GC.GetTotalMemory(false);
                health.MemoryUsedMB = Math.Round(gcMemory / (1024.0 * 1024.0), 1);

                // Using performance counter for more accurate memory
                try
                {
                    using var memCounter = new PerformanceCounter("Memory", "Available MBytes");
                    float availableMB = memCounter.NextValue();
                    // Estimate total (common default is 8GB, 16GB etc)
                    health.MemoryTotalMB = Math.Round(availableMB + health.MemoryUsedMB, 1);
                    health.MemoryUsagePercent = health.MemoryTotalMB > 0
                        ? Math.Round(health.MemoryUsedMB / health.MemoryTotalMB * 100, 1)
                        : 0;
                }
                catch
                {
                    health.MemoryTotalMB = 0;
                    health.MemoryUsagePercent = 0;
                }

                // CPU
                try
                {
                    using var cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                    cpuCounter.NextValue(); // First call returns 0
                    System.Threading.Thread.Sleep(100);
                    health.CpuUsagePercent = Math.Round(cpuCounter.NextValue(), 1);
                }
                catch
                {
                    health.CpuUsagePercent = 0;
                }

                // Disk
                try
                {
                    var drive = new System.IO.DriveInfo("C:");
                    health.DiskTotalGB = Math.Round(drive.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                    health.DiskUsedGB = Math.Round((drive.TotalSize - drive.AvailableFreeSpace) / (1024.0 * 1024.0 * 1024.0), 1);
                    health.DiskUsagePercent = health.DiskTotalGB > 0
                        ? Math.Round(health.DiskUsedGB / health.DiskTotalGB * 100, 1)
                        : 0;
                }
                catch
                {
                    health.DiskTotalGB = 0;
                    health.DiskUsedGB = 0;
                    health.DiskUsagePercent = 0;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Diagnostics", $"Error getting system health: {ex.Message}");
            }

            return health;
        }

        /// <summary>
        /// Runs database diagnostics (connection, latency, table count, row count).
        /// </summary>
        public static async Task<DatabaseDiagnostics> RunDatabaseDiagnosticsAsync(
            CancellationToken cancellationToken = default)
        {
            var diag = new DatabaseDiagnostics();

            try
            {
                string cs = MainWindow.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                {
                    diag.ErrorMessage = "Database not configured";
                    return diag;
                }

                var sw = Stopwatch.StartNew();

                using var conn = new Microsoft.Data.SqlClient.SqlConnection(cs);
                await conn.OpenAsync(cancellationToken);

                sw.Stop();
                diag.IsConnected = true;
                diag.ConnectionLatencyMs = sw.Elapsed.TotalMilliseconds;
                diag.DatabaseName = conn.Database;
                diag.ServerVersion = conn.ServerVersion;

                // Table count
                string tableQuery = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'";
                using (var cmd = new Microsoft.Data.SqlClient.SqlCommand(tableQuery, conn))
                    diag.TableCount = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));

                // Row count for main table
                string tableName = Properties.Settings.Default.SqlTableName?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(tableName) && SecurityHelper.IsValidSqlIdentifier(tableName))
                {
                    var sw2 = Stopwatch.StartNew();
                    string rowQuery = $"SELECT COUNT(*) FROM {SecurityHelper.SanitizeSqlIdentifier(tableName)}";
                    using (var cmd = new Microsoft.Data.SqlClient.SqlCommand(rowQuery, conn))
                        diag.RowCount = Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken));
                    sw2.Stop();
                    diag.LastQueryTimeMs = sw2.Elapsed.TotalMilliseconds;
                }
            }
            catch (Exception ex)
            {
                diag.IsConnected = false;
                diag.ErrorMessage = ex.Message;
            }

            return diag;
        }

        /// <summary>
        /// Runs a full diagnostics report.
        /// </summary>
        public static async Task<string> GenerateDiagnosticsReportAsync(
            CancellationToken cancellationToken = default)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== SED Plant Reporting Dashboard - Diagnostics Report ===");
            sb.AppendLine($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm:ss}");
            sb.AppendLine();

            // System Health
            sb.AppendLine("--- System Health ---");
            var health = GetSystemHealth();
            sb.AppendLine($"Machine: {health.MachineName}");
            sb.AppendLine($"OS: {health.OsVersion}");
            sb.AppendLine($"CPU Usage: {health.CpuUsagePercent}%");
            sb.AppendLine($"Memory: {health.MemoryUsedMB:F1} MB / {health.MemoryTotalMB:F1} MB ({health.MemoryUsagePercent}%)");
            sb.AppendLine($"Disk (C:): {health.DiskUsedGB:F1} GB / {health.DiskTotalGB:F1} GB ({health.DiskUsagePercent}%)");
            sb.AppendLine($"App Memory: {health.AppMemoryMB:F1} MB");
            sb.AppendLine($"App Uptime: {health.Uptime:hh\\:mm\\:ss}");
            sb.AppendLine($"Process Count: {health.ProcessCount}");
            sb.AppendLine();

            // Database Diagnostics
            sb.AppendLine("--- Database Diagnostics ---");
            var dbDiag = await RunDatabaseDiagnosticsAsync(cancellationToken);
            sb.AppendLine($"Connected: {dbDiag.IsConnected}");
            if (dbDiag.IsConnected)
            {
                sb.AppendLine($"Server: {dbDiag.DatabaseName}");
                sb.AppendLine($"Version: {dbDiag.ServerVersion}");
                sb.AppendLine($"Latency: {dbDiag.ConnectionLatencyMs:F1} ms");
                sb.AppendLine($"Tables: {dbDiag.TableCount}");
                sb.AppendLine($"Rows: {dbDiag.RowCount:N0}");
                sb.AppendLine($"Last Query: {dbDiag.LastQueryTimeMs:F1} ms");
            }
            else
            {
                sb.AppendLine($"Error: {dbDiag.ErrorMessage}");
            }
            sb.AppendLine();

            // Recent Logs
            sb.AppendLine("--- Recent Logs (Last 50) ---");
            var logs = GetRecentLogs(50);
            foreach (var log in logs)
            {
                sb.AppendLine($"[{log.Timestamp:HH:mm:ss}] [{log.Level}] [{log.Category}] {log.Message}");
            }

            return sb.ToString();
        }

        public static void AddLog(string level, string category, string message)
        {
            lock (_logLock)
            {
                _diagnosticLogs.Add(new LogEntry
                {
                    Timestamp = DateTime.Now,
                    Level = level,
                    Category = category,
                    Message = message
                });

                // Keep max 5000 logs
                while (_diagnosticLogs.Count > 5000)
                    _diagnosticLogs.RemoveAt(0);
            }
        }

        public static List<LogEntry> GetRecentLogs(int count = 100)
        {
            lock (_logLock)
            {
                return _diagnosticLogs.TakeLast(count).ToList();
            }
        }

        public static void ClearLogs()
        {
            lock (_logLock)
            {
                _diagnosticLogs.Clear();
            }
        }
    }
}
