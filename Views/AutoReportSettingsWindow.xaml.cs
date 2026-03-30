using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ClosedXML.Excel;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Data.SqlClient;
using MimeKit;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ReportingApp.Properties;
using ReportingApp.Services;
using QColors = QuestPDF.Helpers.Colors;

namespace ReportingApp
{
    public partial class AutoReportSettingsWindow : Window
    {
        private static DispatcherTimer? _autoTimer;

        public AutoReportSettingsWindow()
        {
            InitializeComponent();
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.ico");
                if (File.Exists(p)) Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(p));
            }
            catch { }
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (cmbHour.Items.Count == 0)
                for (int i = 1; i <= 12; i++) cmbHour.Items.Add(i.ToString("00"));
            if (cmbMinute.Items.Count == 0)
            { cmbMinute.Items.Add("00"); cmbMinute.Items.Add("15"); cmbMinute.Items.Add("30"); cmbMinute.Items.Add("45"); }

            if (cmbHour.SelectedIndex < 0) cmbHour.SelectedIndex = 7;
            if (cmbMinute.SelectedIndex < 0) cmbMinute.SelectedIndex = 0;
            LoadSettings();
        }

        private void LoadSettings()
        {
            tglAutoReport.IsChecked = Settings.Default.AutoReportEnabled;
            tglAutoEmail.IsChecked = Settings.Default.AutoEmailEnabled;

            string savedTime = Settings.Default.AutoReportTime ?? "";
            if (!string.IsNullOrWhiteSpace(savedTime))
            {
                try
                {
                    DateTime t = DateTime.Parse(savedTime);
                    int hour = t.Hour > 12 ? t.Hour - 12 : t.Hour == 0 ? 12 : t.Hour;
                    cmbHour.SelectedItem = hour.ToString("00");
                    cmbMinute.SelectedItem = t.Minute.ToString("00");
                    cmbAmPm.SelectedIndex = t.Hour >= 12 ? 1 : 0;
                }
                catch { }
            }

            string fmt = Settings.Default.AutoReportFormat ?? "Both";
            if (fmt == "Excel") rbExcel.IsChecked = true;
            else if (fmt == "PDF") rbPdf.IsChecked = true;
            else rbBoth.IsChecked = true;

            string freq = Settings.Default.AutoReportFrequency ?? "Daily";
            if (freq == "Weekly") rbWeekly.IsChecked = true;
            else if (freq == "Monthly") rbMonthly.IsChecked = true;
            else rbDaily.IsChecked = true;

            txtSavePath.Text = string.IsNullOrWhiteSpace(Settings.Default.AutoReportPath)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AutoReports")
                : Settings.Default.AutoReportPath;

            lblLastRun.Text = string.IsNullOrWhiteSpace(Settings.Default.AutoReportLastRun)
                ? "Never" : Settings.Default.AutoReportLastRun;

            pnlReportSettings.IsEnabled = Settings.Default.AutoReportEnabled;
        }

        private void TglAutoReport_Checked(object sender, RoutedEventArgs e)
        { if (pnlReportSettings != null) pnlReportSettings.IsEnabled = true; }

        private void TglAutoReport_Unchecked(object sender, RoutedEventArgs e)
        { if (pnlReportSettings != null) pnlReportSettings.IsEnabled = false; }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "Select Folder",
                Title = "Select Report Save Folder",
                Filter = "Folders|*.none",
                InitialDirectory = Directory.Exists(txtSavePath.Text) ? txtSavePath.Text : AppDomain.CurrentDomain.BaseDirectory
            };
            if (dlg.ShowDialog() == true)
            { string? sel = Path.GetDirectoryName(dlg.FileName); if (!string.IsNullOrWhiteSpace(sel)) txtSavePath.Text = sel; }
        }

        private async void BtnGenerateNow_Click(object sender, RoutedEventArgs e)
        {
            btnGenerateNow.IsEnabled = false;
            lblProgress.Text = "Generating report...";

            try
            {
                await Task.Run(() => GenerateAndSendReport());
                lblProgress.Text = "Report generated successfully!";
                lblLastRun.Text = Settings.Default.AutoReportLastRun;
                AppLogger.Success("AutoReport", "Manual report generated");
                MessageBox.Show("Report generated!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                lblProgress.Text = "Generation failed!";
                MessageBox.Show("Failed:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                AppLogger.Error("AutoReport", "Manual generation failed: " + ex.Message);
            }
            finally { btnGenerateNow.IsEnabled = true; }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            Settings.Default.AutoReportEnabled = tglAutoReport.IsChecked == true;
            Settings.Default.AutoEmailEnabled = tglAutoEmail.IsChecked == true;

            string hour = cmbHour.SelectedItem?.ToString() ?? "08";
            string minute = cmbMinute.SelectedItem?.ToString() ?? "00";
            string ampm = (cmbAmPm.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";
            Settings.Default.AutoReportTime = $"{hour}:{minute} {ampm}";

            string fmt = "Both";
            if (rbExcel.IsChecked == true) fmt = "Excel";
            else if (rbPdf.IsChecked == true) fmt = "PDF";
            Settings.Default.AutoReportFormat = fmt;

            string freq = "Daily";
            if (rbWeekly.IsChecked == true) freq = "Weekly";
            else if (rbMonthly.IsChecked == true) freq = "Monthly";
            Settings.Default.AutoReportFrequency = freq;

            Settings.Default.AutoReportPath = txtSavePath.Text.Trim();
            Settings.Default.Save();

            if (Settings.Default.AutoReportEnabled) StartAutoTimer(); else StopAutoTimer();

            AppLogger.Success("AutoReport", "Auto report settings saved");
            MessageBox.Show("Auto Report settings saved!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        public static void StartAutoTimer()
        {
            StopAutoTimer();
            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _autoTimer.Tick += AutoTimer_Tick;
            _autoTimer.Start();
        }

        public static void StopAutoTimer()
        {
            if (_autoTimer != null) { _autoTimer.Tick -= AutoTimer_Tick; _autoTimer.Stop(); _autoTimer = null; }
        }

        private static void AutoTimer_Tick(object? sender, EventArgs e)
        {
            if (!Settings.Default.AutoReportEnabled) return;
            try
            {
                string savedTime = Settings.Default.AutoReportTime ?? "";
                if (string.IsNullOrWhiteSpace(savedTime)) return;
                DateTime scheduled = DateTime.Parse(savedTime);
                DateTime now = DateTime.Now;
                if (now.Hour == scheduled.Hour && now.Minute == scheduled.Minute)
                {
                    string lastRun = Settings.Default.AutoReportLastRun ?? "";
                    if (!string.IsNullOrWhiteSpace(lastRun) && DateTime.TryParse(lastRun, out DateTime lr) && lr.Date == now.Date)
                        return;
                    Task.Run(() => GenerateAndSendReport());
                }
            }
            catch (Exception ex) { AppLogger.Error("AutoReport", "Timer error: " + ex.Message); }
        }

        public static void GenerateAndSendReport()
        {
            try
            {
                string connStr = MainWindow.BuildConnectionString();
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(connStr) || !MainWindow.IsSafeSqlIdentifier(tableName)) return;

                DataTable data = new();
                using SqlConnection conn = new(connStr);
                conn.Open();

                // Find DateTime column
                string dateTimeCol = "";
                using (SqlDataAdapter sda = new($"SELECT TOP 1 * FROM {tableName}", conn))
                {
                    DataTable schema = new(); sda.Fill(schema);
                    foreach (DataColumn col in schema.Columns)
                        if (col.DataType == typeof(DateTime)) { dateTimeCol = col.ColumnName; break; }
                }
                if (string.IsNullOrWhiteSpace(dateTimeCol)) return;

                DateTime to = DateTime.Now;
                DateTime from = to.AddHours(-24);

                // Build avg columns
                string avgCols;
                using (SqlDataAdapter da2 = new($"SELECT TOP 1 * FROM {tableName}", conn))
                {
                    DataTable s2 = new(); da2.Fill(s2);
                    var cols = s2.Columns.Cast<DataColumn>()
                        .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                                    c.DataType == typeof(float) || c.DataType == typeof(int))
                        .Select(c => $"ROUND(AVG(CAST([{c.ColumnName}] AS FLOAT)), 2) AS [{c.ColumnName}]").ToList();
                    avgCols = cols.Count > 0 ? string.Join(", ", cols) : "COUNT(*) AS [Records]";
                }

                string query = $"SELECT DATEADD(HOUR, DATEDIFF(HOUR, 0, [{dateTimeCol}]), 0) AS [Hour], {avgCols} " +
                    $"FROM {tableName} WHERE [{dateTimeCol}] >= @from AND [{dateTimeCol}] < @to " +
                    $"GROUP BY DATEADD(HOUR, DATEDIFF(HOUR, 0, [{dateTimeCol}]), 0) ORDER BY [Hour]";

                using (SqlCommand cmd = new(query, conn))
                {
                    cmd.Parameters.AddWithValue("@from", from);
                    cmd.Parameters.AddWithValue("@to", to);
                    using SqlDataAdapter da = new(cmd);
                    da.Fill(data);
                }

                // Format hour column
                DataTable finalData = new();
                foreach (DataColumn col in data.Columns)
                    finalData.Columns.Add(col.ColumnName == "Hour" ? new DataColumn("Hour", typeof(string)) : new DataColumn(col.ColumnName, col.DataType));
                foreach (DataRow row in data.Rows)
                {
                    DataRow nr = finalData.NewRow();
                    nr["Hour"] = row["Hour"] == DBNull.Value ? "" : Convert.ToDateTime(row["Hour"]).ToString("dd-MM-yyyy hh:mm tt");
                    foreach (DataColumn col in data.Columns)
                        if (col.ColumnName != "Hour") nr[col.ColumnName] = row[col.ColumnName];
                    finalData.Rows.Add(nr);
                }
                data = finalData;

                string fmt = Settings.Default.AutoReportFormat ?? "Both";
                string ts = DateTime.Now.ToString("yyyyMMdd_hhmm");
                string folder = string.IsNullOrWhiteSpace(Settings.Default.AutoReportPath)
                    ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AutoReports")
                    : Settings.Default.AutoReportPath;
                Directory.CreateDirectory(folder);

                string? excelPath = null, pdfPath = null;

                if (fmt == "Excel" || fmt == "Both")
                {
                    excelPath = Path.Combine(folder, $"SED_AutoReport_{ts}.xlsx");
                    GenerateExcel(data, excelPath, from, to);
                }
                if (fmt == "PDF" || fmt == "Both")
                {
                    pdfPath = Path.Combine(folder, $"SED_AutoReport_{ts}.pdf");
                    GeneratePdf(data, pdfPath, from, to);
                }

                Settings.Default.AutoReportLastRun = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");
                Settings.Default.Save();

                AppLogger.Success("AutoReport", $"Report generated: {fmt}");

                if (Settings.Default.AutoEmailEnabled)
                    SendReportEmail(excelPath, pdfPath, from, to, data.Rows.Count);
            }
            catch (Exception ex) { AppLogger.Error("AutoReport", "Generation failed: " + ex.Message); }
        }

        private static void GenerateExcel(DataTable data, string path, DateTime from, DateTime to)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Auto Report");
            int totalCols = Math.Max(1, data.Columns.Count);

            ws.Cell(1, 1).Value = "SPRAY ENGINEERING DEVICES LIMITED";
            ws.Range(1, 1, 1, totalCols).Merge();
            ws.Cell(1, 1).Style.Font.SetBold(true).Font.SetFontSize(18)
                .Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            ws.Cell(2, 1).Value = "Auto Generated - Hourly Avg Report";
            ws.Range(2, 1, 2, totalCols).Merge();
            ws.Cell(2, 1).Style.Font.SetItalic(true).Font.SetFontSize(13)
                .Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            ws.Cell(3, 1).Value = $"Period: {from:dd-MM-yyyy hh:mm tt} to {to:dd-MM-yyyy hh:mm tt}  |  Records: {data.Rows.Count}";
            ws.Range(3, 1, 3, totalCols).Merge();
            ws.Cell(3, 1).Style.Font.SetBold(true).Font.SetFontSize(11).Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c"))
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            for (int c = 0; c < data.Columns.Count; c++)
            {
                ws.Cell(5, c + 1).Value = data.Columns[c].ColumnName;
                ws.Cell(5, c + 1).Style.Font.SetBold(true).Font.SetFontColor(XLColor.White)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#1a3a5c")).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            for (int r = 0; r < data.Rows.Count; r++)
                for (int c = 0; c < data.Columns.Count; c++)
                {
                    ws.Cell(6 + r, c + 1).Value = data.Rows[r][c]?.ToString() ?? "";
                    ws.Cell(6 + r, c + 1).Style.Fill.SetBackgroundColor(XLColor.FromHtml(r % 2 == 0 ? "#E8EFF8" : "#F4F7FB"))
                        .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                }

            ws.Columns().AdjustToContents();
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            wb.SaveAs(path);
        }

        private static void GeneratePdf(DataTable data, string path, DateTime from, DateTime to)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            int rowCount = data.Rows.Count, colCount = data.Columns.Count;
            var colNames = Enumerable.Range(0, colCount).Select(i => data.Columns[i].ColumnName).ToList();
            var rows = Enumerable.Range(0, rowCount)
                .Select(r => Enumerable.Range(0, colCount).Select(c => data.Rows[r][c]?.ToString() ?? "").ToList()).ToList();

            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape()); page.Margin(1.5f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Background("#162040").Padding(12).Row(row =>
                        {
                            row.RelativeItem().Column(c => {
                                c.Item().Text("SPRAY ENGINEERING DEVICES LIMITED").FontSize(16).Bold().FontColor(QColors.White);
                                c.Item().Text("Auto Generated Report").FontSize(10).FontColor("#B0C4DE");
                            });
                            row.AutoItem().AlignRight().Column(c => {
                                c.Item().Text("REPORT").FontSize(13).Bold().FontColor(QColors.White);
                                c.Item().Text(DateTime.Now.ToString("dd-MM-yyyy hh:mm tt")).FontSize(9).FontColor("#B0C4DE");
                            });
                        });
                        col.Item().Background("#162040").Padding(8)
                            .Text($"Period: {from:dd-MM-yyyy hh:mm tt} to {to:dd-MM-yyyy hh:mm tt}  |  Records: {rowCount}")
                            .FontSize(10).Bold().FontColor("#162040");
                    });

                    page.Content().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(cols => { for (int i = 0; i < Math.Max(1, colCount); i++) cols.RelativeColumn(); });
                        if (colCount > 0)
                        {
                            table.Header(h => { foreach (var name in colNames) h.Cell().Background("#162040").Padding(7).Text(name).Bold().FontColor(QColors.White); });
                            for (int r = 0; r < rowCount; r++)
                            {
                                string bg = r % 2 == 0 ? "#E8EFF8" : "#F4F7FB";
                                foreach (var val in rows[r]) table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#B0C4DE").Padding(6).Text(val);
                            }
                        }
                    });

                    page.Footer().BorderTop(0.5f).BorderColor("#B0C4DE").PaddingTop(6).Row(row =>
                    {
                        row.RelativeItem().Text("Spray Engineering Devices Limited | ISO 9001, 14001 & 45001 | www.sprayengineering.com | Toll Free: 1800-889-1082")
                            .FontSize(7).FontColor("#888888");
                        row.AutoItem().Text(x => { x.Span("Page ").FontSize(8).FontColor("#888888"); x.CurrentPageNumber().FontSize(8); x.Span(" of "); x.TotalPages(); });
                    });
                });
            }).GeneratePdf(path);
        }

        private static void SendReportEmail(string? excelPath, string? pdfPath, DateTime from, DateTime to, int records)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(Settings.Default.SenderEmail)) return;
                string receivers = Settings.Default.ReceiverEmails ?? "";
                if (string.IsNullOrWhiteSpace(receivers)) return;
                if (string.IsNullOrWhiteSpace(Settings.Default.SmtpServer) || !int.TryParse(Settings.Default.SmtpPort, out int port)) return;

                var message = new MimeMessage();
                message.From.Add(new MailboxAddress(Settings.Default.SenderName ?? "", Settings.Default.SenderEmail));
                foreach (string email in receivers.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(e => !string.IsNullOrWhiteSpace(e)))
                    message.To.Add(MailboxAddress.Parse(email));

                // CC/BCC
                foreach (var cc in (Settings.Default.CcEmails ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(SecurityHelper.IsValidEmail))
                    message.Cc.Add(MailboxAddress.Parse(cc));
                foreach (var bcc in (Settings.Default.BccEmails ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(SecurityHelper.IsValidEmail))
                    message.Bcc.Add(MailboxAddress.Parse(bcc));

                message.Subject = "SED Auto Report - " + DateTime.Now.ToString("dd-MM-yyyy");

                string customMsg = Settings.Default.EmailCustomMessage ?? "";
                if (string.IsNullOrWhiteSpace(customMsg))
                    customMsg = "Please find the attached auto-generated report from SED Plant Reporting Dashboard.";
                string sig = (Settings.Default.EmailSignature ?? "").Replace("\n", "<br/>");
                string senderName = Settings.Default.SenderName ?? "SED Automation Team";

                // Load company logo as base64
                string logoTag = "";
                try
                {
                    string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                    if (File.Exists(logoPath))
                    {
                        string base64 = Convert.ToBase64String(File.ReadAllBytes(logoPath));
                        logoTag = $"<img src='data:image/png;base64,{base64}' height='45' style='margin-bottom:8px;'/><br/>";
                    }
                }
                catch { }

                string html = $@"<!DOCTYPE html><html><body style='font-family:Arial,sans-serif;color:#333;margin:0;padding:0;'>
<table width='100%' cellpadding='0' cellspacing='0'>
<tr><td style='background:#1A3A5C;padding:20px 25px;border-radius:8px 8px 0 0;'>
{logoTag}<div style='color:white;font-size:20px;font-weight:bold;'>SPRAY ENGINEERING DEVICES LIMITED</div>
<div style='color:#B0C4DE;font-size:12px;margin-top:4px;'>Plant Reporting Dashboard — Auto Report</div></td></tr></table>

<table width='100%'><tr><td style='background:#2C5282;padding:10px 25px;'>
<div style='color:white;font-size:15px;font-weight:bold;'>Auto Generated Report</div>
<div style='color:#B0C4DE;font-size:11px;'>{DateTime.Now:dd-MM-yyyy hh:mm:ss tt}</div></td></tr></table>

<table width='100%'><tr><td style='background:#F0F8FF;padding:25px;border:1px solid #B0C4DE;border-top:none;'>

<p style='color:#1A3A5C;font-size:14px;'>Dear Team,</p>

<p style='color:#333;font-size:13px;line-height:1.6;'>{customMsg.Replace("\n", "<br/>")}</p>

<div style='background:#D6E8F8;padding:15px;border-radius:6px;margin:15px 0;border-left:4px solid #1A3A5C;'>
<table style='font-size:13px;color:#1A3A5C;'>
<tr><td style='padding:3px 15px 3px 0;font-weight:bold;'>Period:</td><td>{from:dd-MM-yyyy hh:mm tt} to {to:dd-MM-yyyy hh:mm tt}</td></tr>
<tr><td style='padding:3px 15px 3px 0;font-weight:bold;'>Records:</td><td>{records}</td></tr>
<tr><td style='padding:3px 15px 3px 0;font-weight:bold;'>Format:</td><td>{Settings.Default.AutoReportFormat}</td></tr>
<tr><td style='padding:3px 15px 3px 0;font-weight:bold;'>Generated:</td><td>{DateTime.Now:dd-MM-yyyy hh:mm:ss tt}</td></tr>
</table></div>

<p style='color:#333;font-size:13px;'>Please find the report file(s) attached with this email.</p>

<div style='margin-top:20px;padding-top:15px;border-top:1px solid #B0C4DE;'>
<div style='color:#1A3A5C;font-size:12px;line-height:1.8;'>{sig}</div>
</div>

</td></tr></table>

<table width='100%'><tr><td style='background:#1A3A5C;padding:12px 25px;border-radius:0 0 8px 8px;'>
<div style='color:#90A4C0;font-size:10px;text-align:center;line-height:1.6;'>
© {DateTime.Now.Year} Spray Engineering Devices Limited | ISO 9001, 14001 & 45001 Certified<br/>
Mohali, Punjab, India | www.sprayengineering.com | Toll Free: 1800-889-1082<br/><br/>
<span style='color:#FFD04A;font-weight:bold;'>⚠ This is an auto-generated email from SED Plant Reporting System. Please do not reply to this email.</span>
</div></td></tr></table>

</body></html>";

                var bodyBuilder = new BodyBuilder { HtmlBody = html };
                if (!string.IsNullOrWhiteSpace(excelPath) && File.Exists(excelPath)) bodyBuilder.Attachments.Add(excelPath);
                if (!string.IsNullOrWhiteSpace(pdfPath) && File.Exists(pdfPath)) bodyBuilder.Attachments.Add(pdfPath);
                message.Body = bodyBuilder.ToMessageBody();

                using var client = new SmtpClient();
                string pwd = SecurityHelper.Decrypt(Settings.Default.EmailPassword ?? "");
                client.Connect(Settings.Default.SmtpServer, port, Settings.Default.UseSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None);
                client.Authenticate(Settings.Default.SenderEmail, pwd);
                client.Send(message);
                client.Disconnect(true);

                AppLogger.Success("AutoReport", "Report emailed successfully");
            }
            catch (Exception ex) { AppLogger.Error("AutoReport", "Email failed: " + ex.Message); }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
