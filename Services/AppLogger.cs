using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace ReportingApp.Services
{
    public enum LogLevel
    {
        Info,
        Warning,
        Error,
        Success
    }

    public class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public LogLevel Level { get; set; }
        public string Category { get; set; } = "";
        public string Message { get; set; } = "";

        public override string ToString()
        {
            return $"[{Timestamp:yyyy-MM-dd hh:mm:ss tt}] [{Level}] [{Category}] {Message}";
        }
    }

    public static class AppLogger
    {
        private static readonly ConcurrentQueue<LogEntry> _logs = new();
        private static readonly int MaxLogEntries = 5000;
        private static readonly string LogFolder;
        private static readonly object _fileLock = new();

        static AppLogger()
        {
            LogFolder = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "Logs");

            try { Directory.CreateDirectory(LogFolder); }
            catch { }
        }

        public static void Log(LogLevel level, string category, string message)
        {
            var entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Level = level,
                Category = category,
                Message = message
            };

            _logs.Enqueue(entry);

            while (_logs.Count > MaxLogEntries)
                _logs.TryDequeue(out _);

            WriteToFile(entry);
        }

        public static void Info(string category, string message)
            => Log(LogLevel.Info, category, message);

        public static void Warning(string category, string message)
            => Log(LogLevel.Warning, category, message);

        public static void Error(string category, string message)
            => Log(LogLevel.Error, category, message);

        public static void Success(string category, string message)
            => Log(LogLevel.Success, category, message);

        public static LogEntry[] GetLogs()
            => _logs.ToArray();

        public static LogEntry[] GetLogs(LogLevel level)
        {
            var list = new System.Collections.Generic.List<LogEntry>();
            foreach (var entry in _logs)
            {
                if (entry.Level == level)
                    list.Add(entry);
            }
            return list.ToArray();
        }

        public static void Clear()
        {
            while (_logs.TryDequeue(out _)) { }
        }

        private static void WriteToFile(LogEntry entry)
        {
            try
            {
                string fileName = $"SED_Log_{DateTime.Now:yyyyMMdd}.txt";
                string filePath = Path.Combine(LogFolder, fileName);

                lock (_fileLock)
                {
                    File.AppendAllText(filePath,
                        entry.ToString() + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { }
        }

        public static string GetLogFilePath()
        {
            return Path.Combine(LogFolder,
                $"SED_Log_{DateTime.Now:yyyyMMdd}.txt");
        }
    }
}
