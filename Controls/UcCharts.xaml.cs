using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcCharts : UserControl
    {
        private DataTable? _hourlyData;
        private string[] _sensorNames = Array.Empty<string>();
        private readonly Dictionary<string, double> _targets = new();
        private readonly Dictionary<string, Canvas> _sensorCanvases = new();

        private static readonly string[] _tagColors = new[]
        {
            "#7aa2f7", "#9ece6a", "#e0af68", "#f7768e", "#9d7cd8",
            "#7dcfff", "#ff9e64", "#bb9af7", "#60a5fa", "#34d399",
        };

        private static readonly string[] _allHours = new[]
        {
            "00:00","01:00","02:00","03:00","04:00","05:00",
            "06:00","07:00","08:00","09:00","10:00","11:00",
            "12:00","13:00","14:00","15:00","16:00","17:00",
            "18:00","19:00","20:00","21:00","22:00","23:00"
        };

        // Dark theme colors
        private static readonly Color Cbg = Color.FromRgb(11, 17, 32);
        private static readonly Color Cpanel = Color.FromRgb(14, 22, 40);
        private static readonly Color Cborder = Color.FromRgb(26, 37, 64);
        private static readonly Color Ctext = Color.FromRgb(232, 240, 255);
        private static readonly Color Cmuted = Color.FromRgb(86, 95, 137);
        private static readonly Color Cgrid = Color.FromArgb(20, 96, 165, 250);

        public UcCharts()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            dpDate.SelectedDate = DateTime.Today;
            lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");
            GenerateHourlyChart();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e) { }

        private void BtnGenerate_Click(object sender, RoutedEventArgs e) => GenerateHourlyChart();

        private void BtnToday_Click(object sender, RoutedEventArgs e)
        {
            dpDate.SelectedDate = DateTime.Today;
            GenerateHourlyChart();
        }

        private void CmbChartType_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_hourlyData != null && _hourlyData.Rows.Count > 0)
                RenderAllCharts();
        }

        private void GenerateHourlyChart()
        {
            try
            {
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    lblStatus.Text = "SQL settings incomplete";
                    lblNoData.Text = "Configure SQL connection first";
                    lblNoData.Visibility = Visibility.Visible;
                    scrollCharts.Visibility = Visibility.Collapsed;
                    return;
                }

                DateTime selectedDate = dpDate.SelectedDate ?? DateTime.Today;

                using SqlConnection conn = new(cs);
                conn.Open();

                string query = $"SELECT * FROM {tableName} ORDER BY 1 ASC";
                DataTable rawData = new();
                using (SqlCommand cmd = new(query, conn))
                using (SqlDataAdapter da = new(cmd))
                    da.Fill(rawData);

                if (rawData.Rows.Count == 0)
                {
                    lblStatus.Text = "No data found";
                    lblNoData.Text = "No data available";
                    lblNoData.Visibility = Visibility.Visible;
                    scrollCharts.Visibility = Visibility.Collapsed;
                    return;
                }

                _hourlyData = AggregateByHour(rawData, selectedDate);
                _sensorNames = GetNumericColumns();

                if (_hourlyData.Rows.Count == 0)
                {
                    lblStatus.Text = $"No data for {selectedDate:dd-MM-yyyy}";
                    lblNoData.Text = $"No data for {selectedDate:dd-MM-yyyy}";
                    lblNoData.Visibility = Visibility.Visible;
                    scrollCharts.Visibility = Visibility.Collapsed;
                    return;
                }

                lblNoData.Visibility = Visibility.Collapsed;
                scrollCharts.Visibility = Visibility.Visible;
                lblStatus.Text = $"{selectedDate:dd MMM yyyy}  •  {_sensorNames.Length} sensors";
                lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");

                RenderAllCharts();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                lblNoData.Text = "Failed to load data";
                lblNoData.Visibility = Visibility.Visible;
                scrollCharts.Visibility = Visibility.Collapsed;
                AppLogger.Error("Charts", ex.Message);
            }
        }

        private DataTable AggregateByHour(DataTable raw, DateTime selectedDate)
        {
            DataTable result = new();
            result.Columns.Add("Hour", typeof(string));

            string? dtCol = null;
            foreach (DataColumn col in raw.Columns)
                if (col.DataType == typeof(DateTime)) { dtCol = col.ColumnName; break; }

            var numCols = new List<string>();
            foreach (DataColumn col in raw.Columns)
            {
                if (col.ColumnName == dtCol) continue;
                bool isNum = col.DataType == typeof(decimal) || col.DataType == typeof(double) ||
                             col.DataType == typeof(float) || col.DataType == typeof(int) ||
                             col.DataType == typeof(long) || col.DataType == typeof(short);
                if (isNum) numCols.Add(col.ColumnName);
            }

            foreach (string nc in numCols)
                result.Columns.Add(nc, typeof(double));

            if (dtCol == null || numCols.Count == 0) return result;

            DateTime dayStart = selectedDate.Date;
            DateTime dayEnd = dayStart.AddDays(1);

            // Build lookup: hour -> rows
            var groups = new Dictionary<string, List<DataRow>>();
            foreach (DataRow row in raw.Rows)
            {
                if (row[dtCol] == DBNull.Value) continue;
                DateTime dt = Convert.ToDateTime(row[dtCol]);
                if (dt < dayStart || dt >= dayEnd) continue;
                string hourKey = dt.ToString("HH:00");
                if (!groups.ContainsKey(hourKey))
                    groups[hourKey] = new List<DataRow>();
                groups[hourKey].Add(row);
            }

            // Always produce 24 rows (00:00..23:00)
            foreach (string hour in _allHours)
            {
                DataRow newRow = result.NewRow();
                newRow["Hour"] = hour;

                if (groups.ContainsKey(hour))
                {
                    foreach (string nc in numCols)
                    {
                        double sum = 0; int count = 0;
                        foreach (DataRow r in groups[hour])
                        {
                            if (r[nc] == DBNull.Value) continue;
                            sum += Convert.ToDouble(r[nc]); count++;
                        }
                        newRow[nc] = count > 0 ? Math.Round(sum / count, 2) : 0;
                    }
                }
                else
                {
                    foreach (string nc in numCols)
                        newRow[nc] = 0;
                }

                result.Rows.Add(newRow);
            }

            return result;
        }

        private void RenderAllCharts()
        {
            chartsPanel.Children.Clear();
            _sensorCanvases.Clear();
            if (_hourlyData == null || _hourlyData.Rows.Count == 0) return;

            DateTime selectedDate = dpDate.SelectedDate ?? DateTime.Today;
            int chartType = cmbChartType.SelectedIndex;

            for (int si = 0; si < _sensorNames.Length; si++)
            {
                string sn = _sensorNames[si];
                string colorHex = _tagColors[si % _tagColors.Length];
                var color = (Color)ColorConverter.ConvertFromString(colorHex);
                int capturedSi = si;

                // ─── Outer card ───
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
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = color,
                        BlurRadius = 18,
                        ShadowDepth = 0,
                        Opacity = 0.12
                    }
                };

                var grid = new Grid();
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(240) });

                // ─── Header ───
                var hdr = new Border
                {
                    Background = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(Color.FromRgb(8, 14, 28), 0),
                            new GradientStop(Color.FromRgb(12, 20, 38), 1)
                        }, 0),
                    CornerRadius = new CornerRadius(12, 12, 0, 0),
                    Padding = new Thickness(18, 10, 18, 10)
                };

                var hdrGrid = new Grid();
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // Glow dot
                var dot = new Border
                {
                    Width = 10, Height = 10,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(color),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = color, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.6
                    }
                };
                Grid.SetColumn(dot, 0);
                hdrGrid.Children.Add(dot);

                // Sensor name
                var nameTb = new TextBlock
                {
                    Text = sn.ToUpper(),
                    Foreground = new SolidColorBrush(color),
                    FontSize = 13, FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontFamily = new FontFamily("Segoe UI")
                };
                Grid.SetColumn(nameTb, 1);
                hdrGrid.Children.Add(nameTb);

                // Date info
                var dateTb = new TextBlock
                {
                    Text = $"  {selectedDate:dd MMM yyyy}",
                    Foreground = new SolidColorBrush(Cmuted),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(dateTb, 2);
                hdrGrid.Children.Add(dateTb);

                // Target label
                var tLabel = new TextBlock
                {
                    Text = "Y-Max:",
                    Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                    FontSize = 11, FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                Grid.SetColumn(tLabel, 3);
                hdrGrid.Children.Add(tLabel);

                // Target input
                var tBox = new TextBox
                {
                    Width = 65, Height = 26, FontSize = 11, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Ctext),
                    Background = new SolidColorBrush(Color.FromRgb(8, 14, 28)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                    BorderThickness = new Thickness(1),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                if (_targets.ContainsKey(sn))
                    tBox.Text = _targets[sn].ToString("F0");
                Grid.SetColumn(tBox, 4);
                hdrGrid.Children.Add(tBox);

                // Set button
                var sBtn = new Button
                {
                    Content = "Set",
                    Width = 42, Height = 26, FontSize = 10, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Ctext),
                    Background = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(Color.FromRgb(224, 175, 104), 0),
                            new GradientStop(Color.FromRgb(200, 150, 80), 1)
                        }, 0),
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Tag = sn
                };
                sBtn.Click += (s, e) =>
                {
                    string tag = (string)((Button)s).Tag;
                    if (double.TryParse(tBox.Text, out double val) && val > 0)
                    {
                        _targets[tag] = val;
                        if (_sensorCanvases.ContainsKey(tag))
                        {
                            var c = _sensorCanvases[tag];
                            c.Children.Clear();
                            if (chartType == 0)
                                DrawBarChart(c, tag, color);
                            else
                                DrawPieChart(c, tag, color);
                        }
                    }
                };
                Grid.SetColumn(sBtn, 5);
                hdrGrid.Children.Add(sBtn);

                hdr.Child = hdrGrid;
                Grid.SetRow(hdr, 0);
                grid.Children.Add(hdr);

                // ─── Chart canvas ───
                var canvas = new Canvas
                {
                    Background = new SolidColorBrush(Color.FromRgb(8, 13, 26)),
                    ClipToBounds = true
                };
                string capturedName = sn;
                Color capturedColor = color;
                canvas.Loaded += (s, e) =>
                {
                    canvas.Children.Clear();
                    if (chartType == 0) DrawBarChart(canvas, capturedName, capturedColor);
                    else DrawPieChart(canvas, capturedName, capturedColor);
                };
                canvas.SizeChanged += (s, e) =>
                {
                    canvas.Children.Clear();
                    if (chartType == 0) DrawBarChart(canvas, capturedName, capturedColor);
                    else DrawPieChart(canvas, capturedName, capturedColor);
                };

                _sensorCanvases[sn] = canvas;
                Grid.SetRow(canvas, 1);
                grid.Children.Add(canvas);

                card.Child = grid;
                chartsPanel.Children.Add(card);
            }
        }

        // ═══════════════════════════════════════
        //  BAR CHART — 24 hours, target Y-axis
        // ═══════════════════════════════════════
        private void DrawBarChart(Canvas canvas, string sensorName, Color color)
        {
            if (_hourlyData == null || _hourlyData.Rows.Count == 0) return;

            double w = canvas.ActualWidth > 0 ? canvas.ActualWidth : 800;
            double h = canvas.ActualHeight > 0 ? canvas.ActualHeight : 240;

            double padL = 52, padR = 18, padT = 20, padB = 40;
            double plotW = w - padL - padR;
            double plotH = h - padT - padB;
            if (plotW < 50 || plotH < 50) return;

            // Y-axis max: target or auto
            double maxVal = GetYMax(sensorName);
            if (maxVal <= 0) maxVal = 100;

            // ── Grid lines ──
            for (int i = 0; i <= 5; i++)
            {
                double y = padT + plotH * i / 5.0;
                canvas.Children.Add(new Line
                {
                    X1 = padL, Y1 = y, X2 = padL + plotW, Y2 = y,
                    Stroke = new SolidColorBrush(Cgrid),
                    StrokeThickness = 0.5,
                    StrokeDashArray = new DoubleCollection { 3, 3 }
                });
                double val = maxVal * (5 - i) / 5.0;
                var lbl = new TextBlock
                {
                    Text = val.ToString("0"),
                    FontSize = 9, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Cmuted)
                };
                Canvas.SetLeft(lbl, 4);
                Canvas.SetTop(lbl, y - 7);
                canvas.Children.Add(lbl);
            }

            // ── Axes ──
            canvas.Children.Add(new Line
            {
                X1 = padL, Y1 = padT - 2, X2 = padL, Y2 = padT + plotH,
                Stroke = new SolidColorBrush(Color.FromRgb(41, 52, 80)),
                StrokeThickness = 1.5
            });
            canvas.Children.Add(new Line
            {
                X1 = padL, Y1 = padT + plotH, X2 = padL + plotW, Y2 = padT + plotH,
                Stroke = new SolidColorBrush(Color.FromRgb(41, 52, 80)),
                StrokeThickness = 1.5
            });

            // ── 24 hour bars ──
            int totalBars = 24;
            double barGap = plotW / totalBars;
            double barWidth = Math.Max(6, barGap * 0.65);

            // Build lookup from hourly data
            var lookup = new Dictionary<string, double>();
            if (_hourlyData != null)
            {
                foreach (DataRow row in _hourlyData.Rows)
                {
                    string h2 = row["Hour"].ToString() ?? "";
                    double v = row[sensorName] == DBNull.Value ? 0 : Convert.ToDouble(row[sensorName]);
                    lookup[h2] = v;
                }
            }

            for (int hi = 0; hi < 24; hi++)
            {
                string hourStr = $"{hi:D2}:00";
                double val = lookup.ContainsKey(hourStr) ? lookup[hourStr] : 0;
                double barH = Math.Max(0, (val / maxVal) * plotH);
                double bx = padL + hi * barGap + (barGap - barWidth) / 2;
                double by = padT + plotH - barH;

                // Bar with gradient
                Color barColor = val > 0 ? color : Color.FromArgb(30, color.R, color.G, color.B);
                var bar = new Rectangle
                {
                    Width = barWidth,
                    Height = barH,
                    Fill = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(barColor, 0),
                            new GradientStop(Color.FromArgb(
                                (byte)(barColor.A * 0.6), barColor.R, barColor.G, barColor.B), 1)
                        }, new Point(0, 0), new Point(0, 1)),
                    RadiusX = 3, RadiusY = 3,
                    ToolTip = $"{hourStr}  —  {val:F2}"
                };
                Canvas.SetLeft(bar, bx);
                Canvas.SetTop(bar, by);
                canvas.Children.Add(bar);

                // Value on top
                if (barH > 18 && val > 0)
                {
                    var valLbl = new TextBlock
                    {
                        Text = val.ToString("F0"),
                        FontSize = 7, FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromArgb(200, 192, 202, 245))
                    };
                    Canvas.SetLeft(valLbl, bx + barWidth / 2 - 6);
                    Canvas.SetTop(valLbl, by - 13);
                    canvas.Children.Add(valLbl);
                }

                // X-axis hour label
                var hourLbl = new TextBlock
                {
                    Text = hourStr,
                    FontSize = 7, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(hi % 2 == 0 ? Cmuted : Color.FromArgb(80, 86, 95, 137))
                };
                Canvas.SetLeft(hourLbl, bx - 4);
                Canvas.SetTop(hourLbl, padT + plotH + 4);
                canvas.Children.Add(hourLbl);
            }

            // ── Target line ──
            if (_targets.ContainsKey(sensorName))
            {
                double target = _targets[sensorName];
                if (target > 0 && target <= maxVal)
                {
                    double ty = padT + plotH - (target / maxVal) * plotH;
                    canvas.Children.Add(new Line
                    {
                        X1 = padL, Y1 = ty, X2 = padL + plotW, Y2 = ty,
                        Stroke = new SolidColorBrush(Color.FromRgb(224, 175, 104)),
                        StrokeThickness = 2,
                        StrokeDashArray = new DoubleCollection { 8, 4 }
                    });
                    var tLbl = new TextBlock
                    {
                        Text = $"TARGET {target:F0}",
                        FontSize = 9, FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104))
                    };
                    Canvas.SetLeft(tLbl, padL + plotW - 65);
                    Canvas.SetTop(tLbl, ty - 16);
                    canvas.Children.Add(tLbl);
                }
            }
        }

        // ═══════════════════════════════════════
        //  PIE CHART — Target vs Achieved
        // ═══════════════════════════════════════
        private void DrawPieChart(Canvas canvas, string sensorName, Color color)
        {
            if (_hourlyData == null || _hourlyData.Rows.Count == 0) return;

            double w = canvas.ActualWidth > 0 ? canvas.ActualWidth : 800;
            double h = canvas.ActualHeight > 0 ? canvas.ActualHeight : 240;

            // Calculate achieved = sum of all hourly averages
            double achieved = 0;
            var lookup = new Dictionary<string, double>();
            foreach (DataRow row in _hourlyData.Rows)
            {
                string h2 = row["Hour"].ToString() ?? "";
                double v = row[sensorName] == DBNull.Value ? 0 : Convert.ToDouble(row[sensorName]);
                lookup[h2] = v;
                achieved += v;
            }
            achieved = Math.Round(achieved, 2);

            // Target
            double target = _targets.ContainsKey(sensorName) && _targets[sensorName] > 0
                ? _targets[sensorName] : achieved * 1.2;

            double percent = target > 0 ? Math.Min(achieved / target * 100, 100) : 0;
            percent = Math.Round(percent, 1);

            Color segmentColor = color;
            Color bgColor = Color.FromRgb(8, 13, 26);

            // Center of donut
            double cx = w * 0.28;
            double cy = h * 0.42;
            double outerR = Math.Min(w * 0.2, h * 0.38);
            double innerR = outerR * 0.55;

            // ── Outer glow ──
            var glowRing = new Ellipse
            {
                Width = outerR * 2 + 20,
                Height = outerR * 2 + 20,
                Fill = new SolidColorBrush(segmentColor) { Opacity = 0.06 }
            };
            Canvas.SetLeft(glowRing, cx - outerR - 10);
            Canvas.SetTop(glowRing, cy - outerR - 10);
            canvas.Children.Add(glowRing);

            // ── Background full circle ──
            var bgCircle = new Ellipse
            {
                Width = outerR * 2,
                Height = outerR * 2,
                Fill = new SolidColorBrush(Color.FromArgb(40, segmentColor.R, segmentColor.G, segmentColor.B))
            };
            Canvas.SetLeft(bgCircle, cx - outerR);
            Canvas.SetTop(bgCircle, cy - outerR);
            canvas.Children.Add(bgCircle);

            // ── Achieved filled pie slice ──
            if (percent > 0)
            {
                double sweepDeg = Math.Min(percent * 3.6, 359.9);
                double startDeg = 90;

                double startRad = startDeg * Math.PI / 180.0;
                double endRad = (startDeg - sweepDeg) * Math.PI / 180.0;

                double startX = cx + outerR * Math.Cos(startRad);
                double startY = cy - outerR * Math.Sin(startRad);
                double endX = cx + outerR * Math.Cos(endRad);
                double endY = cy - outerR * Math.Sin(endRad);

                bool isLargeArc = sweepDeg > 180;

                // Build a filled pie slice: center -> arc start -> arc -> back to center
                var fig = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
                fig.Segments.Add(new LineSegment(new Point(startX, startY), true));
                fig.Segments.Add(new ArcSegment
                {
                    Point = new Point(endX, endY),
                    Size = new Size(outerR, outerR),
                    IsLargeArc = isLargeArc,
                    SweepDirection = SweepDirection.Clockwise
                });
                fig.Segments.Add(new LineSegment(new Point(cx, cy), true));

                var geo = new PathGeometry();
                geo.Figures.Add(fig);

                var piePath = new Path
                {
                    Data = geo,
                    Fill = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop(segmentColor, 0),
                            new GradientStop(Color.FromArgb(200, segmentColor.R, segmentColor.G, segmentColor.B), 1)
                        }, new Point(0, 0), new Point(1, 1)),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = segmentColor,
                        BlurRadius = 18,
                        ShadowDepth = 0,
                        Opacity = 0.4
                    }
                };
                canvas.Children.Add(piePath);
            }

            // ── Inner circle (donut hole) ──
            var innerCircle = new Ellipse
            {
                Width = innerR * 2,
                Height = innerR * 2,
                Fill = new SolidColorBrush(bgColor)
            };
            Canvas.SetLeft(innerCircle, cx - innerR);
            Canvas.SetTop(innerCircle, cy - innerR);
            canvas.Children.Add(innerCircle);

            // ── Inner circle border ──
            var innerBorder = new Ellipse
            {
                Width = innerR * 2,
                Height = innerR * 2,
                Stroke = new SolidColorBrush(Color.FromArgb(30, segmentColor.R, segmentColor.G, segmentColor.B)),
                StrokeThickness = 1.5
            };
            Canvas.SetLeft(innerBorder, cx - innerR);
            Canvas.SetTop(innerBorder, cy - innerR);
            canvas.Children.Add(innerBorder);

            // ── Center text ──
            var pctText = new TextBlock
            {
                Text = $"{percent:F0}%",
                FontSize = 26,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(segmentColor),
                TextAlignment = TextAlignment.Center,
                Width = innerR * 1.5
            };
            pctText.Measure(new Size(innerR * 1.5, 40));
            Canvas.SetLeft(pctText, cx - innerR * 0.75);
            Canvas.SetTop(pctText, cy - 18);
            canvas.Children.Add(pctText);

            var subText = new TextBlock
            {
                Text = "ACHIEVED",
                FontSize = 8,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(130, segmentColor.R, segmentColor.G, segmentColor.B)),
                TextAlignment = TextAlignment.Center,
                Width = innerR * 1.5
            };
            Canvas.SetLeft(subText, cx - innerR * 0.75);
            Canvas.SetTop(subText, cy + 10);
            canvas.Children.Add(subText);

            // ── Right side: Stats ──
            double statsX = w * 0.55;
            double statsY = h * 0.12;

            var titleTb = new TextBlock
            {
                Text = "TARGET vs ACHIEVED",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(160, 192, 202, 245))
            };
            Canvas.SetLeft(titleTb, statsX);
            Canvas.SetTop(titleTb, statsY);
            canvas.Children.Add(titleTb);

            // Target row
            var targetDot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(60, 86, 95, 137))
            };
            Canvas.SetLeft(targetDot, statsX);
            Canvas.SetTop(targetDot, statsY + 28);
            canvas.Children.Add(targetDot);

            var targetVal = new TextBlock
            {
                Text = $"  Target: {target:F2}",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(192, 202, 245))
            };
            Canvas.SetLeft(targetVal, statsX + 16);
            Canvas.SetTop(targetVal, statsY + 22);
            canvas.Children.Add(targetVal);

            // Achieved row
            var achDot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(segmentColor),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = segmentColor, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.6
                }
            };
            Canvas.SetLeft(achDot, statsX);
            Canvas.SetTop(achDot, statsY + 52);
            canvas.Children.Add(achDot);

            var achVal = new TextBlock
            {
                Text = $"  Achieved: {achieved:F2}",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(segmentColor)
            };
            Canvas.SetLeft(achVal, statsX + 16);
            Canvas.SetTop(achVal, statsY + 46);
            canvas.Children.Add(achVal);

            // ── Bottom: Hourly mini bars ──
            double miniY = h - 45;
            double miniBarW = (w - statsX) / 24;
            double miniMaxH = 30;

            double miniMax = 0;
            foreach (var kv in lookup) if (kv.Value > miniMax) miniMax = kv.Value;
            if (miniMax <= 0) miniMax = 1;

            var miniTitle = new TextBlock
            {
                Text = "Hourly Breakdown",
                FontSize = 8,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(120, 192, 202, 245))
            };
            Canvas.SetLeft(miniTitle, statsX);
            Canvas.SetTop(miniTitle, miniY - 14);
            canvas.Children.Add(miniTitle);

            for (int hi = 0; hi < 24; hi++)
            {
                string hourStr = $"{hi:D2}:00";
                double val = lookup.ContainsKey(hourStr) ? lookup[hourStr] : 0;
                double bh = (val / miniMax) * miniMaxH;
                if (bh < 1 && val > 0) bh = 1;

                var miniBar = new Rectangle
                {
                    Width = Math.Max(2, miniBarW - 1.5),
                    Height = bh,
                    Fill = new SolidColorBrush(segmentColor) { Opacity = 0.5 },
                    RadiusX = 1, RadiusY = 1,
                    ToolTip = $"{hourStr}: {val:F2}"
                };
                Canvas.SetLeft(miniBar, statsX + hi * miniBarW);
                Canvas.SetTop(miniBar, miniY + miniMaxH - bh);
                canvas.Children.Add(miniBar);
            }
        }

        // ─── Y-axis max: target value if set, else auto from data ───
        private double GetYMax(string sensorName)
        {
            if (_targets.ContainsKey(sensorName) && _targets[sensorName] > 0)
                return _targets[sensorName];

            double maxVal = 0;
            if (_hourlyData != null)
            {
                foreach (DataRow row in _hourlyData.Rows)
                {
                    if (row[sensorName] == DBNull.Value) continue;
                    double v = Convert.ToDouble(row[sensorName]);
                    if (v > maxVal) maxVal = v;
                }
            }
            return Math.Ceiling(maxVal * 1.2);
        }

        private string[] GetNumericColumns()
        {
            if (_hourlyData == null) return Array.Empty<string>();
            return _hourlyData.Columns.Cast<DataColumn>()
                .Where(c => c.ColumnName != "Hour" &&
                            (c.DataType == typeof(double) || c.DataType == typeof(decimal) ||
                             c.DataType == typeof(float) || c.DataType == typeof(int) ||
                             c.DataType == typeof(long) || c.DataType == typeof(short)))
                .Select(c => c.ColumnName)
                .ToArray();
        }
    }
}
