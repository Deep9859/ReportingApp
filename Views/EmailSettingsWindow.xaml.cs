using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using ReportingApp.Properties;
using ReportingApp.Services;
using WColor = System.Windows.Media.Color;
using WBrush = System.Windows.Media.SolidColorBrush;
using WBrushes = System.Windows.Media.Brushes;
using WButton = System.Windows.Controls.Button;

namespace ReportingApp
{
    public partial class EmailSettingsWindow : Window
    {
        private List<string> _emails = new();

        public EmailSettingsWindow()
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

        private void EmailSettingsWindow_Loaded(object sender, RoutedEventArgs e) => LoadSettings();

        private void LoadSettings()
        {
            try
            {
                string provider = Settings.Default.EmailProvider;
                if (provider == "Outlook") rbOutlook.IsChecked = true;
                else if (provider == "Custom") rbCustom.IsChecked = true;
                else rbGmail.IsChecked = true;

                txtSmtpServer.Text = Settings.Default.SmtpServer;
                txtPort.Text = Settings.Default.SmtpPort;
                txtSenderEmail.Text = Settings.Default.SenderEmail;
                txtSenderName.Text = Settings.Default.SenderName;
                txtPassword.Password = SecurityHelper.Decrypt(Settings.Default.EmailPassword ?? "");
                chkSsl.IsChecked = Settings.Default.UseSsl;
                txtCcEmails.Text = Settings.Default.CcEmails ?? "";
                txtBccEmails.Text = Settings.Default.BccEmails ?? "";

                txtSignature.Text = string.IsNullOrEmpty(Settings.Default.EmailSignature)
                    ? "Regards,\n" + Settings.Default.SenderName +
                      "\nSpray Engineering Devices Limited\nMohali, Punjab, India\n" +
                      "www.sprayengineering.com\nTel: +91-172-3508200"
                    : Settings.Default.EmailSignature;

                txtCustomMessage.Text = string.IsNullOrEmpty(Settings.Default.EmailCustomMessage)
                    ? "Please find the attached auto-generated report from SED Plant Reporting Dashboard. Kindly review the data and take necessary action if required."
                    : Settings.Default.EmailCustomMessage;

                string saved = Settings.Default.ReceiverEmails ?? "";
                if (!string.IsNullOrEmpty(saved))
                {
                    _emails = saved.Split(',').Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
                    RefreshEmailList();
                }

                SetProviderDefaults();
            }
            catch { }
        }

        private void Provider_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            SetProviderDefaults();
        }

        private void SetProviderDefaults()
        {
            if (txtSmtpServer == null) return;

            if (rbGmail?.IsChecked == true)
            {
                txtSmtpServer.Text = "smtp.gmail.com"; txtPort.Text = "587";
                chkSsl.IsChecked = true; txtSmtpServer.IsReadOnly = true; txtPort.IsReadOnly = true;
                lblPassword.Text = "App Password";
                lblPasswordHint.Text = "Gmail: Google Account > Security > 2-Step Verification > App Passwords";
                lblPasswordHint.Visibility = Visibility.Visible;
            }
            else if (rbOutlook?.IsChecked == true)
            {
                txtSmtpServer.Text = "smtp.office365.com"; txtPort.Text = "587";
                chkSsl.IsChecked = true; txtSmtpServer.IsReadOnly = true; txtPort.IsReadOnly = true;
                lblPassword.Text = "Password";
                lblPasswordHint.Text = "Use your Microsoft account password";
                lblPasswordHint.Visibility = Visibility.Visible;
            }
            else
            {
                txtSmtpServer.IsReadOnly = false; txtPort.IsReadOnly = false;
                lblPassword.Text = "Password"; lblPasswordHint.Visibility = Visibility.Collapsed;
                if (txtSmtpServer.Text == "smtp.gmail.com" || txtSmtpServer.Text == "smtp.office365.com")
                { txtSmtpServer.Text = ""; txtPort.Text = "587"; }
            }
        }

