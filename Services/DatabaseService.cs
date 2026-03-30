using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;

namespace ReportingApp.Services
{
    /// <summary>
    /// Service for database operations with async support and parameterized queries.
    /// Implements IDisposable for proper resource management.
    /// </summary>
    public interface IDatabaseService : IDisposable
    {
        /// <summary>
        /// Executes a query and returns a DataTable.
        /// </summary>
        Task<DataTable> ExecuteQueryAsync(string query, Dictionary<string, object>? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Executes a non-query command (INSERT, UPDATE, DELETE).
        /// </summary>
        Task<int> ExecuteNonQueryAsync(string query, Dictionary<string, object>? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Tests the database connection.
        /// </summary>
        Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets the schema of a table.
        /// </summary>
        Task<DataTable> GetTableSchemaAsync(string tableName, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets all table names from the database.
        /// </summary>
        Task<List<string>> GetTableNamesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks if a table exists in the database.
        /// </summary>
        Task<bool> TableExistsAsync(string tableName, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Database service for the main SQL Server connection.
    /// </summary>
    public class DatabaseService : IDatabaseService
    {
        private readonly string _connectionString;
        private readonly int _commandTimeout;

        public DatabaseService(string? connectionString = null)
        {
            _connectionString = connectionString ?? BuildConnectionString();
            _commandTimeout = 30;
        }

        /// <summary>
        /// Builds connection string from application settings.
        /// </summary>
        public static string BuildConnectionString()
        {
            var server = Settings.Default.SqlServerName ?? "";
            var db = Settings.Default.SqlDatabaseName ?? "";
            var authMode = Settings.Default.SqlAuthMode ?? "Windows";
            var username = Settings.Default.SqlUsername ?? "";
            var password = Settings.Default.SqlPassword ?? "";

            if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(db))
                return string.Empty;

            if (authMode == "SQL" && !string.IsNullOrWhiteSpace(username))
            {
                var decryptedPwd = SecurityHelper.TryDecrypt(password);
                return $"Server={server};Database={db};User Id={username};Password={decryptedPwd};" +
                       $"TrustServerCertificate=True;Encrypt=True;Connection Timeout={15};";
            }

            return $"Server={server};Database={db};Integrated Security=True;" +
                   $"TrustServerCertificate=True;Encrypt=True;Connection Timeout={15};";
        }

        /// <inheritdoc />
        public async Task<DataTable> ExecuteQueryAsync(string query, Dictionary<string, object>? parameters = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ArgumentException("Query cannot be empty", nameof(query));

            var dataTable = new DataTable();
            
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            
            await using var command = connection.CreateCommand();
            command.CommandText = query;
            command.CommandType = CommandType.Text;
            command.CommandTimeout = _commandTimeout;

            // Add parameters safely
            if (parameters != null)
            {
                foreach (var param in parameters)
                {
                    command.Parameters.Add(CreateParameter(param.Key, param.Value));
                }
            }

            try
            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                dataTable.Load(reader);
            }
            catch (SqlException ex)
            {
                AppLogger.Error("Database", $"Query failed: {ex.Message}");
                throw new DatabaseException($"Query execution failed: {ex.Message}", ex);
            }

            return dataTable;
        }

        /// <inheritdoc />
        public async Task<int> ExecuteNonQueryAsync(string query, Dictionary<string, object>? parameters = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ArgumentException("Query cannot be empty", nameof(query));

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            
            await using var command = connection.CreateCommand();
            command.CommandText = query;
            command.CommandType = CommandType.Text;
            command.CommandTimeout = _commandTimeout;

            if (parameters != null)
            {
                foreach (var param in parameters)
                {
                    command.Parameters.Add(CreateParameter(param.Key, param.Value));
                }
            }

            try
            {
                return await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqlException ex)
            {
                AppLogger.Error("Database", $"Non-query failed: {ex.Message}");
                throw new DatabaseException($"Command execution failed: {ex.Message}", ex);
            }
        }

        /// <inheritdoc />
        public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync(cancellationToken);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Database", $"Connection test failed: {ex.Message}");
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<DataTable> GetTableSchemaAsync(string tableName, CancellationToken cancellationToken = default)
        {
            if (!SecurityHelper.IsValidSqlIdentifier(tableName))
                throw new ArgumentException($"Invalid table name: {tableName}", nameof(tableName));

            // Use INFORMATION_SCHEMA for portable, safe schema queries
            string query = @"
                SELECT 
                    COLUMN_NAME,
                    DATA_TYPE,
                    CHARACTER_MAXIMUM_LENGTH,
                    IS_NULLABLE,
                    COLUMN_DEFAULT,
                    NUMERIC_PRECISION,
                    NUMERIC_SCALE
                FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME = @TableName
                ORDER BY ORDINAL_POSITION";

            return await ExecuteQueryAsync(query, 
                new Dictionary<string, object> { { "TableName", tableName } }, 
                cancellationToken);
        }

        /// <inheritdoc />
        public async Task<List<string>> GetTableNamesAsync(CancellationToken cancellationToken = default)
        {
            const string query = @"
                SELECT TABLE_NAME 
                FROM INFORMATION_SCHEMA.TABLES 
                WHERE TABLE_TYPE = 'BASE TABLE' 
                ORDER BY TABLE_NAME";

            var dataTable = await ExecuteQueryAsync(query, null, cancellationToken);
            var tables = new List<string>();

            foreach (DataRow row in dataTable.Rows)
            {
                tables.Add(row["TABLE_NAME"].ToString()!);
            }

            return tables;
        }

        /// <inheritdoc />
        public async Task<bool> TableExistsAsync(string tableName, CancellationToken cancellationToken = default)
        {
            if (!SecurityHelper.IsValidSqlIdentifier(tableName))
                return false;

            string query = @"
                SELECT COUNT(*) 
                FROM INFORMATION_SCHEMA.TABLES 
                WHERE TABLE_NAME = @TableName";

            var result = await ExecuteQueryAsync(query,
                new Dictionary<string, object> { { "TableName", tableName } },
                cancellationToken);

            return Convert.ToInt32(result.Rows[0][0]) > 0;
        }

        /// <summary>
        /// Creates a SQL parameter with proper type detection.
        /// </summary>
        private static SqlParameter CreateParameter(string name, object? value)
        {
            var parameter = new SqlParameter
            {
                ParameterName = name.StartsWith("@") ? name : $"@{name}",
                Value = value ?? DBNull.Value,
                SqlDbType = MapToSqlDbType(value)
            };

            return parameter;
        }

        /// <summary>
        /// Maps CLR types to SQL Server types.
        /// </summary>
        private static SqlDbType MapToSqlDbType(object? value)
        {
            return value switch
            {
                null => SqlDbType.VarChar,
                string => SqlDbType.VarChar,
                int => SqlDbType.Int,
                long => SqlDbType.BigInt,
                short => SqlDbType.SmallInt,
                byte => SqlDbType.TinyInt,
                bool => SqlDbType.Bit,
                decimal => SqlDbType.Decimal,
                double => SqlDbType.Float,
                float => SqlDbType.Real,
                DateTime => SqlDbType.DateTime,
                DateTimeOffset => SqlDbType.DateTimeOffset,
                byte[] => SqlDbType.VarBinary,
                Guid => SqlDbType.UniqueIdentifier,
                _ => SqlDbType.VarChar
            };
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Custom exception for database errors.
    /// </summary>
    public class DatabaseException : Exception
    {
        public DatabaseException(string message) : base(message) { }
        public DatabaseException(string message, Exception inner) : base(message, inner) { }
    }
}
