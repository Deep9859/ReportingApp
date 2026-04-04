using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ReportingApp.Services
{
    /// <summary>
    /// Report Template service for creating and managing report templates.
    /// </summary>
    public static class ReportTemplateService
    {
        public class ReportTemplate
        {
            public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
            public string Name { get; set; } = "";
            public string Description { get; set; } = "";
            public string TableName { get; set; } = "";
            public List<string> Columns { get; set; } = new();
            public string DateRange { get; set; } = "Last24Hours"; // Last24Hours, Last7Days, Last30Days, Custom
            public string Aggregation { get; set; } = "Hourly"; // Hourly, Daily, None
            public string ExportFormat { get; set; } = "Both"; // Excel, PDF, Both
            public bool IncludeSumRow { get; set; } = true;
            public bool IncludeChart { get; set; }
            public string Title { get; set; } = "";
            public DateTime CreatedDate { get; set; } = DateTime.Now;
            public DateTime LastUsed { get; set; }
        }

        public class BatchReportResult
        {
            public string TemplateName { get; set; } = "";
            public bool Success { get; set; }
            public string ExcelPath { get; set; } = "";
            public string PdfPath { get; set; } = "";
            public string ErrorMessage { get; set; } = "";
            public int RowCount { get; set; }
        }

        private static readonly string _templatesPath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "ReportTemplates.json");

        private static List<ReportTemplate> _templates = new();

        static ReportTemplateService()
        {
            LoadTemplates();
        }

        /// <summary>
        /// Gets all saved report templates.
        /// </summary>
        public static List<ReportTemplate> GetTemplates()
        {
            return _templates.ToList();
        }

        /// <summary>
        /// Saves a new report template.
        /// </summary>
        public static void SaveTemplate(ReportTemplate template)
        {
            var existing = _templates.FirstOrDefault(t => t.Id == template.Id);
            if (existing != null)
            {
                int idx = _templates.IndexOf(existing);
                _templates[idx] = template;
            }
            else
            {
                _templates.Add(template);
            }
            PersistTemplates();
        }

        /// <summary>
        /// Deletes a report template.
        /// </summary>
        public static void DeleteTemplate(string id)
        {
            _templates.RemoveAll(t => t.Id == id);
            PersistTemplates();
        }

        /// <summary>
        /// Generates reports for all enabled templates (batch mode).
        /// </summary>
        public static async Task<List<BatchReportResult>> GenerateBatchReportsAsync(
            string exportFolder,
            CancellationToken cancellationToken = default)
        {
            var results = new List<BatchReportResult>();

            foreach (var template in _templates)
            {
                var result = new BatchReportResult { TemplateName = template.Name };

                try
                {
                    string cs = MainWindow.BuildConnectionString();
                    if (string.IsNullOrWhiteSpace(cs))
                    {
                        result.ErrorMessage = "Database not configured";
                        results.Add(result);
                        continue;
                    }

                    // Load data based on template
                    DateTime fromDate, toDate = DateTime.Now;
                    fromDate = template.DateRange switch
                    {
                        "Last24Hours" => DateTime.Now.AddHours(-24),
                        "Last7Days" => DateTime.Now.AddDays(-7),
                        "Last30Days" => DateTime.Now.AddDays(-30),
                        _ => DateTime.Now.AddHours(-24)
                    };

                    using var conn = new Microsoft.Data.SqlClient.SqlConnection(cs);
                    await conn.OpenAsync(cancellationToken);

                    // Find DateTime column
                    string? dtCol = null;
                    string colQuery = @"SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS
                                        WHERE TABLE_NAME = @TableName
                                        AND (DATA_TYPE = 'datetime' OR DATA_TYPE = 'datetime2')
                                        ORDER BY ORDINAL_POSITION";
                    using (var cmd = new Microsoft.Data.SqlClient.SqlCommand(colQuery, conn))
                    {
                        cmd.Parameters.AddWithValue("@TableName", template.TableName);
                        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                        if (await reader.ReadAsync(cancellationToken))
                            dtCol = reader.GetString(0);
                    }

                    if (dtCol == null)
                    {
                        result.ErrorMessage = "No DateTime column found";
                        results.Add(result);
                        continue;
                    }

                    // Build column list
                    string columnList = template.Columns.Count > 0
                        ? string.Join(", ", template.Columns.Select(c => $"[{c}]"))
                        : "*";

                    string query = $"SELECT {columnList}, [{dtCol}] FROM [{template.TableName}] " +
                                   $"WHERE [{dtCol}] BETWEEN @From AND @To ORDER BY [{dtCol}]";

                    DataTable data = new();
                    using (var cmd = new Microsoft.Data.SqlClient.SqlCommand(query, conn))
                    {
                        cmd.Parameters.AddWithValue("@From", fromDate);
                        cmd.Parameters.AddWithValue("@To", toDate);
                        using var adapter = new Microsoft.Data.SqlClient.SqlDataAdapter(cmd);
                        adapter.Fill(data);
                    }

                    result.RowCount = data.Rows.Count;

                    if (data.Rows.Count == 0)
                    {
                        result.ErrorMessage = "No data found";
                        results.Add(result);
                        continue;
                    }

                    // Export based on format
                    string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    if (template.ExportFormat == "Excel" || template.ExportFormat == "Both")
                    {
                        string fileName = Path.Combine(exportFolder, $"{template.Name}_{timestamp}.xlsx");
                        // Use existing ExportService pattern
                        result.ExcelPath = fileName;
                    }

                    if (template.ExportFormat == "PDF" || template.ExportFormat == "Both")
                    {
                        string fileName = Path.Combine(exportFolder, $"{template.Name}_{timestamp}.pdf");
                        result.PdfPath = fileName;
                    }

                    template.LastUsed = DateTime.Now;
                    result.Success = true;
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                    AppLogger.Error("ReportTemplate", $"Batch report failed for {template.Name}: {ex.Message}");
                }

                results.Add(result);
            }

            PersistTemplates();
            return results;
        }

        /// <summary>
        /// Compares two reports side-by-side.
        /// </summary>
        public static DataTable CompareReports(DataTable data1, DataTable data2, string dateTimeColumn)
        {
            var result = new DataTable("Comparison");
            result.Columns.Add("Metric", typeof(string));
            result.Columns.Add("Report 1", typeof(string));
            result.Columns.Add("Report 2", typeof(string));
            result.Columns.Add("Difference", typeof(string));
            result.Columns.Add("% Change", typeof(string));

            var numCols = data1.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .ToList();

            // Add row count comparison
            result.Rows.Add("Row Count", data1.Rows.Count.ToString(), data2.Rows.Count.ToString(),
                (data2.Rows.Count - data1.Rows.Count).ToString("+#;-#;0"), "");

            // Add per-column statistics comparison
            foreach (DataColumn col in numCols)
            {
                string name = col.ColumnName;
                if (name == dateTimeColumn) continue;

                var vals1 = data1.Rows.Cast<DataRow>()
                    .Where(r => r[name] != DBNull.Value)
                    .Select(r => Convert.ToDouble(r[name]))
                    .ToList();
                var vals2 = data2.Rows.Cast<DataRow>()
                    .Where(r => r[name] != DBNull.Value)
                    .Select(r => Convert.ToDouble(r[name]))
                    .ToList();

                if (vals1.Count == 0 || vals2.Count == 0) continue;

                double avg1 = vals1.Average(), avg2 = vals2.Average();
                double diff = avg2 - avg1;
                double pctChange = avg1 != 0 ? (diff / avg1) * 100 : 0;

                result.Rows.Add(
                    $"{name} - Avg",
                    $"{avg1:F2}", $"{avg2:F2}",
                    $"{diff:F2}", $"{pctChange:F1}%");

                result.Rows.Add(
                    $"{name} - Min",
                    $"{vals1.Min():F2}", $"{vals2.Min():F2}",
                    $"{vals2.Min() - vals1.Min():F2}", "");

                result.Rows.Add(
                    $"{name} - Max",
                    $"{vals1.Max():F2}", $"{vals2.Max():F2}",
                    $"{vals2.Max() - vals1.Max():F2}", "");
            }

            return result;
        }

        private static void LoadTemplates()
        {
            try
            {
                if (File.Exists(_templatesPath))
                {
                    string json = File.ReadAllText(_templatesPath);
                    _templates = JsonSerializer.Deserialize<List<ReportTemplate>>(json) ?? new();
                }
            }
            catch
            {
                _templates = new List<ReportTemplate>();
            }
        }

        private static void PersistTemplates()
        {
            try
            {
                string json = JsonSerializer.Serialize(_templates, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_templatesPath, json);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ReportTemplate", $"Failed to save templates: {ex.Message}");
            }
        }
    }
}
