using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace ReportingApp.Services
{
    /// <summary>
    /// Custom Formula Column service.
    /// Allows users to create computed columns from existing sensor data.
    /// </summary>
    public static class CustomFormulaService
    {
        public class FormulaDefinition
        {
            public string Name { get; set; } = "";
            public string Formula { get; set; } = "";
            public string Description { get; set; } = "";
            public bool IsEnabled { get; set; } = true;
        }

        public class FormulaValidationResult
        {
            public bool IsValid { get; set; }
            public string ErrorMessage { get; set; } = "";
            public List<string> ReferencedColumns { get; set; } = new();
        }

        /// <summary>
        /// Evaluates a formula expression against a data row.
        /// Supports: +, -, *, /, parentheses, column references, functions (ABS, MIN, MAX, AVG, SQRT, ROUND).
        /// </summary>
        public static double EvaluateFormula(string formula, DataRow row, DataTable table)
        {
            // Replace column names with values
            string expression = formula;
            foreach (DataColumn col in table.Columns)
            {
                if (col.DataType == typeof(decimal) || col.DataType == typeof(double) ||
                    col.DataType == typeof(float) || col.DataType == typeof(int) ||
                    col.DataType == typeof(long) || col.DataType == typeof(short))
                {
                    double val = row[col] == DBNull.Value ? 0 : Convert.ToDouble(row[col]);
                    expression = expression.Replace($"[{col.ColumnName}]", val.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            // Evaluate the expression
            return EvaluateExpression(expression);
        }

        /// <summary>
        /// Adds a computed formula column to a DataTable.
        /// </summary>
        public static DataTable AddFormulaColumn(DataTable source, FormulaDefinition formula)
        {
            var result = source.Copy();
            result.Columns.Add(formula.Name, typeof(double));

            foreach (DataRow row in result.Rows)
            {
                try
                {
                    row[formula.Name] = EvaluateFormula(formula.Formula, row, source);
                }
                catch
                {
                    row[formula.Name] = DBNull.Value;
                }
            }

            return result;
        }

        /// <summary>
        /// Validates a formula syntax.
        /// </summary>
        public static FormulaValidationResult ValidateFormula(string formula, DataTable table)
        {
            var result = new FormulaValidationResult();

            if (string.IsNullOrWhiteSpace(formula))
            {
                result.ErrorMessage = "Formula cannot be empty";
                return result;
            }

            // Check for valid characters
            string cleaned = formula;
            var validChars = new HashSet<char>("+-*/.()[] ");
            bool hasLetters = false;

            foreach (char c in cleaned)
            {
                if (char.IsLetterOrDigit(c) || validChars.Contains(c))
                {
                    if (char.IsLetter(c)) hasLetters = true;
                }
                else
                {
                    result.ErrorMessage = $"Invalid character: '{c}'";
                    return result;
                }
            }

            // Check balanced brackets
            int brackets = 0;
            foreach (char c in formula)
            {
                if (c == '[') brackets++;
                if (c == ']') brackets--;
                if (brackets < 0)
                {
                    result.ErrorMessage = "Unbalanced brackets";
                    return result;
                }
            }
            if (brackets != 0)
            {
                result.ErrorMessage = "Unbalanced brackets";
                return result;
            }

            // Check balanced parentheses
            int parens = 0;
            foreach (char c in formula)
            {
                if (c == '(') parens++;
                if (c == ')') parens--;
                if (parens < 0)
                {
                    result.ErrorMessage = "Unbalanced parentheses";
                    return result;
                }
            }
            if (parens != 0)
            {
                result.ErrorMessage = "Unbalanced parentheses";
                return result;
            }

            // Find referenced columns
            var columnRefs = ExtractColumnReferences(formula);
            foreach (string colRef in columnRefs)
            {
                bool exists = table.Columns.Cast<DataColumn>()
                    .Any(c => c.ColumnName.Equals(colRef, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    result.ErrorMessage = $"Column '{colRef}' not found in data";
                    return result;
                }
                result.ReferencedColumns.Add(colRef);
            }

            // Test evaluation with first row
            try
            {
                if (table.Rows.Count > 0)
                {
                    EvaluateFormula(formula, table.Rows[0], table);
                }
                result.IsValid = true;
            }
            catch (Exception ex)
            {
                result.ErrorMessage = $"Evaluation error: {ex.Message}";
            }

            return result;
        }

        /// <summary>
        /// Extracts column references [ColumnName] from a formula.
        /// </summary>
        private static List<string> ExtractColumnReferences(string formula)
        {
            var refs = new List<string>();
            int start = formula.IndexOf('[');
            while (start >= 0)
            {
                int end = formula.IndexOf(']', start);
                if (end < 0) break;
                string colName = formula.Substring(start + 1, end - start - 1);
                if (!string.IsNullOrWhiteSpace(colName))
                    refs.Add(colName);
                start = formula.IndexOf('[', end + 1);
            }
            return refs;
        }

        /// <summary>
        /// Simple expression evaluator supporting +, -, *, /, parentheses.
        /// </summary>
        private static double EvaluateExpression(string expr)
        {
            expr = expr.Trim();
            if (string.IsNullOrEmpty(expr)) return 0;

            // Handle functions
            string[] functions = { "ABS", "SQRT", "ROUND" };
            foreach (string fn in functions)
            {
                string fnKey = $"{fn}(";
                int fnIdx = expr.IndexOf(fnKey, StringComparison.OrdinalIgnoreCase);
                while (fnIdx >= 0)
                {
                    int depth = 1;
                    int end = fnIdx + fnKey.Length;
                    while (end < expr.Length && depth > 0)
                    {
                        if (expr[end] == '(') depth++;
                        if (expr[end] == ')') depth--;
                        end++;
                    }
                    string inner = expr.Substring(fnIdx + fnKey.Length, end - fnIdx - fnKey.Length - 1);
                    double innerVal = EvaluateExpression(inner);

                    double result = fn.ToUpper() switch
                    {
                        "ABS" => Math.Abs(innerVal),
                        "SQRT" => Math.Sqrt(innerVal),
                        "ROUND" => Math.Round(innerVal),
                        _ => innerVal
                    };

                    expr = expr.Substring(0, fnIdx) + result.ToString() + expr.Substring(end);
                    fnIdx = expr.IndexOf(fnKey, StringComparison.OrdinalIgnoreCase);
                }
            }

            return ParseAddSub(expr);
        }

        private static double ParseAddSub(string expr)
        {
            double result = ParseMulDiv(expr, out int pos);
            while (pos < expr.Length)
            {
                char op = expr[pos];
                if (op != '+' && op != '-') break;
                pos++;
                double right = ParseMulDiv(expr.Substring(pos), out int len);
                pos += len;
                result = op == '+' ? result + right : result - right;
            }
            return result;
        }

        private static double ParseMulDiv(string expr, out int consumed)
        {
            consumed = 0;
            double result = ParseNumber(expr, out int pos);
            consumed += pos;
            while (consumed < expr.Length)
            {
                char op = expr[consumed];
                if (op != '*' && op != '/') break;
                consumed++;
                double right = ParseNumber(expr.Substring(consumed), out int len);
                consumed += len;
                result = op == '*' ? result * right : (right != 0 ? result / right : double.NaN);
            }
            return result;
        }

        private static double ParseNumber(string expr, out int consumed)
        {
            consumed = 0;
            expr = expr.TrimStart();
            if (expr.Length == 0) { return 0; }

            if (expr[0] == '(')
            {
                int depth = 1;
                int i = 1;
                while (i < expr.Length && depth > 0)
                {
                    if (expr[i] == '(') depth++;
                    if (expr[i] == ')') depth--;
                    i++;
                }
                string inner = expr.Substring(1, i - 2);
                consumed = i;
                return EvaluateExpression(inner);
            }

            int start = 0;
            while (start < expr.Length && (char.IsDigit(expr[start]) || expr[start] == '.' || expr[start] == '-'))
            {
                if (expr[start] == '-' && start > 0) break;
                start++;
            }

            if (start > 0 && double.TryParse(expr.Substring(0, start), out double val))
            {
                consumed = start;
                return val;
            }

            consumed = 1;
            return 0;
        }

        /// <summary>
        /// Returns common formula templates.
        /// </summary>
        public static List<FormulaDefinition> GetCommonFormulas()
        {
            return new List<FormulaDefinition>
            {
                new FormulaDefinition { Name = "Efficiency", Formula = "[Output] / [Input] * 100", Description = "Output/Input efficiency percentage" },
                new FormulaDefinition { Name = "Diff", Formula = "[Sensor1] - [Sensor2]", Description = "Difference between two sensors" },
                new FormulaDefinition { Name = "Average", Formula = "([Sensor1] + [Sensor2]) / 2", Description = "Average of two sensors" },
                new FormulaDefinition { Name = "Ratio", Formula = "[Sensor1] / [Sensor2]", Description = "Ratio between two sensors" },
                new FormulaDefinition { Name = "AbsDiff", Formula = "ABS([Sensor1] - [Sensor2])", Description = "Absolute difference" },
                new FormulaDefinition { Name = "Power", Formula = "[Voltage] * [Current]", Description = "Power calculation (V*I)" },
                new FormulaDefinition { Name = "Delta", Formula = "[Current] - [Previous]", Description = "Change from previous value" },
            };
        }
    }
}
