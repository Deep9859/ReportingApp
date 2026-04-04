using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;
using ReportingApp.Views;

namespace ReportingApp
{
    public partial class SettingsHubWindow : Window
    {
        private readonly Dictionary<string, ComboBox> _valueCombos = new();

        public SettingsHubWindow()
        {
            InitializeComponent();
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (System.IO.File.Exists(p)) Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(p));
            }
            catch { }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadSqlSettings();
            LoadShiftSettings();
            LoadPageVisibility();
            LoadValueModes();
            LoadLogs();
            LoadSmsSettings();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        // ═══════════════════════════════════════════════════
        //  TAB 1: CHANGE PASSWORD
        // ═══════════════════════════════════════════════════
        private void BtnChangePassword_Click(object sender, RoutedEventArgs e)
        {
            lblPwdError.Text = "";
            string oldPwd = txtOldPassword.Password ?? "";
            string newPwd = txtNewPassword.Password ?? "";
            string confirmPwd = txtConfirmPassword.Password ?? "";

            string storedHash = Settings.Default.AppPasswordHash ?? "";
            bool isValid = string.IsNullOrWhiteSpace(storedHash)
                ? string.IsNullOrWhiteSpace(oldPwd)
                : SecurityHelper.VerifyPassword(oldPwd, storedHash);

            if (!isValid) { lblPwdError.Text = "Current password is incorrect!"; return; }
            if (string.IsNullOrWhiteSpace(newPwd)) { lblPwdError.Text = "New password cannot be empty!"; return; }
            if (newPwd.Length < 6) { lblPwdError.Text = "Password must be at least 6 characters!"; return; }
            if (newPwd != confirmPwd) { lblPwdError.Text = "Passwords do not match!"; return; }

            Settings.Default.AppPasswordHash = SecurityHelper.HashPassword(newPwd);
            Settings.Default.Save();
            AppLogger.Success("Auth", "Password changed successfully");
            MessageBox.Show("Password changed successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            txtOldPassword.Clear(); txtNewPassword.Clear(); txtConfirmPassword.Clear();
        }

        // ═══════════════════════════════════════════════════
        //  TAB 2: SQL SETTINGS
        // ═══════════════════════════════════════════════════
        private void LoadSqlSettings()
        {
            txtServer.Text = Settings.Default.SqlServerName;
            txtDatabase.Text = Settings.Default.SqlDatabaseName;
            txtTable.Text = Settings.Default.SqlTableName;
            bool sqlAuth = Settings.Default.SqlAuthMode == "SQL";
            rbSqlAuth.IsChecked = sqlAuth;
            rbWinAuth.IsChecked = !sqlAuth;
            if (sqlAuth)
            {
                txtUsername.Text = Settings.Default.SqlUsername;
                txtSqlPassword.Password = SecurityHelper.Decrypt(Settings.Default.SqlPassword ?? "");
            }
            UpdateAuthFields();
        }

        private void RbAuth_Checked(object sender, RoutedEventArgs e) => UpdateAuthFields();

        private void UpdateAuthFields()
        {
            if (pnlSqlAuth != null)
                pnlSqlAuth.Visibility = rbSqlAuth?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private string BuildSqlConnectionString()
        {
            string server = txtServer.Text.Trim();
            string database = txtDatabase.Text.Trim();
            if (rbSqlAuth.IsChecked == true)
                return $"Server={server};Database={database};User Id={txtUsername.Text.Trim()};Password={txtSqlPassword.Password};TrustServerCertificate=True;Connect Timeout=5;Encrypt=True;";
            return $"Server={server};Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5;Encrypt=True;";
        }

        private void BtnTestSql_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtServer.Text) || string.IsNullOrEmpty(txtDatabase.Text))
            { MessageBox.Show("Please enter Server and Database name!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            try
            {
                using SqlConnection conn = new(BuildSqlConnectionString());
                conn.Open();
                MessageBox.Show($"Connection successful!\n\nServer: {txtServer.Text}\nDatabase: {txtDatabase.Text}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                AppLogger.Success("SQL", "Test connection successful");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Connection failed!\n\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                AppLogger.Error("SQL", "Test failed: " + SanitizeLogMessage(ex.Message));
            }
        }

        private void BtnBrowseTable_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string cs = BuildSqlConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                { MessageBox.Show("Enter Server and Database first!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

                // Save current connection string so TableSelectWindow can use it
                Settings.Default.SqlServerName = txtServer.Text.Trim();
                Settings.Default.SqlDatabaseName = txtDatabase.Text.Trim();

                var dlg = new TableSelectWindow { Owner = this };
                dlg.ShowDialog();

                if (!string.IsNullOrWhiteSpace(dlg.SelectedTable))
                {
                    // If multiple selected, join with comma
                    if (dlg.SelectedTables.Count > 1)
                        txtTable.Text = string.Join(", ", dlg.SelectedTables);
                    else
                        txtTable.Text = dlg.SelectedTable;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not load tables:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnSaveSql_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtServer.Text) || string.IsNullOrEmpty(txtDatabase.Text) || string.IsNullOrEmpty(txtTable.Text))
            { MessageBox.Show("Please fill all fields!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            Settings.Default.SqlServerName = txtServer.Text.Trim();
            Settings.Default.SqlDatabaseName = txtDatabase.Text.Trim();
            Settings.Default.SqlTableName = txtTable.Text.Trim();
            Settings.Default.SqlAuthMode = rbSqlAuth.IsChecked == true ? "SQL" : "Windows";
            if (rbSqlAuth.IsChecked == true)
            { Settings.Default.SqlUsername = txtUsername.Text.Trim(); Settings.Default.SqlPassword = SecurityHelper.Encrypt(txtSqlPassword.Password); }
            else { Settings.Default.SqlUsername = ""; Settings.Default.SqlPassword = ""; }
            Settings.Default.Save();
            if (Application.Current.MainWindow is MainWindow mw) mw.RefreshSqlStatus();
            AppLogger.Success("SQL", "Database settings saved");
            MessageBox.Show("Database settings saved!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ═══════════════════════════════════════════════════
        //  TAB 3: SHIFT SETTINGS
        // ═══════════════════════════════════════════════════
        private void LoadShiftSettings()
        {
            for (int i = 0; i < 24; i++)
            { string t = i.ToString("00") + ":00"; cmbShiftAStart.Items.Add(t); cmbShiftBStart.Items.Add(t); cmbShiftCStart.Items.Add(t); }
            int a = Settings.Default.ShiftAStart, b = Settings.Default.ShiftBStart, c = Settings.Default.ShiftCStart;
            if (a == 0 && b == 0 && c == 0) { a = 6; b = 14; c = 22; }
            cmbShiftAStart.SelectedIndex = a; cmbShiftBStart.SelectedIndex = b; cmbShiftCStart.SelectedIndex = c;
            cmbShiftAStart.SelectionChanged += (s, ev) => UpdateShiftLabels();
            cmbShiftBStart.SelectionChanged += (s, ev) => UpdateShiftLabels();
            cmbShiftCStart.SelectionChanged += (s, ev) => UpdateShiftLabels();
            UpdateShiftLabels();
        }

        private void UpdateShiftLabels()
        {
            int a = cmbShiftAStart.SelectedIndex, b = cmbShiftBStart.SelectedIndex, c = cmbShiftCStart.SelectedIndex;
            lblShiftARange.Text = $"{a:00}:00 > {b:00}:00";
            lblShiftBRange.Text = $"{b:00}:00 > {c:00}:00";
            lblShiftCRange.Text = $"{c:00}:00 > {a:00}:00 (+1)";
        }

        private void BtnSaveShifts_Click(object sender, RoutedEventArgs e)
        {
            int a = cmbShiftAStart.SelectedIndex, b = cmbShiftBStart.SelectedIndex, c = cmbShiftCStart.SelectedIndex;
            if (a == b || b == c || a == c) { MessageBox.Show("Shift times cannot be same!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            Settings.Default.ShiftAStart = a; Settings.Default.ShiftBStart = b; Settings.Default.ShiftCStart = c;
            Settings.Default.Save();
            AppLogger.Success("Shift", $"Saved: A={a:00}, B={b:00}, C={c:00}");
            MessageBox.Show($"Shift settings saved!\n\nShift A: {a:00}:00-{b:00}:00\nShift B: {b:00}:00-{c:00}:00\nShift C: {c:00}:00-{a:00}:00", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ═══════════════════════════════════════════════════
        //  TAB 4: PREFERENCES & BACKUP
        // ═══════════════════════════════════════════════════
        private void BtnOpenPrefsBackup_Click(object sender, RoutedEventArgs e)
        {
            var window = new PreferencesBackupWindow { Owner = this };
            window.ShowDialog();
        }

        // ═══════════════════════════════════════════════════
        //  TAB 5: PAGE VISIBILITY
        // ═══════════════════════════════════════════════════
        private void LoadPageVisibility()
        {
            string vis = Settings.Default.PageVisibility ?? "";
            tglLiveData.IsChecked = IsVis(vis, "LiveData", true);
            tglTrends.IsChecked = IsVis(vis, "Trends", true);
            tglCustomData.IsChecked = IsVis(vis, "CustomData", true);
            tglShiftReport.IsChecked = IsVis(vis, "ShiftReport", true);
            tglCharts.IsChecked = IsVis(vis, "Charts", true);
            tglEmail.IsChecked = IsVis(vis, "Email", true);
            tglAutoReport.IsChecked = IsVis(vis, "AutoReport", true);
            tglGaugeDashboard.IsChecked = IsVis(vis, "GaugeDashboard", true);
            tglAnalytics.IsChecked = IsVis(vis, "Analytics", true);
            tglSensorHealth.IsChecked = IsVis(vis, "SensorHealth", true);
            tglDiagnostics.IsChecked = IsVis(vis, "Diagnostics", true);
        }

        private static bool IsVis(string s, string key, bool def)
        {
            if (string.IsNullOrWhiteSpace(s)) return def;
            foreach (var p in s.Split(';')) { var kv = p.Split('='); if (kv.Length == 2 && kv[0].Trim() == key) return bool.TryParse(kv[1].Trim(), out bool v) ? v : def; }
            return def;
        }

        private void BtnSaveVisibility_Click(object sender, RoutedEventArgs e)
        {
            string vis = $"LiveData={tglLiveData.IsChecked};Trends={tglTrends.IsChecked};CustomData={tglCustomData.IsChecked};" +
                         $"ShiftReport={tglShiftReport.IsChecked};Charts={tglCharts.IsChecked};Email={tglEmail.IsChecked};AutoReport={tglAutoReport.IsChecked};" +
                         $"GaugeDashboard={tglGaugeDashboard.IsChecked};Analytics={tglAnalytics.IsChecked};SensorHealth={tglSensorHealth.IsChecked};Diagnostics={tglDiagnostics.IsChecked}";
            Settings.Default.PageVisibility = vis; Settings.Default.Save();
            if (Application.Current.MainWindow is MainWindow mw) mw.ApplyPageVisibility();
            AppLogger.Info("Settings", "Page visibility updated");
            MessageBox.Show("Page visibility saved! Changes applied.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ═══════════════════════════════════════════════════
        //  TAB 6: VALUE MODE
        // ═══════════════════════════════════════════════════
        private void LoadValueModes()
        {
            try
            {
                Dictionary<string, string> modes = new();
                string raw = Settings.Default.ColumnValueModes ?? "";
                if (!string.IsNullOrWhiteSpace(raw))
                    foreach (string pair in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    { var kv = pair.Split('=', 2); if (kv.Length == 2) modes[kv[0].Trim()] = kv[1].Trim().ToUpper(); }

                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                { pnlValueColumns.Children.Add(new TextBlock { Text = "SQL not configured. Configure SQL first.", Foreground = new SolidColorBrush(Color.FromRgb(42, 64, 96)), FontSize = 12, Margin = new Thickness(0, 10, 0, 0) }); return; }

                using SqlConnection conn = new(cs); conn.Open();
                DataTable schema = new(); using (SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn)) sda.Fill(schema);

                int idx = 0;
                foreach (DataColumn col in schema.Columns)
                {
                    if (col.DataType == typeof(DateTime)) continue;
                    bool isNum = col.DataType == typeof(decimal) || col.DataType == typeof(double) || col.DataType == typeof(float) || col.DataType == typeof(int) || col.DataType == typeof(long) || col.DataType == typeof(short);
                    if (!isNum) continue;

                    string bgHex = idx % 2 == 0 ? "#0e1428" : "#0e1428";
                    var row = new Border { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex)!), BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(3), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 4) };
                    var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                    var lbl = new TextBlock { Text = col.ColumnName, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(lbl, 0); g.Children.Add(lbl);
                    var cmb = new ComboBox { Width = 130, Height = 30, FontSize = 12, FontWeight = FontWeights.Bold, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
                    cmb.Items.Add("LAST Value"); cmb.Items.Add("AVG Value");
                    string mode = modes.ContainsKey(col.ColumnName) ? modes[col.ColumnName] : "LAST";
                    cmb.SelectedIndex = mode == "AVG" ? 1 : 0;
                    Grid.SetColumn(cmb, 1); g.Children.Add(cmb);
                    row.Child = g; pnlValueColumns.Children.Add(row);
                    _valueCombos[col.ColumnName] = cmb;
                    idx++;
                }
                if (idx == 0) pnlValueColumns.Children.Add(new TextBlock { Text = "No numeric columns found.", Foreground = new SolidColorBrush(Color.FromRgb(42, 64, 96)), FontSize = 12 });
            }
            catch (Exception ex) { pnlValueColumns.Children.Add(new TextBlock { Text = "Error: " + ex.Message, Foreground = new SolidColorBrush(Color.FromRgb(244, 114, 182)), FontSize = 11, TextWrapping = TextWrapping.Wrap }); }
        }

        private void BtnSetAllAvg_Click(object sender, RoutedEventArgs e) { foreach (var c in _valueCombos.Values) c.SelectedIndex = 1; }
        private void BtnSetAllLast_Click(object sender, RoutedEventArgs e) { foreach (var c in _valueCombos.Values) c.SelectedIndex = 0; }

        private void BtnSaveValueModes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<string> pairs = new();
                foreach (var kvp in _valueCombos) pairs.Add($"{kvp.Key}={(kvp.Value.SelectedIndex == 1 ? "AVG" : "LAST")}");
                Settings.Default.ColumnValueModes = string.Join(";", pairs); Settings.Default.Save();
                MessageBox.Show("Value selection modes saved!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show("Error: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        // ═══════════════════════════════════════════════════
        //  TAB 7: LOGS
        // ═══════════════════════════════════════════════════
        private void LoadLogs() => dgLogs.ItemsSource = AppLogger.GetLogs().OrderByDescending(l => l.Timestamp).ToList();
        private void BtnRefreshLogs_Click(object sender, RoutedEventArgs e) => LoadLogs();
        private void BtnClearLogs_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Clear all logs?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            { AppLogger.Clear(); LoadLogs(); }
        }

        // ═══════════════════════════════════════════════════
        //  TAB 8: SMS ALERTS
        // ═══════════════════════════════════════════════════
        private void LoadSmsSettings()
        {
            RefreshSmsRulesGrid();
        }

        private void RefreshSmsRulesGrid()
        {
            dgSmsRules.ItemsSource = null;
            dgSmsRules.ItemsSource = AlertService.GetRules();
        }

        private void BtnAddSmsRule_Click(object sender, RoutedEventArgs e)
        {
            var rule = new AlertService.AlertRule
            {
                SensorName = "SensorName",
                Condition = "Above",
                Threshold = 100,
                CooldownMinutes = 5,
                IsEnabled = true
            };
            AlertService.AddRule(rule);
            RefreshSmsRulesGrid();
        }

        private async void BtnTestSms_Click(object sender, RoutedEventArgs e)
        {
            lblSmsStatus.Text = "Sending...";
            var config = new AlertService.SmsConfig
            {
                IsEnabled = chkSmsEnabled.IsChecked ?? false,
                AccountSid = txtTwilioSid.Text?.Trim() ?? "",
                AuthToken = txtTwilioToken.Password ?? "",
                FromNumber = txtSmsFrom.Text?.Trim() ?? "",
                ToNumbers = (txtSmsTo.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray()
            };
            AlertService.Configure(config);
            var (success, message) = await AlertService.TestConnectionAsync();
            lblSmsStatus.Text = message;
        }

        private void BtnSaveSms_Click(object sender, RoutedEventArgs e)
        {
            var config = new AlertService.SmsConfig
            {
                IsEnabled = chkSmsEnabled.IsChecked ?? false,
                AccountSid = txtTwilioSid.Text?.Trim() ?? "",
                AuthToken = txtTwilioToken.Password ?? "",
                FromNumber = txtSmsFrom.Text?.Trim() ?? "",
                ToNumbers = (txtSmsTo.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray()
            };
            AlertService.Configure(config);
            AppLogger.Success("SMS", "SMS settings saved");
            lblSmsStatus.Text = "Saved!";
        }

        // ═══════════════════════════════════════════════════
        //  TAB 10: REPORT COMPARISON
        // ═══════════════════════════════════════════════════
        private void BtnReportComparison_Click(object sender, RoutedEventArgs e)
        {
            var window = new ReportComparisonWindow { Owner = this };
            window.ShowDialog();
        }

        private static string SanitizeLogMessage(string msg)
        {
            return System.Text.RegularExpressions.Regex.Replace(msg,
                @"(Password|pwd|User Id|uid)\s*=\s*[^;]+",
                "$1=***", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
    }
}
