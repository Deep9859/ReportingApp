using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace ReportingApp.Services
{
    /// <summary>
    /// Interface for shift report operations.
    /// </summary>
    public interface IReportService
    {
        /// <summary>
        /// Loads shift report data for the specified shift and date.
        /// </summary>
        Task<DataTable> LoadShiftReportAsync(
            DateTime shiftDate,
            string shiftName,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets the current active shift based on time.
        /// </summary>
        string GetCurrentShiftName();

        /// <summary>
        /// Gets shift time boundaries.
        /// </summary>
        (DateTime Start, DateTime End) GetShiftTimeBoundaries(DateTime date, string shiftName);
    }

    /// <summary>
    /// Interface for email operations.
    /// </summary>
    public interface IEmailService
    {
        /// <summary>
        /// Sends an email with optional attachments.
        /// </summary>
        Task<bool> SendEmailAsync(
            string subject,
            string body,
            string[]? recipients = null,
            string[]? attachments = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Tests the email configuration.
        /// </summary>
        Task<(bool Success, string Message)> TestConnectionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Validates email configuration.
        /// </summary>
        bool ValidateConfiguration();
    }

    /// <summary>
    /// Interface for data export operations.
    /// </summary>
    public interface IExportService
    {
        /// <summary>
        /// Exports data to Excel file.
        /// </summary>
        Task<string> ExportToExcelAsync(
            DataTable data,
            string fileName,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Exports data to PDF file.
        /// </summary>
        Task<string> ExportToPdfAsync(
            DataTable data,
            string fileName,
            string title = "Report",
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Interface for authentication operations.
    /// </summary>
    public interface IAuthenticationService
    {
        /// <summary>
        /// Validates user credentials.
        /// </summary>
        Task<(bool Success, int AttemptsRemaining, bool IsLockedOut)> ValidatePasswordAsync(
            string password,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Sets a new password.
        /// </summary>
        bool SetPassword(string newPassword);

        /// <summary>
        /// Checks if the account is locked out.
        /// </summary>
        bool IsLockedOut(out TimeSpan remainingTime);

        /// <summary>
        /// Gets the current login attempt count.
        /// </summary>
        int GetLoginAttempts();
    }
}
