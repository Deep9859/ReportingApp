using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcSensorHealth : UserControl
    {
        private DispatcherTimer? _refreshTimer;
        private DataTable? _currentData;
        private readonly Dictionary<string, SensorStatus> _sensorStatuses = new();

        private static readonly string[] _tagColors = new[]
        {
            "#7aa2f7", "#9ece6a", "#e0af68", "#f7768e", "#9d7cd8",
            "#7dcfff", "#ff9e64", "#bb9af7", "#60a5fa", "#34d399",
            "#f7768e", "#e0af68", "#9ece6a", "#7aa2f7", "#9d7cd8"
        };

        private enum SensorState { Online, Warning, Critical, Offline }

        private class SensorStatus
        {
            public string Name { get; set; } = "";
            public double CurrentValue { get; set; }
            public double Min { get; set; }
            public double Max { get; set; }
            public double Avg { get; set; }
            public int DataPoints { get; set; }
            public DateTime LastUpdate { get; set; }
            public SensorState State { get; set; }
            public double HighAlarm { get; set; }
            public double LowAlarm { get; set; }
            public double HighWarning { get; set; }
            public double LowWarning { get; set; }
        }

        public UcSensorHealth()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            StartAutoRefresh();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            StopAutoRefresh();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadSensorData();

        private void StartAutoRefresh()
        {
            StopAutoRefresh();
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _refreshTimer.Tick += (s, e) => LoadSensorData();
            _refreshTimer.Start();
            LoadSensorData();
        }

        private void StopAutoRefresh() => _refreshTimer?.Stop();

        private void LoadSensorData()
        {
            try
            {
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    lblStatus.Text = "SQL settings incomplete";
                    lblNoData.Visibility = Visibility.Visible;
                    sensorPanel.Children.Clear();
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                // Get last 100 records for stats
                string query = $"SELECT TOP 100 * FROM {tableName} ORDER BY 1 DESC";
                DataTable dt = new();
                using (SqlCommand cmd = new(query, conn))
                using (SqlDataAdapter da = new(cmd))
                    da.Fill(dt);

                if (dt.Rows.Count == 0)
                {
                    lblStatus.Text = "No data found";
                    lblNoData.Visibility = Visibility.Visible;
                    return;
                }

                _currentData = dt;
                AnalyzeSensors(dt);

                lblNoData.Visibility = Visibility.Collapsed;
                lblStatus.Text = $"{_sensorStatuses.Count} sensors analyzed";
                lblLastUpdate.Text = $"Last Update: {DateTime.Now:HH:mm:ss}";
                lblConnectionStatus.Text = "Connected";
                lblTime.Text = DateTime.Now.ToString("HH:mm:ss");

                RenderSensorCards();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                lblConnectionStatus.Text = "Connection Failed";
                AppLogger.Error("SensorHealth", ex.Message);
            }
        }

        private void AnalyzeSensors(DataTable dt)
        {
            _sensorStatuses.Clear();

            var numCols = dt.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .ToList();

            foreach (DataColumn col in numCols)
            {
                string name = col.ColumnName;
                var values = new List<double>();

                foreach (DataRow row in dt.Rows)
                {
                    if (row[col] != DBNull.Value)
                        values.Add(Convert.ToDouble(row[col]));
                }

                if (values.Count == 0) continue;

                double current = values[0]; // Latest value (TOP 1 DESC)
                double min = values.Min();
                double max = values.Max();
                double avg = values.Average();

                // Determine sensor state based on value consistency
                SensorState state;
                if (values.Count < dt.Rows.Count * 0.5)
                    state = SensorState.Offline;
                else if (max - min < 0.001 && dt.Rows.Count > 10)
                    state = SensorState.Critical; // Stuck sensor
                else if (Math.Abs(current - avg) > 2 * StandardDeviation(values))
                    state = SensorState.Warning; // Outlier
                else
                    state = SensorState.Online;

                _sensorStatuses[name] = new SensorStatus
                {
                    Name = name,
                    CurrentValue = current,
                    Min = min,
                    Max = max,
                    Avg = avg,
                    DataPoints = values.Count,
                    LastUpdate = DateTime.Now,
                    State = state
                };
            }
        }

        private double StandardDeviation(List<double> values)
        {
            if (values.Count < 2) return 0;
            double avg = values.Average();
            double sumSq = values.Sum(v => (v - avg) * (v - avg));
            return Math.Sqrt(sumSq / (values.Count - 1));
        }

        private void RenderSensorCards()
        {
            sensorPanel.Children.Clear();

            int online = 0, warning = 0, critical = 0, offline = 0;

            foreach (var status in _sensorStatuses.Values)
            {
                switch (status.State)
                {
                    case SensorState.Online: online++; break;
                    case SensorState.Warning: warning++; break;
                    case SensorState.Critical: critical++; break;
                    case SensorState.Offline: offline++; break;
                }
            }

            lblOnline.Text = $"Online: {online}";
            lblWarning.Text = $"Warning: {warning}";
            lblCritical.Text = $"Critical: {critical}";
            lblOffline.Text = $"Offline: {offline}";

            // Create DataGrid for sensor health
            var dg = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                FontSize = 12,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                ColumnHeaderHeight = 36,
                RowHeight = 36,
                BorderThickness = new Thickness(0),
                CanUserSortColumns = true,
                CanUserResizeColumns = true,
                AlternationCount = 2,
                Background = new SolidColorBrush(Color.FromRgb(12, 18, 36)),
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                RowBackground = new SolidColorBrush(Color.FromRgb(14, 20, 40)),
                AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(10, 16, 32)),
                HorizontalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                VerticalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64))
            };

            // Status column
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Status",
                Binding = new System.Windows.Data.Binding("StatusIcon"),
                Width = 60,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Sensor Name
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Sensor",
                Binding = new System.Windows.Data.Binding("Name"),
                Width = 180,
                FontWeight = FontWeights.Bold,
                ElementStyle = CreateCellStyle(TextAlignment.Left)
            });

            // Current Value
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Current",
                Binding = new System.Windows.Data.Binding("CurrentValueStr"),
                Width = 100,
                FontWeight = FontWeights.Bold,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Min
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Min",
                Binding = new System.Windows.Data.Binding("MinStr"),
                Width = 90,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Max
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Max",
                Binding = new System.Windows.Data.Binding("MaxStr"),
                Width = 90,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Avg
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Avg",
                Binding = new System.Windows.Data.Binding("AvgStr"),
                Width = 90,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Range
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Range",
                Binding = new System.Windows.Data.Binding("RangeStr"),
                Width = 100,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Data Points
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Samples",
                Binding = new System.Windows.Data.Binding("DataPoints"),
                Width = 80,
                ElementStyle = CreateCellStyle(TextAlignment.Center)
            });

            // Health Bar
            dg.Columns.Add(new DataGridTemplateColumn
            {
                Header = "Health",
                Width = 150,
                CellTemplate = CreateHealthBarTemplate()
            });

            // Populate items
            int idx = 0;
            foreach (var s in _sensorStatuses.Values)
            {
                string statusIcon = s.State switch
                {
                    SensorState.Online => "Online",
                    SensorState.Warning => "Warning",
                    SensorState.Critical => "Critical",
                    SensorState.Offline => "Offline",
                    _ => "Unknown"
                };

                double healthPct = s.Max > s.Min
                    ? Math.Min(100, Math.Max(0, ((s.CurrentValue - s.Min) / (s.Max - s.Min)) * 100))
                    : 0;

                dg.Items.Add(new
                {
                    StatusIcon = statusIcon,
                    Name = s.Name,
                    CurrentValueStr = s.CurrentValue.ToString("F2"),
                    MinStr = s.Min.ToString("F2"),
                    MaxStr = s.Max.ToString("F2"),
                    AvgStr = s.Avg.ToString("F2"),
                    RangeStr = (s.Max - s.Min).ToString("F2"),
                    DataPoints = s.DataPoints,
                    HealthPct = healthPct,
                    StateColor = s.State switch
                    {
                        SensorState.Online => "#34d399",
                        SensorState.Warning => "#e0af68",
                        SensorState.Critical => "#f7768e",
                        SensorState.Offline => "#565f89",
                        _ => "#565f89"
                    }
                });

                idx++;
            }

            // Row style
            dg.RowStyle = new Style(typeof(DataGridRow));
            dg.RowStyle.Setters.Add(new Setter(DataGridRow.BackgroundProperty, new SolidColorBrush(Color.FromRgb(14, 20, 40))));
            var trigger = new Trigger { Property = DataGridRow.AlternationIndexProperty, Value = 1 };
            trigger.Setters.Add(new Setter(DataGridRow.BackgroundProperty, new SolidColorBrush(Color.FromRgb(10, 16, 32))));
            dg.RowStyle.Triggers.Add(trigger);

            // Column header style
            dg.ColumnHeaderStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.BackgroundProperty, new SolidColorBrush(Color.FromRgb(44, 82, 130))));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.ForegroundProperty, new SolidColorBrush(Color.FromRgb(96, 165, 250))));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.FontWeightProperty, FontWeights.Bold));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.FontSizeProperty, 12.0));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.PaddingProperty, new Thickness(10, 0, 10, 0)));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(22, 32, 64))));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.BorderThicknessProperty, new Thickness(0.5)));

            sensorPanel.Children.Add(dg);
        }

        private Style CreateCellStyle(TextAlignment align)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(232, 240, 255))));
            style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, align));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            return style;
        }

        private DataTemplate CreateHealthBarTemplate()
        {
            var template = new DataTemplate();
            var factory = new FrameworkElementFactory(typeof(Border));
            factory.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            factory.SetValue(Border.HeightProperty, 16.0);
            factory.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(30, 96, 165, 250)));
            factory.SetValue(Border.MarginProperty, new Thickness(5, 0, 5, 0));

            var innerBorder = new FrameworkElementFactory(typeof(Border));
            innerBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            innerBorder.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            innerBorder.SetBinding(Border.WidthProperty, new System.Windows.Data.Binding("HealthPct") { Converter = new HealthBarConverter() });
            innerBorder.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("StateColor") { Converter = new ColorToBrushConverter() });

            factory.AppendChild(innerBorder);
            template.VisualTree = factory;
            return template;
        }
    }

    public class HealthBarConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is double pct) return pct * 1.4;
            return 0;
        }
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotImplementedException();
    }

    public class ColorToBrushConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is string hex)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                return new SolidColorBrush(color);
            }
            return new SolidColorBrush(Colors.Gray);
        }
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotImplementedException();
    }
}
