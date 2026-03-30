using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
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
    public partial class UcShiftReport : UserControl
    {
        private DataTable? _shiftData;
        private bool _isThemeSubscribed;
        private bool _uiReady;
        private readonly DispatcherTimer _timer = new();
        private string _lastShiftName = "";

        public UcShiftReport()
        {
            InitializeComponent();
            Unloaded += UserControl_Unloaded;
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyTheme();
            SubscribeTheme();
            lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");
            _uiReady = true;
            UpdateShiftSelectionUi();
            UpdateShiftBadge();

            // Auto-refresh every minute to detect shift changes
            _timer.Interval = TimeSpan.FromMinutes(1);
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private void UserControl_Unloaded(object? sender, RoutedEventArgs e)
        {
            _timer.Stop();
            _timer.Tick -= Timer_Tick;
            UnsubscribeTheme();
            _uiReady = false;
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            string currentShift = MainWindow.GetCurrentShiftName();
            if (_lastShiftName != "" && _lastShiftName != currentShift)
            {
                // Shift changed! Auto-reload if viewing current shift
                AppLogger.Info("ShiftReport", $"Shift changed: {_lastShiftName} -> {currentShift}");
                if (rbCurrent?.IsChecked == true)
                    LoadShiftReport();
            }
            _lastShiftName = currentShift;
            UpdateShiftBadge();
        }

        private void UpdateShiftBadge()
        {
            string shift = MainWindow.GetCurrentShiftName();
            lblCurrentShiftBadge.Text = shift;
            _lastShiftName = shift;

            switch (shift)
            {
                case "Shift A":
                    badgeShift.Background = new WpfBrush(WpfColor.FromRgb(122, 162, 247));
                    break;
                case "Shift B":
                    badgeShift.Background = new WpfBrush(WpfColor.FromRgb(158, 206, 106));
                    break;
                case "Shift C":
                    badgeShift.Background = new WpfBrush(WpfColor.FromRgb(224, 175, 104));
                    break;
            }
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
            dgShift.Background = ThemeManager.ChartBgBrush;
            dgShift.Foreground = ThemeManager.LabelBrush;
        }

        private void ShiftSelection_Changed(object sender, RoutedEventArgs e)
        {
            if (!_uiReady) return;
            UpdateShiftSelectionUi();
        }

        private void UpdateShiftSelectionUi()
        {
            if (pnlCustomDate == null) return;
            pnlCustomDate.Visibility = rbCustom?.IsChecked == true
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnLoad_Click(object sender, RoutedEventArgs e) => LoadShiftReport();

        private void LoadShiftReport()
        {
            try
            {
                DateTime shiftStart, shiftEnd;
                string shiftName;

                if (rbCurrent?.IsChecked == true)
                {
                    var range = MainWindow.GetCurrentShiftRange();
                    shiftStart = range.start;
                    shiftEnd = range.end;
                    shiftName = MainWindow.GetCurrentShiftName();
                }
                else if (rbPrevious?.IsChecked == true)
                {
                    // Get previous shift
                    var currentRange = MainWindow.GetCurrentShiftRange();
                    int a = Settings.Default.ShiftAStart;
                    int b = Settings.Default.ShiftBStart;
                    int c = Settings.Default.ShiftCStart;
                    if (a == 0 && b == 0 && c == 0) { a = 6; b = 14; c = 22; }

                    string currentShift = MainWindow.GetCurrentShiftName();
                    if (currentShift == "Shift A")
                    {
                        shiftName = "Shift C";
                        shiftEnd = currentRange.start;
                        shiftStart = shiftEnd.AddHours(-(c < a ? 24 - c + a : a - c));
                        // Simplified: previous shift C
                        shiftStart = currentRange.start.AddHours(-8);
                        shiftEnd = currentRange.start;
                    }
                    else if (currentShift == "Shift B")
                    {
                        shiftName = "Shift A";
                        shiftEnd = currentRange.start;
                        shiftStart = shiftEnd.AddHours(-8);
                    }
                    else
                    {
                        shiftName = "Shift B";
                        shiftEnd = currentRange.start;
                        shiftStart = shiftEnd.AddHours(-8);
                    }
                }
                else if (rbCustom?.IsChecked == true && dpCustomDate?.SelectedDate != null)
                {
                    DateTime date = dpCustomDate.SelectedDate.Value.Date;
                    shiftName = (cmbCustomShift?.SelectedItem as ComboBoxItem)
                        ?.Content?.ToString() ?? "Shift A";

                    int startHour;
                    switch (shiftName)
                    {
                        case "Shift B": startHour = Settings.Default.ShiftBStart; break;
                        case "Shift C": startHour = Settings.Default.ShiftCStart; break;
                        default: startHour = Settings.Default.ShiftAStart; break;
                    }

                    shiftStart = date.AddHours(startHour);
                    shiftEnd = shiftStart.AddHours(8);
                }
                else
                {
                    MessageBox.Show("Please select a valid shift/date.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    MessageBox.Show("SQL settings incomplete or invalid.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                // Find DateTime column
                string dateTimeCol = "";
                DataTable schema = new();
                using (SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn))
                {
                    sda.Fill(schema);
                    foreach (DataColumn col in schema.Columns)
                        if (col.DataType == typeof(DateTime))
                        { dateTimeCol = col.ColumnName; break; }
                }

                if (string.IsNullOrWhiteSpace(dateTimeCol))
                {
                    MessageBox.Show("No DateTime column found.", "Warning",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // ── Get numeric columns & value modes ──
                var numericCols = schema.Columns.Cast<DataColumn>()
                    .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                                c.DataType == typeof(float) || c.DataType == typeof(int) ||
                                c.DataType == typeof(long) || c.DataType == typeof(short))
                    .Select(c => c.ColumnName).ToList();

                string hourExpr = $"DATEADD(HOUR, DATEDIFF(HOUR, 0, [{dateTimeCol}]), 0)";

                _shiftData = new DataTable();
                string query;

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
                                $"WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd " +
                                $"GROUP BY {hourExpr} " +
                                $"ORDER BY [{dateTimeCol}] ASC";
                    }
                    else if (avgCols.Count == 0)
                    {
                        string allCols = string.Join(", ", numericCols.Select(c => $"[{c}]"));
                        query = $"WITH Ranked AS ( " +
                                $"SELECT [{dateTimeCol}], {allCols}, " +
                                $"ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd) " +
                                $"SELECT {hourExpr} AS [{dateTimeCol}], {allCols} " +
                                $"FROM Ranked WHERE rn = 1 " +
                                $"ORDER BY [{dateTimeCol}] ASC";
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
                                $"WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd " +
                                $"GROUP BY {hourExpr}), " +
                                $"Ranked AS ( " +
                                $"SELECT {hourExpr} AS [HourKey], {lastColsInner}, " +
                                $"ROW_NUMBER() OVER (PARTITION BY {hourExpr} ORDER BY [{dateTimeCol}] DESC) AS rn " +
                                $"FROM {tableName} " +
                                $"WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd) " +
                                $"SELECT A.[HourKey] AS [{dateTimeCol}], " +
                                string.Join(", ", avgCols.Select(c => $"A.[{c}]")) + ", " +
                                lastColsSel + " " +
                                $"FROM AvgData A " +
                                $"INNER JOIN Ranked L ON A.[HourKey] = L.[HourKey] AND L.rn = 1 " +
                                $"ORDER BY A.[HourKey] ASC";
                    }
                }
                else
                {
                    query = $"SELECT * FROM {tableName} " +
                            $"WHERE [{dateTimeCol}] >= @shiftStart AND [{dateTimeCol}] < @shiftEnd " +
                            $"ORDER BY [{dateTimeCol}] ASC";
                }

                using (SqlCommand cmd = new(query, conn))
                {
                    cmd.Parameters.AddWithValue("@shiftStart", shiftStart);
                    cmd.Parameters.AddWithValue("@shiftEnd", shiftEnd);
                    using SqlDataAdapter da = new(cmd);
                    da.Fill(_shiftData);
                }

                // Add SUM Row
                if (_shiftData.Rows.Count > 0)
                {
                    DataRow sumRow = _shiftData.NewRow();
                    bool firstCol = true;

                    foreach (DataColumn col in _shiftData.Columns)
                    {
                        if (firstCol)
                        {
                            sumRow[col] = col.DataType == typeof(DateTime)
                                ? (object)DBNull.Value : "SUM";
                            firstCol = false;
                            continue;
                        }

                        if (col.DataType == typeof(decimal) || col.DataType == typeof(double) ||
                            col.DataType == typeof(float) || col.DataType == typeof(int) ||
                            col.DataType == typeof(long))
                        {
                            try
                            {
                                double sum = 0;
                                foreach (DataRow row in _shiftData.Rows)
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

                    _shiftData.Rows.Add(sumRow);
                }

                dgShift.ItemsSource = _shiftData.DefaultView;
                lblNoData.Visibility = _shiftData.Rows.Count == 0
                    ? Visibility.Visible : Visibility.Collapsed;
                lblStatus.Text = $"[OK] {_shiftData.Rows.Count} records for {shiftName}";
                lblTime.Text = $"Shift: {shiftStart:hh:mm tt} - {shiftEnd:hh:mm tt}  |  {shiftStart:dd-MM-yyyy}";

                AppLogger.Info("ShiftReport", $"{_shiftData.Rows.Count} records loaded for {shiftName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                lblStatus.Text = "Failed to load shift report";
                lblNoData.Visibility = Visibility.Visible;
                AppLogger.Error("ShiftReport", ex.Message);
            }
        }

        private void DgShift_AutoGeneratingColumn(object sender,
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
        private void DgShift_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            if (_shiftData == null || _shiftData.Rows.Count == 0) return;

            // Check if this is the last row (SUM row)
            if (e.Row.GetIndex() == _shiftData.Rows.Count - 1)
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
            if (_shiftData == null || _shiftData.Rows.Count == 0)
            {
                MessageBox.Show("No data to export!", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = $"SED_ShiftReport_{DateTime.Now:yyyyMMdd_hhmm}",
                    DefaultExt = ".xlsx",
                    Filter = "Excel Files (*.xlsx)|*.xlsx",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                if (dlg.ShowDialog() != true) return;
                string path = dlg.FileName;

                int dataRowCount = _shiftData.Rows.Count;
                bool hasTotalRow = dataRowCount > 1 &&
                    _shiftData.Rows[dataRowCount - 1][0]?.ToString() == "SUM";
                int pureDataRows = hasTotalRow ? dataRowCount - 1 : dataRowCount;

                // Build period text with 12-hour format
                string firstTime = pureDataRows > 0
                    ? FormatCellValue(_shiftData.Rows[0][0], _shiftData.Columns[0].DataType) : "";
                string lastTime = pureDataRows > 1
                    ? FormatCellValue(_shiftData.Rows[pureDataRows - 1][0], _shiftData.Columns[0].DataType) : firstTime;
                string periodText = $"Period:  {firstTime}   to   {lastTime}   Total Records: {pureDataRows}";

                using var wb = new XLWorkbook();
                var ws = wb.Worksheets.Add("Shift Report");
                int totalCols = _shiftData.Columns.Count;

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
                ws.Cell(2, 1).Value = "Plant Reporting Dashboard — Shift Report";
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

                // Row 4: Spacer
                ws.Row(4).Height = 8;

                // Row 5: Column Headers
                for (int c = 0; c < totalCols; c++)
                {
                    ws.Cell(5, c + 1).Value = _shiftData.Columns[c].ColumnName;
                    ws.Cell(5, c + 1).Style
                        .Font.SetBold(true).Font.SetFontSize(12).Font.SetFontColor(XLColor.White)
                        .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                        .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                        .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }

                // Data rows
                for (int r = 0; r < pureDataRows; r++)
                {
                    string bgColor = r % 2 == 0 ? "#E8EFF8" : "#F4F7FB";
                    for (int c = 0; c < totalCols; c++)
                    {
                        string cellVal = FormatCellValue(_shiftData.Rows[r][c], _shiftData.Columns[c].DataType);
                        ws.Cell(6 + r, c + 1).Value = cellVal;
                        ws.Cell(6 + r, c + 1).Style
                            .Font.SetFontSize(11).Font.SetFontColor(XLColor.FromHtml("#1a3050"))
                            .Fill.SetBackgroundColor(XLColor.FromHtml(bgColor))
                            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                            .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                    }
                }

                // SUM Row
                int sumRowIndex = 6 + pureDataRows;
                ws.Cell(sumRowIndex, 1).Value = "SUM";
                ws.Cell(sumRowIndex, 1).Style
                    .Font.SetBold(true).Font.SetFontSize(11).Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                    .Alignment.SetVertical(XLAlignmentVerticalValues.Center);

                for (int c = 1; c < totalCols; c++)
                {
                    if (IsNumericType(_shiftData.Columns[c].DataType))
                    {
                        double sum = 0;
                        for (int r = 0; r < pureDataRows; r++)
                            if (_shiftData.Rows[r][c] != DBNull.Value)
                                sum += Convert.ToDouble(_shiftData.Rows[r][c]);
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

                // Equal column widths — set each column to proper width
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
                AppLogger.Success("Export", "Shift report Excel exported: " + path);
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
            if (_shiftData == null || _shiftData.Rows.Count == 0)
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
                    FileName = $"SED_ShiftReport_{DateTime.Now:yyyyMMdd_hhmm}",
                    DefaultExt = ".pdf",
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                if (dlg.ShowDialog() != true) return;
                string path = dlg.FileName;

                int colCount = _shiftData.Columns.Count;
                int totalRows = _shiftData.Rows.Count;
                bool hasTotalRow = totalRows > 1 &&
                    _shiftData.Rows[totalRows - 1][0]?.ToString() == "SUM";
                int pureDataRows = hasTotalRow ? totalRows - 1 : totalRows;

                var colNames = _shiftData.Columns.Cast<DataColumn>()
                    .Select(c => c.ColumnName).ToList();

                // Build period text with 12-hour format
                string firstTime = pureDataRows > 0
                    ? FormatCellValue(_shiftData.Rows[0][0], _shiftData.Columns[0].DataType) : "";
                string lastTime = pureDataRows > 1
                    ? FormatCellValue(_shiftData.Rows[pureDataRows - 1][0], _shiftData.Columns[0].DataType) : firstTime;
                string periodText = $"Period: {firstTime} to {lastTime} | Records: {pureDataRows}";

                // Calculate SUM
                var sumValues = new string[colCount];
                sumValues[0] = "SUM";
                for (int c = 1; c < colCount; c++)
                {
                    if (IsNumericType(_shiftData.Columns[c].DataType))
                    {
                        double sum = 0;
                        for (int r = 0; r < pureDataRows; r++)
                            if (_shiftData.Rows[r][c] != DBNull.Value)
                                sum += Convert.ToDouble(_shiftData.Rows[r][c]);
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
                            // Row 1: Company name
                            col.Item().Background("#162040").Padding(10)
                                .Text("SPRAY ENGINEERING DEVICES LIMITED")
                                .FontColor(QColors.White).Bold().FontSize(15);
                            // Row 2: Report type
                            col.Item().Background("#162040").Padding(6)
                                .Text("Plant Reporting Dashboard")
                                .FontColor(QColors.White).FontSize(10);
                            // Row 3: Report sub-type
                            col.Item().Background("#162040").PaddingHorizontal(10).PaddingBottom(6)
                                .Row(row =>
                                {
                                    row.RelativeItem().Text("SHIFT REPORT")
                                        .FontColor(QColors.White).Bold().FontSize(11);
                                    row.ConstantItem(120).AlignRight()
                                        .Text(DateTime.Now.ToString("dd-MM-yyyy hh:mm tt"))
                                        .FontColor(QColors.White).FontSize(9);
                                });
                            // Row 4: Period info
                            col.Item().Background("#162040").Padding(6)
                                .Text(periodText)
                                .FontColor("#162040").Bold().FontSize(9);
                        });

                        page.Content().PaddingTop(8).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                for (int i = 0; i < colCount; i++) cols.RelativeColumn();
                            });

                            // Column headers
                            table.Header(header =>
                            {
                                foreach (string name in colNames)
                                    header.Cell().Background("#162040").Padding(5)
                                        .AlignCenter()
                                        .Text(name).FontColor(QColors.White).Bold().FontSize(9);
                            });

                            // Data rows (alternating)
                            for (int r = 0; r < pureDataRows; r++)
                            {
                                string bg = r % 2 == 0 ? "#E8EFF8" : "#F4F7FB";
                                for (int c = 0; c < colCount; c++)
                                {
                                    string val = FormatCellValue(_shiftData.Rows[r][c], _shiftData.Columns[c].DataType);
                                    table.Cell().Background(bg)
                                        .BorderBottom(0.5f).BorderColor("#B0C4DE")
                                        .Padding(4).AlignCenter()
                                        .Text(val).FontSize(8);
                                }
                            }

                            // SUM row (dark blue bg, white bold)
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
                AppLogger.Success("Export", "Shift report PDF exported: " + path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("PDF export failed:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    }
}
