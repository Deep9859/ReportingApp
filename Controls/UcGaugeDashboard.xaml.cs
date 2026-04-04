using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcGaugeDashboard : UserControl
    {
        private DispatcherTimer? _refreshTimer;
        private DataTable? _currentData;
        private string[] _sensorNames = Array.Empty<string>();
        private readonly Dictionary<string, double> _sensorMax = new();
        private int _columns = 2;

        private static readonly string[] _tagColors = new[]
        {
            "#7aa2f7", "#9ece6a", "#e0af68", "#f7768e", "#9d7cd8",
            "#7dcfff", "#ff9e64", "#bb9af7", "#60a5fa", "#34d399",
            "#f7768e", "#e0af68", "#9ece6a", "#7aa2f7", "#9d7cd8"
        };

        public UcGaugeDashboard()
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

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadData();

        private void CmbLayout_Changed(object sender, SelectionChangedEventArgs e)
        {
            _columns = cmbLayout.SelectedIndex + 2;
            if (_currentData != null && _currentData.Rows.Count > 0)
                RenderGauges();
        }

        private void StartAutoRefresh()
        {
            StopAutoRefresh();
            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Tick += (s, e) => LoadData();
            UpdateRefreshInterval();
            _refreshTimer.Start();
            LoadData();
        }

        private void StopAutoRefresh() => _refreshTimer?.Stop();

        private void UpdateRefreshInterval()
        {
            if (_refreshTimer == null) return;
            int[] intervals = { 5, 10, 30, 60, 300 };
            int idx = Math.Min(cmbRefreshInterval.SelectedIndex, intervals.Length - 1);
            _refreshTimer.Interval = TimeSpan.FromSeconds(intervals[Math.Max(0, idx)]);
        }

        private void LoadData()
        {
            try
            {
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    lblStatus.Text = "SQL settings incomplete";
                    lblNoData.Visibility = Visibility.Visible;
                    gaugePanel.Children.Clear();
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                string query = $"SELECT TOP 1 * FROM {tableName} ORDER BY 1 DESC";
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
                _sensorNames = GetNumericColumns(dt);

                if (_sensorNames.Length == 0)
                {
                    lblStatus.Text = "No numeric columns";
                    lblNoData.Visibility = Visibility.Visible;
                    return;
                }

                lblNoData.Visibility = Visibility.Collapsed;
                lblStatus.Text = $"{_sensorNames.Length} sensors";
                lblLastUpdate.Text = $"Last Update: {DateTime.Now:HH:mm:ss}";
                lblConnectionStatus.Text = "Connected";
                lblTime.Text = DateTime.Now.ToString("HH:mm:ss");

                RenderGauges();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                lblConnectionStatus.Text = "Connection Failed";
                AppLogger.Error("GaugeDashboard", ex.Message);
            }
        }

        private void RenderGauges()
        {
            gaugePanel.Children.Clear();
            if (_currentData == null || _currentData.Rows.Count == 0) return;

            DataRow row = _currentData.Rows[0];

            for (int i = 0; i < _sensorNames.Length; i++)
            {
                string name = _sensorNames[i];
                double value = row[name] == DBNull.Value ? 0 : Convert.ToDouble(row[name]);
                double max = _sensorMax.ContainsKey(name) ? _sensorMax[name] : 100;
                string colorHex = _tagColors[i % _tagColors.Length];
                var color = (Color)ColorConverter.ConvertFromString(colorHex);

                var gaugeCard = CreateGaugeCard(name, value, max, color);
                gaugePanel.Children.Add(gaugeCard);
            }
        }

        private Border CreateGaugeCard(string sensorName, double value, double max, Color color)
        {
            double cardWidth = 260;
            double cardHeight = 220;
            double percent = max > 0 ? Math.Min(value / max * 100, 100) : 0;

            // Card border
            var card = new Border
            {
                Width = cardWidth,
                Height = cardHeight,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(14, 22, 42), 0),
                        new GradientStop(Color.FromRgb(10, 16, 30), 1)
                    }, 0),
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = color,
                    BlurRadius = 16,
                    ShadowDepth = 0,
                    Opacity = 0.15
                }
            };

            var canvas = new Canvas { Width = cardWidth, Height = cardHeight };

            // Sensor name
            var nameTb = new TextBlock
            {
                Text = sensorName.ToUpper(),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(color),
                TextAlignment = TextAlignment.Center,
                Width = cardWidth
            };
            Canvas.SetLeft(nameTb, 0);
            Canvas.SetTop(nameTb, 12);
            canvas.Children.Add(nameTb);

            // Gauge arc parameters
            double cx = cardWidth / 2;
            double cy = cardHeight * 0.58;
            double outerR = 70;
            double innerR = 55;

            // Background arc
            DrawArc(canvas, cx, cy, outerR, innerR, 0, 100,
                Color.FromArgb(25, 255, 255, 255), 135, 270);

            // Value arc
            if (percent > 0)
            {
                DrawArc(canvas, cx, cy, outerR, innerR, 0, percent,
                    color, 135, 270);
            }

            // Glow effect on gauge
            var glowEllipse = new Ellipse
            {
                Width = innerR * 2 - 10,
                Height = innerR * 2 - 10,
                Fill = new SolidColorBrush(color) { Opacity = 0.04 }
            };
            Canvas.SetLeft(glowEllipse, cx - innerR + 5);
            Canvas.SetTop(glowEllipse, cy - innerR + 5);
            canvas.Children.Add(glowEllipse);

            // Center value text
            var valueTb = new TextBlock
            {
                Text = value.ToString("F1"),
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                TextAlignment = TextAlignment.Center,
                Width = innerR * 1.4
            };
            Canvas.SetLeft(valueTb, cx - innerR * 0.7);
            Canvas.SetTop(valueTb, cy - 16);
            canvas.Children.Add(valueTb);

            // Max label
            var maxTb = new TextBlock
            {
                Text = $"/ {max:F0}",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromArgb(130, 138, 176, 224)),
                TextAlignment = TextAlignment.Center,
                Width = innerR * 1.4
            };
            Canvas.SetLeft(maxTb, cx - innerR * 0.7);
            Canvas.SetTop(maxTb, cy + 10);
            canvas.Children.Add(maxTb);

            // Min label (left side of arc)
            var minTb = new TextBlock
            {
                Text = "0",
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(100, 138, 176, 224))
            };
            double minAngle = 135 * Math.PI / 180;
            Canvas.SetLeft(minTb, cx + (outerR + 8) * Math.Cos(minAngle) - 5);
            Canvas.SetTop(minTb, cy + (outerR + 8) * Math.Sin(minAngle) - 7);
            canvas.Children.Add(minTb);

            // Max label (right side of arc)
            var maxLbl = new TextBlock
            {
                Text = max.ToString("F0"),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(100, 138, 176, 224))
            };
            double maxAngle = (135 + 270) * Math.PI / 180;
            Canvas.SetLeft(maxLbl, cx + (outerR + 8) * Math.Cos(maxAngle) - 8);
            Canvas.SetTop(maxLbl, cy + (outerR + 8) * Math.Sin(maxAngle) - 7);
            canvas.Children.Add(maxLbl);

            // Percentage label
            var pctTb = new TextBlock
            {
                Text = $"{percent:F0}%",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(160, color.R, color.G, color.B)),
                TextAlignment = TextAlignment.Center,
                Width = cardWidth
            };
            Canvas.SetLeft(pctTb, 0);
            Canvas.SetTop(pctTb, cardHeight - 30);
            canvas.Children.Add(pctTb);

            card.Child = canvas;
            return card;
        }

        private void DrawArc(Canvas canvas, double cx, double cy, double outerR, double innerR,
            double fromPercent, double toPercent, Color color, double startAngleDeg, double sweepDeg)
        {
            double angleFrom = startAngleDeg + (fromPercent / 100.0) * sweepDeg;
            double angleTo = startAngleDeg + (toPercent / 100.0) * sweepDeg;

            if (angleTo <= angleFrom) return;

            double radFrom = angleFrom * Math.PI / 180.0;
            double radTo = angleTo * Math.PI / 180.0;

            Point p1 = new(cx + outerR * Math.Cos(radFrom), cy + outerR * Math.Sin(radFrom));
            Point p2 = new(cx + outerR * Math.Cos(radTo), cy + outerR * Math.Sin(radTo));
            Point p3 = new(cx + innerR * Math.Cos(radTo), cy + innerR * Math.Sin(radTo));
            Point p4 = new(cx + innerR * Math.Cos(radFrom), cy + innerR * Math.Sin(radFrom));

            bool largeArc = (angleTo - angleFrom) > 180;

            var fig = new PathFigure { StartPoint = p1, IsClosed = true };
            fig.Segments.Add(new ArcSegment(p2, new Size(outerR, outerR), 0, largeArc, SweepDirection.Clockwise, true));
            fig.Segments.Add(new LineSegment(p3, true));
            fig.Segments.Add(new ArcSegment(p4, new Size(innerR, innerR), 0, largeArc, SweepDirection.Counterclockwise, true));

            var geo = new PathGeometry();
            geo.Figures.Add(fig);

            var path = new Path
            {
                Data = geo,
                Fill = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(color, 0),
                        new GradientStop(Color.FromArgb(180, color.R, color.G, color.B), 1)
                    }, new Point(0, 0), new Point(1, 1)),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = color,
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.3
                }
            };
            canvas.Children.Add(path);
        }

        private string[] GetNumericColumns(DataTable dt)
        {
            return dt.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .Select(c => c.ColumnName)
                .ToArray();
        }
    }
}
