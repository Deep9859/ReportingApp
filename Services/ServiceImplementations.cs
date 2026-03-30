using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ReportingApp.Services
{
    /// <summary>
    /// Implementation of the report service.
    /// </summary>
    public class ReportService : IReportService
    {
        private readonly IDatabaseService _db;

        public ReportService(IDatabaseService db)
        {
            _db = db;
        }

        public async Task<DataTable> LoadShiftReportAsync(DateTime shiftDate, string shiftName, CancellationToken cancellationToken = default)
        {
            var (shiftStart, shiftEnd) = GetShiftTimeBoundaries(shiftDate, shiftName);

            string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
            string cs = DatabaseService.BuildConnectionString();

            if (string.IsNullOrWhiteSpace(cs) || !SecurityHelper.IsValidSqlIdentifier(tableName))
            {
                throw new InvalidOperationException("SQL settings incomplete or invalid");
            }

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync(cancellationToken);

            // Find DateTime column using parameterized query
            DataTable schema = new();
            using (var sda = new SqlDataAdapter("SELECT TOP 1 * FROM [@TableName]", conn))
            {
                sda.SelectCommand.Parameters.AddWithValue("@TableName", tableName);
                sda.Fill(schema);
            }

            string? dateTimeCol = schema.Columns
                .Cast<DataColumn>()
                .FirstOrDefault(c => c.DataType == typeof(DateTime))?.ColumnName;

            if (string.IsNullOrEmpty(dateTimeCol))
            {
                throw new InvalidOperationException("No DateTime column found in table");
            }

            // Get numeric columns
            var numericCols = schema.Columns.Cast<DataColumn>()
                .Where(c => IsNumericType(c.DataType))
                .Select(c => c.ColumnName)
                .ToList();

            string hourExpr = $"DATEADD(HOUR, DATEDIFF(HOUR, 0, [{dateTimeCol}]), 0)";
            var parameters = new Dictionary<string, object>
            {
                { "@shiftStart", shiftStart },
                { "@shiftEnd", shiftEnd }
            };

            DataTable result = new();
            string query = BuildShiftQuery(tableName, dateTimeCol, numericCols, hourExpr, parameters);

            await using var cmd = new SqlCommand(query, conn);
            foreach (var param in parameters)
            {
                cmd.Parameters.AddWithValue(param.Key, param.Value);
            }

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            result.Load(reader);

            // Add SUM Row
            AddSumRow(result);

            return result;
        }

        private static string BuildShiftQuery(string tableName, string dateTimeCol, 
            System.Collections.Generic.List<string> numericCols, string hourExpr,
            Dictionary<string, object> parameters)
        {
            if (numericCols.Count == 0)
            {
                return $@"
                    SELECT * FROM [{tableName}] 
                    WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd 
                    ORDER BY [{dateTimeCol}] ASC";
            }

            var avgCols = numericCols.Where(c =>
                ValueSelectionWindow.GetAllColumnModes().TryGetValue(c, out var m) && m == "AVG").ToList();
            var lastCols = numericCols.Where(c =>
                !ValueSelectionWindow.GetAllColumnModes().TryGetValue(c, out var m) || m != "AVG").ToList();

            if (lastCols.Count == 0)
            {
                var selAvg = string.Join(", ", avgCols.Select(c => $"ROUND(AVG(CAST([{c}] AS FLOAT)), 2) AS [{c}]"));
                return $@"
                    SELECT {hourExpr} AS [{dateTimeCol}], {selAvg} 
                    FROM [{tableName}] 
                    WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd 
                    GROUP BY {hourExpr} 
                    ORDER BY [{dateTimeCol}] ASC";
            }

            if (avgCols.Count == 0)
            {
                var allCols = string.Join(", ", numericCols.Select(c => $"[{c}]"));
                return $@"
                    WITH Ranked AS (
                        SELECT [{dateTimeCol}], {allCols}, 
                        ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn 
                        FROM [{tableName}] 
                        WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd
                    )
                    SELECT {hourExpr} AS [{dateTimeCol}], {allCols} 
                    FROM Ranked WHERE rn = 1 
                    ORDER BY [{dateTimeCol}] ASC";
            }

            var selAvgMixed = string.Join(", ", avgCols.Select(c => $"ROUND(AVG(CAST([{c}] AS FLOAT)), 2) AS [{c}]"));
            var lastColsSel = string.Join(", ", lastCols.Select(c => $"L.[{c}]"));
            var lastColsInner = string.Join(", ", lastCols.Select(c => $"[{c}]"));

            return $@"
                WITH AvgData AS (
                    SELECT {hourExpr} AS [HourKey], {selAvgMixed} 
                    FROM [{tableName}] 
                    WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd 
                    GROUP BY {hourExpr}), 
                Ranked AS (
                    SELECT {hourExpr} AS [HourKey], {lastColsInner}, 
                    ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn 
                    FROM [{tableName}] 
                    WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd
                )
                SELECT A.[HourKey] AS [{dateTimeCol}], 
                    {string.Join(", ", avgCols.Select(c => $"A.[{c}]"))}, {lastColsSel} 
                FROM AvgData A 
                INNER JOIN Ranked L ON A.[HourKey] = L.[HourKey] AND L.rn = 1 
                ORDER BY A.[HourKey] ASC";
        }

        private static void AddSumRow(DataTable table)
        {
            if (table.Rows.Count == 0) return;

            DataRow sumRow = table.NewRow();
            bool firstCol = true;

            foreach (DataColumn col in table.Columns)
            {
                if (firstCol)
                {
                    sumRow[col] = col.DataType == typeof(DateTime) ? DBNull.Value : "SUM";
                    firstCol = false;
                    continue;
                }

                if (IsNumericType(col.DataType))
                {
                    try
                    {
                        double sum = 0;
                        foreach (DataRow row in table.Rows)
                        {
                            if (row[col] != DBNull.Value)
                                sum += Convert.ToDouble(row[col]);
                        }
                        sumRow[col] = Convert.ChangeType(Math.Round(sum, 2), col.DataType);
                    }
                    catch { sumRow[col] = DBNull.Value; }
                }
                else
                {
                    sumRow[col] = DBNull.Value;
                }
            }

            table.Rows.Add(sumRow);
        }

        private static bool IsNumericType(Type type)
        {
            return type == typeof(decimal) || type == typeof(double) ||
                   type == typeof(float) || type == typeof(int) ||
                   type == typeof(long) || type == typeof(short);
        }

        public string GetCurrentShiftName()
        {
            int hour = DateTime.Now.Hour;
            int shiftAStart = Settings.Default.ShiftAStart;
            int shiftBStart = Settings.Default.ShiftBStart;
            int shiftCStart = Settings.Default.ShiftCStart;

            if (hour >= shiftAStart && hour < shiftAStart + 8)
                return "Shift A";
            if (hour >= shiftBStart && hour < shiftBStart + 8)
                return "Shift B";
            if (hour >= shiftCStart && hour < shiftCStart + 8)
                return "Shift C";

            return "Shift A"; // Default
        }

        public (DateTime Start, DateTime End) GetShiftTimeBoundaries(DateTime date, string shiftName)
        {
            int startHour = shiftName switch
            {
                "Shift A" => Settings.Default.ShiftAStart,
                "Shift B" => Settings.Default.ShiftBStart,
                "Shift C" => Settings.Default.ShiftCStart,
                _ => Settings.Default.ShiftAStart
            };

            var shiftStart = date.Date.AddHours(startHour);
            var shiftEnd = shiftStart.AddHours(8);
            return (shiftStart, shiftEnd);
        }
    }

    /// <summary>
    /// Implementation of the export service.
    /// </summary>
    public class ExportService : IExportService
    {
        public async Task<string> ExportToExcelAsync(DataTable data, string fileName, CancellationToken cancellationToken = default)
        {
            return await Task.Run(() =>
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    $"{fileName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");

                using var workbook = new XLWorkbook();
                var worksheet = workbook.Worksheets.Add("Report");

                // Add headers
                for (int col = 0; col < data.Columns.Count; col++)
                {
                    var cell = worksheet.Cell(1, col + 1);
                    cell.Value = data.Columns[col].ColumnName;
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.LightGray;
                }

                // Add data
                for (int row = 0; row < data.Rows.Count; row++)
                {
                    for (int col = 0; col < data.Columns.Count; col++)
                    {
                        var value = data.Rows[row][col];
                        worksheet.Cell(row + 2, col + 1).Value = value == DBNull.Value ? "" : value?.ToString();
                    }
                }

                worksheet.Columns().AdjustToContents();
                workbook.SaveAs(path);

                AppLogger.Success("Export", $"Excel exported: {path}");
                return path;
            }, cancellationToken);
        }

        public async Task<string> ExportToPdfAsync(DataTable data, string fileName, string title = "Report", CancellationToken cancellationToken = default)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            return await Task.Run(() =>
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    $"{fileName}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");

                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4.Landscape());
                        page.Margin(20);
                        page.DefaultTextStyle(x => x.FontSize(10));

                        page.Header().Element(c => ComposeHeader(c, title));
                        page.Content().Element(c => ComposeTable(c, data));
                        page.Footer().Element(c => ComposeFooter(c));
                    });
                }).GeneratePdf(path);

                AppLogger.Success("Export", $"PDF exported: {path}");
                return path;
            }, cancellationToken);
        }

        private static void ComposeHeader(IContainer container, string title)
        {
            container.Column(column =>
            {
                column.Item().Text(title)
                    .FontSize(20).Bold().FontColor(Colors.Blue.Darken2);
                column.Item().Text($"Generated: {DateTime.Now:dd-MM-yyyy hh:mm:ss tt}")
                    .FontSize(10).FontColor(Colors.Grey.Medium);
                column.Item().PaddingBottom(10);
            });
        }

        private static void ComposeTable(IContainer container, DataTable data)
        {
            container.Table(table =>
            {
                // Define columns
                table.ColumnsDefinition(columns =>
                {
                    for (int i = 0; i < data.Columns.Count; i++)
                        columns.RelativeColumn();
                });

                // Header
                table.Header(header =>
                {
                    foreach (DataColumn col in data.Columns)
                    {
                        header.Cell().Element(CellStyle).Text(col.ColumnName).Bold();
                    }

                    static IContainer CellStyle(IContainer c) =>
                        c.DefaultTextStyle(x => x.Bold())
                         .Padding(5)
                         .Background(Colors.Grey.Lighten3);
                });

                // Rows
                foreach (DataRow row in data.Rows)
                {
                    foreach (var cell in row.ItemArray)
                    {
                        table.Cell().Element(CellStyle)
                            .Text(cell == DBNull.Value ? "" : cell?.ToString() ?? "");
                    }

                    static IContainer CellStyle(IContainer c) =>
                        c.Padding(5);
                }
            });
        }

        private static void ComposeFooter(IContainer container)
        {
            container.AlignCenter().Text(text =>
            {
                text.Span("Page ");
                text.CurrentPageNumber();
                text.Span(" of ");
                text.TotalPages();
            });
        }
    }
}
