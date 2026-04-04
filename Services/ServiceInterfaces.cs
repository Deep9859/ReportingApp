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

}
