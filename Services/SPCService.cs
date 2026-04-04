using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace ReportingApp.Services
{
    /// <summary>
    /// Statistical Process Control (SPC) analysis service.
    /// Provides Control Charts with UCL/LCL calculations.
    /// </summary>
    public static class SPCService
    {
        public class SPCResult
        {
            public string SensorName { get; set; } = "";
            public double Mean { get; set; }
            public double UCL { get; set; } // Upper Control Limit
            public double LCL { get; set; } // Lower Control Limit
            public double UWL { get; set; } // Upper Warning Limit
            public double LWL { get; set; } // Lower Warning Limit
            public double StandardDeviation { get; set; }
            public List<SPCPoint> Points { get; set; } = new();
            public int OutOfControlCount { get; set; }
            public bool IsInControl => OutOfControlCount == 0;
        }

        public class SPCPoint
        {
            public double Value { get; set; }
            public DateTime Timestamp { get; set; }
            public bool IsOutOfControl { get; set; }
            public bool IsWarning { get; set; }
            public string Reason { get; set; } = "";
        }

        /// <summary>
        /// Generates X-bar control chart data for a sensor.
        /// </summary>
        public static SPCResult GenerateControlChart(
            DataTable data, string sensorColumn, string? dateTimeColumn = null,
            int subgroupSize = 5)
        {
            var result = new SPCResult { SensorName = sensorColumn };

            var values = new List<(double Value, DateTime Time)>();
            foreach (DataRow row in data.Rows)
            {
                if (row[sensorColumn] == DBNull.Value) continue;
                double val = Convert.ToDouble(row[sensorColumn]);
                DateTime time = DateTime.Now;
                if (dateTimeColumn != null && row[dateTimeColumn] != DBNull.Value)
                    time = Convert.ToDateTime(row[dateTimeColumn]);
                values.Add((val, time));
            }

            if (values.Count < 3) return result;

            // Calculate subgroup means
            var subgroupMeans = new List<(double Mean, DateTime Time)>();
            for (int i = 0; i < values.Count; i += subgroupSize)
            {
                var group = values.Skip(i).Take(subgroupSize).ToList();
                if (group.Count > 0)
                {
                    subgroupMeans.Add((group.Average(g => g.Value), group.Last().Time));
                }
            }

            // Overall mean and standard deviation
            double mean = subgroupMeans.Average(s => s.Mean);
            double sumSq = subgroupMeans.Sum(s => (s.Mean - mean) * (s.Mean - mean));
            double stdDev = Math.Sqrt(sumSq / Math.Max(1, subgroupMeans.Count - 1));

            // Control limits (3-sigma)
            double ucl = mean + 3 * stdDev;
            double lcl = mean - 3 * stdDev;
            double uwl = mean + 2 * stdDev;
            double lwl = mean - 2 * stdDev;

            result.Mean = mean;
            result.StandardDeviation = stdDev;
            result.UCL = Math.Round(ucl, 4);
            result.LCL = Math.Round(lcl, 4);
            result.UWL = Math.Round(uwl, 4);
            result.LWL = Math.Round(lwl, 4);

            // Evaluate each point
            foreach (var (m, t) in subgroupMeans)
            {
                var point = new SPCPoint { Value = m, Timestamp = t };

                if (m > ucl || m < lcl)
                {
                    point.IsOutOfControl = true;
                    point.Reason = m > ucl ? "Above UCL" : "Below LCL";
                    result.OutOfControlCount++;
                }
                else if (m > uwl || m < lwl)
                {
                    point.IsWarning = true;
                    point.Reason = m > uwl ? "Above UWL" : "Below LWL";
                }

                result.Points.Add(point);
            }

            return result;
        }

        /// <summary>
        /// Detects runs (7+ consecutive points on same side of mean).
        /// </summary>
        public static List<int> DetectRuns(List<double> values, double mean)
        {
            var runStarts = new List<int>();
            if (values.Count < 7) return runStarts;

            int consecutiveAbove = 0, consecutiveBelow = 0;
            int runStartAbove = -1, runStartBelow = -1;

            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] > mean)
                {
                    consecutiveAbove++;
                    if (runStartAbove < 0) runStartAbove = i;
                    consecutiveBelow = 0;
                    runStartBelow = -1;

                    if (consecutiveAbove == 7) runStarts.Add(runStartAbove);
                }
                else if (values[i] < mean)
                {
                    consecutiveBelow++;
                    if (runStartBelow < 0) runStartBelow = i;
                    consecutiveAbove = 0;
                    runStartAbove = -1;

                    if (consecutiveBelow == 7) runStarts.Add(runStartBelow);
                }
                else
                {
                    consecutiveAbove = 0;
                    consecutiveBelow = 0;
                    runStartAbove = -1;
                    runStartBelow = -1;
                }
            }

            return runStarts;
        }

        /// <summary>
        /// Detects trends (7+ consecutive points increasing or decreasing).
        /// </summary>
        public static List<int> DetectTrends(List<double> values)
        {
            var trendStarts = new List<int>();
            if (values.Count < 7) return trendStarts;

            int increasing = 1, decreasing = 1;
            int incStart = 0, decStart = 0;

            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] > values[i - 1])
                {
                    increasing++;
                    if (increasing == 2) incStart = i - 1;
                    decreasing = 1;
                    if (increasing == 7) trendStarts.Add(incStart);
                }
                else if (values[i] < values[i - 1])
                {
                    decreasing++;
                    if (decreasing == 2) decStart = i - 1;
                    increasing = 1;
                    if (decreasing == 7) trendStarts.Add(decStart);
                }
                else
                {
                    increasing = 1;
                    decreasing = 1;
                }
            }

            return trendStarts;
        }
    }
}
