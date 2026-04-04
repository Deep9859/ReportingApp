using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcDiagnostics : UserControl
    {
        private DispatcherTimer? _refreshTimer;
        private int _activeTab = 0;

        public UcDiagnostics()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _refreshTimer.Tick += (s, ev) => RefreshCurrentTab();
            _refreshTimer.Start();
            RefreshCurrentTab();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            _refreshTimer?.Stop();
            _refreshTimer = null;
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshCurrentTab();
        private void BtnSystemHealth_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
        private void BtnDatabaseDiag_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
        private void BtnLogs_Click(object sender, RoutedEventArgs e) => SwitchTab(2);

        private void SwitchTab(int tab)
        {
            _activeTab = tab;
            var buttons = new[] { BtnSystemHealth, BtnDatabaseDiag, BtnLogs };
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
            RefreshCurrentTab();
        }

        private void RefreshCurrentTab()
        {
            contentPanel.Children.Clear();
            lblTime.Text = DateTime.Now.ToString("HH:mm:ss");

            switch (_activeTab)
            {
                case 0: RenderSystemHealth(); break;
                case 1: RenderDatabaseDiag(); break;
                case 2: RenderLogs(); break;
            }
        }

        private void RenderSystemHealth()
        {
            lblStatus.Text = "System Health";

            var health = DiagnosticsService.GetSystemHealth();

            // Title
            contentPanel.Children.Add(new TextBlock
            {
                Text = "System Health Monitor",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 15)
            });

            // System info
            AddMetricCard("System", new Dictionary<string, string>
            {
                { "Machine", health.MachineName },
                { "OS", health.OsVersion },
                { "Processes", health.ProcessCount.ToString() },
                { "Uptime", $"{health.Uptime.Days}d {health.Uptime.Hours}h {health.Uptime.Minutes}m" }
            }, Color.FromRgb(96, 165, 250));

            // CPU
            AddGaugeMetric("CPU Usage", health.CpuUsagePercent, 100, "%",
                health.CpuUsagePercent > 80 ? Color.FromRgb(247, 118, 142) :
                health.CpuUsagePercent > 50 ? Color.FromRgb(224, 175, 104) :
                Color.FromRgb(52, 211, 153));

            // Memory
            AddGaugeMetric("Memory Usage", health.MemoryUsagePercent, 100,
                $"{health.MemoryUsedMB:F1} MB / {health.MemoryTotalMB:F1} MB",
                health.MemoryUsagePercent > 80 ? Color.FromRgb(247, 118, 142) :
                health.MemoryUsagePercent > 50 ? Color.FromRgb(224, 175, 104) :
                Color.FromRgb(52, 211, 153));

            // Disk
            AddGaugeMetric("Disk Usage (C:)", health.DiskUsagePercent, 100,
                $"{health.DiskUsedGB:F1} GB / {health.DiskTotalGB:F1} GB",
                health.DiskUsagePercent > 80 ? Color.FromRgb(247, 118, 142) :
                health.DiskUsagePercent > 50 ? Color.FromRgb(224, 175, 104) :
                Color.FromRgb(52, 211, 153));

            // App Memory
            AddGaugeMetric("App Memory", Math.Min(health.AppMemoryMB, 500), 500, "MB",
                health.AppMemoryMB > 300 ? Color.FromRgb(247, 118, 142) :
                health.AppMemoryMB > 150 ? Color.FromRgb(224, 175, 104) :
                Color.FromRgb(52, 211, 153));

            lblConnectionStatus.Text = $"Last refresh: {health.Timestamp:HH:mm:ss}";
        }

        private void RenderDatabaseDiag()
        {
            lblStatus.Text = "Database Diagnostics";

            contentPanel.Children.Add(new TextBlock
            {
                Text = "Database Diagnostics",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 15)
            });

            // Run async diagnostics
            _ = RunDbDiagAsync();
        }

        private async System.Threading.Tasks.Task RunDbDiagAsync()
        {
            try
            {
                var diag = await DiagnosticsService.RunDatabaseDiagnosticsAsync();

                await Dispatcher.InvokeAsync(() =>
                {
                    AddMetricCard("Connection", new Dictionary<string, string>
                    {
                        { "Status", diag.IsConnected ? "Connected" : "Disconnected" },
                        { "Database", diag.DatabaseName },
                        { "Server Version", diag.ServerVersion },
                        { "Latency", $"{diag.ConnectionLatencyMs:F1} ms" },
                        { "Tables", diag.TableCount.ToString() },
                        { "Rows (Main)", diag.RowCount.ToString("N0") },
                        { "Last Query Time", $"{diag.LastQueryTimeMs:F1} ms" }
                    }, diag.IsConnected ? Color.FromRgb(52, 211, 153) : Color.FromRgb(247, 118, 142));

                    if (!string.IsNullOrEmpty(diag.ErrorMessage))
                    {
                        contentPanel.Children.Add(new TextBlock
                        {
                            Text = $"Error: {diag.ErrorMessage}",
                            Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142)),
                            FontSize = 12, Margin = new Thickness(0, 10, 0, 0)
                        });
                    }

                    lblConnectionStatus.Text = diag.IsConnected ? "Connected" : "Connection Failed";
                });
            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    contentPanel.Children.Add(new TextBlock
                    {
                        Text = $"Diagnostics error: {ex.Message}",
                        Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142)),
                        FontSize = 12
                    });
                });
            }
        }

        private void RenderLogs()
        {
            lblStatus.Text = "Application Logs";

            contentPanel.Children.Add(new TextBlock
            {
                Text = "Application Logs",
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 15)
            });

            var logs = DiagnosticsService.GetRecentLogs(200);

            if (logs.Count == 0)
            {
                contentPanel.Children.Add(new TextBlock
                {
                    Text = "No logs available",
                    Foreground = new SolidColorBrush(Color.FromArgb(100, 138, 176, 224)),
                    FontSize = 14
                });
                return;
            }

            var dg = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                FontSize = 11,
                ColumnHeaderHeight = 32,
                RowHeight = 28,
                BorderThickness = new Thickness(0),
                CanUserSortColumns = true,
                Background = new SolidColorBrush(Color.FromRgb(12, 18, 36)),
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                RowBackground = new SolidColorBrush(Color.FromRgb(14, 20, 40)),
                AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(10, 16, 32)),
                AlternationCount = 2,
                HorizontalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)),
                VerticalGridLinesBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64))
            };

            dg.Columns.Add(new DataGridTextColumn { Header = "Time", Binding = new System.Windows.Data.Binding("Timestamp"), Width = 120 });
            dg.Columns.Add(new DataGridTextColumn { Header = "Level", Binding = new System.Windows.Data.Binding("Level"), Width = 80 });
            dg.Columns.Add(new DataGridTextColumn { Header = "Category", Binding = new System.Windows.Data.Binding("Category"), Width = 120 });
            dg.Columns.Add(new DataGridTextColumn { Header = "Message", Binding = new System.Windows.Data.Binding("Message"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            dg.ColumnHeaderStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.BackgroundProperty, new SolidColorBrush(Color.FromRgb(44, 82, 130))));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.ForegroundProperty, new SolidColorBrush(Color.FromRgb(96, 165, 250))));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.FontWeightProperty, FontWeights.Bold));
            dg.ColumnHeaderStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.PaddingProperty, new Thickness(10, 0, 10, 0)));

            foreach (var log in logs)
                dg.Items.Add(new { log.Timestamp, log.Level, log.Category, log.Message });

            contentPanel.Children.Add(dg);
        }

        private void AddMetricCard(string title, Dictionary<string, string> metrics, Color accentColor)
        {
            var card = new Border
            {
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(14, 22, 42), 0),
                        new GradientStop(Color.FromRgb(10, 16, 30), 1)
                    }, 0),
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, accentColor.R, accentColor.G, accentColor.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(15, 10, 15, 10)
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(accentColor),
                FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8)
            });

            foreach (var (key, value) in metrics)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock
                {
                    Text = $"{key}: ",
                    Foreground = new SolidColorBrush(Color.FromArgb(130, 138, 176, 224)),
                    FontSize = 12, Width = 150
                });
                row.Children.Add(new TextBlock
                {
                    Text = value,
                    Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                    FontSize = 12, FontWeight = FontWeights.Bold
                });
                stack.Children.Add(row);
            }

            card.Child = stack;
            contentPanel.Children.Add(card);
        }

        private void AddGaugeMetric(string label, double value, double max, string unit, Color color)
        {
            double pct = max > 0 ? Math.Min(value / max * 100, 100) : 0;

            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(15, 14, 22, 42)),
                CornerRadius = new CornerRadius(8),
                BorderBrush = new SolidColorBrush(Color.FromArgb(30, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(15, 8, 15, 8)
            };

            var stack = new StackPanel();

            // Header row
            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)),
                FontSize = 13, FontWeight = FontWeights.Bold
            });
            var valTb = new TextBlock
            {
                Text = $"{value:F1} {unit}",
                Foreground = new SolidColorBrush(color),
                FontSize = 14, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            header.Children.Add(valTb);
            stack.Children.Add(header);

            // Progress bar
            var barBg = new Border
            {
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(25, 255, 255, 255)),
                Margin = new Thickness(0, 6, 0, 0)
            };
            var barFill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            barFill.SetBinding(Border.WidthProperty, new System.Windows.Data.Binding("Value")
            {
                Source = new BarWidthConverter { MaxWidth = 400, Percentage = pct }
            });
            barBg.Child = barFill;
            stack.Children.Add(barBg);

            card.Child = stack;
            contentPanel.Children.Add(card);
        }

        private async void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var report = await DiagnosticsService.GenerateDiagnosticsReportAsync();
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "Text Files (*.txt)|*.txt",
                    FileName = $"SED_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
                };
                if (dlg.ShowDialog() == true)
                {
                    File.WriteAllText(dlg.FileName, report);
                    lblStatus.Text = "Report exported!";
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Export error: {ex.Message}";
            }
        }
    }

    public class BarWidthConverter : System.Windows.Data.IValueConverter
    {
        public double MaxWidth { get; set; } = 400;
        public double Percentage { get; set; }

        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return MaxWidth * Percentage / 100.0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => throw new NotImplementedException();
    }
}
