using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ReportingApp.Properties;
using ReportingApp.Services;
using QColors = QuestPDF.Helpers.Colors;
using WpfColor = System.Windows.Media.Color;
using WpfBrush = System.Windows.Media.SolidColorBrush;
using WpfBrushes = System.Windows.Media.Brushes;

namespace ReportingApp.Controls
{
    public partial class UcCustomData : UserControl
    {
        private DataTable? _customData;
        private bool _isThemeSubscribed;

        public UcCustomData()
        {
            InitializeComponent();
            Unloaded += UserControl_Unloaded;
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyTheme();
            SubscribeTheme();
            InitTimePickerCombos();

            if (dpFrom.SelectedDate == null) dpFrom.SelectedDate = DateTime.Today;
            if (dpTo.SelectedDate == null) dpTo.SelectedDate = DateTime.Today;

            lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");
        }

        private void UserControl_Unloaded(object? sender, RoutedEventArgs e)
        {
            UnsubscribeTheme();
        }

        private void SubscribeTheme()
        {
            if (_isThemeSubscribed) return;
            ThemeManager.ThemeChanged += OnThemeChanged;
            _isThemeSubscribed = true;
        }

        private void UnsubscribeTheme()
        {
            if (!_isThemeSubscribed) return;
            ThemeManager.ThemeChanged -= OnThemeChanged;
            _isThemeSubscribed = false;
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(ApplyTheme);
        }

