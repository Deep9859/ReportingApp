using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace ReportingApp.Services
{
    /// <summary>
    /// Correlation Matrix analysis service.
    /// Calculates Pearson correlation coefficients between sensor columns.
    /// </summary>
    public static class CorrelationService
    {
        public class CorrelationResult
        {
            public string[] ColumnNames { get; set; } = Array.Empty<string>();
            public double[,] Matrix { get; set; } = new double[0, 0];
            public Dictionary<string, CorrelationPair> StrongPairs { get; set; } = new();
        }

        public class CorrelationPair
        {
            public string Column1 { get; set; } = "";
            public string Column2 { get; set; } = "";
            public double Correlation { get; set; }
            public string Strength { get; set; } = "";
            public string Direction { get; set; } = "";
        }

        /// <summary>
        /// Calculates the full correlation matrix for all numeric columns.
        /// </summary>
        public static CorrelationResult CalculateCorrelationMatrix(DataTable data)
        {
            var result = new CorrelationResult();

            var numCols = data.Columns.Cast<DataColumn>()
                .Where(c => c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                            c.DataType == typeof(float) || c.DataType == typeof(int) ||
                            c.DataType == typeof(long) || c.DataType == typeof(short))
                .Select(c => c.ColumnName)
                .ToArray();

            if (numCols.Length < 2) return result;

            result.ColumnNames = numCols;
            int n = numCols.Length;
            result.Matrix = new double[n, n];

            // Extract column data
            var columnData = new Dictionary<string, List<double>>();
            foreach (string col in numCols)
            {
                columnData[col] = new List<double>();
                foreach (DataRow row in data.Rows)
                {
                    if (row[col] != DBNull.Value)
                        columnData[col].Add(Convert.ToDouble(row[col]));
                }
            }

            // Calculate pairwise correlations
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (i == j)
                    {
                        result.Matrix[i, j] = 1.0;
                        continue;
                    }

                    double corr = CalculatePearsonCorrelation(
                        columnData[numCols[i]], columnData[numCols[j]]);
                    result.Matrix[i, j] = Math.Round(corr, 4);

                    // Track strong correlations (|r| > 0.7)
                    if (i < j && Math.Abs(corr) > 0.7)
                    {
                        string key = $"{numCols[i]}|{numCols[j]}";
                        result.StrongPairs[key] = new CorrelationPair
                        {
                            Column1 = numCols[i],
                            Column2 = numCols[j],
                            Correlation = corr,
                            Strength = Math.Abs(corr) switch
                            {
                                > 0.9 => "Very Strong",
                                > 0.8 => "Strong",
                                > 0.7 => "Moderate",
                                _ => "Weak"
                            },
                            Direction = corr > 0 ? "Positive" : "Negative"
                        };
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Calculates Pearson correlation coefficient between two lists.
        /// </summary>
        private static double CalculatePearsonCorrelation(List<double> x, List<double> y)
        {
            int n = Math.Min(x.Count, y.Count);
            if (n < 3) return 0;

            double sumX = 0, sumY = 0, sumXY = 0, sumX2 = 0, sumY2 = 0;

            for (int i = 0; i < n; i++)
            {
                sumX += x[i];
                sumY += y[i];
                sumXY += x[i] * y[i];
                sumX2 += x[i] * x[i];
                sumY2 += y[i] * y[i];
            }

            double numerator = n * sumXY - sumX * sumY;
            double denominator = Math.Sqrt((n * sumX2 - sumX * sumX) * (n * sumY2 - sumY * sumY));

            if (Math.Abs(denominator) < 1e-10) return 0;
            return numerator / denominator;
        }

        /// <summary>
        /// Gets correlation strength description.
        /// </summary>
        public static string GetCorrelationDescription(double r)
        {
            double abs = Math.Abs(r);
            string direction = r >= 0 ? "Positive" : "Negative";

            string strength = abs switch
            {
                >= 0.9 => "Very Strong",
                >= 0.7 => "Strong",
                >= 0.5 => "Moderate",
                >= 0.3 => "Weak",
                _ => "Very Weak"
            };

            return $"{strength} {direction} ({r:F3})";
        }
    }
}
