using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace ReportingApp.Services
{
    /// <summary>
    /// Simple predictive analytics using linear regression and moving averages.
    /// </summary>
    public static class PredictiveAnalyticsService
    {
        public class PredictionResult
        {
            public string SensorName { get; set; } = "";
            public double PredictedValue { get; set; }
            public double Confidence { get; set; }
            public double TrendSlope { get; set; }
            public string TrendDirection { get; set; } = "";
            public List<double> PredictedValues { get; set; } = new();
            public List<double> ConfidenceUpper { get; set; } = new();
            public List<double> ConfidenceLower { get; set; } = new();
            public double RSquared { get; set; }
            public string PredictionSummary { get; set; } = "";
        }

        /// <summary>
        /// Performs linear regression prediction for a sensor column.
        /// </summary>
        public static PredictionResult Predict(
            DataTable data, string sensorColumn, int forecastPoints = 24)
        {
            var result = new PredictionResult { SensorName = sensorColumn };

            var values = new List<double>();
            foreach (DataRow row in data.Rows)
            {
                if (row[sensorColumn] != DBNull.Value)
                    values.Add(Convert.ToDouble(row[sensorColumn]));
            }

            if (values.Count < 10) return result;

            // Linear regression: y = mx + b
            int n = values.Count;
            double sumX = 0, sumY = 0, sumXY = 0, sumX2 = 0;

            for (int i = 0; i < n; i++)
            {
                sumX += i;
                sumY += values[i];
                sumXY += i * values[i];
                sumX2 += i * i;
            }

            double denominator = n * sumX2 - sumX * sumX;
            double slope = denominator != 0 ? (n * sumXY - sumX * sumY) / denominator : 0;
            double intercept = n > 0 ? (sumY - slope * sumX) / n : 0;

            result.TrendSlope = Math.Round(slope, 6);
            result.TrendDirection = slope > 0.001 ? "Increasing" : slope < -0.001 ? "Decreasing" : "Stable";

            // Calculate R-squared
            double meanY = sumY / n;
            double ssRes = 0, ssTot = 0;
            for (int i = 0; i < n; i++)
            {
                double predicted = slope * i + intercept;
                ssRes += (values[i] - predicted) * (values[i] - predicted);
                ssTot += (values[i] - meanY) * (values[i] - meanY);
            }
            result.RSquared = ssTot > 0 ? Math.Round(1 - ssRes / ssTot, 4) : 0;

            // Standard error
            double stdError = Math.Sqrt(ssRes / Math.Max(1, n - 2));

            // Predict future values
            for (int i = 0; i < forecastPoints; i++)
            {
                int futureX = n + i;
                double predicted = slope * futureX + intercept;
                double margin = 1.96 * stdError; // 95% confidence interval

                result.PredictedValues.Add(Math.Round(predicted, 4));
                result.ConfidenceUpper.Add(Math.Round(predicted + margin, 4));
                result.ConfidenceLower.Add(Math.Round(predicted - margin, 4));
            }

            result.PredictedValue = result.PredictedValues.LastOrDefault();
            result.Confidence = Math.Round(Math.Max(0, result.RSquared) * 100, 1);

            // Moving average prediction (last 10 values)
            int window = Math.Min(10, values.Count);
            double movingAvg = values.TakeLast(window).Average();
            double lastValue = values.Last();

            result.PredictionSummary = $"Linear: {result.PredictedValue:F2} | " +
                $"Moving Avg: {movingAvg:F2} | " +
                $"Trend: {result.TrendDirection} ({slope:F4}/point) | " +
                $"R²: {result.RSquared:F3}";

            return result;
        }

        /// <summary>
        /// Detects anomalies using z-score method.
        /// </summary>
        public static List<(int Index, double Value, double ZScore)> DetectAnomalies(
            List<double> values, double threshold = 3.0)
        {
            var anomalies = new List<(int, double, double)>();
            if (values.Count < 5) return anomalies;

            double mean = values.Average();
            double stdDev = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Count);

            if (stdDev < 0.001) return anomalies;

            for (int i = 0; i < values.Count; i++)
            {
                double zScore = (values[i] - mean) / stdDev;
                if (Math.Abs(zScore) > threshold)
                    anomalies.Add((i, values[i], Math.Round(zScore, 3)));
            }

            return anomalies;
        }

        /// <summary>
        /// Calculates exponential smoothing forecast.
        /// </summary>
        public static List<double> ExponentialSmoothing(List<double> values, double alpha = 0.3, int forecastPoints = 12)
        {
            var result = new List<double>();
            if (values.Count < 3) return result;

            // Initialize with first value
            double smoothed = values[0];

            // Apply exponential smoothing
            for (int i = 1; i < values.Count; i++)
            {
                smoothed = alpha * values[i] + (1 - alpha) * smoothed;
            }

            // Forecast
            for (int i = 0; i < forecastPoints; i++)
            {
                result.Add(Math.Round(smoothed, 4));
            }

            return result;
        }
    }
}
