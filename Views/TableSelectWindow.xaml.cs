using System;
using System.Windows;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class TableSelectWindow : Window
    {
        public string SelectedTable { get; private set; } = "";

        public TableSelectWindow()
        {
            InitializeComponent();
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.ico");
                if (System.IO.File.Exists(p)) Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(p));
            }
            catch { }
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadTablesFromDatabase();
        }

        private void LoadTablesFromDatabase()
        {
            try
            {
                // Try trending DB first, then reporting DB
                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    cs = MainWindow.BuildConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                {
                    lblStatus.Text = "No database configured!";
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                // Load tables and views
                string query = @"
                    SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
                    WHERE TABLE_TYPE = 'BASE TABLE'
                    UNION
                    SELECT TABLE_NAME FROM INFORMATION_SCHEMA.VIEWS
                    ORDER BY TABLE_NAME";

                using SqlCommand cmd = new(query, conn);
                using SqlDataReader reader = cmd.ExecuteReader();

                int count = 0;
                string savedTable = Settings.Default.TrendTableName ?? "";
                int selectedIdx = -1;

                while (reader.Read())
                {
                    string tableName = reader.GetString(0);
                    cmbTables.Items.Add(tableName);

                    if (tableName.Equals(savedTable, StringComparison.OrdinalIgnoreCase))
                        selectedIdx = count;

                    count++;
                }

                if (selectedIdx >= 0)
                    cmbTables.SelectedIndex = selectedIdx;
                else if (cmbTables.Items.Count > 0)
                    cmbTables.SelectedIndex = 0;

                lblStatus.Text = $"{count} tables/views found";
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Failed to load tables";
                lblError.Text = ex.Message;
                AppLogger.Error("TableSelect", "Failed to load tables: " + ex.Message);
            }
        }

        private void BtnSelect_Click(object sender, RoutedEventArgs e)
        {
            lblError.Text = "";

            string table = cmbTables.Text?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(table))
            { lblError.Text = "Please select a table!"; return; }

            if (!MainWindow.IsSafeSqlIdentifier(table))
            { lblError.Text = "Invalid table name!"; return; }

            // Verify table exists
            try
            {
                string cs = TrendSettingsManager.BuildTrendConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    cs = MainWindow.BuildConnectionString();
                using SqlConnection conn = new(cs);
                conn.Open();
                using SqlCommand cmd = new($"SELECT TOP 1 * FROM {table}", conn);
                cmd.ExecuteNonQuery();

                SelectedTable = table;
                Close();
            }
            catch (Exception ex)
            {
                lblError.Text = "Table not found: " + ex.Message;
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
    }
}
