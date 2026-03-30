using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReportingApp.Services;

namespace ReportingApp
{
    public class TrendSensorConfig
    {
        public string ColumnName { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Unit { get; set; } = "";
        public double MinValue { get; set; } = 0;
        public double MaxValue { get; set; } = 100;
        public double HighAlarm { get; set; } = double.NaN;
        public double LowAlarm { get; set; } = double.NaN;
        public double HighWarning { get; set; } = double.NaN;
        public double LowWarning { get; set; } = double.NaN;
        public string ColorHex { get; set; } = "#34d399";
        public bool IsEnabled { get; set; } = true;
        public int YAxisIndex { get; set; } = 0; // 0=left, 1=right
        public double LineThickness { get; set; } = 2.0;
    }

    public class TrendSettingsData
    {
        public string TableName { get; set; } = "";
        public string DateTimeColumn { get; set; } = "";
        public List<TrendSensorConfig> Sensors { get; set; } = new();
        public int RefreshIntervalSeconds { get; set; } = 5;
        public int DefaultTimeRangeMinutes { get; set; } = 30;
        public bool ShowGrid { get; set; } = true;
        public bool ShowLegend { get; set; } = true;
        public bool ShowCrosshair { get; set; } = true;
        public bool DarkChartBackground { get; set; } = true;

        // ─── Separate Trending Database Connection ──────
        public string TrendDbServer { get; set; } = "";
        public string TrendDbName { get; set; } = "";
        public string TrendDbAuthMode { get; set; } = "Windows"; // "Windows" or "SQL"
        public string TrendDbUsername { get; set; } = "";
        public string TrendDbPassword { get; set; } = ""; // encrypted
        public bool TrendDbConfigured { get; set; } = false;
    }

    public static class TrendSettingsManager
    {
        private static readonly string SettingsFilePath;
        private static TrendSettingsData? _cached;

        static TrendSettingsManager()
        {
            SettingsFilePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "TrendSettings.json");
        }

        public static TrendSettingsData Load()
        {
            if (_cached != null)
                return _cached;

            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var options = new JsonSerializerOptions
                    {
                        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
                    };
                    _cached = JsonSerializer.Deserialize<TrendSettingsData>(json, options)
                              ?? new TrendSettingsData();
                    return _cached;
                }
            }
            catch
            {
                AppLogger.Error("TrendSettings", "Failed to load trend settings");
            }

            _cached = new TrendSettingsData();
            return _cached;
        }

        public static void Save(TrendSettingsData data)
        {
            try
            {
                _cached = data;
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
                };
                string json = JsonSerializer.Serialize(data, options);
                File.WriteAllText(SettingsFilePath, json);
                AppLogger.Success("TrendSettings", "Trend settings saved");
            }
            catch (Exception ex)
            {
                AppLogger.Error("TrendSettings", "Save failed: " + ex.Message);
            }
        }

        public static void ClearCache()
        {
            _cached = null;
        }

        // ─── Default Color Palette (matches Live Strip order) ──
        private static readonly string[] DefaultColors =
        {
            "#60a5fa", "#34d399", "#fbbf24", "#f472b6",
            "#a78bfa", "#5dcaa5", "#ed93b1", "#97c459",
            "#f09595", "#85b7eb", "#FFB86B", "#6BFFB8",
            "#D06BFF", "#FF6BD0", "#6BD0FF", "#FFFF6B"
        };

        public static string GetDefaultColor(int index)
        {
            return DefaultColors[index % DefaultColors.Length];
        }

        /// <summary>
        /// Builds connection string for the separate Trending database.
        /// </summary>
        public static string BuildTrendConnectionString()
        {
            var data = Load();
            if (!data.TrendDbConfigured || string.IsNullOrWhiteSpace(data.TrendDbServer) || string.IsNullOrWhiteSpace(data.TrendDbName))
                return "";

            if (data.TrendDbAuthMode == "SQL")
            {
                string pwd = SecurityHelper.Decrypt(data.TrendDbPassword ?? "");
                return $"Server={data.TrendDbServer};Database={data.TrendDbName};" +
                       $"User Id={data.TrendDbUsername};Password={pwd};" +
                       $"TrustServerCertificate=True;Connect Timeout=5;Encrypt=True;";
            }

            return $"Server={data.TrendDbServer};Database={data.TrendDbName};" +
                   $"Integrated Security=True;TrustServerCertificate=True;" +
                   $"Connect Timeout=5;Encrypt=True;";
        }

        /// <summary>
        /// Check if trending database is connected.
        /// </summary>
        public static bool IsTrendDbConnected()
        {
            try
            {
                string cs = BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs)) return false;
                using var conn = new Microsoft.Data.SqlClient.SqlConnection(cs);
                conn.Open();
                return true;
            }
            catch { return false; }
        }
    }
}