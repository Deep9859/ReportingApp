using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ReportingApp.Services
{
    /// <summary>
    /// SMS Alert service using Twilio API.
    /// </summary>
    public static class AlertService
    {
        public class SmsConfig
        {
            public string AccountSid { get; set; } = "";
            public string AuthToken { get; set; } = "";
            public string FromNumber { get; set; } = "";
            public string[] ToNumbers { get; set; } = Array.Empty<string>();
            public bool IsEnabled { get; set; }
        }

        public class AlertRule
        {
            public string SensorName { get; set; } = "";
            public string Condition { get; set; } = "Above"; // Above, Below, Equals
            public double Threshold { get; set; }
            public string Message { get; set; } = "";
            public bool IsEnabled { get; set; } = true;
            public int CooldownMinutes { get; set; } = 5;
            public DateTime LastTriggered { get; set; } = DateTime.MinValue;
        }

        private static readonly HttpClient _httpClient = new();
        private static SmsConfig _config = new();
        public static void Configure(SmsConfig config) => _config = config;
        public static SmsConfig GetConfig() => _config;
        private static readonly object _rulesLock = new();
        private static readonly System.Collections.Generic.List<AlertRule> _rules = new();
        public static void AddRule(AlertRule rule) { lock (_rulesLock) _rules.Add(rule); }
        public static System.Collections.Generic.List<AlertRule> GetRules() { lock (_rulesLock) return new List<AlertRule>(_rules); }
        public static void ClearRules() { lock (_rulesLock) _rules.Clear(); }

        /// <summary>
        /// Checks sensor values against alert rules and sends SMS if triggered.
        /// </summary>
        public static async Task CheckAndAlert(
            System.Collections.Generic.Dictionary<string, double> sensorValues,
            CancellationToken cancellationToken = default)
        {
            if (!_config.IsEnabled || string.IsNullOrWhiteSpace(_config.AccountSid))
                return;

            List<AlertRule> snapshot;
            lock (_rulesLock) snapshot = new List<AlertRule>(_rules);

            foreach (var rule in snapshot)
            {
                if (!rule.IsEnabled) continue;
                if (!sensorValues.ContainsKey(rule.SensorName)) continue;

                double value = sensorValues[rule.SensorName];
                bool triggered = rule.Condition switch
                {
                    "Above" => value > rule.Threshold,
                    "Below" => value < rule.Threshold,
                    "Equals" => Math.Abs(value - rule.Threshold) < 0.001,
                    "AboveOrEqual" => value >= rule.Threshold,
                    "BelowOrEqual" => value <= rule.Threshold,
                    _ => false
                };

                if (triggered)
                {
                    // Check cooldown
                    if ((DateTime.Now - rule.LastTriggered).TotalMinutes < rule.CooldownMinutes)
                        continue;

                    rule.LastTriggered = DateTime.Now;

                    string message = string.IsNullOrWhiteSpace(rule.Message)
                        ? $"ALERT: {rule.SensorName} is {rule.Condition} {rule.Threshold}. Current value: {value:F2}"
                        : rule.Message.Replace("{value}", value.ToString("F2"))
                            .Replace("{sensor}", rule.SensorName)
                            .Replace("{threshold}", rule.Threshold.ToString("F2"));

                    await SendSmsAsync(message, cancellationToken);
                    AppLogger.Info("AlertService", $"SMS alert sent for {rule.SensorName}: {value:F2}");
                }
            }
        }

        /// <summary>
        /// Sends an SMS message via Twilio.
        /// </summary>
        public static async Task<bool> SendSmsAsync(
            string message,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_config.AccountSid) ||
                string.IsNullOrWhiteSpace(_config.AuthToken) ||
                string.IsNullOrWhiteSpace(_config.FromNumber))
                return false;

            bool anySuccess = false;

            foreach (string toNumber in _config.ToNumbers)
            {
                if (string.IsNullOrWhiteSpace(toNumber)) continue;

                try
                {
                    string url = $"https://api.twilio.com/2010-04-01/Accounts/{_config.AccountSid}/Messages.json";

                    var content = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("From", _config.FromNumber),
                        new KeyValuePair<string, string>("To", toNumber),
                        new KeyValuePair<string, string>("Body", message)
                    });

                    var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = content
                    };

                    string auth = Convert.ToBase64String(
                        Encoding.ASCII.GetBytes($"{_config.AccountSid}:{_config.AuthToken}"));
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", auth);

                    var response = await _httpClient.SendAsync(request, cancellationToken);

                    if (response.IsSuccessStatusCode)
                    {
                        anySuccess = true;
                        AppLogger.Success("AlertService", $"SMS sent to {toNumber}");
                    }
                    else
                    {
                        string error = await response.Content.ReadAsStringAsync(cancellationToken);
                        AppLogger.Error("AlertService", $"SMS failed to {toNumber}: {response.StatusCode} - {error}");
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error("AlertService", $"SMS error to {toNumber}: {ex.Message}");
                }
            }

            return anySuccess;
        }

        /// <summary>
        /// Tests the SMS configuration by sending a test message.
        /// </summary>
        public static async Task<(bool Success, string Message)> TestConnectionAsync(
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_config.AccountSid))
                return (false, "Twilio Account SID not configured");

            bool result = await SendSmsAsync("SED Plant Reporting Dashboard - Test SMS", cancellationToken);
            return result
                ? (true, "Test SMS sent successfully")
                : (false, "Failed to send test SMS");
        }
    }
}