        private void BtnAddEmail_Click(object sender, RoutedEventArgs e)
        {
            string email = txtNewEmail.Text.Trim();
            if (!SecurityHelper.IsValidEmail(email))
            { MessageBox.Show("Invalid email address!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (_emails.Contains(email))
            { MessageBox.Show("Email already added!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            _emails.Add(email);
            RefreshEmailList();
            txtNewEmail.Text = "";
        }

        private void RefreshEmailList()
        {
            if (pnlEmails == null) return;
            pnlEmails.Children.Clear();
            foreach (var email in _emails)
            {
                var row = new Border
                {
                    Margin = new Thickness(0, 2, 0, 2),
                    CornerRadius = new CornerRadius(4),
                    Background = new WBrush(WColor.FromRgb(41, 46, 66)),
                    Padding = new Thickness(8, 4, 8, 4)
                };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var tb = new TextBlock { Text = email, FontSize = 12, Foreground = new WBrush(WColor.FromRgb(192, 202, 245)), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(tb, 0);
                var btnRm = new WButton
                {
                    Content = "X",
                    Width = 22,
                    Height = 22,
                    Background = WBrushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new WBrush(WColor.FromRgb(247, 118, 142)),
                    FontSize = 11,
                    Cursor = Cursors.Hand,
                    Tag = email
                };
                btnRm.Click += (s, ev) => { _emails.Remove(((WButton)s).Tag.ToString()!); RefreshEmailList(); };
                Grid.SetColumn(btnRm, 1);
                g.Children.Add(tb); g.Children.Add(btnRm);
                row.Child = g;
                pnlEmails.Children.Add(row);
            }
        }

        // ─── Async Test Email with Retry ──────────────────
        private async void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtSenderEmail.Text) || string.IsNullOrEmpty(txtPassword.Password))
            { MessageBox.Show("Please fill Sender Email and Password!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (_emails.Count == 0)
            { MessageBox.Show("Please add at least one receiver email!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            btnTest.IsEnabled = false;
            lblLoading.Text = "Sending test email...";

            try
            {
                await Task.Run(() => SendEmailInternal(
                    "SED Reporting App - Test Email",
                    BuildHtmlBody("Test Email", "<p style='color:#1A3A5C;font-weight:bold;'>Test Email - Configuration Successful</p>" +
                        "<p>Email configuration is working correctly.</p>"),
                    null, null));

                lblLoading.Text = "";
                MessageBox.Show("Test email sent successfully!\nCheck your inbox.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                AppLogger.Success("Email", "Test email sent successfully");
            }
            catch (Exception ex)
            {
                lblLoading.Text = "Retrying...";
                // Retry once
                try
                {
                    await Task.Delay(2000);
                    await Task.Run(() => SendEmailInternal(
                        "SED Reporting App - Test Email",
                        BuildHtmlBody("Test Email", "<p>Retry - Test email.</p>"), null, null));
                    lblLoading.Text = "";
                    MessageBox.Show("Test email sent on retry!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex2)
                {
                    lblLoading.Text = "";
                    MessageBox.Show("Test failed!\n\n" + ex2.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    AppLogger.Error("Email", "Test email failed: " + ex2.Message);
                }
            }
            finally { btnTest.IsEnabled = true; lblLoading.Text = ""; }
        }

        private void SendEmailInternal(string subject, string htmlBody, string? attachExcel, string? attachPdf)
        {
            string senderName = "", senderEmail = "", smtp = "", port = "", pwd = "";
            bool ssl = true;
            Dispatcher.Invoke(() => {
                senderName = txtSenderName.Text.Trim();
                senderEmail = txtSenderEmail.Text.Trim();
                smtp = txtSmtpServer.Text.Trim();
                port = txtPort.Text.Trim();
                pwd = txtPassword.Password;
                ssl = chkSsl.IsChecked ?? true;
            });

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));

            foreach (var email in _emails)
                message.To.Add(MailboxAddress.Parse(email));

            // CC
            string ccText = "";
            Dispatcher.Invoke(() => ccText = txtCcEmails.Text);
            foreach (var cc in ccText.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(e => SecurityHelper.IsValidEmail(e)))
                message.Cc.Add(MailboxAddress.Parse(cc));

            // BCC
            string bccText = "";
            Dispatcher.Invoke(() => bccText = txtBccEmails.Text);
            foreach (var bcc in bccText.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(e => SecurityHelper.IsValidEmail(e)))
                message.Bcc.Add(MailboxAddress.Parse(bcc));

            message.Subject = subject;
            var bodyBuilder = new BodyBuilder { HtmlBody = htmlBody };

            if (!string.IsNullOrWhiteSpace(attachExcel) && File.Exists(attachExcel))
                bodyBuilder.Attachments.Add(attachExcel);
            if (!string.IsNullOrWhiteSpace(attachPdf) && File.Exists(attachPdf))
                bodyBuilder.Attachments.Add(attachPdf);

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Connect(smtp, int.Parse(port), ssl ? SecureSocketOptions.StartTls : SecureSocketOptions.None);
            client.Authenticate(senderEmail, pwd);
            client.Send(message);
            client.Disconnect(true);
        }

        private string BuildHtmlBody(string title, string bodyContent)
        {
            string logo = "";
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (File.Exists(p)) logo = Convert.ToBase64String(File.ReadAllBytes(p));
            }
            catch { }

            string logoTag = string.IsNullOrEmpty(logo) ? "" :
                $"<img src='data:image/png;base64,{logo}' height='45' style='margin-bottom:8px;'/><br/>";
            string sig = (Settings.Default.EmailSignature ?? "").Replace("\n", "<br/>");

            return $@"<!DOCTYPE html><html><head><meta charset='utf-8'/></head>
<body style='font-family:Arial,sans-serif;color:#333;'>
<table width='100%' cellpadding='0' cellspacing='0'>
<tr><td style='background:#1A3A5C;padding:20px 25px;border-radius:8px 8px 0 0;'>
{logoTag}<div style='color:white;font-size:20px;font-weight:bold;'>SPRAY ENGINEERING DEVICES LIMITED</div>
<div style='color:#B0C4DE;font-size:12px;'>Plant Reporting Dashboard</div></td></tr></table>
<table width='100%'><tr><td style='background:#2C5282;padding:10px 25px;'>
<div style='color:white;font-size:15px;font-weight:bold;'>{title}</div>
<div style='color:#B0C4DE;font-size:11px;'>Generated: {DateTime.Now:dd-MM-yyyy HH:mm:ss}</div></td></tr></table>
<table width='100%'><tr><td style='background:#F0F8FF;padding:20px 25px;border:1px solid #B0C4DE;border-top:none;'>
{bodyContent}</td></tr></table>
<table width='100%' style='margin-top:20px;'><tr><td style='background:#1A3A5C;padding:15px 25px;border-radius:0 0 8px 8px;'>
{logoTag}<div style='color:#B0C4DE;font-size:11px;line-height:1.8;'>{sig}</div></td></tr></table>
</body></html>";
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtSmtpServer.Text) || string.IsNullOrEmpty(txtPort.Text) || string.IsNullOrEmpty(txtSenderEmail.Text))
            { MessageBox.Show("Please fill required fields!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            string provider = "Gmail";
            if (rbOutlook?.IsChecked == true) provider = "Outlook";
            else if (rbCustom?.IsChecked == true) provider = "Custom";

            Settings.Default.EmailProvider = provider;
            Settings.Default.SmtpServer = txtSmtpServer.Text.Trim();
            Settings.Default.SmtpPort = txtPort.Text.Trim();
            Settings.Default.SenderEmail = txtSenderEmail.Text.Trim();
            Settings.Default.SenderName = txtSenderName.Text.Trim();
            Settings.Default.EmailPassword = SecurityHelper.Encrypt(txtPassword.Password);
            Settings.Default.UseSsl = chkSsl.IsChecked == true;
            Settings.Default.ReceiverEmails = string.Join(",", _emails);
            Settings.Default.CcEmails = txtCcEmails.Text.Trim();
            Settings.Default.BccEmails = txtBccEmails.Text.Trim();
            Settings.Default.EmailSignature = txtSignature.Text;
            Settings.Default.EmailCustomMessage = txtCustomMessage.Text;
            Settings.Default.Save();

            AppLogger.Success("Email", "Email settings saved");
            MessageBox.Show("Email settings saved!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
