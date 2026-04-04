using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcAnalytics : UserControl
    {
        private DataTable? _currentData;
        private string? _dateTimeColumn;
        private int _activeTab = 0;
        private static readonly string[] _tagColors = new[]
        {
            "#7aa2f7", "#9ece6a", "#e0af68", "#f7768e", "#9d7cd8",
            "#7dcfff", "#ff9e64", "#bb9af7", "#60a5fa", "#34d399"
        };

        public UcAnalytics()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e) { }
        private void UserControl_Unloaded(object sender, RoutedEventArgs e) { }

        private void BtnSPC_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
        private void BtnCorrelation_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
        private void BtnPrediction_Click(object sender, RoutedEventArgs e) => SwitchTab(2);
        private void BtnFormulas_Click(object sender, RoutedEventArgs e) => SwitchTab(3);

        private void SwitchTab(int tab)
        {
            _activeTab = tab;
            var buttons = new[] { BtnSPC, BtnCorrelation, BtnPrediction, BtnFormulas };
            for (int i = 0; i < buttons.Length; i++)
            {
                if (i == tab)
                {
                    buttons[i].Background = new SolidColorBrush(Color.FromRgb(44, 82, 130));
                    buttons[i].Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250));
                }
                else
                {
                    buttons[i].Background = new SolidColorBrush(Color.FromRgb(12, 18, 36));
                    buttons[i].Foreground = new SolidColorBrush(Color.FromRgb(107, 115, 148));
                }
            }

            if (_currentData != null)
                RenderCurrentTab();
        }

        private void BtnAnalyze_Click(object sender, RoutedEventArgs e) => LoadData();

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
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                // Get last 1000 records
                string query = $"SELECT TOP 1000 * FROM {tableName} ORDER BY 1 DESC";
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

                // Find DateTime column
                foreach (DataColumn col in dt.Columns)
                {
                    if (col.DataType == typeof(DateTime))
                    {
                        _dateTimeColumn = col.ColumnName;
                        break;
                    }
                }

                _currentData = dt;
                lblNoData.Visibility = Visibility.Collapsed;
                lblStatus.Text = $"{dt.Rows.Count} records loaded";
                lblLastUpdate.Text = $"Last Update: {DateTime.Now:HH:mm:ss}";
                lblConnectionStatus.Text = "Connected";
                lblTime.Text = DateTime.Now.ToString("HH:mm:ss");

                RenderCurrentTab();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                lblConnectionStatus.Text = "Connection Failed";
                AppLogger.Error("Analytics", ex.Message);
            }
        }

        private void RenderCurrentTab()
        {
            contentPanel.Children.Clear();
            switch (_activeTab)
            {
                case 0: RenderSPCCharts(); break;
                case 1: RenderCorrelationMatrix(); break;
                case 2: RenderPredictions(); break;
                case 3: RenderFormulas(); break;
            }
        }

        // ═══════════════════════════════════════
        //  SPC CONTROL CHARTS
        // ═══════════════════════════════════════
        private void RenderSPCCharts()
        {
            if (_currentData == null) return;

            var numCols = _currentData.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .ToList();

            for (int i = 0; i < numCols.Count; i++)
            {
                string colName = numCols[i].ColumnName;
                var spcResult = SPCService.GenerateControlChart(_currentData, colName, _dateTimeColumn);

                if (spcResult.Points.Count < 3) continue;

                string colorHex = _tagColors[i % _tagColors.Length];
                var color = (Color)ColorConverter.ConvertFromString(colorHex);

                var card = CreateSPCCard(spcResult, color);
                contentPanel.Children.Add(card);
            }
        }

        private Border CreateSPCCard(SPCService.SPCResult spc, Color color)
        {
            var card = new Border
            {
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(14, 22, 42), 0),
                        new GradientStop(Color.FromRgb(10, 16, 30), 1)
                    }, 0),
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 0, 16),
                Padding = new Thickness(15, 10, 15, 10)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(200) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            header.Children.Add(new TextBlock
            {
                Text = "SPC Chart: ",
                Foreground = new SolidColorBrush(Color.FromRgb(138, 176, 224)),
                FontSize = 13, FontWeight = FontWeights.Bold
            });
            header.Children.Add(new TextBlock
            {
                Text = spc.SensorName.ToUpper(),
                Foreground = new SolidColorBrush(color),
                FontSize = 13, FontWeight = FontWeights.Bold
            });
            header.Children.Add(new TextBlock
            {
                Text = spc.IsInControl ? "  [IN CONTROL]" : $"  [{spc.OutOfControlCount} OUT OF CONTROL]",
                Foreground = new SolidColorBrush(spc.IsInControl ? Color.FromRgb(52, 211, 153) : Color.FromRgb(247, 118, 142)),
                FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(10, 2, 0, 0)
            });
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // SPC Canvas
            var canvas = new Canvas { Background = new SolidColorBrush(Color.FromRgb(8, 13, 26)), ClipToBounds = true };
            string capturedName = spc.SensorName;
            Color capturedColor = color;
            canvas.Loaded += (s, e) => DrawSPCChart(canvas, spc, color);
            canvas.SizeChanged += (s, e) => { canvas.Children.Clear(); DrawSPCChart(canvas, spc, color); };
            Grid.SetRow(canvas, 1);
            grid.Children.Add(canvas);

            // Stats footer
            var stats = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            string[] labels = { $"Mean: {spc.Mean:F2}", $"UCL: {spc.UCL:F2}", $"LCL: {spc.LCL:F2}",
                               $"UWL: {spc.UWL:F2}", $"LWL: {spc.LWL:F2}", $"SD: {spc.StandardDeviation:F4}" };
            foreach (var lbl in labels)
            {
                stats.Children.Add(new TextBlock
                {
                    Text = lbl,
                    Foreground = new SolidColorBrush(Color.FromArgb(180, 138, 176, 224)),
                    FontSize = 10, FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 15, 0)
                });
            }
            Grid.SetRow(stats, 2);
            grid.Children.Add(stats);

            card.Child = grid;
            return card;
        }

        private void DrawSPCChart(Canvas canvas, SPCService.SPCResult spc, Color color)
        {
            if (spc.Points.Count == 0) return;

            double w = canvas.ActualWidth > 0 ? canvas.ActualWidth : 800;
            double h = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;

            double padL = 55, padR = 15, padT = 15, padB = 15;
            double plotW = w - padL - padR;
            double plotH = h - padT - padB;
            if (plotW < 50 || plotH < 50) return;

            double minVal = Math.Min(spc.LCL, spc.Points.Min(p => p.Value)) * 0.95;
            double maxVal = Math.Max(spc.UCL, spc.Points.Max(p => p.Value)) * 1.05;
            double range = maxVal - minVal;
            if (range < 0.001) range = 1;

            double MapY(double val) => padT + plotH - ((val - minVal) / range * plotH);
            double MapX(int idx) => padL + (idx / (double)Math.Max(1, spc.Points.Count - 1)) * plotW;
            double UnmapY(double y) => maxVal - ((y - padT) / plotH * range);

            // Grid lines
            double[] yVals = { minVal, spc.LCL, spc.LWL, spc.Mean, spc.UWL, spc.UCL, maxVal };
            string[] yLabels = { minVal.ToString("F1"), "LCL", "LWL", "Mean", "UWL", "UCL", maxVal.ToString("F1") };
            for (int i = 0; i < yVals.Length; i++)
            {
                double y = MapY(yVals[i]);
                var line = new Line
                {
                    X1 = padL, Y1 = y, X2 = padL + plotW, Y2 = y,
                    StrokeThickness = i == 3 ? 1.5 : 0.5,
                    StrokeDashArray = i == 3 ? null : new DoubleCollection { 3, 3 }
                };
                if (i == 0 || i == 6) line.Stroke = new SolidColorBrush(Color.FromArgb(15, 96, 165, 250));
                else if (i == 1 || i == 5) line.Stroke = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                else if (i == 2 || i == 4) line.Stroke = new SolidColorBrush(Color.FromRgb(224, 175, 104));
                else line.Stroke = new SolidColorBrush(Color.FromArgb(40, 96, 165, 250));
                canvas.Children.Add(line);

                var lbl = new TextBlock
                {
                    Text = yLabels[i], FontSize = 8, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromArgb(150, 138, 176, 224))
                };
                Canvas.SetLeft(lbl, 2);
                Canvas.SetTop(lbl, y - 7);
                canvas.Children.Add(lbl);
            }

            // Data line
            var points = new PointCollection();
            for (int i = 0; i < spc.Points.Count; i++)
            {
                points.Add(new Point(MapX(i), MapY(spc.Points[i].Value)));
            }

            if (points.Count > 1)
            {
                var polyline = new Polyline
                {
                    Points = points,
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = 1.5,
                    Fill = new SolidColorBrush(Color.FromArgb(15, color.R, color.G, color.B))
                };
                canvas.Children.Add(polyline);
            }

            // Data points with out-of-control highlighting
            for (int i = 0; i < spc.Points.Count; i++)
            {
                double x = MapX(i), y = MapY(spc.Points[i].Value);
                Color dotColor = spc.Points[i].IsOutOfControl
                    ? Color.FromRgb(247, 118, 142)
                    : spc.Points[i].IsWarning
                        ? Color.FromRgb(224, 175, 104)
                        : color;

                var dot = new Ellipse
                {
                    Width = spc.Points[i].IsOutOfControl ? 8 : 5,
                    Height = spc.Points[i].IsOutOfControl ? 8 : 5,
                    Fill = new SolidColorBrush(dotColor),
                    ToolTip = $"Value: {spc.Points[i].Value:F2}\n{spc.Points[i].Reason}"
                };
                Canvas.SetLeft(dot, x - 2.5);
                Canvas.SetTop(dot, y - 2.5);
                canvas.Children.Add(dot);
            }

            // ═══ RULER (Horizontal draggable line — Value) ═══
            double rulerY = MapY(spc.Mean);
            var rulerColor = Color.FromRgb(255, 200, 50);

            var rulerLine = new Line
            {
                X1 = padL, Y1 = rulerY, X2 = padL + plotW, Y2 = rulerY,
                Stroke = new SolidColorBrush(rulerColor),
                StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 6, 3 },
                Cursor = System.Windows.Input.Cursors.SizeNS
            };

            var rulerLabel = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(220, 40, 35, 10)),
                BorderBrush = new SolidColorBrush(rulerColor),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1),
                Cursor = System.Windows.Input.Cursors.SizeNS
            };
            double rulerValue = UnmapY(rulerY);
            var rulerText = new TextBlock
            {
                Text = $"{rulerValue:F2}",
                Foreground = new SolidColorBrush(rulerColor),
                FontSize = 9,
                FontWeight = FontWeights.Bold
            };
            rulerLabel.Child = rulerText;
            Canvas.SetLeft(rulerLabel, w - padR - 52);
            Canvas.SetTop(rulerLabel, rulerY - 10);

            var rulerHandle = new Ellipse
            {
                Width = 10, Height = 10,
                Fill = new SolidColorBrush(rulerColor),
                Stroke = new SolidColorBrush(Colors.White),
                StrokeThickness = 1.5,
                Cursor = System.Windows.Input.Cursors.SizeNS
            };
            Canvas.SetLeft(rulerHandle, padL + plotW - 5);
            Canvas.SetTop(rulerHandle, rulerY - 5);

            canvas.Children.Add(rulerLine);
            canvas.Children.Add(rulerLabel);
            canvas.Children.Add(rulerHandle);

            // ═══ RULER (Vertical draggable line — Data Point Index) ═══
            double rulerX = padL + plotW / 2;
            var vRulerColor = Color.FromRgb(100, 220, 255);

            var vRulerLine = new Line
            {
                X1 = rulerX, Y1 = padT, X2 = rulerX, Y2 = padT + plotH,
                Stroke = new SolidColorBrush(vRulerColor),
                StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 6, 3 },
                Cursor = System.Windows.Input.Cursors.SizeWE
            };

            int GetNearestPointIdx(double x)
            {
                int bestIdx = 0;
                double bestDist = double.MaxValue;
                for (int i = 0; i < spc.Points.Count; i++)
                {
                    double px = MapX(i);
                    double d = Math.Abs(px - x);
                    if (d < bestDist) { bestDist = d; bestIdx = i; }
                }
                return bestIdx;
            }

            int initIdx = GetNearestPointIdx(rulerX);
            double initIdxVal = spc.Points[initIdx].Value;
            var vRulerLabel = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(220, 10, 30, 50)),
                BorderBrush = new SolidColorBrush(vRulerColor),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1),
                Cursor = System.Windows.Input.Cursors.SizeWE
            };
            var vRulerText = new TextBlock
            {
                Text = $"#{initIdx + 1} = {initIdxVal:F2}",
                Foreground = new SolidColorBrush(vRulerColor),
                FontSize = 9,
                FontWeight = FontWeights.Bold
            };
            vRulerLabel.Child = vRulerText;
            Canvas.SetLeft(vRulerLabel, rulerX - 30);
            Canvas.SetTop(vRulerLabel, padT + plotH + 1);

            var vRulerHandle = new Ellipse
            {
                Width = 10, Height = 10,
                Fill = new SolidColorBrush(vRulerColor),
                Stroke = new SolidColorBrush(Colors.White),
                StrokeThickness = 1.5,
                Cursor = System.Windows.Input.Cursors.SizeWE
            };
            Canvas.SetLeft(vRulerHandle, rulerX - 5);
            Canvas.SetTop(vRulerHandle, padT + plotH - 5);

            canvas.Children.Add(vRulerLine);
            canvas.Children.Add(vRulerLabel);
            canvas.Children.Add(vRulerHandle);

            // ═══ Horizontal Ruler Drag ═══
            bool hDragging = false;

            rulerHandle.MouseLeftButtonDown += (s, e) => { hDragging = true; rulerHandle.CaptureMouse(); UpdateHRuler(e.GetPosition(canvas).Y); e.Handled = true; };
            canvas.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    var pos = e.GetPosition(canvas);
                    if (pos.X >= padL && pos.X <= padL + plotW && pos.Y >= padT && pos.Y <= padT + plotH)
                    { hDragging = true; rulerHandle.CaptureMouse(); UpdateHRuler(pos.Y); e.Handled = true; }
                }
            };

            void UpdateHRuler(double mouseY)
            {
                double clamped = Math.Max(padT, Math.Min(padT + plotH, mouseY));
                rulerLine.Y1 = clamped; rulerLine.Y2 = clamped;
                Canvas.SetTop(rulerLabel, clamped - 10);
                Canvas.SetTop(rulerHandle, clamped - 5);
                double val = UnmapY(clamped);
                rulerText.Text = $"{val:F2}";
            }

            // ═══ Vertical Ruler Drag ═══
            bool vDragging = false;

            vRulerHandle.MouseLeftButtonDown += (s, e) => { vDragging = true; vRulerHandle.CaptureMouse(); UpdateVRuler(e.GetPosition(canvas).X); e.Handled = true; };

            void UpdateVRuler(double mouseX)
            {
                double clamped = Math.Max(padL, Math.Min(padL + plotW, mouseX));
                vRulerLine.X1 = clamped; vRulerLine.X2 = clamped;
                Canvas.SetLeft(vRulerLabel, clamped - 30);
                Canvas.SetLeft(vRulerHandle, clamped - 5);
                int idx = GetNearestPointIdx(clamped);
                double vVal = spc.Points[idx].Value;
                vRulerText.Text = $"#{idx + 1} = {vVal:F2}";
            }

            // ═══ Combined Mouse Handlers ═══
            canvas.MouseMove += (s, e) =>
            {
                var pos = e.GetPosition(canvas);
                if (hDragging) { UpdateHRuler(pos.Y); e.Handled = true; }
                if (vDragging) { UpdateVRuler(pos.X); e.Handled = true; }
            };

            canvas.MouseLeftButtonUp += (s, e) =>
            {
                if (hDragging) { hDragging = false; rulerHandle.ReleaseMouseCapture(); e.Handled = true; }
                if (vDragging) { vDragging = false; vRulerHandle.ReleaseMouseCapture(); e.Handled = true; }
            };
        }

        // ═══════════════════════════════════════
        //  CORRELATION MATRIX
        // ═══════════════════════════════════════
        private void RenderCorrelationMatrix()
        {
            if (_currentData == null) return;

            var result = CorrelationService.CalculateCorrelationMatrix(_currentData);
            if (result.ColumnNames.Length < 2)
            {
                contentPanel.Children.Add(new TextBlock
                {
                    Text = "Need at least 2 numeric columns for correlation analysis",
                    Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                    FontSize = 14, Margin = new Thickness(20)
                });
                return;
            }

            // Title
            contentPanel.Children.Add(new TextBlock
            {
                Text = "Correlation Matrix (Pearson)",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 15)
            });

            // Matrix DataGrid
            var dg = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                FontSize = 10,
                ColumnHeaderHeight = 30,
                RowHeight = 28,
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Color.FromRgb(12, 18, 36)),
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                RowBackground = new SolidColorBrush(Color.FromRgb(14, 20, 40)),
                HorizontalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                VerticalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            // Add columns
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = "Sensor",
                Binding = new System.Windows.Data.Binding("Sensor"),
                Width = 120,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250))
            });

            int n = result.ColumnNames.Length;
            for (int j = 0; j < n; j++)
            {
                int capturedJ = j;
                dg.Columns.Add(new DataGridTextColumn
                {
                    Header = result.ColumnNames[j],
                    Binding = new System.Windows.Data.Binding($"Col{capturedJ}"),
                    Width = 80,
                    FontWeight = FontWeights.Bold
                });
            }

            // Add rows
            for (int i = 0; i < n; i++)
            {
                var rowData = new System.Dynamic.ExpandoObject() as IDictionary<string, object>;
                rowData["Sensor"] = result.ColumnNames[i];
                for (int j = 0; j < n; j++)
                {
                    double corr = result.Matrix[i, j];
                    rowData[$"Col{j}"] = corr.ToString("F3");
                }
                dg.Items.Add(rowData);
            }

            contentPanel.Children.Add(dg);

            // Strong correlations
            if (result.StrongPairs.Count > 0)
            {
                contentPanel.Children.Add(new TextBlock
                {
                    Text = "\nStrong Correlations (|r| > 0.7)",
                    Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                    FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 15, 0, 10)
                });

                foreach (var pair in result.StrongPairs.Values)
                {
                    var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"{pair.Column1} <-> {pair.Column2}: ",
                        Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                        FontSize = 12, FontWeight = FontWeights.Bold
                    });
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"{pair.Correlation:F3} ({pair.Strength} {pair.Direction})",
                        Foreground = new SolidColorBrush(pair.Direction == "Positive"
                            ? Color.FromRgb(52, 211, 153) : Color.FromRgb(247, 118, 142)),
                        FontSize = 12, FontWeight = FontWeights.Bold
                    });
                    contentPanel.Children.Add(panel);
                }
            }
        }

        // ═══════════════════════════════════════
        //  PREDICTIVE ANALYTICS
        // ═══════════════════════════════════════
        private void RenderPredictions()
        {
            if (_currentData == null) return;

            var numCols = _currentData.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .ToList();

            contentPanel.Children.Add(new TextBlock
            {
                Text = "Predictive Analytics (Linear Regression + Moving Average)",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 15)
            });

            foreach (DataColumn col in numCols)
            {
                var prediction = PredictiveAnalyticsService.Predict(_currentData, col.ColumnName);
                if (string.IsNullOrEmpty(prediction.PredictionSummary)) continue;

                string colorHex = _tagColors[numCols.IndexOf(col) % _tagColors.Length];
                var color = (Color)ColorConverter.ConvertFromString(colorHex);

                var card = new Border
                {
                    Background = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(Color.FromRgb(14, 22, 42), 0),
                            new GradientStop(Color.FromRgb(10, 16, 30), 1)
                        }, 0),
                    CornerRadius = new CornerRadius(10),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 0, 10),
                    Padding = new Thickness(15, 10, 15, 10)
                };

                var stack = new StackPanel();

                // Sensor name
                stack.Children.Add(new TextBlock
                {
                    Text = col.ColumnName.ToUpper(),
                    Foreground = new SolidColorBrush(color),
                    FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5)
                });

                // Stats
                var statsGrid = new Grid();
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition());
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition());
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition());
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition());

                string[] statLabels = { "Trend", "Predicted", "Confidence", "R²" };
                string[] statValues = {
                    prediction.TrendDirection,
                    prediction.PredictedValue.ToString("F2"),
                    $"{prediction.Confidence}%",
                    prediction.RSquared.ToString("F3")
                };

                for (int i = 0; i < 4; i++)
                {
                    var panel = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
                    panel.Children.Add(new TextBlock
                    {
                        Text = statLabels[i],
                        Foreground = new SolidColorBrush(Color.FromArgb(130, 138, 176, 224)),
                        FontSize = 9, FontWeight = FontWeights.SemiBold
                    });
                    var valTb = new TextBlock
                    {
                        Text = statValues[i],
                        FontSize = 14, FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255))
                    };
                    if (i == 0)
                        valTb.Foreground = new SolidColorBrush(
                            prediction.TrendDirection == "Increasing" ? Color.FromRgb(52, 211, 153) :
                            prediction.TrendDirection == "Decreasing" ? Color.FromRgb(247, 118, 142) :
                            Color.FromRgb(224, 175, 104));
                    panel.Children.Add(valTb);
                    Grid.SetColumn(panel, i);
                    statsGrid.Children.Add(panel);
                }
                stack.Children.Add(statsGrid);

                // Summary
                stack.Children.Add(new TextBlock
                {
                    Text = prediction.PredictionSummary,
                    Foreground = new SolidColorBrush(Color.FromArgb(150, 138, 176, 224)),
                    FontSize = 10, Margin = new Thickness(0, 5, 0, 0)
                });

                card.Child = stack;
                contentPanel.Children.Add(card);
            }
        }

        // ═══════════════════════════════════════
        //  CUSTOM FORMULAS
        // ═══════════════════════════════════════
        private void RenderFormulas()
        {
            contentPanel.Children.Add(new TextBlock
            {
                Text = "Custom Formula Columns",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10)
            });

            contentPanel.Children.Add(new TextBlock
            {
                Text = "Use [ColumnName] syntax. Supported: +, -, *, /, ABS(), SQRT(), ROUND()",
                Foreground = new SolidColorBrush(Color.FromArgb(150, 138, 176, 224)),
                FontSize = 11, Margin = new Thickness(0, 0, 0, 15)
            });

            // Formula input
            var inputPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };

            var nameBox = new TextBox
            {
                Width = 150, Height = 30, FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                Background = new SolidColorBrush(Color.FromRgb(14, 20, 40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            nameBox.SetValue(System.Windows.Controls.Primitives.TextBoxBase.IsInactiveSelectionHighlightEnabledProperty, false);

            var namePlaceholder = new TextBlock
            {
                Text = "Formula Name", Foreground = new SolidColorBrush(Color.FromArgb(100, 138, 176, 224)),
                FontSize = 11, IsHitTestVisible = false, Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var nameGrid = new Grid();
            nameGrid.Children.Add(nameBox);
            nameGrid.Children.Add(namePlaceholder);
            nameBox.TextChanged += (s, e) => namePlaceholder.Visibility = string.IsNullOrEmpty(nameBox.Text) ? Visibility.Visible : Visibility.Collapsed;

            var formulaBox = new TextBox
            {
                Width = 400, Height = 30, FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                Background = new SolidColorBrush(Color.FromRgb(14, 20, 40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            var addBtn = new Button
            {
                Content = "Add Formula", Height = 30, Padding = new Thickness(15, 0, 15, 0),
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(96, 165, 250), 0),
                        new GradientStop(Color.FromRgb(137, 116, 247), 1)
                    }, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                BorderThickness = new Thickness(0), FontWeight = FontWeights.Bold,
                FontSize = 12, Cursor = System.Windows.Input.Cursors.Hand
            };
            addBtn.Click += (s, e) =>
            {
                if (_currentData == null || string.IsNullOrWhiteSpace(nameBox.Text) || string.IsNullOrWhiteSpace(formulaBox.Text))
                    return;

                var validation = CustomFormulaService.ValidateFormula(formulaBox.Text, _currentData);
                if (!validation.IsValid)
                {
                    MessageBox.Show(validation.ErrorMessage, "Invalid Formula", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var formula = new CustomFormulaService.FormulaDefinition
                {
                    Name = nameBox.Text,
                    Formula = formulaBox.Text
                };

                _currentData = CustomFormulaService.AddFormulaColumn(_currentData, formula);
                nameBox.Text = "";
                formulaBox.Text = "";

                // Show result
                RenderFormulaResult(formula);
            };

            inputPanel.Children.Add(nameGrid);
            inputPanel.Children.Add(formulaBox);
            inputPanel.Children.Add(addBtn);
            contentPanel.Children.Add(inputPanel);

            // Common formulas
            contentPanel.Children.Add(new TextBlock
            {
                Text = "Common Formula Templates:",
                Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 15, 0, 8)
            });

            foreach (var formula in CustomFormulaService.GetCommonFormulas())
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock
                {
                    Text = $"{formula.Name}: ",
                    Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                    FontSize = 11, FontWeight = FontWeights.Bold
                });
                row.Children.Add(new TextBlock
                {
                    Text = formula.Formula,
                    Foreground = new SolidColorBrush(Color.FromArgb(180, 232, 240, 255)),
                    FontSize = 11, FontFamily = new FontFamily("Consolas")
                });
                row.Children.Add(new TextBlock
                {
                    Text = $"  ({formula.Description})",
                    Foreground = new SolidColorBrush(Color.FromArgb(100, 138, 176, 224)),
                    FontSize = 10
                });
                contentPanel.Children.Add(row);
            }
        }

        private void RenderFormulaResult(CustomFormulaService.FormulaDefinition formula)
        {
            if (_currentData == null || !_currentData.Columns.Contains(formula.Name)) return;

            var values = _currentData.Rows.Cast<DataRow>()
                .Where(r => r[formula.Name] != DBNull.Value)
                .Select(r => Convert.ToDouble(r[formula.Name]))
                .ToList();

            if (values.Count == 0) return;

            var resultCard = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(20, 96, 165, 250)),
                CornerRadius = new CornerRadius(8),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 96, 165, 250)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(12, 8, 12, 8)
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = $"Formula '{formula.Name}' added successfully!",
                Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5)
            });

            var stats = new StackPanel { Orientation = Orientation.Horizontal };
            string[] labels = { $"Min: {values.Min():F2}", $"Max: {values.Max():F2}",
                               $"Avg: {values.Average():F2}", $"Count: {values.Count}" };
            foreach (var lbl in labels)
            {
                stats.Children.Add(new TextBlock
                {
                    Text = lbl,
                    Foreground = new SolidColorBrush(Color.FromArgb(180, 138, 176, 224)),
                    FontSize = 11, FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 15, 0)
                });
            }
            stack.Children.Add(stats);

            resultCard.Child = stack;
            contentPanel.Children.Add(resultCard);
        }
    }
}
