using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Data.SqlClient;
using ReportingApp.Views;

namespace ReportingApp.Controls
{
    public partial class UcTrends : UserControl
    {
        private DispatcherTimer _timer = new();
        private TrendSettingsData _settings = new();
        private DataTable? _data;
        private int _timeRangeMinutes = 15;
        private bool _isPaused = false;
        private bool _isLive = true;
        private bool _isFixedMode = true;
        private double _zoomLevel = 1.0;
        private double _panOffset = 0;
        private double _panOffsetY = 0;
        private bool _isDragging = false;
        private Point _dragStart;
        private Point _lastMousePos;
        private bool _mouseOnChart = false;
        private int _selectedLineStyle = 0;
        private int _selectedChartStyle = 0;
        private int _selectedMultiChart = 0;
        private string _selectedUnitFilter = "All";
        private EventHandler? _timerTickHandler;

        private static readonly string[] _penColors = new[]
        {
            "#7AA2F7", "#F7768E", "#9ECE6A", "#E0AF68", "#BB9AF7",
            "#7DCFFF", "#FF9E64", "#9D7CD8", "#60A5FA", "#34D399",
        };

        private static readonly DoubleCollection[] _lineStyles = new[]
        {
            new DoubleCollection(),
            new DoubleCollection { 6, 3 },
            new DoubleCollection { 2, 2 },
            new DoubleCollection { 8, 3, 2, 3 },
            new DoubleCollection { 10, 3 },
        };

        public UcTrends() => InitializeComponent();

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            TrendSettingsManager.ClearCache();
            _settings = TrendSettingsManager.Load();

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
            dpFromDate.SelectedDate = DateTime.Today.AddDays(-1);
            dpToDate.SelectedDate = DateTime.Today;

            if (!_settings.TrendDbConfigured)
            {
                OpenConfigWindow();
                TrendSettingsManager.ClearCache();
                _settings = TrendSettingsManager.Load();
            }

            _timeRangeMinutes = GetRangeMinutes();
            StartTimer();
            LoadAndDraw();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            _timer.Stop();
            if (_timerTickHandler != null) { _timer.Tick -= _timerTickHandler; _timerTickHandler = null; }
        }

        // ═══ CONFIGURE ═══
        private void BtnConfigure_Click(object sender, RoutedEventArgs e) => OpenConfigWindow();
        private void OpenConfigWindow()
        {
            var win = new TrendConfigureWindow(); win.Owner = Window.GetWindow(this); win.ShowDialog();
            if (win.WasSaved)
            {
                TrendSettingsManager.ClearCache(); _settings = TrendSettingsManager.Load(); _zoomLevel = 1.0; _panOffset = 0; _panOffsetY = 0; LoadAndDraw();
                if (Window.GetWindow(this) is MainWindow mw) mw.RefreshTrendDbStatus();
            }
        }

        // ═══ PLAY/PAUSE ═══
        private void BtnPlayPause_Click(object sender, RoutedEventArgs e)
        {
            _isPaused = !_isPaused;
            if (_isPaused) { _timer.Stop(); btnPauseButton.Content = "Play"; }
            else { _timer.Start(); btnPauseButton.Content = "Pause"; LoadAndDraw(); }
        }

        // ═══ TIME RANGE ═══
        private void CmbTimeRange_Changed(object sender, SelectionChangedEventArgs e)
        { _timeRangeMinutes = GetRangeMinutes(); _zoomLevel = 1.0; _panOffset = 0; _panOffsetY = 0; LoadAndDraw(); }

        private int GetRangeMinutes()
        {
            if (cmbTimeRange.SelectedItem is ComboBoxItem item)
            {
                string v = item.Content?.ToString() ?? "15 min";
                if (v.Contains("5 min")) return 5; if (v.Contains("15 min")) return 15;
                if (v.Contains("30 min")) return 30; if (v.Contains("1 hour")) return 60;
                if (v.Contains("4 hour")) return 240; if (v.Contains("24 hour")) return 1440;
            }
            return 15;
        }

        // ═══ MODE TOGGLE ═══
        private void RbMode_Changed(object sender, RoutedEventArgs e)
        {
            if (rbLive == null || liveControls == null || historicalControls == null) return;
            _isLive = rbLive.IsChecked == true;
            if (_isLive)
            {
                liveControls.Visibility = Visibility.Visible; historicalControls.Visibility = Visibility.Collapsed;
                _isPaused = false; btnPauseButton.Content = "Pause";
                StartTimer(); LoadAndDraw();
            }
            else { liveControls.Visibility = Visibility.Collapsed; historicalControls.Visibility = Visibility.Visible; _timer.Stop(); _isPaused = true; }
        }

        // ═══ HISTORICAL ═══
        private void BtnLoadHistorical_Click(object sender, RoutedEventArgs e)
        {
            if (dpFromDate.SelectedDate == null || dpToDate.SelectedDate == null) return;

            // From time
            int fromH = int.Parse(cmbFromHour.SelectedItem?.ToString() ?? "12");
            string fromAmPm = (cmbFromAmPm.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";
            if (fromAmPm == "PM" && fromH != 12) fromH += 12;
            if (fromAmPm == "AM" && fromH == 12) fromH = 0;
            int fromM = int.Parse(cmbFromMinute.SelectedItem?.ToString() ?? "00");

            // To time
            int toH = int.Parse(cmbToHour.SelectedItem?.ToString() ?? "11");
            string toAmPm = (cmbToAmPm.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "PM";
            if (toAmPm == "PM" && toH != 12) toH += 12;
            if (toAmPm == "AM" && toH == 12) toH = 0;
            int toM = int.Parse(cmbToMinute.SelectedItem?.ToString() ?? "55");

            DateTime from = dpFromDate.SelectedDate.Value.Date.AddHours(fromH).AddMinutes(fromM);
            DateTime to = dpToDate.SelectedDate.Value.Date.AddHours(toH).AddMinutes(toM);
            if (from >= to) return;
            _zoomLevel = 1.0; _panOffset = 0; _panOffsetY = 0;
            LoadAndDrawHistorical(from, to);
        }

        // ═══ LINE STYLE ═══
        private void CmbLineStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cmbLineStyle != null)
                _selectedLineStyle = cmbLineStyle.SelectedIndex;
            if (_data?.Rows.Count > 0) DrawChart();
        }

