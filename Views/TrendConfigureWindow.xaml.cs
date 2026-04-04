using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Views
{
    public partial class TrendConfigureWindow : Window
    {
        public bool WasSaved { get; private set; }
        private ObservableCollection<TrendSensorConfig> _sensors = new();
        private string _dateTimeColumn = "";

        private readonly List<CheckBox> _chkEnabled = new();
        private readonly List<TextBox> _txtDisplayName = new();
        private readonly List<TextBox> _txtUnit = new();
        private readonly List<TextBox> _txtMin = new();
        private readonly List<TextBox> _txtMax = new();
        private readonly List<TextBox> _txtHighAlarm = new();
        private readonly List<TextBox> _txtLowAlarm = new();
        private readonly List<Border> _colorPreviews = new();
        private readonly List<Border> _traceLines = new();
        private readonly List<string> _colorValues = new();

        public TrendConfigureWindow()
        {
            InitializeComponent();
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (System.IO.File.Exists(p))
                    Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(p));
            }
            catch { }
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // Load existing settings
            TrendSettingsManager.ClearCache();
            var data = TrendSettingsManager.Load();

            if (!string.IsNullOrWhiteSpace(data.TrendDbServer))
                txtServer.Text = data.TrendDbServer;
            if (!string.IsNullOrWhiteSpace(data.TrendDbName))
                txtDatabase.Text = data.TrendDbName;
            if (!string.IsNullOrWhiteSpace(data.TableName))
                txtTable.Text = data.TableName;

            if (data.TrendDbAuthMode == "SQL")
            {
                rbSqlAuth.IsChecked = true;
                if (!string.IsNullOrWhiteSpace(data.TrendDbUsername))
                    txtUsername.Text = data.TrendDbUsername;
                if (!string.IsNullOrWhiteSpace(data.TrendDbPassword))
                    txtPassword.Password = SecurityHelper.Decrypt(data.TrendDbPassword);
            }

            _dateTimeColumn = data.DateTimeColumn ?? "";
            UpdateAuthFields();

            // If already configured, auto-load sensors
            if (data.TrendDbConfigured && !string.IsNullOrWhiteSpace(data.TableName))
            {
                if (data.Sensors.Count > 0)
                {
                    _sensors = new ObservableCollection<TrendSensorConfig>(data.Sensors);
                    BuildSensorGrid();
                    lblStatus.Text = "Config loaded";
                    lblFooter.Text = $"{_sensors.Count} sensors configured";
                }
                else
                {
                    LoadSensorColumns();
                    BuildSensorGrid();
                }
            }
        }

        private void RbAuth_Checked(object sender, RoutedEventArgs e) => UpdateAuthFields();

        private void UpdateAuthFields()
        {
            if (rbSqlAuth == null) return;
            bool isSql = rbSqlAuth.IsChecked == true;
            var vis = isSql ? Visibility.Visible : Visibility.Collapsed;
            lblUsername.Visibility = vis;
            borderUsername.Visibility = vis;
            lblPassword.Visibility = vis;
            borderPassword.Visibility = vis;
        }

        private string BuildConnectionString()
        {
            string server = txtServer.Text.Trim();
            string database = txtDatabase.Text.Trim();

            if (rbSqlAuth.IsChecked == true)
                return $"Server={server};Database={database};" +
                       $"User Id={txtUsername.Text.Trim()};Password={txtPassword.Password};" +
                       $"TrustServerCertificate=True;Connect Timeout=5;Encrypt=True;";

            return $"Server={server};Database={database};" +
                   $"Integrated Security=True;TrustServerCertificate=True;" +
                   $"Connect Timeout=5;Encrypt=True;";
        }

        private void BtnVerify_Click(object sender, RoutedEventArgs e)
        {
            lblStatus.Text = "";
            if (string.IsNullOrWhiteSpace(txtServer.Text) || string.IsNullOrWhiteSpace(txtDatabase.Text))
            {
                lblStatus.Text = "Enter Server & DB!";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                return;
            }

            try
            {
                using SqlConnection conn = new(BuildConnectionString());
                conn.Open();
                lblStatus.Text = "Connected!";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(158, 206, 106));
                AppLogger.Success("TrendConfigure", "Connection verified");
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Failed!";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                MessageBox.Show("Connection failed!\n\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnLoadTable_Click(object sender, RoutedEventArgs e)
        {
            lblStatus.Text = "";
            if (string.IsNullOrWhiteSpace(txtServer.Text) || string.IsNullOrWhiteSpace(txtDatabase.Text) || string.IsNullOrWhiteSpace(txtTable.Text))
            {
                lblStatus.Text = "Fill all fields!";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                return;
            }

            lblStatus.Text = "Connecting...";
            lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(224, 175, 104));

            try
            {
                string cs = BuildConnectionString();
                string tableName = txtTable.Text.Trim();

                // Connect and verify table
                using (SqlConnection testConn = new(cs))
                {
                    testConn.Open();

                    // Use bracket-safe table name
                    string safeTable = tableName.Replace("]", "]]");
                    using (SqlCommand cmd = new($"SELECT COUNT(*) FROM [{safeTable}]", testConn))
                    {
                        int rowCount = Convert.ToInt32(cmd.ExecuteScalar());
                        lblFooter.Text = $"Table: {tableName} | {rowCount} rows";
                    }
                }

                // Save connection settings
                TrendSettingsManager.ClearCache();
                var data = TrendSettingsManager.Load();
                data.TrendDbServer = txtServer.Text.Trim();
                data.TrendDbName = txtDatabase.Text.Trim();
                data.TableName = tableName;
                data.TrendDbAuthMode = rbSqlAuth.IsChecked == true ? "SQL" : "Windows";
                data.TrendDbUsername = rbSqlAuth.IsChecked == true ? txtUsername.Text.Trim() : "";
                data.TrendDbPassword = rbSqlAuth.IsChecked == true ? SecurityHelper.Encrypt(txtPassword.Password) : "";
                data.TrendDbConfigured = true;
                TrendSettingsManager.Save(data);
                TrendSettingsManager.ClearCache();

                // Load columns from the verified connection
                LoadSensorColumnsDirect(cs, tableName);
                BuildSensorGrid();

                if (_sensors.Count > 0)
                {
                    lblStatus.Text = $"Loaded {_sensors.Count} sensors!";
                    lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(158, 206, 106));
                }
                else
                {
                    lblStatus.Text = "No columns found!";
                    lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                    MessageBox.Show($"Connected to '{tableName}' but found no usable columns.\n\nCheck that the table has columns.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Load failed!";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                MessageBox.Show("Failed to load table:\n\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadSensorColumns()
        {
            LoadSensorColumnsDirect(BuildConnectionString(), txtTable.Text.Trim());
        }

        private void LoadSensorColumnsDirect(string cs, string tableName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(cs) || string.IsNullOrWhiteSpace(tableName)) return;
                using SqlConnection conn = new(cs); conn.Open();

                // Load sample data - use bracket-safe table name
                string safeTable = tableName.Replace("]", "]]");
                DataTable sampleData = new();
                using (SqlDataAdapter da = new($"SELECT TOP 500 * FROM [{safeTable}]", conn))
                    da.Fill(sampleData);

                // If no rows, get schema only
                if (sampleData.Rows.Count == 0)
                {
                    using SqlDataAdapter da2 = new($"SELECT TOP 0 * FROM [{safeTable}]", conn);
                    da2.Fill(sampleData);
                }

                // Load existing sensor settings
                TrendSettingsManager.ClearCache();
                var existingSettings = TrendSettingsManager.Load();
                var existingSensors = new Dictionary<string, TrendSensorConfig>(StringComparer.OrdinalIgnoreCase);
                if (existingSettings.TableName == tableName)
                    foreach (var s in existingSettings.Sensors)
                        existingSensors[s.ColumnName] = s;

                int colorIndex = 0;
                _sensors.Clear();

                // Detect DateTime column
                _dateTimeColumn = "";
                foreach (DataColumn col in sampleData.Columns)
                    if (col.DataType == typeof(DateTime)) { _dateTimeColumn = col.ColumnName; break; }

                // Check if data is ROW-based (has TagName + Value columns)
                string? tagCol = null;
                string? valCol = null;
                foreach (DataColumn col in sampleData.Columns)
                {
                    string name = col.ColumnName.ToLower();
                    if (name.Contains("tag") && name.Contains("name")) tagCol = col.ColumnName;
                    else if (name == "tagname" || name == "tag_name" || name == "sensor" || name == "sensorname") tagCol = col.ColumnName;
                    if (name == "value" || name == "val" || name == "reading" || name == "data") valCol = col.ColumnName;
                }

                bool isRowBased = tagCol != null && valCol != null && tagCol != _dateTimeColumn;

                if (isRowBased)
                {
                    // ROW-BASED: Unique TagName values become sensors
                    var uniqueTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (DataRow row in sampleData.Rows)
                    {
                        if (row[tagCol!] != DBNull.Value)
                        {
                            string tagName = row[tagCol!].ToString()?.Trim() ?? "";
                            if (!string.IsNullOrWhiteSpace(tagName))
                                uniqueTags.Add(tagName);
                        }
                    }

                    foreach (string tagName in uniqueTags.OrderBy(t => t))
                    {
                        if (existingSensors.TryGetValue(tagName, out var existing))
                        {
                            _sensors.Add(new TrendSensorConfig
                            {
                                ColumnName = existing.ColumnName,
                                DisplayName = existing.DisplayName,
                                Unit = existing.Unit,
                                MinValue = existing.MinValue,
                                MaxValue = existing.MaxValue,
                                HighAlarm = existing.HighAlarm,
                                LowAlarm = existing.LowAlarm,
                                ColorHex = existing.ColorHex,
                                IsEnabled = existing.IsEnabled,
                                LineThickness = existing.LineThickness,
                                YAxisIndex = existing.YAxisIndex
                            });
                        }
                        else
                        {
                            _sensors.Add(new TrendSensorConfig
                            {
                                ColumnName = tagName,
                                DisplayName = tagName,
                                Unit = "",
                                MinValue = 0,
                                MaxValue = 100,
                                HighAlarm = double.NaN,
                                LowAlarm = double.NaN,
                                ColorHex = TrendSettingsManager.GetDefaultColor(colorIndex),
                                IsEnabled = true,
                                LineThickness = 2.0
                            });
                            colorIndex++;
                        }
                    }

                    lblFooter.Text = $"Row-based: {uniqueTags.Count} tags found (Tag: {tagCol}, Value: {valCol})";
                }
                else
                {
                    // COLUMN-BASED: Each column is a sensor
                    foreach (DataColumn col in sampleData.Columns)
                    {
                        if (col.ColumnName == _dateTimeColumn) continue;

                        bool isNumeric = col.DataType == typeof(decimal) || col.DataType == typeof(double) ||
                            col.DataType == typeof(float) || col.DataType == typeof(int) ||
                            col.DataType == typeof(long) || col.DataType == typeof(short) ||
                            col.DataType == typeof(byte);

                        if (existingSensors.TryGetValue(col.ColumnName, out var existing))
                        {
                            _sensors.Add(new TrendSensorConfig
                            {
                                ColumnName = existing.ColumnName,
                                DisplayName = existing.DisplayName,
                                Unit = existing.Unit,
                                MinValue = existing.MinValue,
                                MaxValue = existing.MaxValue,
                                HighAlarm = existing.HighAlarm,
                                LowAlarm = existing.LowAlarm,
                                ColorHex = existing.ColorHex,
                                IsEnabled = existing.IsEnabled && isNumeric,
                                LineThickness = existing.LineThickness,
                                YAxisIndex = existing.YAxisIndex
                            });
                        }
                        else
                        {
                            _sensors.Add(new TrendSensorConfig
                            {
                                ColumnName = col.ColumnName,
                                DisplayName = col.ColumnName,
                                Unit = "",
                                MinValue = 0,
                                MaxValue = 100,
                                HighAlarm = double.NaN,
                                LowAlarm = double.NaN,
                                ColorHex = TrendSettingsManager.GetDefaultColor(colorIndex),
                                IsEnabled = isNumeric,
                                LineThickness = 2.0
                            });
                            colorIndex++;
                        }
                    }

                    lblFooter.Text = $"Column-based: {_sensors.Count} columns found";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading columns:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BuildSensorGrid()
        {
            gridSensors.Children.Clear(); gridSensors.ColumnDefinitions.Clear(); gridSensors.RowDefinitions.Clear();
            _chkEnabled.Clear(); _txtDisplayName.Clear(); _txtUnit.Clear();
            _txtMin.Clear(); _txtMax.Clear(); _txtHighAlarm.Clear(); _txtLowAlarm.Clear();
            _colorPreviews.Clear(); _traceLines.Clear(); _colorValues.Clear();

            if (_sensors.Count == 0) return;

            int[] widths = { 40, 38, 35, 135, 130, 70, 65, 65, 80, 80, 90 };
            string[] headers = { "Sr.", "On", "Trace", "Sensor Name", "Display Name", "Unit", "Min", "Max", "High Alarm", "Low Alarm", "Color" };

            for (int c = 0; c < widths.Length; c++)
                gridSensors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[c]) });

            gridSensors.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            for (int c = 0; c < headers.Length; c++)
            {
                var border = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(8, 12, 26)),
                    BorderThickness = new Thickness(0, 0, 1, 1)
                };
                border.Child = new TextBlock { Text = headers[c], Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(border, 0); Grid.SetColumn(border, c); gridSensors.Children.Add(border);
            }

            for (int si = 0; si < _sensors.Count; si++)
            {
                var sensor = _sensors[si];
                gridSensors.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
                int row = si + 1;

                var sColor = Color.FromRgb(96, 165, 250);
                try { sColor = (Color)ColorConverter.ConvertFromString(sensor.ColorHex); } catch { }

                var rowBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(si % 2 == 0 ? "#0C1220" : "#0E1830"));

                AddCellBorder(row, 0, rowBg); AddCenteredBoldText((si + 1).ToString(), row, 0);
                AddCellBorder(row, 1, rowBg);
                var chk = new CheckBox { IsChecked = sensor.IsEnabled, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(chk, row); Grid.SetColumn(chk, 1); gridSensors.Children.Add(chk); _chkEnabled.Add(chk);

                AddCellBorder(row, 2, rowBg);
                var trace = new Border { Width = 22, Height = 4, Background = new SolidColorBrush(sColor), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(trace, row); Grid.SetColumn(trace, 2); gridSensors.Children.Add(trace); _traceLines.Add(trace);

                AddCellBorder(row, 3, rowBg); AddCenteredBoldText(sensor.ColumnName, row, 3);

                _txtDisplayName.Add(MakeEditBox(sensor.DisplayName, row, 4, rowBg));
                _txtUnit.Add(MakeEditBox(sensor.Unit, row, 5, rowBg));
                _txtMin.Add(MakeEditBox(sensor.MinValue.ToString(), row, 6, rowBg));
                _txtMax.Add(MakeEditBox(sensor.MaxValue.ToString(), row, 7, rowBg));
                _txtHighAlarm.Add(MakeEditBox(double.IsNaN(sensor.HighAlarm) ? "NaN" : sensor.HighAlarm.ToString(), row, 8, rowBg));
                _txtLowAlarm.Add(MakeEditBox(double.IsNaN(sensor.LowAlarm) ? "NaN" : sensor.LowAlarm.ToString(), row, 9, rowBg));

                AddCellBorder(row, 10, rowBg);
                _colorValues.Add(sensor.ColorHex);

                var colorPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var colorPreview = new Border { Width = 28, Height = 18, Background = new SolidColorBrush(sColor), CornerRadius = new CornerRadius(3), BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) };
                _colorPreviews.Add(colorPreview);

                var pickBtn = new Button { Content = "Pick", Width = 40, Height = 22, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(96, 165, 250)), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Tag = si };
                pickBtn.Click += PickColor_Click;

                colorPanel.Children.Add(colorPreview); colorPanel.Children.Add(pickBtn);
                Grid.SetRow(colorPanel, row); Grid.SetColumn(colorPanel, 10); gridSensors.Children.Add(colorPanel);
            }
        }

        private void PickColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not int idx) return;

            var pickerWin = new Window { Title = $"Pick Color — {_sensors[idx].ColumnName}", Width = 520, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, ResizeMode = ResizeMode.NoResize, Background = new SolidColorBrush(Color.FromRgb(10, 16, 32)) };
            var mainStack = new StackPanel { Margin = new Thickness(15, 10, 15, 10) };
            mainStack.Children.Add(new TextBlock { Text = $"Choose color for: {_sensors[idx].ColumnName}", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)), Margin = new Thickness(0, 0, 0, 10) });

            var sv = new ScrollViewer { MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var wp = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };

            for (int g = 0; g <= 255; g += 13) AddColorCell(wp, Color.FromRgb((byte)Math.Min(255, g), (byte)Math.Min(255, g), (byte)Math.Min(255, g)), pickerWin);
            for (double sat = 1.0; sat >= 0.3; sat -= 0.15)
                for (double val = 1.0; val >= 0.25; val -= 0.15)
                    for (int hue = 0; hue < 360; hue += 6)
                        AddColorCell(wp, HsvToColor(hue, sat, val), pickerWin);

            sv.Content = wp; mainStack.Children.Add(sv);

            var cs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            cs.Children.Add(new TextBlock { Text = "Hex: ", FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)) });
            var txtC = new TextBox { Width = 110, Height = 30, Text = _colorValues[idx], FontSize = 13, FontWeight = FontWeights.Bold, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            cs.Children.Add(txtC);
            var cp = new Border { Width = 30, Height = 30, Margin = new Thickness(8, 0, 0, 0), CornerRadius = new CornerRadius(4), BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)), BorderThickness = new Thickness(1) };
            try { cp.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_colorValues[idx])); } catch { }
            txtC.TextChanged += (s2, ev2) => { try { cp.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(txtC.Text.Trim())); } catch { } };
            cs.Children.Add(cp);
            var ab = new Button { Content = "Apply", Width = 70, Height = 30, Margin = new Thickness(10, 0, 0, 0), Background = new SolidColorBrush(Color.FromRgb(8, 12, 26)), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontSize = 12, FontWeight = FontWeights.Bold, Cursor = System.Windows.Input.Cursors.Hand };
            ab.Click += (s2, ev2) => { string hex = txtC.Text.Trim(); if (!hex.StartsWith("#")) hex = "#" + hex; try { ColorConverter.ConvertFromString(hex); pickerWin.Tag = hex; pickerWin.DialogResult = true; pickerWin.Close(); } catch { MessageBox.Show("Invalid color!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); } };
            cs.Children.Add(ab); mainStack.Children.Add(cs);

            pickerWin.Content = mainStack; pickerWin.ShowDialog();

            if (pickerWin.DialogResult == true && pickerWin.Tag is string newColor)
            {
                _colorValues[idx] = newColor;
                try
                {
                    var nc = (Color)ColorConverter.ConvertFromString(newColor);
                    _colorPreviews[idx].Background = new SolidColorBrush(nc);
                    _traceLines[idx].Background = new SolidColorBrush(nc);
                }
                catch { }
            }
        }

        private void AddColorCell(WrapPanel panel, Color clr, Window pickerWin)
        {
            string hex = $"#{clr.R:X2}{clr.G:X2}{clr.B:X2}";
            var cell = new Border { Width = 18, Height = 18, Margin = new Thickness(1), Background = new SolidColorBrush(clr), CornerRadius = new CornerRadius(2), Cursor = System.Windows.Input.Cursors.Hand, BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Tag = hex };
            cell.MouseLeftButtonDown += (s, ev) => { pickerWin.Tag = (string)((Border)s).Tag; pickerWin.DialogResult = true; pickerWin.Close(); };
            cell.MouseEnter += (s, ev) => ((Border)s).BorderBrush = Brushes.White;
            cell.MouseLeave += (s, ev) => ((Border)s).BorderBrush = Brushes.Transparent;
            panel.Children.Add(cell);
        }

        private static Color HsvToColor(double hue, double sat, double val)
        {
            double c = val * sat, x = c * (1 - Math.Abs((hue / 60.0) % 2 - 1)), m = val - c;
            double r = 0, g = 0, b = 0;
            if (hue < 60) { r = c; g = x; } else if (hue < 120) { r = x; g = c; } else if (hue < 180) { g = c; b = x; } else if (hue < 240) { g = x; b = c; } else if (hue < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Min(255, (r + m) * 255), (byte)Math.Min(255, (g + m) * 255), (byte)Math.Min(255, (b + m) * 255));
        }

        private void AddCellBorder(int row, int col, SolidColorBrush bg)
        { var b = new Border { Background = bg, BorderBrush = new SolidColorBrush(Color.FromRgb(22, 32, 64)), BorderThickness = new Thickness(0, 0, 1, 1) }; Grid.SetRow(b, row); Grid.SetColumn(b, col); gridSensors.Children.Add(b); }

        private void AddCenteredBoldText(string text, int row, int col)
        { var tb = new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; Grid.SetRow(tb, row); Grid.SetColumn(tb, col); gridSensors.Children.Add(tb); }

        private TextBox MakeEditBox(string text, int row, int col, SolidColorBrush bg)
        { AddCellBorder(row, col, bg); var txt = new TextBox { Text = text, FontWeight = FontWeights.Bold, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(232, 240, 255)), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(4, 0, 4, 0) }; Grid.SetRow(txt, row); Grid.SetColumn(txt, col); gridSensors.Children.Add(txt); return txt; }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            // Validate
            if (string.IsNullOrWhiteSpace(txtServer.Text) || string.IsNullOrWhiteSpace(txtDatabase.Text) || string.IsNullOrWhiteSpace(txtTable.Text))
            {
                MessageBox.Show("Please fill Server, Database and Table name!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Read sensor values
            for (int i = 0; i < _sensors.Count; i++)
            {
                _sensors[i].IsEnabled = _chkEnabled[i].IsChecked == true;
                _sensors[i].DisplayName = _txtDisplayName[i].Text.Trim();
                _sensors[i].Unit = _txtUnit[i].Text.Trim();
                if (double.TryParse(_txtMin[i].Text, out double mn)) _sensors[i].MinValue = mn;
                if (double.TryParse(_txtMax[i].Text, out double mx)) _sensors[i].MaxValue = mx;
                _sensors[i].HighAlarm = double.TryParse(_txtHighAlarm[i].Text, out double ha) ? ha : double.NaN;
                _sensors[i].LowAlarm = double.TryParse(_txtLowAlarm[i].Text, out double la) ? la : double.NaN;
                _sensors[i].ColorHex = _colorValues[i];
            }

            // Save everything
            TrendSettingsManager.ClearCache();
            var data = TrendSettingsManager.Load();

            data.TrendDbServer = txtServer.Text.Trim();
            data.TrendDbName = txtDatabase.Text.Trim();
            data.TableName = txtTable.Text.Trim();
            data.TrendDbAuthMode = rbSqlAuth.IsChecked == true ? "SQL" : "Windows";
            data.TrendDbUsername = rbSqlAuth.IsChecked == true ? txtUsername.Text.Trim() : "";
            data.TrendDbPassword = rbSqlAuth.IsChecked == true ? SecurityHelper.Encrypt(txtPassword.Password) : "";
            data.TrendDbConfigured = true;
            data.DateTimeColumn = _dateTimeColumn;
            data.Sensors = _sensors.ToList();

            TrendSettingsManager.ClearCache();
            TrendSettingsManager.Save(data);
            TrendSettingsManager.ClearCache();

            Settings.Default.TrendTableName = txtTable.Text.Trim();
            Settings.Default.Save();

            WasSaved = true;
            AppLogger.Success("TrendConfigure", $"Saved {_sensors.Count(s => s.IsEnabled)} sensors for {txtTable.Text.Trim()}");
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
    }
}
