using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;
using ReportingApp.Controls;

namespace ReportingApp
{
    /// <summary>
    /// Main application window - dashboard and navigation hub.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly System.Windows.Threading.DispatcherTimer _clockTimer;
        private readonly System.Windows.Threading.DispatcherTimer _sidebarHideTimer;
        private readonly System.Windows.Threading.DispatcherTimer _dbSizeTimer;
        private readonly System.Windows.Threading.DispatcherTimer _blinkTimer;
        private CancellationTokenSource? _sqlStatusCts;
        private Button? _activeNavButton;
        private bool _sidebarVisible = true;
        private bool _blinkVisible = true;
        private bool _dbSizeCritical = false;
        private static readonly SolidColorBrush _activeButtonBg = new(Color.FromRgb(30, 50, 90));
        private static readonly SolidColorBrush _activeButtonFg = new(Color.FromRgb(96, 165, 250));

        public MainWindow()
        {
            _clockTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _clockTimer.Tick += (s, e) => UpdateClock();
            _clockTimer.Start();

            // Auto-hide sidebar timer (10 minutes)
            _sidebarHideTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(10)
            };
            _sidebarHideTimer.Tick += (s, e) => HideSidebar();

            // Database size check timer (every 2 minutes)
            _dbSizeTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(2)
            };
            _dbSizeTimer.Tick += (s, e) => CheckDatabaseSize();

            // Blink timer for critical DB warning (every 500ms)
            _blinkTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _blinkTimer.Tick += (s, e) => ToggleBlink();

            InitializeComponent();
            
            SetWindowIcon();

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
            StateChanged += MainWindow_StateChanged;
        }

        private void SetWindowIcon()
        {
            try
            {
                string iconPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (System.IO.File.Exists(iconPath))
                    Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(iconPath));
            }
            catch { }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                _clockTimer.Interval = TimeSpan.FromSeconds(5);
            }
            else
            {
                _clockTimer.Interval = TimeSpan.FromSeconds(1);
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateClock();
            RefreshSqlStatus();
            RefreshTrendDbStatus();
            UpdateShiftDisplay();
            CheckDatabaseSize();
            _dbSizeTimer.Start();
            
            // Open Live Data page first on startup
            NavigateToPage("LiveData");
            SetActiveButton(null, BtnLiveData);
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _clockTimer?.Stop();
            _dbSizeTimer?.Stop();
            _blinkTimer?.Stop();
            _sqlStatusCts?.Cancel();
        }

        private void UpdateClock()
        {
            string timeStr = DateTime.Now.ToString("HH:mm:ss");
            string dateStr = DateTime.Now.ToString("dd-MM-yyyy");
            if (lblClock != null) lblClock.Text = timeStr;
            if (lblDate != null) lblDate.Text = DateTime.Now.ToString("dddd, MMMM dd, yyyy");
            if (footerClock != null) footerClock.Text = timeStr;
            if (footerDate != null) footerDate.Text = dateStr;
            UpdateShiftDisplay();
        }

        private void UpdateShiftDisplay()
        {
            string shiftName = GetCurrentShiftName();
            if (footerShift != null) footerShift.Text = shiftName;
        }

        public void NavigateToPage(string pageName)
        {
            // Show sidebar and reset auto-hide timer on navigation
            ShowSidebar();

            contentFrame?.Navigate(null);

            try
            {
                switch (pageName)
                {
                    case "ShiftReport":
                        contentFrame?.Navigate(new UcShiftReport());
                        break;
                    case "Trends":
                        contentFrame?.Navigate(new UcTrends());
                        break;
                    case "CustomData":
                        contentFrame?.Navigate(new UcCustomData());
                        break;
                    case "LiveData":
                        contentFrame?.Navigate(new UcLiveData());
                        break;
                    case "Charts":
                        contentFrame?.Navigate(new UcCharts());
                        break;
                    case "AboutUs":
                        contentFrame?.Navigate(new UcAboutUs());
                        break;
                    case "UserGuide":
                        contentFrame?.Navigate(new UcUserGuide());
                        break;
                    case "GaugeDashboard":
                        contentFrame?.Navigate(new UcGaugeDashboard());
                        break;
                    case "Analytics":
                        contentFrame?.Navigate(new UcAnalytics());
                        break;
                    case "SensorHealth":
                        contentFrame?.Navigate(new UcSensorHealth());
                        break;
                    case "Diagnostics":
                        contentFrame?.Navigate(new UcDiagnostics());
                        break;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainWindow", $"Navigation error: {ex.Message}");
            }
        }

        private void BtnShiftReport_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("ShiftReport");
            SetActiveButton(sender as Button, BtnShiftReport);
        }

        private void BtnTrends_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("Trends");
            SetActiveButton(sender as Button, BtnTrends);
        }

        private void BtnCustomData_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("CustomData");
            SetActiveButton(sender as Button, BtnCustomData);
        }

        private void BtnLiveData_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("LiveData");
            SetActiveButton(sender as Button, BtnLiveData);
        }

        private void BtnCharts_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("Charts");
            SetActiveButton(sender as Button, BtnCharts);
        }

        private void BtnAutoReport_Click(object sender, RoutedEventArgs e)
        {
            var pwd = new PasswordWindow();
            pwd.Owner = this;
            if (pwd.ShowDialog() != true) return;

            var autoReport = new AutoReportSettingsWindow();
            autoReport.Owner = this;
            autoReport.ShowDialog();
        }

        private void BtnEmailSettings_Click(object sender, RoutedEventArgs e)
        {
            var pwd = new PasswordWindow();
            pwd.Owner = this;
            if (pwd.ShowDialog() != true) return;

            var emailSettings = new EmailSettingsWindow();
            emailSettings.Owner = this;
            emailSettings.ShowDialog();
        }

        // ═══ SIDEBAR TOGGLE & AUTO-HIDE ═══
        private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
        {
            if (_sidebarVisible) HideSidebar();
            else ShowSidebar();
        }

        private void HideSidebar()
        {
            _sidebarHideTimer.Stop();
            sidebarColumn.Width = new GridLength(0);
            _sidebarVisible = false;
        }

        private void ShowSidebar()
        {
            sidebarColumn.Width = new GridLength(220);
            _sidebarVisible = true;
            ResetSidebarTimer();
        }

        private void ResetSidebarTimer()
        {
            _sidebarHideTimer.Stop();
            _sidebarHideTimer.Start();
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            var pwd = new PasswordWindow();
            pwd.Owner = this;
            if (pwd.ShowDialog() != true) return;

            var settings = new SettingsHubWindow();
            settings.ShowDialog();
            RefreshSqlStatus();
        }

        private void BtnAboutUs_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("AboutUs");
            SetActiveButton(sender as Button, BtnAboutUs);
        }

        private void BtnUserGuide_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("UserGuide");
            SetActiveButton(sender as Button, BtnUserGuide);
        }

        private void BtnGaugeDashboard_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("GaugeDashboard");
            SetActiveButton(sender as Button, BtnGaugeDashboard);
        }


        private void BtnAnalytics_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("Analytics");
            SetActiveButton(sender as Button, BtnAnalytics);
        }

        private void BtnSensorHealth_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("SensorHealth");
            SetActiveButton(sender as Button, BtnSensorHealth);
        }

        private void BtnDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage("Diagnostics");
            SetActiveButton(sender as Button, BtnDiagnostics);
        }

        private void SetActiveButton(Button? clickedButton, Button? matchingButton)
        {
            if (matchingButton == null) return;

            if (_activeNavButton != null && _activeNavButton != matchingButton)
            {
                _activeNavButton.Background = new SolidColorBrush(Colors.Transparent);
                _activeNavButton.Foreground = new SolidColorBrush(Color.FromRgb(138, 176, 224));
            }

            if (matchingButton != null)
            {
                matchingButton.Background = _activeButtonBg;
                matchingButton.Foreground = _activeButtonFg;
                _activeNavButton = matchingButton;
            }
        }

        private void SetSqlStatus(Color color, string text)
        {
            if (sidebarSqlIndicator != null) sidebarSqlIndicator.Fill = new SolidColorBrush(color);
            if (sidebarSqlStatus != null) sidebarSqlStatus.Text = text;
        }

        private void SetTrendStatus(Color color, string text)
        {
            if (sidebarTrendIndicator != null) sidebarTrendIndicator.Fill = new SolidColorBrush(color);
            if (sidebarTrendStatus != null) sidebarTrendStatus.Text = text;
        }

        public void RefreshSqlStatus()
        {
            var old = _sqlStatusCts;
            _sqlStatusCts = new CancellationTokenSource();
            old?.Cancel();
            old?.Dispose();

            try
            {
                string cs = BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                {
                    SetSqlStatus(Colors.Gray, "SQL: Not Configured");
                    return;
                }

                _ = TestSqlConnectionAsync(cs, _sqlStatusCts.Token);
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainWindow", $"SQL status refresh error: {ex.Message}");
                SetSqlStatus(Colors.Gray, "SQL: Error");
            }
        }

        private async Task TestSqlConnectionAsync(string connectionString, CancellationToken cancellationToken)
        {
            try
            {
                using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync(cancellationToken);
                
                await Dispatcher.InvokeAsync(() =>
                {
                    SetSqlStatus(Color.FromRgb(52, 211, 153), $"SQL: {Settings.Default.SqlServerName}");
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    SetSqlStatus(Color.FromRgb(244, 114, 182), "SQL: Connection Failed");
                });
            }
        }

        // ═══════════════════════════════════════════════════
        //  DATABASE SIZE MONITORING
        // ═══════════════════════════════════════════════════
        private void CheckDatabaseSize()
        {
            _ = CheckSqlDbSizeAsync();
            _ = CheckTrendDbSizeAsync();
        }

        private async Task CheckSqlDbSizeAsync()
        {
            try
            {
                string cs = BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs)) return;

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync();

                string dbName = conn.Database;
                string sizeQuery = @"
                    SELECT 
                        SUM(size * 8.0 / 1024) AS SizeMB,
                        (SELECT SUM(size * 8.0 / 1024) FROM sys.master_files WHERE database_id = DB_ID()) AS MaxSizeMB
                    FROM sys.master_files 
                    WHERE database_id = DB_ID() AND type_desc = 'ROWS'";

                using var cmd = new SqlCommand(sizeQuery, conn);
                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    double sizeMB = reader.IsDBNull(0) ? 0 : Convert.ToDouble(reader[0]);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        string sizeText = sizeMB < 1024
                            ? $"SQL DB: {sizeMB:F0} MB"
                            : $"SQL DB: {sizeMB / 1024:F1} GB";

                        if (sidebarSqlDbSize != null)
                            sidebarSqlDbSize.Text = sizeText;
                    });

                    await CheckAndHandleDbThreshold("SQL", sizeMB, cs, dbName);
                }
            }
            catch { }
        }

        private async Task CheckTrendDbSizeAsync()
        {
            try
            {
                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs)) return;

                using var conn = new SqlConnection(cs);
                await conn.OpenAsync();

                string dbName = conn.Database;
                string sizeQuery = @"
                    SELECT SUM(size * 8.0 / 1024) AS SizeMB
                    FROM sys.master_files 
                    WHERE database_id = DB_ID() AND type_desc = 'ROWS'";

                using var cmd = new SqlCommand(sizeQuery, conn);
                var result = await cmd.ExecuteScalarAsync();
                if (result != null && result != DBNull.Value)
                {
                    double sizeMB = Convert.ToDouble(result);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        string sizeText = sizeMB < 1024
                            ? $"Trend DB: {sizeMB:F0} MB"
                            : $"Trend DB: {sizeMB / 1024:F1} GB";

                        if (sidebarTrendDbSize != null)
                            sidebarTrendDbSize.Text = sizeText;
                    });

                    await CheckAndHandleDbThreshold("Trend", sizeMB, cs, dbName);
                }
            }
            catch { }
        }

        private async Task CheckAndHandleDbThreshold(string dbType, double sizeMB, string connectionString, string dbName)
        {
            // Get max allowed size (default 10GB if not set)
            double maxMB = 10240; // 10 GB default
            try
            {
                using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync();
                string maxQuery = @"
                    SELECT SUM(max_size * 8.0 / 1024) 
                    FROM sys.master_files 
                    WHERE database_id = DB_ID() AND type_desc = 'ROWS'";
                using var cmd = new SqlCommand(maxQuery, conn);
                var res = await cmd.ExecuteScalarAsync();
                if (res != null && res != DBNull.Value)
                {
                    double parsedMax = Convert.ToDouble(res);
                    if (parsedMax > 0) maxMB = parsedMax;
                }
            }
            catch { }

            double percent = (sizeMB / maxMB) * 100;

            await Dispatcher.InvokeAsync(() =>
            {
                if (sidebarSqlDbSize != null && dbType == "SQL")
                    sidebarSqlDbSize.Text += $" ({percent:F0}%)";
                if (sidebarTrendDbSize != null && dbType == "Trend")
                    sidebarTrendDbSize.Text += $" ({percent:F0}%)";
            });

            if (percent >= 90)
            {
                var config = BackupService.GetConfig();
                if (config.AutoBackupEnabled)
                {
                    // Auto backup + auto delete
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (sidebarDbWarning != null)
                        {
                            sidebarDbWarning.Text = $"⚡ {dbType} DB {percent:F0}% - Auto backup running...";
                            sidebarDbWarning.Visibility = Visibility.Visible;
                        }
                    });

                    try
                    {
                        string table = Settings.Default.SqlTableName?.Trim() ?? "";
                        if (!string.IsNullOrWhiteSpace(table))
                        {
                            await BackupService.CreateCsvBackupAsync(table);
                            await BackupService.ArchiveOldDataAsync(table);

                            await Dispatcher.InvokeAsync(() =>
                            {
                                if (sidebarDbWarning != null)
                                    sidebarDbWarning.Text = $"✅ {dbType} DB backup done & old data archived";
                                AppLogger.Success("DBMonitor", $"{dbType} DB auto backup + archive completed");
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (sidebarDbWarning != null)
                                sidebarDbWarning.Text = $"❌ {dbType} DB backup failed";
                            AppLogger.Error("DBMonitor", $"Auto backup failed: {ex.Message}");
                        });
                    }

                    // Hide warning after 10 seconds
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(10000);
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (sidebarDbWarning != null)
                                sidebarDbWarning.Visibility = Visibility.Collapsed;
                            _blinkTimer?.Stop();
                            _dbSizeCritical = false;
                        });
                    });
                }
                else
                {
                    // Auto backup disabled - blink warning
                    await Dispatcher.InvokeAsync(() =>
                    {
                        _dbSizeCritical = true;
                        if (sidebarDbWarning != null)
                        {
                            sidebarDbWarning.Text = $"⚠️ {dbType} DB {percent:F0}% - Create Backup!";
                            sidebarDbWarning.Visibility = Visibility.Visible;
                        }
                        _blinkTimer?.Start();
                    });
                }
            }
            else
            {
                // Below 90% - stop blinking
                await Dispatcher.InvokeAsync(() =>
                {
                    _dbSizeCritical = false;
                    _blinkTimer?.Stop();
                    if (sidebarDbWarning != null)
                    {
                        sidebarDbWarning.Visibility = Visibility.Collapsed;
                        sidebarDbWarning.Opacity = 1;
                    }
                });
            }
        }

        private void ToggleBlink()
        {
            if (sidebarDbWarning != null && _dbSizeCritical)
            {
                _blinkVisible = !_blinkVisible;
                sidebarDbWarning.Opacity = _blinkVisible ? 1.0 : 0.2;
            }
        }

        public void ApplyPageVisibility()
        {
            try
            {
                string vis = Settings.Default.PageVisibility ?? "";
                BtnLiveData.Visibility = IsPageVis(vis, "LiveData") ? Visibility.Visible : Visibility.Collapsed;
                BtnTrends.Visibility = IsPageVis(vis, "Trends") ? Visibility.Visible : Visibility.Collapsed;
                BtnCustomData.Visibility = IsPageVis(vis, "CustomData") ? Visibility.Visible : Visibility.Collapsed;
                BtnShiftReport.Visibility = IsPageVis(vis, "ShiftReport") ? Visibility.Visible : Visibility.Collapsed;
                BtnCharts.Visibility = IsPageVis(vis, "Charts") ? Visibility.Visible : Visibility.Collapsed;
                BtnGaugeDashboard.Visibility = IsPageVis(vis, "GaugeDashboard") ? Visibility.Visible : Visibility.Collapsed;
                BtnAnalytics.Visibility = IsPageVis(vis, "Analytics") ? Visibility.Visible : Visibility.Collapsed;
                BtnSensorHealth.Visibility = IsPageVis(vis, "SensorHealth") ? Visibility.Visible : Visibility.Collapsed;
                BtnDiagnostics.Visibility = IsPageVis(vis, "Diagnostics") ? Visibility.Visible : Visibility.Collapsed;
                BtnEmailSettings.Visibility = IsPageVis(vis, "Email") ? Visibility.Visible : Visibility.Collapsed;
                BtnAutoReport.Visibility = IsPageVis(vis, "AutoReport") ? Visibility.Visible : Visibility.Collapsed;
                AppLogger.Info("MainWindow", "Page visibility applied");
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainWindow", $"Error applying page visibility: {ex.Message}");
            }
        }

        private static bool IsPageVis(string s, string key)
        {
            if (string.IsNullOrWhiteSpace(s)) return true;
            foreach (var p in s.Split(';'))
            {
                var kv = p.Split('=');
                if (kv.Length == 2 && kv[0].Trim() == key)
                    return bool.TryParse(kv[1].Trim(), out bool v) ? v : true;
            }
            return true;
        }

        public void RefreshTrendDbStatus()
        {
            try
            {
                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                {
                    SetTrendStatus(Color.FromRgb(86, 95, 137), "Trend: Not configured");
                    return;
                }

                var settings = TrendSettingsManager.Load();
                string dbName = settings.TrendDbName;
                _ = TestTrendDbConnectionAsync(cs, dbName);
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainWindow", $"Trend DB status refresh error: {ex.Message}");
                SetTrendStatus(Color.FromRgb(86, 95, 137), "Trend: Error");
            }
        }

        private async Task TestTrendDbConnectionAsync(string connectionString, string dbName)
        {
            try
            {
                using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync();

                await Dispatcher.InvokeAsync(() =>
                {
                    SetTrendStatus(Color.FromRgb(52, 211, 153), $"Trend: {dbName}");
                });
            }
            catch
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    SetTrendStatus(Color.FromRgb(244, 114, 182), "Trend: Connection Failed");
                });
            }
        }

        public void UpdateTrendDbStatus(bool connected, string dbName)
        {
            try
            {
                if (connected)
                {
                    AppLogger.Info("MainWindow", $"Trend DB Connected: {dbName}");
                    SetTrendStatus(Color.FromRgb(52, 211, 153), $"Trend: {dbName}");
                }
                else
                {
                    AppLogger.Info("MainWindow", "Trend DB: Not configured");
                    SetTrendStatus(Color.FromRgb(86, 95, 137), "Trend: Not configured");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainWindow", $"Error updating trend DB status: {ex.Message}");
            }
        }

        public static string BuildConnectionString()
        {
            return DatabaseService.BuildConnectionString();
        }

        public static bool IsSafeSqlIdentifier(string identifier)
        {
            return SecurityHelper.IsValidSqlIdentifier(identifier);
        }

        public static string GetCurrentShiftName()
        {
            int currentHour = DateTime.Now.Hour;
            int shiftAStart = Settings.Default.ShiftAStart;
            int shiftBStart = Settings.Default.ShiftBStart;
            int shiftCStart = Settings.Default.ShiftCStart;

            if (IsHourInShift(currentHour, shiftAStart, shiftBStart))
                return "Shift A";
            else if (IsHourInShift(currentHour, shiftBStart, shiftCStart))
                return "Shift B";
            else
                return "Shift C";
        }

        public static (DateTime start, DateTime end, string name) GetCurrentShiftRange()
        {
            int currentHour = DateTime.Now.Hour;
            DateTime today = DateTime.Today;
            DateTime yesterday = today.AddDays(-1);
            
            int shiftAStart = Settings.Default.ShiftAStart;
            int shiftBStart = Settings.Default.ShiftBStart;
            int shiftCStart = Settings.Default.ShiftCStart;

            string shiftName;
            DateTime shiftStart;
            DateTime shiftEnd;

            if (IsHourInShift(currentHour, shiftAStart, shiftBStart))
            {
                shiftName = "Shift A";
                shiftStart = today.AddHours(shiftAStart);
                shiftEnd = today.AddHours(shiftBStart);
            }
            else if (IsHourInShift(currentHour, shiftBStart, shiftCStart))
            {
                shiftName = "Shift B";
                shiftStart = today.AddHours(shiftBStart);
                shiftEnd = today.AddHours(shiftCStart);
            }
            else
            {
                shiftName = "Shift C";
                if (currentHour >= shiftCStart)
                {
                    shiftStart = today.AddHours(shiftCStart);
                    shiftEnd = today.AddHours(shiftAStart).AddDays(1);
                }
                else
                {
                    shiftStart = yesterday.AddHours(shiftCStart);
                    shiftEnd = today.AddHours(shiftAStart);
                }
            }

            return (shiftStart, shiftEnd, shiftName);
        }

        private static bool IsHourInShift(int hour, int shiftStart, int nextShiftStart)
        {
            if (shiftStart < nextShiftStart)
            {
                return hour >= shiftStart && hour < nextShiftStart;
            }
            else
            {
                return hour >= shiftStart || hour < nextShiftStart;
            }
        }
    }
}