        private void ApplyTheme()
        {
            rootGrid.Background = ThemeManager.PanelBgBrush;
            filterBar.Background = ThemeManager.PanelBgBrush;
            filterBar.BorderBrush = ThemeManager.BorderBrush;
            gridBorder.Background = ThemeManager.ChartBgBrush;
            gridBorder.BorderBrush = ThemeManager.BorderBrush;
            footerBar.Background = ThemeManager.PanelBgBrush;
            footerBar.BorderBrush = ThemeManager.BorderBrush;
            lblStatus.Foreground = ThemeManager.TextBrush;
            lblTime.Foreground = ThemeManager.TextBrush;
            lblNoData.Foreground = ThemeManager.TextBrush;
            dgData.Background = ThemeManager.ChartBgBrush;
            dgData.Foreground = ThemeManager.LabelBrush;
            dgData.RowBackground = ThemeManager.ChartBgBrush;
            dgData.AlternatingRowBackground = ThemeManager.PanelBgBrush;

            // Tokyo Night colors for DatePicker & ComboBox
            var inputBg = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 35, 53));
            var textFg = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(192, 202, 245));
            var borderBr = ThemeManager.InputBorderBrush;

            dpFrom.Background = inputBg; dpFrom.Foreground = textFg; dpFrom.BorderBrush = borderBr; dpFrom.FontWeight = FontWeights.Bold;
            dpTo.Background = inputBg; dpTo.Foreground = textFg; dpTo.BorderBrush = borderBr; dpTo.FontWeight = FontWeights.Bold;

            foreach (var cmb in new[] { cmbFromHour, cmbFromMinute, cmbFromAmPm,
                                         cmbToHour, cmbToMinute, cmbToAmPm })
            {
                cmb.Background = inputBg;
                cmb.Foreground = textFg;
                cmb.BorderBrush = borderBr;
                cmb.FontWeight = FontWeights.Bold;
            }
        }

        // ─── 12-Hour Time Picker Setup ────────────────────
        private void InitTimePickerCombos()
        {
            // Hours 1-12
            for (int i = 1; i <= 12; i++)
            {
                string h = i.ToString("00");
                cmbFromHour.Items.Add(h);
                cmbToHour.Items.Add(h);
            }

            // Minutes 00,05,10,...,55
            for (int i = 0; i < 60; i += 5)
            {
                string m = i.ToString("00");
                cmbFromMinute.Items.Add(m);
                cmbToMinute.Items.Add(m);
            }

            // Default: From 12:00 AM, To 11:55 PM
            cmbFromHour.SelectedIndex = 11; // 12
            cmbFromMinute.SelectedIndex = 0; // 00
            cmbFromAmPm.SelectedIndex = 0;   // AM

            cmbToHour.SelectedIndex = 10;    // 11
            cmbToMinute.SelectedIndex = 11;  // 55
            cmbToAmPm.SelectedIndex = 1;     // PM
        }

        private DateTime? ParseDateTime(DatePicker dp, ComboBox cmbHour,
            ComboBox cmbMinute, ComboBox cmbAmPm)
        {
            if (dp.SelectedDate == null || cmbHour.SelectedItem == null ||
                cmbMinute.SelectedItem == null || cmbAmPm.SelectedItem == null)
                return null;

            int hour = int.Parse(cmbHour.SelectedItem.ToString()!);
            int minute = int.Parse(cmbMinute.SelectedItem.ToString()!);
            string ampm = (cmbAmPm.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";

            // Convert 12-hour to 24-hour
            if (ampm == "AM" && hour == 12) hour = 0;
            else if (ampm == "PM" && hour != 12) hour += 12;

            return dp.SelectedDate.Value.Date.Add(new TimeSpan(hour, minute, 0));
        }

        private void BtnLoad_Click(object sender, RoutedEventArgs e)
        {
            LoadCustomData();
        }

        private void LoadCustomData()
        {
            try
            {
                DateTime? fromDt = ParseDateTime(dpFrom, cmbFromHour, cmbFromMinute, cmbFromAmPm);
                DateTime? toDt = ParseDateTime(dpTo, cmbToHour, cmbToMinute, cmbToAmPm);

                if (fromDt == null || toDt == null)
                {
                    MessageBox.Show("Please select valid date and time.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                DateTime from = fromDt.Value;
                DateTime toExclusive = toDt.Value.AddMinutes(1);

                if (from >= toExclusive)
                {
                    MessageBox.Show("Invalid date/time range. 'From' must be before 'To'.",
                        "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs))
                {
                    MessageBox.Show("SQL connection settings are incomplete.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (!MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    MessageBox.Show("Invalid SQL table/view name.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                string dateTimeCol = FindDateTimeColumn(conn, tableName);
                if (string.IsNullOrWhiteSpace(dateTimeCol))
                {
                    MessageBox.Show("No DateTime column found in table.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                _customData = new DataTable();

                // ── Get numeric columns & value modes ──
                DataTable colSchema = new();
                using (SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn))
                    sda.Fill(colSchema);

                var numericCols = colSchema.Columns.Cast<DataColumn>()
                    .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                                c.DataType == typeof(float) || c.DataType == typeof(int) ||
                                c.DataType == typeof(long) || c.DataType == typeof(short))
                    .Select(c => c.ColumnName).ToList();

                string query;
                string hourExpr = $"DATEADD(HOUR, DATEDIFF(HOUR, 0, [{dateTimeCol}]), 0)";

                if (numericCols.Count > 0)
                {
                    var modes = ValueSelectionWindow.GetAllColumnModes();
                    var avgCols = numericCols.Where(c =>
                        modes.TryGetValue(c, out string? m) && m == "AVG").ToList();
                    var lastCols = numericCols.Where(c =>
                        !modes.TryGetValue(c, out string? m) || m != "AVG").ToList();

                    if (lastCols.Count == 0)
                    {
                        string selAvg = string.Join(", ",
                            avgCols.Select(c => $"ROUND(AVG(CAST([{c}] AS FLOAT)), 2) AS [{c}]"));
                        query = $"SELECT {hourExpr} AS [{dateTimeCol}], {selAvg} " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to " +
                                $"GROUP BY {hourExpr} " +
                                $"ORDER BY [{dateTimeCol}] DESC";
                    }
                    else if (avgCols.Count == 0)
                    {
                        string allCols = string.Join(", ", numericCols.Select(c => $"[{c}]"));
                        query = $"WITH Ranked AS ( " +
                                $"SELECT [{dateTimeCol}], {allCols}, " +
                                $"ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to) " +
                                $"SELECT {hourExpr} AS [{dateTimeCol}], {allCols} " +
                                $"FROM Ranked WHERE rn = 1 " +
                                $"ORDER BY [{dateTimeCol}] DESC";
                    }
                    else
                    {
                        string selAvg = string.Join(", ",
                            avgCols.Select(c => $"ROUND(AVG(CAST([{c}] AS FLOAT)), 2) AS [{c}]"));
                        string lastColsSel = string.Join(", ", lastCols.Select(c => $"L.[{c}]"));
                        string lastColsInner = string.Join(", ", lastCols.Select(c => $"[{c}]"));

                        query = $"WITH AvgData AS ( " +
                                $"SELECT {hourExpr} AS [HourKey], {selAvg} " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to " +
                                $"GROUP BY {hourExpr}), " +
                                $"Ranked AS ( " +
                                $"SELECT {hourExpr} AS [HourKey], {lastColsInner}, " +
                                $"ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to) " +
                                $"SELECT A.[HourKey] AS [{dateTimeCol}], " +
                                string.Join(", ", avgCols.Select(c => $"A.[{c}]")) + ", " +
                                lastColsSel + " " +
                                $"FROM AvgData A " +
                                $"INNER JOIN Ranked L ON A.[HourKey] = L.[HourKey] AND L.rn = 1 " +
                                $"ORDER BY A.[HourKey] DESC";
                    }
                }
                else
                {
                    query = $"SELECT * FROM {tableName} " +
                            $"WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to " +
                            $"ORDER BY [{dateTimeCol}] DESC";
                }

                using (SqlCommand cmd = new(query, conn))
                {
                    cmd.Parameters.AddWithValue("@from", from);
                    cmd.Parameters.AddWithValue("@to", toExclusive);
                    using SqlDataAdapter da = new(cmd);
                    da.Fill(_customData);
                }

                // Add SUM row at the bottom
                if (_customData.Rows.Count > 0)
                {
                    DataRow sumRow = _customData.NewRow();
                    bool firstCol = true;

                    foreach (DataColumn col in _customData.Columns)
                    {
                        if (firstCol)
                        {
                            sumRow[col] = col.DataType == typeof(DateTime)
                                ? (object)DBNull.Value : "SUM";
                            firstCol = false;
                            continue;
                        }

                        if (IsNumericType(col.DataType))
                        {
                            try
                            {
                                double sum = 0;
                                foreach (DataRow row in _customData.Rows)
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

                    _customData.Rows.Add(sumRow);
                }

                dgData.ItemsSource = _customData.DefaultView;
                lblNoData.Visibility = _customData.Rows.Count == 0
                    ? Visibility.Visible : Visibility.Collapsed;
                lblStatus.Text = $"[OK] {_customData.Rows.Count} records loaded";
                lblTime.Text = $"Range: {from:dd-MM-yyyy hh:mm tt} to {toDt.Value:dd-MM-yyyy hh:mm tt}";

                AppLogger.Info("CustomData", $"{_customData.Rows.Count} records loaded");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading custom data:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                lblStatus.Text = "Failed to load custom data";
                lblNoData.Visibility = Visibility.Visible;
                AppLogger.Error("CustomData", ex.Message);
            }
        }

        private static string FindDateTimeColumn(SqlConnection conn, string tableName)
        {
            using SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn);
            DataTable schema = new();
            sda.Fill(schema);

            foreach (DataColumn col in schema.Columns)
            {
                if (col.DataType == typeof(DateTime))
                    return col.ColumnName;
            }
            return "";
        }

        // ─── Auto Generate Column — Equal Space, Center, Bold, 2 Decimal ─
        private void DgData_AutoGeneratingColumn(object sender,
            DataGridAutoGeneratingColumnEventArgs e)
        {
            e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);

            if (e.Column is DataGridTextColumn textColumn)
            {
                Type dataType = e.PropertyType;
                if (dataType == typeof(decimal) || dataType == typeof(double) ||
                    dataType == typeof(float))
                {
                    textColumn.Binding = new Binding(e.PropertyName)
                    { StringFormat = "F2" };
                }

                Style elementStyle = new(typeof(TextBlock));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.TextAlignmentProperty, TextAlignment.Center));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.FontWeightProperty, FontWeights.Bold));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center));
                textColumn.ElementStyle = elementStyle;
            }
        }

        // ─── Style SUM Row in DataGrid ──────────────────
        private void DgData_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            if (_customData == null || _customData.Rows.Count == 0) return;

            // Check if this is the last row (SUM row)
            if (e.Row.GetIndex() == _customData.Rows.Count - 1)
            {
                e.Row.Background = new WpfBrush(WpfColor.FromRgb(41, 46, 66));  // Tokyo Night border
                e.Row.Foreground = new WpfBrush(WpfColor.FromRgb(158, 206, 106));  // Tokyo Night green
                e.Row.FontWeight = FontWeights.Bold;
                e.Row.FontSize = 13;
            }
            else
            {
                // Reset normal rows - Tokyo Night
                e.Row.Foreground = new WpfBrush(WpfColor.FromRgb(192, 202, 245));
                e.Row.FontWeight = FontWeights.Bold;
                e.Row.FontSize = 12;
                e.Row.Background = e.Row.GetIndex() % 2 == 1
                    ? new WpfBrush(WpfColor.FromRgb(22, 22, 30))
                    : new WpfBrush(WpfColor.FromRgb(26, 27, 38));
            }
        }

        // ─── Format Cell Value Helper ─────────────────────
        private static string FormatCellValue(object? val, Type colType)
        {
            if (val == null || val == DBNull.Value) return "";
            if (colType == typeof(DateTime))
                return Convert.ToDateTime(val).ToString("dd-MM-yyyy hh:mm:ss tt");
            if (colType == typeof(decimal) || colType == typeof(double) ||
                colType == typeof(float))
                return Convert.ToDouble(val).ToString("F2");
            if (colType == typeof(int) || colType == typeof(long) || colType == typeof(short))
                return Convert.ToDouble(val).ToString("F2");
            return val.ToString() ?? "";
        }

        private static bool IsNumericType(Type t) =>
            t == typeof(decimal) || t == typeof(double) || t == typeof(float) ||
            t == typeof(int) || t == typeof(long) || t == typeof(short);

        // ─── Export Excel ─────────────────────────────────
        private void BtnExportExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_customData == null || _customData.Rows.Count == 0)
            {
                MessageBox.Show("No data to export!", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = $"SED_CustomData_{DateTime.Now:yyyyMMdd_hhmm}",
                    DefaultExt = ".xlsx",
                    Filter = "Excel Files (*.xlsx)|*.xlsx",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                if (dlg.ShowDialog() != true) return;
                string path = dlg.FileName;

                int rowCount = _customData.Rows.Count;
                int totalCols = _customData.Columns.Count;

                string firstTime = rowCount > 0 ? FormatCellValue(_customData.Rows[0][0], _customData.Columns[0].DataType) : "";
                string lastTime = rowCount > 1 ? FormatCellValue(_customData.Rows[rowCount - 1][0], _customData.Columns[0].DataType) : firstTime;
                string periodText = $"Period:  {firstTime}   to   {lastTime}   Total Records: {rowCount}";

                using var wb = new XLWorkbook();
                var ws = wb.Worksheets.Add("Custom Data");

                // Row 1: Company Name
                ws.Cell(1, 1).Value = "SPRAY ENGINEERING DEVICES LIMITED";
                ws.Range(1, 1, 1, totalCols).Merge();
                ws.Cell(1, 1).Style
                    .Font.SetBold(true).Font.SetFontSize(18).Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                ws.Row(1).Height = 35;

                // Row 2: Sub-header
                ws.Cell(2, 1).Value = "Plant Reporting Dashboard — Custom Data Export";
                ws.Range(2, 1, 2, totalCols).Merge();
                ws.Cell(2, 1).Style
                    .Font.SetFontSize(13).Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                ws.Row(2).Height = 28;

                // Row 3: Period info
                ws.Cell(3, 1).Value = periodText;
                ws.Range(3, 1, 3, totalCols).Merge();
                ws.Cell(3, 1).Style
                    .Font.SetBold(true).Font.SetFontSize(11)
                    .Font.SetFontColor(XLColor.FromHtml("#1a3a5c"))
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#D6E4F2"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                ws.Row(3).Height = 25;

                ws.Row(4).Height = 8;

                // Row 5: Column Headers
                for (int c = 0; c < totalCols; c++)
                {
                    ws.Cell(5, c + 1).Value = _customData.Columns[c].ColumnName;
                    ws.Cell(5, c + 1).Style
                        .Font.SetBold(true).Font.SetFontSize(12).Font.SetFontColor(XLColor.White)
                        .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                        .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                        .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }

                // Data rows
                for (int r = 0; r < rowCount; r++)
                {
                    string bgColor = r % 2 == 0 ? "#E8EFF8" : "#F4F7FB";
                    for (int c = 0; c < totalCols; c++)
                    {
                        string cellVal = FormatCellValue(_customData.Rows[r][c], _customData.Columns[c].DataType);
                        ws.Cell(6 + r, c + 1).Value = cellVal;
                        ws.Cell(6 + r, c + 1).Style
                            .Font.SetFontSize(11).Font.SetFontColor(XLColor.FromHtml("#1a3050"))
                            .Fill.SetBackgroundColor(XLColor.FromHtml(bgColor))
                            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                            .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                    }
                }

                // SUM Row
                int sumRowIndex = 6 + rowCount;
                ws.Cell(sumRowIndex, 1).Value = "SUM";
                ws.Cell(sumRowIndex, 1).Style
                    .Font.SetBold(true).Font.SetFontSize(11).Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);

                for (int c = 1; c < totalCols; c++)
                {
                    if (IsNumericType(_customData.Columns[c].DataType))
                    {
                        double sum = 0;
                        for (int r = 0; r < rowCount; r++)
                            if (_customData.Rows[r][c] != DBNull.Value)
                                sum += Convert.ToDouble(_customData.Rows[r][c]);
                        ws.Cell(sumRowIndex, c + 1).Value = sum.ToString("F2");
                    }
                    else
                    {
                        ws.Cell(sumRowIndex, c + 1).Value = "";
                    }

                    ws.Cell(sumRowIndex, c + 1).Style
                        .Font.SetBold(true).Font.SetFontSize(11).Font.SetFontColor(XLColor.White)
                        .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                        .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                        .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }

                // Footer
                int footerRow = sumRowIndex + 2;
                ws.Cell(footerRow, 1).Value =
                    $"Generated: {DateTime.Now:dd-MM-yyyy hh:mm:ss tt}   |   Spray Engineering Devices Limited   |   www.sprayengineering.com   |   ISO 9001, 14001 & 45001 Certified";
                ws.Range(footerRow, 1, footerRow, totalCols).Merge();
                ws.Cell(footerRow, 1).Style
                    .Font.SetFontSize(9).Font.SetFontColor(XLColor.FromHtml("#666666"))
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#F0F4F8"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);

                // Equal column widths
                ws.Columns().AdjustToContents();
                double maxWidth = 0;
                for (int c = 1; c <= totalCols; c++)
                {
                    double cw = ws.Column(c).Width;
                    if (cw > maxWidth) maxWidth = cw;
                }
                maxWidth = Math.Max(maxWidth, 18);
                for (int c = 1; c <= totalCols; c++)
                    ws.Column(c).Width = maxWidth;

                wb.SaveAs(path);

                MessageBox.Show("Excel exported!\n" + path, "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                AppLogger.Success("Export", "Custom data Excel exported: " + path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export failed:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─── Export PDF ───────────────────────────────────
        private void BtnExportPdf_Click(object sender, RoutedEventArgs e)
        {
            if (_customData == null || _customData.Rows.Count == 0)
            {
                MessageBox.Show("No data to export!", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                QuestPDF.Settings.License = LicenseType.Community;

                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = $"SED_CustomData_{DateTime.Now:yyyyMMdd_hhmm}",
                    DefaultExt = ".pdf",
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                if (dlg.ShowDialog() != true) return;
                string path = dlg.FileName;

                int colCount = _customData.Columns.Count;
                int rowCount = _customData.Rows.Count;
                var colNames = _customData.Columns.Cast<DataColumn>()
                    .Select(c => c.ColumnName).ToList();

                string firstTime = rowCount > 0 ? FormatCellValue(_customData.Rows[0][0], _customData.Columns[0].DataType) : "";
                string lastTime = rowCount > 1 ? FormatCellValue(_customData.Rows[rowCount - 1][0], _customData.Columns[0].DataType) : firstTime;
                string periodText = $"Period: {firstTime} to {lastTime} | Records: {rowCount}";

                // Calculate SUM
                var sumValues = new string[colCount];
                sumValues[0] = "SUM";
                for (int c = 1; c < colCount; c++)
                {
                    if (IsNumericType(_customData.Columns[c].DataType))
                    {
                        double sum = 0;
                        for (int r = 0; r < rowCount; r++)
                            if (_customData.Rows[r][c] != DBNull.Value)
                                sum += Convert.ToDouble(_customData.Rows[r][c]);
                        sumValues[c] = sum.ToString("F2");
                    }
                    else
                    {
                        sumValues[c] = "";
                    }
                }

                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4.Landscape());
                        page.Margin(1.2f, Unit.Centimetre);
                        page.DefaultTextStyle(x => x.FontSize(8));

                        page.Header().Column(col =>
                        {
                            col.Item().Background("#162040").Padding(10)
                                .Text("SPRAY ENGINEERING DEVICES LIMITED")
                                .FontColor(QColors.White).Bold().FontSize(15);
                            col.Item().Background("#162040").Padding(6)
                                .Text("Plant Reporting Dashboard")
                                .FontColor(QColors.White).FontSize(10);
                            col.Item().Background("#162040").PaddingHorizontal(10).PaddingBottom(6)
                                .Row(row =>
                                {
                                    row.RelativeItem().Text("CUSTOM DATA REPORT")
                                        .FontColor(QColors.White).Bold().FontSize(11);
                                    row.ConstantItem(150).AlignRight()
                                        .Text(DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt"))
                                        .FontColor(QColors.White).FontSize(9);
                                });
                            col.Item().Background("#162040").Padding(6)
                                .Text(periodText)
                                .FontColor("#162040").Bold().FontSize(9);
                        });

                        page.Content().PaddingTop(8).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                for (int i = 0; i < colCount; i++)
                                    cols.RelativeColumn();
                            });

                            table.Header(header =>
                            {
                                foreach (string name in colNames)
                                    header.Cell().Background("#162040").Padding(5)
                                        .AlignCenter()
                                        .Text(name).FontColor(QColors.White).Bold().FontSize(9);
                            });

                            for (int r = 0; r < rowCount; r++)
                            {
                                string bg = r % 2 == 0 ? "#E8EFF8" : "#F4F7FB";
                                for (int c = 0; c < colCount; c++)
                                {
                                    string val = FormatCellValue(_customData.Rows[r][c], _customData.Columns[c].DataType);
                                    table.Cell().Background(bg)
                                        .BorderBottom(0.5f).BorderColor("#B0C4DE")
                                        .Padding(4).AlignCenter()
                                        .Text(val).FontSize(8);
                                }
                            }

                            // SUM row
                            for (int c = 0; c < colCount; c++)
                            {
                                table.Cell().Background("#162040")
                                    .Padding(5).AlignCenter()
                                    .Text(sumValues[c]).FontColor(QColors.White).Bold().FontSize(9);
                            }
                        });

                        page.Footer().AlignCenter().Text(text =>
                        {
                            text.Span("© Spray Engineering Devices Limited | ISO 9001, 14001 & 45001 Certified | www.sprayengineering.com ")
                                .FontSize(8).FontColor("#888888");
                            text.Span("Page ").FontSize(8).FontColor("#888888");
                            text.CurrentPageNumber().FontSize(8).FontColor("#888888");
                            text.Span(" of ").FontSize(8).FontColor("#888888");
                            text.TotalPages().FontSize(8).FontColor("#888888");
                        });
                    });
                }).GeneratePdf(path);

                MessageBox.Show("PDF exported!\n" + path, "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                AppLogger.Success("Export", "Custom data PDF exported: " + path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("PDF export failed:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    }
}
