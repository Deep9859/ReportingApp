using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Views
{
    public partial class ReportComparisonWindow : Window
    {
        public ReportComparisonWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            SetDefaultDates();
        }

        private void SetWindowIcon()
        {
            try
            {
                string iconPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (System.IO.File.Exists(iconPath))
                    Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(iconPath));
            }
            catch { }
        }

        private void SetDefaultDates()
        {
            dpFrom1.SelectedDate = DateTime.Today.AddDays(-1);
            dpTo1.SelectedDate = DateTime.Today;
            dpFrom2.SelectedDate = DateTime.Today;
            dpTo2.SelectedDate = DateTime.Today.AddDays(1);
        }

        private async void BtnCompare_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                lblStatus.Text = "Loading data...";
                dgComparison.Items.Clear();

                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    lblStatus.Text = "SQL settings incomplete";
                    return;
                }

                // Find DateTime column
                string? dtCol = null;
                using (var conn = new SqlConnection(cs))
                {
                    await conn.OpenAsync();
                    string colQuery = @"SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS
                                        WHERE TABLE_NAME = @TableName
                                        AND (DATA_TYPE = 'datetime' OR DATA_TYPE = 'datetime2')
                                        ORDER BY ORDINAL_POSITION";
                    using var cmd = new SqlCommand(colQuery, conn);
                    cmd.Parameters.AddWithValue("@TableName", tableName);
                    using var reader = await cmd.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                        dtCol = reader.GetString(0);
                }

                if (dtCol == null)
                {
                    lblStatus.Text = "No DateTime column found";
                    return;
                }

                // Get date ranges
                DateTime from1 = (dpFrom1.SelectedDate ?? DateTime.Today).Add(
                    TimeSpan.TryParse(txtTimeFrom1.Text, out var t1) ? t1 : TimeSpan.Zero);
                DateTime to1 = (dpTo1.SelectedDate ?? DateTime.Today).Add(
                    TimeSpan.TryParse(txtTimeTo1.Text, out var t2) ? t2 : new TimeSpan(23, 59, 59));
                DateTime from2 = (dpFrom2.SelectedDate ?? DateTime.Today).Add(
                    TimeSpan.TryParse(txtTimeFrom2.Text, out var t3) ? t3 : TimeSpan.Zero);
                DateTime to2 = (dpTo2.SelectedDate ?? DateTime.Today).Add(
                    TimeSpan.TryParse(txtTimeTo2.Text, out var t4) ? t4 : new TimeSpan(23, 59, 59));

                // Load data for both periods
                DataTable data1 = await LoadDataAsync(cs, tableName, dtCol, from1, to1);
                DataTable data2 = await LoadDataAsync(cs, tableName, dtCol, from2, to2);

                if (data1.Rows.Count == 0 && data2.Rows.Count == 0)
                {
                    lblStatus.Text = "No data found for either period";
                    return;
                }

                // Compare
                var comparison = ReportTemplateService.CompareReports(data1, data2, dtCol);

                // Display results
                int improved = 0, degraded = 0, unchanged = 0;

                foreach (DataRow row in comparison.Rows)
                {
                    string metric = row["Metric"].ToString() ?? "";
                    string r1 = row["Report 1"].ToString() ?? "";
                    string r2 = row["Report 2"].ToString() ?? "";
                    string diff = row["Difference"].ToString() ?? "";
                    string pct = row["% Change"].ToString() ?? "";

                    string status = "Neutral";
                    Color statusColor = Color.FromRgb(138, 176, 224);

                    if (!string.IsNullOrEmpty(pct) && pct != "")
                    {
                        double pctVal = 0;
                        string pctClean = pct.Replace("%", "").Trim();
                        if (double.TryParse(pctClean, out pctVal))
                        {
                            if (pctVal > 5) { status = "Increased"; statusColor = Color.FromRgb(52, 211, 153); improved++; }
                            else if (pctVal < -5) { status = "Decreased"; statusColor = Color.FromRgb(247, 118, 142); degraded++; }
                            else { status = "Stable"; statusColor = Color.FromRgb(224, 175, 104); unchanged++; }
                        }
                    }

                    dgComparison.Items.Add(new ComparisonRow
                    {
                        Metric = metric,
                        Report1 = r1,
                        Report2 = r2,
                        Difference = diff,
                        PercentChange = pct,
                        Status = status,
                        StatusColor = statusColor
                    });
                }

                lblStatus.Text = "Comparison complete";
                lblSummary.Text = $"Period 1: {from1:dd-MM-yyyy HH:mm} to {to1:dd-MM-yyyy HH:mm} ({data1.Rows.Count} rows) | " +
                                  $"Period 2: {from2:dd-MM-yyyy HH:mm} to {to2:dd-MM-yyyy HH:mm} ({data2.Rows.Count} rows) | " +
                                  $"Improved: {improved} | Degraded: {degraded} | Stable: {unchanged}";
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                AppLogger.Error("ReportComparison", ex.Message);
            }
        }

        private async Task<DataTable> LoadDataAsync(string cs, string tableName, string dtCol, DateTime from, DateTime to)
        {
            DataTable dt = new();
            using var conn = new SqlConnection(cs);
            await conn.OpenAsync();

            string query = $"SELECT * FROM [{tableName}] WHERE [{dtCol}] BETWEEN @From AND @To ORDER BY [{dtCol}]";
            using var cmd = new SqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@From", from);
            cmd.Parameters.AddWithValue("@To", to);
            cmd.CommandTimeout = 120;

            using var adapter = new SqlDataAdapter(cmd);
            adapter.Fill(dt);
            return dt;
        }

        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            if (dgComparison.Items.Count == 0)
            {
                MessageBox.Show("No comparison data to export.", "Export", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Metric,Report 1,Report 2,Difference,% Change,Status");

                foreach (ComparisonRow row in dgComparison.Items)
                {
                    sb.AppendLine($"{row.Metric},{row.Report1},{row.Report2},{row.Difference},{row.PercentChange},{row.Status}");
                }

                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "CSV Files (*.csv)|*.csv",
                    FileName = $"ReportComparison_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
                };

                if (dlg.ShowDialog() == true)
                {
                    System.IO.File.WriteAllText(dlg.FileName, sb.ToString());
                    lblStatus.Text = "Exported to CSV!";
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Export error: {ex.Message}";
            }
        }
    }

    public class ComparisonRow
    {
        public string Metric { get; set; } = "";
        public string Report1 { get; set; } = "";
        public string Report2 { get; set; } = "";
        public string Difference { get; set; } = "";
        public string PercentChange { get; set; } = "";
        public string Status { get; set; } = "";
        public Color StatusColor { get; set; }
    }
}
