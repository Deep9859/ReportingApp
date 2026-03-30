using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;

namespace ReportingApp
{
    public partial class ValueSelectionWindow : Window
    {
        private readonly Dictionary<string, ComboBox> _columnCombos = new();
        private readonly Dictionary<string, string> _currentModes = new();

        public ValueSelectionWindow()
        {
            InitializeComponent();
            LoadCurrentModes();
            LoadColumnsFromSql();
        }

        // ─── Load saved modes from settings ───────────────────
        private void LoadCurrentModes()
        {
            try
            {
                string raw = Settings.Default.ColumnValueModes ?? "";
                if (string.IsNullOrWhiteSpace(raw)) return;
                foreach (string pair in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] kv = pair.Split('=', 2);
                    if (kv.Length == 2)
                        _currentModes[kv[0].Trim()] = kv[1].Trim().ToUpper();
                }
            }
            catch { }
        }

        // ─── Load numeric columns from SQL table ──────────────
        private void LoadColumnsFromSql()
        {
            try
            {
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    ShowMessage("SQL settings incomplete. Please configure SQL settings first.");
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                DataTable schema = new();
                using (SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn))
                    sda.Fill(schema);

                int index = 0;
                foreach (DataColumn col in schema.Columns)
                {
                    // Skip DateTime columns
                    if (col.DataType == typeof(DateTime)) continue;

                    // Only numeric columns
                    bool isNumeric = col.DataType == typeof(decimal) ||
                                     col.DataType == typeof(double) ||
                                     col.DataType == typeof(float) ||
                                     col.DataType == typeof(int) ||
                                     col.DataType == typeof(long) ||
                                     col.DataType == typeof(short);
                    if (!isNumeric) continue;

                    AddColumnRow(col.ColumnName, index);
                    index++;
                }

                if (index == 0)
                    ShowMessage("No numeric columns found in table.");
            }
            catch (Exception ex)
            {
                ShowMessage("Error loading columns: " + ex.Message);
            }
        }

        // ─── Add a row for each column ────────────────────────
        private void AddColumnRow(string columnName, int index)
        {
            string bgColor = index % 2 == 0 ? "#0c1224" : "#0e1428";

            Border rowBorder = new()
            {
                Background = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString(bgColor)!),
                BorderBrush = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#B0C4DE")!),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 4)
            };

            Grid rowGrid = new();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

            // Column name label
            TextBlock lbl = new()
            {
                Text = columnName,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#162040")!),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            rowGrid.Children.Add(lbl);

            // ComboBox for AVG / LAST
            ComboBox cmb = new()
            {
                Width = 140,
                Height = 32,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            cmb.Items.Add("LAST Value");
            cmb.Items.Add("AVG Value");

            // Set saved mode or default to LAST
            string mode = _currentModes.ContainsKey(columnName)
                ? _currentModes[columnName] : "LAST";
            cmb.SelectedIndex = mode == "AVG" ? 1 : 0;

            Grid.SetColumn(cmb, 1);
            rowGrid.Children.Add(cmb);

            rowBorder.Child = rowGrid;
            pnlColumns.Children.Add(rowBorder);

            _columnCombos[columnName] = cmb;
        }

        private void ShowMessage(string message)
        {
            TextBlock msg = new()
            {
                Text = message,
                FontSize = 13,
                Foreground = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#888888")!),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 30, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            pnlColumns.Children.Add(msg);
        }

        // ─── Set All AVG ──────────────────────────────────────
        private void BtnSetAllAvg_Click(object sender, RoutedEventArgs e)
        {
            foreach (var cmb in _columnCombos.Values)
                cmb.SelectedIndex = 1; // AVG Value
        }

        // ─── Set All LAST ─────────────────────────────────────
        private void BtnSetAllLast_Click(object sender, RoutedEventArgs e)
        {
            foreach (var cmb in _columnCombos.Values)
                cmb.SelectedIndex = 0; // LAST Value
        }

        // ─── Save ─────────────────────────────────────────────
        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<string> pairs = new();
                foreach (var kvp in _columnCombos)
                {
                    string mode = kvp.Value.SelectedIndex == 1 ? "AVG" : "LAST";
                    pairs.Add($"{kvp.Key}={mode}");
                }

                Settings.Default.ColumnValueModes = string.Join(";", pairs);
                Settings.Default.Save();

                MessageBox.Show("Value selection modes saved successfully!",
                    "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error saving: " + ex.Message,
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─── Cancel ───────────────────────────────────────────
        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        // ─── Static Helper: Get mode for a column ─────────────
        public static string GetColumnMode(string columnName)
        {
            try
            {
                string raw = Settings.Default.ColumnValueModes ?? "";
                if (string.IsNullOrWhiteSpace(raw)) return "LAST";
                foreach (string pair in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] kv = pair.Split('=', 2);
                    if (kv.Length == 2 && kv[0].Trim().Equals(columnName, StringComparison.OrdinalIgnoreCase))
                        return kv[1].Trim().ToUpper();
                }
            }
            catch { }
            return "LAST";
        }

        // ─── Static Helper: Get all modes as dictionary ───────
        public static Dictionary<string, string> GetAllColumnModes()
        {
            Dictionary<string, string> modes = new();
            try
            {
                string raw = Settings.Default.ColumnValueModes ?? "";
                if (string.IsNullOrWhiteSpace(raw)) return modes;
                foreach (string pair in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] kv = pair.Split('=', 2);
                    if (kv.Length == 2)
                        modes[kv[0].Trim()] = kv[1].Trim().ToUpper();
                }
            }
            catch { }
            return modes;
        }
    }
}
