using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Data.SqlClient;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class TableSelectWindow : Window
    {
        public string SelectedTable { get; private set; } = "";
        public List<string> SelectedTables { get; private set; } = new();

        public TableSelectWindow()
        {
            InitializeComponent();
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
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

                string query = @"
                    SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
                    WHERE TABLE_TYPE = 'BASE TABLE'
                    UNION
                    SELECT TABLE_NAME FROM INFORMATION_SCHEMA.VIEWS
                    ORDER BY TABLE_NAME";

                using SqlCommand cmd = new(query, conn);
                using SqlDataReader reader = cmd.ExecuteReader();

                int count = 0;
                while (reader.Read())
                {
                    lstTables.Items.Add(reader.GetString(0));
                    count++;
                }

                if (lstTables.Items.Count > 0)
                    lstTables.SelectedIndex = 0;

                lblStatus.Text = $"{count} tables/views found";
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Failed to load tables";
                lblError.Text = ex.Message;
                AppLogger.Error("TableSelect", "Failed to load tables: " + ex.Message);
            }
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool allSelected = lstTables.SelectedItems.Count == lstTables.Items.Count;
            if (allSelected)
                lstTables.UnselectAll();
            else
                lstTables.SelectAll();
        }

        private void BtnSelect_Click(object sender, RoutedEventArgs e)
        {
            lblError.Text = "";

            SelectedTables = lstTables.SelectedItems
                .Cast<string>()
                .Where(t => SecurityHelper.IsValidSqlIdentifier(t))
                .ToList();

            if (SelectedTables.Count == 0)
            {
                lblError.Text = "Please select at least one table!";
                return;
            }

            SelectedTable = SelectedTables.FirstOrDefault() ?? "";
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
    }
}