        // ═══ CHART STYLE ═══
        private void CmbChartStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cmbChartStyle != null)
                _selectedChartStyle = cmbChartStyle.SelectedIndex;
            if (_data?.Rows.Count > 0) DrawChart();
        }

        // ═══ MULTI CHART ═══
        private void CmbMultiChart_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cmbMultiChart != null)
                _selectedMultiChart = cmbMultiChart.SelectedIndex;
            _zoomLevel = 1.0; _panOffset = 0; _panOffsetY = 0;
            if (_data?.Rows.Count > 0) { DrawChart(); BuildStats(); }
        }

        // ═══ UNIT FILTER ═══
        private void CmbUnitFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (cmbUnitFilter != null && cmbUnitFilter.SelectedItem is ComboBoxItem item)
                _selectedUnitFilter = item.Content?.ToString() ?? "All";
            if (_data?.Rows.Count > 0) { DrawChart(); BuildStats(); }
        }

        // ═══ FIXED/AUTO MODE ═══
        private void BtnMode_Click(object sender, RoutedEventArgs e)
        {
            _isFixedMode = !_isFixedMode;
            if (_isFixedMode) { btnModeToggle.Content = "Fixed"; _panOffsetY = 0; }
            else { btnModeToggle.Content = "Auto"; }
            if (_data?.Rows.Count > 0) DrawChart();
        }

        // ═══ ZOOM ═══
        private void ChartArea_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_data == null || _data.Rows.Count == 0) return;

            // Get cursor position relative to chart area (0-1 range)
            var mousePos = e.GetPosition(chartCanvas);
            double cursorRatioX = mousePos.X / Math.Max(1, chartCanvas.ActualWidth);

            double oldZoom = _zoomLevel;
            _zoomLevel = Math.Max(0.5, Math.Min(20, _zoomLevel * (e.Delta > 0 ? 1.3 : 0.7)));

            // Adjust pan so cursor position stays fixed
            double zoomRatio = _zoomLevel / oldZoom;
            double totalRange = _timeRangeMinutes * 60;
            double cursorTime = _panOffset + (cursorRatioX - 0.5) * totalRange / oldZoom;
            _panOffset = cursorTime - (cursorRatioX - 0.5) * totalRange / _zoomLevel;
            _panOffset = Math.Max(-totalRange / 2, Math.Min(totalRange / 2, _panOffset));

            lblZoom.Text = $"Zoom: {_zoomLevel * 100:F0}%";
            DrawChart();
            e.Handled = true;
        }

        // ═══ PAN ═══
        private void ChartArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            _dragStart = e.GetPosition(chartCanvas);
            chartOverlay.CaptureMouse();
            chartOverlay.Cursor = Cursors.SizeAll;
        }
        private void ChartArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isDragging = false;
            chartOverlay.ReleaseMouseCapture();
            chartOverlay.Cursor = Cursors.Arrow;
        }

        private void ChartArea_MouseMove(object sender, MouseEventArgs e)
        {
            if (_data == null || _data.Rows.Count == 0) return;
            _lastMousePos = e.GetPosition(chartCanvas);
            _mouseOnChart = true;

            if (_isDragging)
            {
                var pos = e.GetPosition(chartCanvas);
                double dx = pos.X - _dragStart.X;
                double totalRange = _timeRangeMinutes * 60;

                // Horizontal pan - left-right drag moves through time
                double timeDelta = (dx / Math.Max(1, chartCanvas.ActualWidth)) * totalRange / _zoomLevel;
                _panOffset -= timeDelta;
                _panOffset = Math.Max(-totalRange / 2, Math.Min(totalRange / 2, _panOffset));

                _dragStart = pos;
            }

            // Update stats at cursor position
            if (!_isDragging)
            {
                int cursorIdx = GetCursorDataIndex(_lastMousePos.X);
                if (cursorIdx >= 0) BuildStatsAtCursor(cursorIdx);
            }

            DrawChart();
        }

        private void ChartArea_MouseLeave(object sender, MouseEventArgs e)
        {
            _mouseOnChart = false;
            if (!_isDragging) { DrawChart(); BuildStats(); }
        }

        private int GetCursorDataIndex(double mouseX)
        {
            if (_data == null || _data.Rows.Count == 0) return -1;
            double w = chartCanvas.ActualWidth > 0 ? chartCanvas.ActualWidth : 800;
            int unitGroupCount = 1;
            try
            {
                var enabledSensors = _settings.Sensors.Where(s => s.IsEnabled).ToList();
                if (_selectedUnitFilter != "All")
                    enabledSensors = enabledSensors.Where(s =>
                    { string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit; return string.Equals(u, _selectedUnitFilter, StringComparison.OrdinalIgnoreCase); }).ToList();
                var ug = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in enabledSensors) { string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit; ug.Add(u); }
                unitGroupCount = ug.Count;
            } catch { }
            double yAxisWidth = 40;
            double padL = 15 + unitGroupCount * yAxisWidth;
            double padR = 15;
            double plotW = w - padL - padR;
            if (plotW < 50) return -1;

            double mx = mouseX;
            if (mx < padL || mx > padL + plotW) return -1;

            int rowCount = _data.Rows.Count;
            int visibleCount = (int)(rowCount / _zoomLevel);
            int startIdx = Math.Max(0, Math.Min(rowCount - visibleCount, (int)(_panOffset * rowCount / (_timeRangeMinutes * 60))));
            if (startIdx + visibleCount > rowCount) visibleCount = rowCount - startIdx;
            if (visibleCount < 2) { visibleCount = rowCount; startIdx = 0; }

            double ratio = (mx - padL) / plotW;
            int idx = startIdx + (int)(ratio * visibleCount);
            return Math.Max(0, Math.Min(rowCount - 1, idx));
        }

        // ═══ ZOOM BUTTONS ═══
        private void BtnResetZoom_Click(object sender, RoutedEventArgs e)
        { _zoomLevel = 1.0; _panOffset = 0; _panOffsetY = 0; lblZoom.Text = "Zoom: 100%"; if (_data?.Rows.Count > 0) DrawChart(); }

        private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
        { if (_data == null || _data.Rows.Count == 0) return; _zoomLevel = Math.Min(20, _zoomLevel * 1.5); lblZoom.Text = $"Zoom: {_zoomLevel * 100:F0}%"; DrawChart(); }

        private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
        { if (_data == null || _data.Rows.Count == 0) return; _zoomLevel = Math.Max(0.5, _zoomLevel / 1.5); lblZoom.Text = $"Zoom: {_zoomLevel * 100:F0}%"; DrawChart(); }

        // ═══ TIMER ═══
        private void StartTimer()
        {
            _timer.Stop();
            if (_timerTickHandler != null) _timer.Tick -= _timerTickHandler;
            _timerTickHandler = (s, e) => { if (!_isPaused) LoadAndDraw(); };
            _timer.Interval = TimeSpan.FromSeconds(Math.Max(3, _settings.RefreshIntervalSeconds));
            _timer.Tick += _timerTickHandler;
            _timer.Start();
        }

        // ═══ LOAD DATA ═══
        private void LoadAndDraw()
        {
            try
            {
                if (lblNoData == null || chartCanvas == null || lblStatus == null) return;
                if (!_settings.TrendDbConfigured || string.IsNullOrWhiteSpace(_settings.TableName))
                { lblNoData.Text = "Click 'Configure' to set up trends"; lblNoData.Visibility = Visibility.Visible; chartCanvas.Visibility = Visibility.Collapsed; chartOverlay.Visibility = Visibility.Collapsed; return; }

                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                {
                    lblNoData.Text = "Database not configured. Click 'Configure' to set up.";
                    lblNoData.Visibility = Visibility.Visible;
                    chartCanvas.Visibility = Visibility.Collapsed;
                    chartOverlay.Visibility = Visibility.Collapsed;
                    lblStatus.Text = "DB not connected";
                    return;
                }
                DateTime from = DateTime.Now.AddMinutes(-_timeRangeMinutes), to = DateTime.Now;
                LoadDataFromDb(cs, from, to);

                if (_data == null || _data.Rows.Count == 0)
                {
                    lblNoData.Text = $"No data found in table '{_settings.TableName}' for last {_timeRangeMinutes} minutes.\n\nCheck if SQL Server is running and data exists.";
                    lblNoData.Visibility = Visibility.Visible;
                    chartCanvas.Visibility = Visibility.Collapsed;
                    chartOverlay.Visibility = Visibility.Collapsed;
                    lblStatus.Text = "No data";
                    return;
                }

                lblNoData.Visibility = Visibility.Collapsed; chartCanvas.Visibility = Visibility.Visible; chartOverlay.Visibility = Visibility.Visible;
                int ec = _settings.Sensors.Count(s => s.IsEnabled);
                lblStatus.Text = $"{_data.Rows.Count} pts | {ec} sensors";
                lblRefresh.Text = DateTime.Now.ToString("HH:mm:ss");
                PopulateUnitFilter();
                DrawChart(); BuildStats();
            }
            catch (Exception ex) { if (lblStatus != null) lblStatus.Text = "Error: " + ex.Message; }
        }

        private void LoadAndDrawHistorical(DateTime from, DateTime to)
        {
            try
            {
                if (lblNoData == null || chartCanvas == null || lblStatus == null) return;
                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs)) return;
                LoadDataFromDb(cs, from, to);

                if (_data == null || _data.Rows.Count == 0)
                { lblNoData.Text = $"No data for {from:dd-MM HH:mm} to {to:dd-MM HH:mm}"; lblNoData.Visibility = Visibility.Visible; chartCanvas.Visibility = Visibility.Collapsed; chartOverlay.Visibility = Visibility.Collapsed; return; }

                lblNoData.Visibility = Visibility.Collapsed; chartCanvas.Visibility = Visibility.Visible; chartOverlay.Visibility = Visibility.Visible;
                lblStatus.Text = $"[Historical] {_data.Rows.Count} pts";
                lblRefresh.Text = $"{from:dd-MM HH:mm} — {to:dd-MM HH:mm}";
                PopulateUnitFilter();
                DrawChart(); BuildStats();
            }
            catch (Exception ex) { if (lblStatus != null) lblStatus.Text = "Error: " + ex.Message; }
        }

        private void LoadDataFromDb(string cs, DateTime from, DateTime to)
        {
            string tableName = _settings.TableName; if (string.IsNullOrWhiteSpace(tableName)) return;
            string dtCol = _settings.DateTimeColumn;
            using SqlConnection conn = new(cs); conn.Open();
            if (string.IsNullOrWhiteSpace(dtCol))
            { using SqlDataAdapter sda = new($"SELECT TOP 1 * FROM [{tableName}]", conn); DataTable s = new(); sda.Fill(s);
              foreach (DataColumn c in s.Columns) if (c.DataType == typeof(DateTime)) { dtCol = c.ColumnName; break; }
              if (!string.IsNullOrWhiteSpace(dtCol)) { _settings.DateTimeColumn = dtCol; TrendSettingsManager.Save(_settings); } }
            if (string.IsNullOrWhiteSpace(dtCol)) return;

            DataTable rawData = new();
            string safe = tableName.Replace("]", "]]");
            using (SqlCommand cmd = new($"SELECT * FROM [{safe}] WHERE [{dtCol}] >= @f AND [{dtCol}] <= @t ORDER BY [{dtCol}] ASC", conn))
            { cmd.Parameters.AddWithValue("@f", from); cmd.Parameters.AddWithValue("@t", to); using SqlDataAdapter da = new(cmd); da.Fill(rawData); }

            string? tagCol = null, valCol = null;
            foreach (DataColumn col in rawData.Columns)
            { string n = col.ColumnName.ToLower();
              if (n.Contains("tag") && n.Contains("name")) tagCol = col.ColumnName;
              else if (n == "tagname" || n == "sensor" || n == "sensorname") tagCol = col.ColumnName;
              if (n == "value" || n == "val" || n == "reading") valCol = col.ColumnName; }

            _data = (tagCol != null && valCol != null && tagCol != dtCol) ? PivotData(rawData, dtCol, tagCol, valCol) : rawData;
        }

        private DataTable PivotData(DataTable raw, string dtCol, string tagCol, string valCol)
        {
            var pivoted = new DataTable(); pivoted.Columns.Add(dtCol, typeof(DateTime));
            var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in raw.Rows) if (row[tagCol] != DBNull.Value) { string t = row[tagCol].ToString()?.Trim() ?? ""; if (!string.IsNullOrWhiteSpace(t)) tags.Add(t); }
            foreach (string tag in tags.OrderBy(t => t)) pivoted.Columns.Add(tag, typeof(double));
            var groups = new SortedDictionary<DateTime, Dictionary<string, double>>();
            foreach (DataRow row in raw.Rows)
            { if (row[dtCol] == DBNull.Value) continue; DateTime dt = Convert.ToDateTime(row[dtCol]);
              string tag = row[tagCol] == DBNull.Value ? "" : row[tagCol].ToString()?.Trim() ?? "";
              double val = row[valCol] == DBNull.Value ? 0 : Convert.ToDouble(row[valCol]);
              if (!groups.ContainsKey(dt)) groups[dt] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
              groups[dt][tag] = val; }
            foreach (var kvp in groups)
            { DataRow newRow = pivoted.NewRow(); newRow[dtCol] = kvp.Key;
              foreach (string tag in tags) newRow[tag] = kvp.Value.ContainsKey(tag) ? kvp.Value[tag] : 0;
              pivoted.Rows.Add(newRow); }
            return pivoted;
        }

        // ═══ UNIT FILTER ═══
        private void PopulateUnitFilter()
        {
            if (cmbUnitFilter == null) return;
            var enabledSensors = _settings.Sensors.Where(s => s.IsEnabled).ToList();
            var units = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in enabledSensors)
            {
                string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit;
                units.Add(u);
            }

            string prevSelection = _selectedUnitFilter;
            cmbUnitFilter.Items.Clear();
            cmbUnitFilter.Items.Add(new ComboBoxItem { Content = "All", IsSelected = true });
            foreach (string u in units)
                cmbUnitFilter.Items.Add(new ComboBoxItem { Content = u });

            // Restore previous selection if still valid
            foreach (ComboBoxItem item in cmbUnitFilter.Items)
            {
                if (item.Content?.ToString() == prevSelection)
                { item.IsSelected = true; break; }
            }
            _selectedUnitFilter = (cmbUnitFilter.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All";
        }

        // ═══ DRAW CHART ═══
        private void DrawChart()
        {
            chartCanvas.Children.Clear();
            if (_data == null || _data.Rows.Count == 0) return;

            double w = chartCanvas.ActualWidth > 0 ? chartCanvas.ActualWidth : 800;
            double h = chartCanvas.ActualHeight > 0 ? chartCanvas.ActualHeight : 400;

            var enabledSensors = _settings.Sensors.Where(s => s.IsEnabled).ToList();
            if (enabledSensors.Count == 0) return;

            // Apply unit filter
            if (_selectedUnitFilter != "All")
                enabledSensors = enabledSensors.Where(s =>
                {
                    string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit;
                    return string.Equals(u, _selectedUnitFilter, StringComparison.OrdinalIgnoreCase);
                }).ToList();
            if (enabledSensors.Count == 0) return;

            string dtCol = _settings.DateTimeColumn ?? "";

            // ── Group sensors by Unit ──
            var unitGroupList = new List<KeyValuePair<string, List<int>>>();
            var unitGroupsDict = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int si = 0; si < enabledSensors.Count; si++)
            {
                string unit = string.IsNullOrWhiteSpace(enabledSensors[si].Unit) ? enabledSensors[si].DisplayName : enabledSensors[si].Unit;
                if (!unitGroupsDict.ContainsKey(unit)) unitGroupsDict[unit] = new List<int>();
                unitGroupsDict[unit].Add(si);
            }
            foreach (var kvp in unitGroupsDict) unitGroupList.Add(kvp);

            int rowCount = _data.Rows.Count;
            int visibleCount = (int)(rowCount / _zoomLevel);
            int startIdx = Math.Max(0, Math.Min(rowCount - visibleCount, (int)(_panOffset * rowCount / (_timeRangeMinutes * 60))));
            if (startIdx + visibleCount > rowCount) visibleCount = rowCount - startIdx;
            if (visibleCount < 2) { visibleCount = rowCount; startIdx = 0; }

            // ── Theme colors ──
            var (bgTop, bgBottom, gridColor, borderClr, textClr, labelTextClr) = GetThemeColors();

            // ── Multi chart: determine panels ──
            int panelCount = _selectedMultiChart == 0 ? 1 : Math.Min(_selectedMultiChart + 1, unitGroupList.Count);
            if (panelCount <= 1)
            {
                // Single chart (original behavior)
                DrawSingleChart(w, h, enabledSensors, unitGroupsDict, dtCol, rowCount, visibleCount, startIdx,
                    bgTop, bgBottom, gridColor, borderClr, textClr, labelTextClr);
            }
            else
            {
                // Multiple charts: one per unit group (up to panelCount)
                double gap = 4;
                double panelH = (h - gap * (panelCount - 1)) / panelCount;
                for (int pi = 0; pi < panelCount && pi < unitGroupList.Count; pi++)
                {
                    double panelY = pi * (panelH + gap);
                    var panelSensors = new List<TrendSensorConfig>();
                    var panelIndices = unitGroupList[pi].Value;
                    foreach (int idx in panelIndices) panelSensors.Add(enabledSensors[idx]);

                    var panelUnitGroups = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                    panelUnitGroups[unitGroupList[pi].Key] = Enumerable.Range(0, panelSensors.Count).ToList();

                    // Temporarily set canvas offset
                    DrawSingleChartPanel(w, panelH, panelSensors, panelUnitGroups, dtCol, rowCount, visibleCount, startIdx,
                        bgTop, bgBottom, gridColor, borderClr, textClr, labelTextClr, panelY, unitGroupList[pi].Key);
                }
            }
        }

        private (Color bgTop, Color bgBottom, Color gridColor, Color borderClr, Color textClr, Color labelTextClr) GetThemeColors()
        {
            return _selectedChartStyle switch
            {
                1 => ( // Light
                    Color.FromRgb(240, 242, 245), Color.FromRgb(225, 228, 232),
                    Color.FromArgb(40, 100, 120, 150), Color.FromRgb(180, 190, 200),
                    Color.FromRgb(50, 60, 80), Color.FromRgb(80, 90, 110)),
                2 => ( // Grid
                    Color.FromRgb(15, 20, 35), Color.FromRgb(10, 15, 28),
                    Color.FromArgb(60, 0, 180, 220), Color.FromRgb(0, 180, 220),
                    Color.FromRgb(180, 200, 230), Color.FromRgb(0, 200, 240)),
                3 => ( // Minimal
                    Color.FromRgb(20, 22, 28), Color.FromRgb(16, 18, 24),
                    Color.FromArgb(0, 0, 0, 0), Color.FromRgb(50, 55, 65),
                    Color.FromRgb(160, 170, 190), Color.FromRgb(140, 150, 170)),
                _ => ( // Dark (default)
                    Color.FromRgb(10, 18, 32), Color.FromRgb(6, 12, 22),
                    Color.FromArgb(15, 0, 212, 255), Color.FromRgb(26, 42, 64),
                    Color.FromRgb(192, 202, 245), Color.FromRgb(160, 175, 210))
            };
        }

        private void DrawSingleChart(double w, double h, List<TrendSensorConfig> enabledSensors,
            Dictionary<string, List<int>> unitGroups, string dtCol, int rowCount, int visibleCount, int startIdx,
            Color bgTop, Color bgBottom, Color gridColor, Color borderClr, Color textClr, Color labelTextClr)
        {
            int unitGroupCount = unitGroups.Count;
            double yAxisWidth = 40;
            double padL = 15 + unitGroupCount * yAxisWidth;
            double padR = 15, padT = 30, padB = 35;
            double plotW = w - padL - padR;
            double plotH = h - padT - padB;
            if (plotW < 50 || plotH < 50) return;

            DrawSingleChartPanel(w, h, enabledSensors, unitGroups, dtCol, rowCount, visibleCount, startIdx,
                bgTop, bgBottom, gridColor, borderClr, textClr, labelTextClr, 0, null);
        }

        private void DrawSingleChartPanel(double canvasW, double totalH, List<TrendSensorConfig> enabledSensors,
            Dictionary<string, List<int>> unitGroups, string dtCol, int rowCount, int visibleCount, int startIdx,
            Color bgTop, Color bgBottom, Color gridColor, Color borderClr, Color textClr, Color labelTextClr,
            double yOff, string? panelTitle)
        {
            int unitGroupCount = unitGroups.Count;
            double yAxisWidth = 40;
            double padL = 15 + unitGroupCount * yAxisWidth;
            double padR = 15, padT = panelTitle != null ? 22 : 30, padB = 35;
            double plotW = canvasW - padL - padR;
            double plotH = totalH - padT - padB;
            if (plotW < 50 || plotH < 50) return;

            double offY = yOff;

            // Panel title for multi-chart
            if (panelTitle != null)
            {
                var titleLbl = new TextBlock
                {
                    Text = panelTitle, FontSize = 10, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(textClr)
                };
                Canvas.SetLeft(titleLbl, padL); Canvas.SetTop(titleLbl, offY + 3);
                chartCanvas.Children.Add(titleLbl);
            }

            // ── Plot background ──
            var plotBg = new Rectangle
            {
                Width = plotW, Height = plotH,
                Fill = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(bgTop, 0),
                        new GradientStop(bgBottom, 1)
                    }, 0),
                Stroke = new SolidColorBrush(borderClr),
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotBg, padL); Canvas.SetTop(plotBg, offY + padT);
            chartCanvas.Children.Add(plotBg);

            // ── Grid ──
            int gridLines = 10;
            for (int i = 0; i <= gridLines; i++)
            {
                double y = offY + padT + plotH * i / (double)gridLines;
                chartCanvas.Children.Add(new Line
                {
                    X1 = padL, Y1 = y, X2 = padL + plotW, Y2 = y,
                    Stroke = new SolidColorBrush(gridColor),
                    StrokeThickness = i % 5 == 0 ? 0.7 : 0.3,
                    StrokeDashArray = i % 5 == 0 ? null : new DoubleCollection { 2, 4 }
                });
            }

            // ── Y-axes ──
            int unitCol = 0;
            foreach (var kvp in unitGroups)
            {
                string unitName = kvp.Key;
                List<int> sensorIndices = kvp.Value;

                double groupMin = double.MaxValue, groupMax = double.MinValue;
                foreach (int si in sensorIndices)
                {
                    var sensor = enabledSensors[si];
                    if (_isFixedMode)
                    {
                        if (sensor.MinValue < groupMin) groupMin = sensor.MinValue;
                        if (sensor.MaxValue > groupMax) groupMax = sensor.MaxValue;
                    }
                    else
                    {
                        for (int ri = startIdx; ri < startIdx + visibleCount && ri < rowCount; ri++)
                        {
                            if (!_data.Columns.Contains(sensor.ColumnName) || _data.Rows[ri][sensor.ColumnName] == DBNull.Value) continue;
                            double v = Convert.ToDouble(_data.Rows[ri][sensor.ColumnName]);
                            if (v < groupMin) groupMin = v;
                            if (v > groupMax) groupMax = v;
                        }
                    }
                }
                if (groupMin == double.MaxValue) { groupMin = 0; groupMax = 100; }
                if (!_isFixedMode)
                {
                    double sr = groupMax - groupMin; if (sr < 1) sr = 1;
                    groupMin -= sr * 0.08; groupMax += sr * 0.08;
                }
                if (groupMax <= groupMin) groupMax = groupMin + 100;

                double xAxisX = padL - (unitCol + 1) * yAxisWidth + 5;
                double yLineEnd = padL - (unitCol) * yAxisWidth - 2;

                // ── Y-axis scale with tick marks ──
                int majorTicks = 5;
                int minorTicks = 10;
                for (int i = 0; i <= minorTicks; i++)
                {
                    double y = offY + padT + plotH * i / (double)minorTicks;
                    double val = groupMax - (groupMax - groupMin) * i / (double)minorTicks;

                    if (i % (minorTicks / majorTicks) == 0)
                    {
                        // Major tick - longer line + label
                        chartCanvas.Children.Add(new Line
                        {
                            X1 = xAxisX - 2, Y1 = y, X2 = xAxisX + 2, Y2 = y,
                            Stroke = new SolidColorBrush(textClr), StrokeThickness = 1.5
                        });
                        var lbl = new TextBlock { Text = val.ToString("0.#"), FontSize = 8, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(textClr) };
                        Canvas.SetLeft(lbl, xAxisX + 4); Canvas.SetTop(lbl, y - 6); chartCanvas.Children.Add(lbl);
                    }
                    else
                    {
                        // Minor tick - shorter line
                        chartCanvas.Children.Add(new Line
                        {
                            X1 = xAxisX - 1, Y1 = y, X2 = xAxisX + 1, Y2 = y,
                            Stroke = new SolidColorBrush(Color.FromArgb(80, textClr.R, textClr.G, textClr.B)), StrokeThickness = 1
                        });
                    }
                }

                // Unit name at TOP
                var unitLbl = new TextBlock { Text = unitName, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(labelTextClr) };
                Canvas.SetLeft(unitLbl, xAxisX); Canvas.SetTop(unitLbl, offY + padT - 14);
                chartCanvas.Children.Add(unitLbl);

                // Colored dots below Y-axis
                double dotY = offY + padT + plotH + 5;
                double dotX = xAxisX;
                foreach (int legSi in sensorIndices)
                {
                    Color legColor;
                    try { legColor = (Color)ColorConverter.ConvertFromString(enabledSensors[legSi].ColorHex); }
                    catch { legColor = Color.FromRgb(96, 165, 250); }

                    var dot = new Ellipse
                    {
                        Width = 8, Height = 8,
                        Fill = new SolidColorBrush(legColor),
                        ToolTip = enabledSensors[legSi].DisplayName
                    };
                    Canvas.SetLeft(dot, dotX);
                    Canvas.SetTop(dot, dotY);
                    chartCanvas.Children.Add(dot);
                    dotX += 12;
                }
                unitCol++;
            }

            // ── Draw trend lines ──
            for (int si = 0; si < enabledSensors.Count; si++)
            {
                var sensor = enabledSensors[si];
                Color color;
                try { color = (Color)ColorConverter.ConvertFromString(sensor.ColorHex); }
                catch { color = (Color)ColorConverter.ConvertFromString(_penColors[si % _penColors.Length]); }

                string sensorUnit = string.IsNullOrWhiteSpace(sensor.Unit) ? sensor.DisplayName : sensor.Unit;
                double gMin = double.MaxValue, gMax = double.MinValue;
                if (unitGroups.ContainsKey(sensorUnit))
                {
                    foreach (int gsi in unitGroups[sensorUnit])
                    {
                        var gs = enabledSensors[gsi];
                        if (_isFixedMode)
                        {
                            if (gs.MinValue < gMin) gMin = gs.MinValue;
                            if (gs.MaxValue > gMax) gMax = gs.MaxValue;
                        }
                        else
                        {
                            for (int ri = startIdx; ri < startIdx + visibleCount && ri < rowCount; ri++)
                            {
                                if (!_data.Columns.Contains(gs.ColumnName) || _data.Rows[ri][gs.ColumnName] == DBNull.Value) continue;
                                double v = Convert.ToDouble(_data.Rows[ri][gs.ColumnName]);
                                if (v < gMin) gMin = v; if (v > gMax) gMax = v;
                            }
                        }
                    }
                }
                if (gMin == double.MaxValue) { gMin = 0; gMax = 100; }
                if (!_isFixedMode) { double sr = gMax - gMin; if (sr < 1) sr = 1; gMin -= sr * 0.08; gMax += sr * 0.08; }
                if (gMax <= gMin) gMax = gMin + 100;

                double thickness = sensor.LineThickness > 0 ? sensor.LineThickness : 1.5;
                var points = new List<Point>();

                for (int ri = startIdx; ri < startIdx + visibleCount && ri < rowCount; ri++)
                {
                    if (!_data.Columns.Contains(sensor.ColumnName) || _data.Rows[ri][sensor.ColumnName] == DBNull.Value) continue;
                    double val = Convert.ToDouble(_data.Rows[ri][sensor.ColumnName]);
                    double ratio = (double)(ri - startIdx) / visibleCount;
                    double x = padL + ratio * plotW;
                    double y = offY + padT + plotH - ((val - gMin) / (gMax - gMin)) * plotH;
                    y = Math.Max(offY + padT, Math.Min(offY + padT + plotH, y));
                    points.Add(new Point(x, y));
                }

                if (points.Count >= 2)
                    DrawDataSeries(points, color, thickness, offY + padT, plotH, plotW, visibleCount);
            }

            // ── X-axis with tick marks ──
            int labelCount = Math.Min(10, visibleCount);
            int step = visibleCount / labelCount; if (step < 1) step = 1;
            for (int ri = startIdx; ri < startIdx + visibleCount && ri < rowCount; ri += step)
            {
                if (_data.Rows[ri][dtCol] == DBNull.Value) continue;
                DateTime dt = Convert.ToDateTime(_data.Rows[ri][dtCol]);
                double ratio = (double)(ri - startIdx) / visibleCount;
                double x = padL + ratio * plotW;

                // Tick mark on X-axis
                chartCanvas.Children.Add(new Line
                {
                    X1 = x, Y1 = offY + padT + plotH, X2 = x, Y2 = offY + padT + plotH + 4,
                    Stroke = new SolidColorBrush(Color.FromArgb(150, 128, 160, 200)), StrokeThickness = 1.5
                });

                // Vertical grid line (light)
                chartCanvas.Children.Add(new Line
                {
                    X1 = x, Y1 = offY + padT, X2 = x, Y2 = offY + padT + plotH,
                    Stroke = new SolidColorBrush(gridColor),
                    StrokeThickness = 0.3, StrokeDashArray = new DoubleCollection { 2, 4 }
                });

                var timeLbl = new TextBlock { Text = dt.ToString("HH:mm"), FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromArgb(200, 128, 160, 200)) };
                Canvas.SetLeft(timeLbl, x - 14); Canvas.SetTop(timeLbl, offY + padT + plotH + 5);
                chartCanvas.Children.Add(timeLbl);
            }

            if (_mouseOnChart && !_isDragging)
            {
                double mx = _lastMousePos.X, my = _lastMousePos.Y;
                if (mx >= padL && mx <= padL + plotW && my >= offY + padT && my <= offY + padT + plotH)
                {
                    chartCanvas.Children.Add(new Line
                    {
                        X1 = mx, Y1 = offY + padT, X2 = mx, Y2 = offY + padT + plotH,
                        Stroke = new SolidColorBrush(Color.FromArgb(120, 200, 200, 200)),
                        StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }
                    });
                    chartCanvas.Children.Add(new Line
                    {
                        X1 = padL, Y1 = my, X2 = padL + plotW, Y2 = my,
                        Stroke = new SolidColorBrush(Color.FromArgb(80, 200, 200, 200)),
                        StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }
                    });

                    double ratio = (mx - padL) / plotW;
                    int idx = startIdx + (int)(ratio * visibleCount);
                    idx = Math.Max(0, Math.Min(rowCount - 1, idx));

                    string timeStr = "";
                    if (_data.Columns.Contains(dtCol) && _data.Rows[idx][dtCol] != DBNull.Value)
                        timeStr = Convert.ToDateTime(_data.Rows[idx][dtCol]).ToString("HH:mm:ss");

                    var timeBg = new Border
                    {
                        Background = new SolidColorBrush(Color.FromRgb(20, 30, 50)),
                        CornerRadius = new CornerRadius(2), Padding = new Thickness(4, 1, 4, 1),
                        Child = new TextBlock { Text = timeStr, FontSize = 8, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(200, 220, 255)) }
                    };
                    timeBg.Measure(new Size(100, 20));
                    double tbw = timeBg.DesiredSize.Width;
                    Canvas.SetLeft(timeBg, mx - tbw / 2); Canvas.SetTop(timeBg, offY + padT - 14);
                    chartCanvas.Children.Add(timeBg);

                    // Find nearest sensor
                    int nearestSi = -1;
                    double nearestDist = double.MaxValue;
                    double nearestVal = 0, nearestY = 0;
                    Color nearestColor = Colors.White;

                    for (int si = 0; si < enabledSensors.Count; si++)
                    {
                        var sensor = enabledSensors[si];
                        if (!_data.Columns.Contains(sensor.ColumnName)) continue;
                        if (_data.Rows[idx][sensor.ColumnName] == DBNull.Value) continue;
                        double val = Convert.ToDouble(_data.Rows[idx][sensor.ColumnName]);

                        double sMin, sMax;
                        if (_isFixedMode) { sMin = sensor.MinValue; sMax = sensor.MaxValue; if (sMax <= sMin) sMax = sMin + 100; }
                        else
                        {
                            string cu = string.IsNullOrWhiteSpace(sensor.Unit) ? sensor.DisplayName : sensor.Unit;
                            sMin = double.MaxValue; sMax = double.MinValue;
                            if (unitGroups.ContainsKey(cu))
                            {
                                foreach (int gsi in unitGroups[cu])
                                {
                                    var gs = enabledSensors[gsi];
                                    for (int ri2 = startIdx; ri2 < startIdx + visibleCount && ri2 < rowCount; ri2++)
                                    {
                                        if (!_data.Columns.Contains(gs.ColumnName) || _data.Rows[ri2][gs.ColumnName] == DBNull.Value) continue;
                                        double v2 = Convert.ToDouble(_data.Rows[ri2][gs.ColumnName]);
                                        if (v2 < sMin) sMin = v2; if (v2 > sMax) sMax = v2;
                                    }
                                }
                            }
                            if (sMin == double.MaxValue) { sMin = 0; sMax = 100; }
                            double sr = sMax - sMin; if (sr < 1) sr = 1;
                            sMin -= sr * 0.08; sMax += sr * 0.08;
                            if (sMax <= sMin) sMax = sMin + 100;
                        }
                        double valY = offY + padT + plotH - ((val - sMin) / (sMax - sMin)) * plotH;
                        valY = Math.Max(offY + padT + 8, Math.Min(offY + padT + plotH - 8, valY));
                        double dist = Math.Abs(valY - my);
                        if (dist < nearestDist)
                        {
                            nearestDist = dist; nearestSi = si; nearestVal = val; nearestY = valY;
                            try { nearestColor = (Color)ColorConverter.ConvertFromString(sensor.ColorHex); }
                            catch { nearestColor = (Color)ColorConverter.ConvertFromString(_penColors[si % _penColors.Length]); }
                        }
                    }

                    if (nearestSi >= 0)
                    {
                        var dot = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(nearestColor) };
                        Canvas.SetLeft(dot, mx - 4); Canvas.SetTop(dot, nearestY - 4);
                        chartCanvas.Children.Add(dot);

                        string label = $"{enabledSensors[nearestSi].DisplayName}: {nearestVal:F1}";
                        var valBg = new Border
                        {
                            Background = new SolidColorBrush(Color.FromArgb(230, nearestColor.R, nearestColor.G, nearestColor.B)),
                            CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 2, 5, 2),
                            Child = new TextBlock { Text = label, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = Brushes.White }
                        };
                        valBg.Measure(new Size(150, 20));
                        double posX = mx + 10;
                        if (posX + valBg.DesiredSize.Width > padL + plotW) posX = mx - valBg.DesiredSize.Width - 10;
                        if (posX < padL) posX = padL + 2;
                        double posY = nearestY - valBg.DesiredSize.Height - 4;
                        if (posY < offY + padT) posY = nearestY + 8;
                        Canvas.SetLeft(valBg, posX); Canvas.SetTop(valBg, posY);
                        chartCanvas.Children.Add(valBg);
                    }
                }
            }
        }

        // ── Draw data series based on line style ──
        private void DrawDataSeries(List<Point> points, Color color, double thickness, double plotTop, double plotH, double plotW, int visibleCount)
        {
            int ls = _selectedLineStyle;

            // Area fill styles (Glow=5, Fill=6)
            if (ls == 5) // Glow
            {
                var glowPts = new PointCollection { new Point(points[0].X, plotTop + plotH) };
                foreach (var pt in points) glowPts.Add(pt);
                glowPts.Add(new Point(points[^1].X, plotTop + plotH));
                chartCanvas.Children.Add(new Polygon
                {
                    Points = glowPts,
                    Fill = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(Color.FromArgb(20, color.R, color.G, color.B), 0),
                            new GradientStop(Color.FromArgb(2, color.R, color.G, color.B), 1)
                        }, new Point(0, 0), new Point(0, 1))
                });
            }
            else if (ls == 6) // Fill
            {
                var fillPts = new PointCollection { new Point(points[0].X, plotTop + plotH) };
                foreach (var pt in points) fillPts.Add(pt);
                fillPts.Add(new Point(points[^1].X, plotTop + plotH));
                chartCanvas.Children.Add(new Polygon
                {
                    Points = fillPts,
                    Fill = new SolidColorBrush(Color.FromArgb(35, color.R, color.G, color.B))
                });
            }
            else if (ls == 7) // Bar
            {
                double barWidth = Math.Max(1, plotW / visibleCount * 0.6);
                foreach (var pt in points)
                {
                    double barH = plotTop + plotH - pt.Y;
                    if (barH < 1) barH = 1;
                    chartCanvas.Children.Add(new Rectangle
                    {
                        Width = barWidth, Height = barH,
                        Fill = new SolidColorBrush(Color.FromArgb(180, color.R, color.G, color.B))
                    });
                    Canvas.SetLeft(chartCanvas.Children[^1], pt.X - barWidth / 2);
                    Canvas.SetTop(chartCanvas.Children[^1], pt.Y);
                }
                return;
            }

            // Line drawing styles
            if (ls == 8) // Step
            {
                for (int pi = 1; pi < points.Count; pi++)
                {
                    double midX = (points[pi - 1].X + points[pi].X) / 2;
                    chartCanvas.Children.Add(new Line { X1 = points[pi - 1].X, Y1 = points[pi - 1].Y, X2 = midX, Y2 = points[pi - 1].Y, Stroke = new SolidColorBrush(color), StrokeThickness = thickness });
                    chartCanvas.Children.Add(new Line { X1 = midX, Y1 = points[pi - 1].Y, X2 = midX, Y2 = points[pi].Y, Stroke = new SolidColorBrush(color), StrokeThickness = thickness });
                    chartCanvas.Children.Add(new Line { X1 = midX, Y1 = points[pi].Y, X2 = points[pi].X, Y2 = points[pi].Y, Stroke = new SolidColorBrush(color), StrokeThickness = thickness });
                }
            }
            else if (ls == 9) // Scatter
            {
                double dotSize = Math.Max(3, Math.Min(8, thickness * 2.5));
                foreach (var pt in points)
                {
                    chartCanvas.Children.Add(new Ellipse { Width = dotSize, Height = dotSize, Fill = new SolidColorBrush(color) });
                    Canvas.SetLeft(chartCanvas.Children[^1], pt.X - dotSize / 2);
                    Canvas.SetTop(chartCanvas.Children[^1], pt.Y - dotSize / 2);
                }
            }
            else // Solid/Dashed/Dotted/Dash-Dot/Long Dash (0-4) + lines for Glow/Fill (5,6)
            {
                DoubleCollection? dash = ls < _lineStyles.Length ? (_lineStyles[ls].Count > 0 ? new DoubleCollection(_lineStyles[ls]) : null) : null;
                for (int pi = 1; pi < points.Count; pi++)
                {
                    chartCanvas.Children.Add(new Line
                    {
                        X1 = points[pi - 1].X, Y1 = points[pi - 1].Y,
                        X2 = points[pi].X, Y2 = points[pi].Y,
                        Stroke = new SolidColorBrush(color), StrokeThickness = thickness,
                        StrokeDashArray = dash
                    });
                }
            }
        }

        private void ChartArea_SizeChanged(object sender, SizeChangedEventArgs e)
        { if (_data?.Rows.Count > 0) DrawChart(); }

        // ═══ STATS ═══
        private void BuildStats()
        {
            gridStats.Children.Clear(); gridStats.ColumnDefinitions.Clear(); gridStats.RowDefinitions.Clear();
            if (_data == null || _data.Rows.Count == 0) return;
            var enabledSensors = _settings.Sensors.Where(s => s.IsEnabled).ToList();

            // Apply unit filter
            if (_selectedUnitFilter != "All")
                enabledSensors = enabledSensors.Where(s =>
                {
                    string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit;
                    return string.Equals(u, _selectedUnitFilter, StringComparison.OrdinalIgnoreCase);
                }).ToList();

            if (enabledSensors.Count == 0) return;

            int col = 0, maxCols = 4, row = 0;
            foreach (var sensor in enabledSensors)
            {
                if (!_data.Columns.Contains(sensor.ColumnName)) continue;
                Color color;
                try { color = (Color)ColorConverter.ConvertFromString(sensor.ColorHex); }
                catch { color = (Color)ColorConverter.ConvertFromString(_penColors[col % _penColors.Length]); }

                double min = double.MaxValue, max = double.MinValue, sum = 0;
                int count = 0; double last = 0;
                foreach (DataRow r in _data.Rows)
                { if (r[sensor.ColumnName] == DBNull.Value) continue; double v = Convert.ToDouble(r[sensor.ColumnName]);
                  if (v < min) min = v; if (v > max) max = v; sum += v; count++; last = v; }
                if (count == 0) continue;
                double avg = Math.Round(sum / count, 2);

                if (col >= maxCols) { col = 0; row++; }
                if (gridStats.ColumnDefinitions.Count < maxCols)
                    gridStats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (gridStats.RowDefinitions.Count <= row)
                    gridStats.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(14, 22, 38)),
                    CornerRadius = new CornerRadius(6),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(30, color.R, color.G, color.B)),
                    BorderThickness = new Thickness(1), Margin = new Thickness(4),
                    Padding = new Thickness(10, 6, 10, 6)
                };
                var stack = new StackPanel();
                var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                header.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                header.Children.Add(new TextBlock { Text = sensor.DisplayName, Foreground = new SolidColorBrush(color), FontSize = 10, FontWeight = FontWeights.Bold });
                stack.Children.Add(header);
                var statsRow = new StackPanel { Orientation = Orientation.Horizontal };
                statsRow.Children.Add(MakeStatBox("Last", last.ToString("F1"), color));
                statsRow.Children.Add(MakeStatBox("Min", min.ToString("F1"), Color.FromRgb(96, 165, 250)));
                statsRow.Children.Add(MakeStatBox("Max", max.ToString("F1"), Color.FromRgb(247, 118, 142)));
                statsRow.Children.Add(MakeStatBox("Avg", avg.ToString("F1"), Color.FromRgb(158, 206, 106)));
                statsRow.Children.Add(MakeStatBox("Unit", string.IsNullOrWhiteSpace(sensor.Unit) ? "--" : sensor.Unit, Color.FromRgb(100, 120, 160)));
                statsRow.Children.Add(MakeStatBox("Count", count.ToString(), Color.FromRgb(100, 120, 160)));
                stack.Children.Add(statsRow);
                card.Child = stack;
                Grid.SetRow(card, row); Grid.SetColumn(card, col);
                gridStats.Children.Add(card); col++;
            }
        }

        private StackPanel MakeStatBox(string label, string value, Color color)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            p.Children.Add(new TextBlock { Text = label, Foreground = new SolidColorBrush(Color.FromRgb(80, 100, 130)), FontSize = 8, FontWeight = FontWeights.Bold });
            p.Children.Add(new TextBlock { Text = value, Foreground = new SolidColorBrush(color), FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 1, 0, 0) });
            return p;
        }

        private void BuildStatsAtCursor(int rowIndex)
        {
            gridStats.Children.Clear(); gridStats.ColumnDefinitions.Clear(); gridStats.RowDefinitions.Clear();
            if (_data == null || _data.Rows.Count == 0 || rowIndex < 0 || rowIndex >= _data.Rows.Count) return;
            var enabledSensors = _settings.Sensors.Where(s => s.IsEnabled).ToList();
            if (_selectedUnitFilter != "All")
                enabledSensors = enabledSensors.Where(s =>
                { string u = string.IsNullOrWhiteSpace(s.Unit) ? s.DisplayName : s.Unit; return string.Equals(u, _selectedUnitFilter, StringComparison.OrdinalIgnoreCase); }).ToList();
            if (enabledSensors.Count == 0) return;

            DataRow row = _data.Rows[rowIndex];
            string timeStr = "";
            string dtCol = _settings.DateTimeColumn ?? "";
            if (_data.Columns.Contains(dtCol) && row[dtCol] != DBNull.Value)
                timeStr = Convert.ToDateTime(row[dtCol]).ToString("HH:mm:ss");

            int col = 0, maxCols = 4, gridRow = 0;
            foreach (var sensor in enabledSensors)
            {
                if (!_data.Columns.Contains(sensor.ColumnName)) continue;
                Color color;
                try { color = (Color)ColorConverter.ConvertFromString(sensor.ColorHex); }
                catch { color = (Color)ColorConverter.ConvertFromString(_penColors[col % _penColors.Length]); }

                // Cursor value
                string cursorVal = row[sensor.ColumnName] == DBNull.Value ? "--" : Convert.ToDouble(row[sensor.ColumnName]).ToString("F1");

                // Min, Max, Avg, Sum from ALL data
                double min = double.MaxValue, max = double.MinValue, sum = 0;
                int count = 0;
                foreach (DataRow r in _data.Rows)
                { if (r[sensor.ColumnName] == DBNull.Value) continue; double v = Convert.ToDouble(r[sensor.ColumnName]);
                  if (v < min) min = v; if (v > max) max = v; sum += v; count++; }
                if (count == 0) continue;
                double avg = Math.Round(sum / count, 2);
                string unitStr = string.IsNullOrWhiteSpace(sensor.Unit) ? "" : sensor.Unit;

                if (col >= maxCols) { col = 0; gridRow++; }
                if (gridStats.ColumnDefinitions.Count < maxCols)
                    gridStats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (gridStats.RowDefinitions.Count <= gridRow)
                    gridStats.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(14, 22, 38)),
                    CornerRadius = new CornerRadius(6),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(30, color.R, color.G, color.B)),
                    BorderThickness = new Thickness(1), Margin = new Thickness(4),
                    Padding = new Thickness(10, 6, 10, 6)
                };
                var stack = new StackPanel();
                var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                header.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                header.Children.Add(new TextBlock { Text = sensor.DisplayName, Foreground = new SolidColorBrush(color), FontSize = 10, FontWeight = FontWeights.Bold });
                stack.Children.Add(header);
                var statsRow = new StackPanel { Orientation = Orientation.Horizontal };
                statsRow.Children.Add(MakeStatBox("Value", cursorVal, color));
                statsRow.Children.Add(MakeStatBox("Min", min.ToString("F1"), Color.FromRgb(96, 165, 250)));
                statsRow.Children.Add(MakeStatBox("Max", max.ToString("F1"), Color.FromRgb(247, 118, 142)));
                statsRow.Children.Add(MakeStatBox("Avg", avg.ToString("F1"), Color.FromRgb(158, 206, 106)));
                statsRow.Children.Add(MakeStatBox("Sum", sum.ToString("F1"), Color.FromRgb(224, 175, 104)));
                statsRow.Children.Add(MakeStatBox("Unit", string.IsNullOrWhiteSpace(sensor.Unit) ? "--" : sensor.Unit, Color.FromRgb(100, 120, 160)));
                statsRow.Children.Add(MakeStatBox("Count", count.ToString(), Color.FromRgb(100, 120, 160)));
                statsRow.Children.Add(MakeStatBox("Time", timeStr, Color.FromRgb(200, 200, 220)));
                stack.Children.Add(statsRow);
                card.Child = stack;
                Grid.SetRow(card, gridRow); Grid.SetColumn(card, col);
                gridStats.Children.Add(card); col++;
            }
        }

        // ═══ EXPORT ═══
        private void BtnExportExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_data == null || _data.Rows.Count == 0) { MessageBox.Show("No data to export."); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV Files (*.csv)|*.csv", FileName = $"Trend_{DateTime.Now:yyyyMMdd_HHmmss}.csv" };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    using var writer = new StreamWriter(dlg.FileName);
                    writer.WriteLine(string.Join(",", _data.Columns.Cast<DataColumn>().Select(c => c.ColumnName)));
                    foreach (DataRow row in _data.Rows)
                        writer.WriteLine(string.Join(",", _data.Columns.Cast<DataColumn>().Select(c => row[c] == DBNull.Value ? "" : row[c].ToString())));
                    MessageBox.Show($"Exported {_data.Rows.Count} rows.");
                }
                catch (Exception ex) { MessageBox.Show("Export failed: " + ex.Message); }
            }
        }
    }
}
