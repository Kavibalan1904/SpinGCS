using System.Globalization;
using System.Text.RegularExpressions;

namespace SpinGCS.Application.Formulas;

public record FormulaPreset(
    string Name,
    string Expression,
    string Description,
    IReadOnlyList<string> Parameters);

public record ParameterMapping(
    string ParameterName,
    int? ChannelId,
    string MappingName);

public record DimensionDefinition(
    int Index,
    string Name,
    string DimensionType, // "Readout" or "Logic"
    string DisplayMode,   // "Track", "Peak+", "Peak-", "Diff"
    bool Enabled,
    bool Visible,
    bool IsStandardScale, // true = Standard, false = Sliding Scale
    double ScaleMax,
    double ScaleMin,
    int Resolution,
    double Preset,
    string Colour,
    string FormulaName,
    string FormulaExpression,
    List<ParameterMapping> ParameterMappings,
    bool WarningLimitEnabled,
    double WarningMax,
    double WarningMin,
    string WarningColour,
    bool FailLimitEnabled,
    double FailMax,
    double FailMin,
    string FailColour,
    bool PeakTrackingEnabled,
    string PeakPlusColour,
    string PeakMinusColour,
    string Units);

public static class FormulaEngine
{
    public static readonly IReadOnlyList<FormulaPreset> StandardPresets =
    [
        new("None (Single Probe)", "A", "Single probe direct readout", ["A"]),
        new("Flatness (Max - Min)", "Max(A, B, C) - Min(A, B, C)", "Peak-to-valley flatness deviation across probes", ["A", "B", "C"]),
        new("Diameter (Opposed Probes)", "A + B", "Sum of two opposing probes measuring diameter or thickness", ["A", "B"]),
        new("Thickness (A + B)", "A + B", "Total thickness across two probes", ["A", "B"]),
        new("Step Height / Difference (A - B)", "A - B", "Height step or differential between probe A and B", ["A", "B"]),
        new("Differential Sum (-A + B)", "-A + B", "Negative probe A plus probe B", ["A", "B"]),
        new("Radius / Midpoint ((A + B) / 2)", "(A + B) / 2", "Half sum or center location between two probes", ["A", "B"]),
        new("Center Shift ((A - B) / 2)", "(A - B) / 2", "Axis center offset between two opposing probes", ["A", "B"]),
        new("Shift with Offset ((A - B) / 2 + C)", "(A - B) / 2 + C", "Center shift plus reference datum probe C", ["A", "B", "C"]),
        new("Crown / Convexity (B - (A + C) / 2)", "B - (A + C) / 2", "Surface convexity or peak curvature across 3 probes", ["A", "B", "C"]),
        new("Dual Step Average ((-A + B + C - D) / 2)", "(-A + B + C - D) / 2", "Opposed dual differential average across 4 probes", ["A", "B", "C", "D"]),
        new("Dual Step Inverted ((A - B - C + D) / 2)", "(A - B - C + D) / 2", "Symmetric dual step height across 4 probes", ["A", "B", "C", "D"]),
        new("Taper / Incline ((A - B) / 100)", "(A - B) / 100", "Cone angle or taper per 100mm gauge length", ["A", "B"]),
        new("4-Point Average ((A + B + C + D) / 4)", "(A + B + C + D) / 4", "Mean dimension across 4 radial or linear probes", ["A", "B", "C", "D"]),
        new("Concentricity (2 * sqrt(A^2 + B^2))", "2 * sqrt(A^2 + B^2)", "Total concentricity deviation from orthogonal X/Y probes", ["A", "B"]),
        new("Parallelism (abs(A - B))", "abs(A - B)", "Absolute difference between two parallel reference probes", ["A", "B"]),
        new("Squareness / Perpendicularity (A - B)", "A - B", "Angular deviation of vertical shoulder from datum", ["A", "B"]),
        new("Runout (TIR)", "A", "TIR Runout (used with 'Diff' display mode)", ["A"]),
        new("Custom Expression", "", "User-defined mathematical formula", [])
    ];

    private static readonly HashSet<string> KnownFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "abs", "sqrt", "sqr", "max", "min", "avg", "med", "sin", "cos", "tan", "asin", "acos", "atan",
        "round", "floor", "ceil", "ceiling", "mod", "exp", "log", "log10", "pi", "if", "pmin", "pmax"
    };

    public static List<string> ExtractParameters(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression)) return ["A"];

        var matches = Regex.Matches(expression, @"\b[A-Za-z_][A-Za-z0-9_]*\b");
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in matches)
        {
            string token = m.Value;
            if (!KnownFunctions.Contains(token))
            {
                result.Add(token.ToUpperInvariant());
            }
        }

        return result.Count > 0 ? result.OrderBy(x => x).ToList() : ["A"];
    }

    public static (bool IsValid, string? ErrorMessage) Validate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return (false, "Expression cannot be empty.");
        }

        try
        {
            var detected = ExtractParameters(expression);
            var dummyParams = detected.ToDictionary(k => k, _ => 1.0, StringComparer.OrdinalIgnoreCase);
            var parser = new ExpressionParser(expression, dummyParams);
            parser.Parse();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static double Evaluate(string expression, IReadOnlyDictionary<string, double> parameters)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return parameters.TryGetValue("A", out double aVal) ? aVal : 0.0;
        }

        try
        {
            var parser = new ExpressionParser(expression, parameters);
            return parser.Parse();
        }
        catch
        {
            // Fallback to parameter A if expression parsing encounters syntax errors
            return parameters.TryGetValue("A", out double aVal) ? aVal : 0.0;
        }
    }

    private sealed class ExpressionParser
    {
        private readonly string _expr;
        private readonly IReadOnlyDictionary<string, double> _params;
        private int _pos;

        public ExpressionParser(string expr, IReadOnlyDictionary<string, double> parameters)
        {
            _expr = expr;
            _params = parameters;
            _pos = 0;
        }

        public double Parse()
        {
            double result = ParseExpression();
            SkipWhitespace();
            return result;
        }

        private double ParseExpression()
        {
            double left = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (_pos >= _expr.Length) break;
                char op = _expr[_pos];
                if (op == '+' || op == '-')
                {
                    _pos++;
                    double right = ParseTerm();
                    left = op == '+' ? left + right : left - right;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private double ParseTerm()
        {
            double left = ParsePower();
            while (true)
            {
                SkipWhitespace();
                if (_pos >= _expr.Length) break;
                char op = _expr[_pos];
                if (op == '*' || op == '/' || op == '%')
                {
                    _pos++;
                    double right = ParsePower();
                    if (op == '*') left *= right;
                    else if (op == '/') left = right != 0.0 ? left / right : 0.0;
                    else left = right != 0.0 ? left % right : 0.0;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private double ParsePower()
        {
            double left = ParseUnary();
            SkipWhitespace();
            if (_pos < _expr.Length && _expr[_pos] == '^')
            {
                _pos++;
                double right = ParsePower();
                left = Math.Pow(left, right);
            }
            return left;
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (_pos < _expr.Length)
            {
                if (_expr[_pos] == '+')
                {
                    _pos++;
                    return ParseUnary();
                }
                if (_expr[_pos] == '-')
                {
                    _pos++;
                    return -ParseUnary();
                }
            }
            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (_pos >= _expr.Length) return 0.0;

            if (_expr[_pos] == '(')
            {
                _pos++;
                double result = ParseExpression();
                SkipWhitespace();
                if (_pos < _expr.Length && _expr[_pos] == ')') _pos++;
                return result;
            }

            if (char.IsDigit(_expr[_pos]) || _expr[_pos] == '.')
            {
                int start = _pos;
                while (_pos < _expr.Length && (char.IsDigit(_expr[_pos]) || _expr[_pos] == '.' || _expr[_pos] == 'E' || _expr[_pos] == 'e'))
                {
                    if ((_expr[_pos] == 'E' || _expr[_pos] == 'e') && _pos + 1 < _expr.Length && (_expr[_pos + 1] == '+' || _expr[_pos + 1] == '-'))
                    {
                        _pos += 2;
                    }
                    else
                    {
                        _pos++;
                    }
                }
                string numStr = _expr[start.._pos];
                if (double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
                {
                    return num;
                }
                return 0.0;
            }

            if (char.IsLetter(_expr[_pos]) || _expr[_pos] == '_')
            {
                int start = _pos;
                while (_pos < _expr.Length && (char.IsLetterOrDigit(_expr[_pos]) || _expr[_pos] == '_'))
                {
                    _pos++;
                }
                string ident = _expr[start.._pos];

                SkipWhitespace();
                if (_pos < _expr.Length && _expr[_pos] == '(')
                {
                    // Function call: ident(arg1, arg2, ...)
                    _pos++; // skip '('
                    var args = new List<double>();
                    SkipWhitespace();
                    if (_pos < _expr.Length && _expr[_pos] != ')')
                    {
                        while (true)
                        {
                            args.Add(ParseExpression());
                            SkipWhitespace();
                            if (_pos < _expr.Length && _expr[_pos] == ',')
                            {
                                _pos++;
                            }
                            else
                            {
                                break;
                            }
                        }
                    }
                    if (_pos < _expr.Length && _expr[_pos] == ')') _pos++;

                    return EvaluateFunction(ident, args);
                }

                // Variable identifier
                foreach (var kvp in _params)
                {
                    if (string.Equals(kvp.Key, ident, StringComparison.OrdinalIgnoreCase))
                    {
                        return kvp.Value;
                    }
                }
                return 0.0;
            }

            _pos++;
            return 0.0;
        }

        private static double EvaluateFunction(string name, List<double> args)
        {
            string func = name.ToLowerInvariant();
            if (args.Count == 0)
            {
                return func == "pi" ? Math.PI : 0.0;
            }

            return func switch
            {
                "abs" => Math.Abs(args[0]),
                "sqrt" => args[0] >= 0.0 ? Math.Sqrt(args[0]) : 0.0,
                "sqr" => args[0] * args[0],
                "max" or "pmax" => args.Max(),
                "min" or "pmin" => args.Min(),
                "avg" => args.Average(),
                "med" => CalculateMedian(args),
                "sin" => Math.Sin(args[0]),
                "cos" => Math.Cos(args[0]),
                "tan" => Math.Tan(args[0]),
                "asin" => Math.Asin(Math.Clamp(args[0], -1.0, 1.0)),
                "acos" => Math.Acos(Math.Clamp(args[0], -1.0, 1.0)),
                "atan" => Math.Atan(args[0]),
                "floor" => Math.Floor(args[0]),
                "ceil" or "ceiling" => Math.Ceiling(args[0]),
                "round" => args.Count > 1 ? Math.Round(args[0], (int)args[1]) : Math.Round(args[0]),
                "exp" => Math.Exp(args[0]),
                "log10" or "log" => args[0] > 0.0 ? Math.Log10(args[0]) : 0.0,
                "mod" => args.Count > 1 && args[1] != 0.0 ? args[0] % args[1] : 0.0,
                "pi" => Math.PI,
                "if" => args.Count >= 3 ? (Math.Abs(args[0]) > 1e-9 ? args[1] : args[2]) : (args.Count > 0 ? args[0] : 0.0),
                _ => args[0]
            };
        }

        private static double CalculateMedian(List<double> values)
        {
            if (values.Count == 0) return 0.0;
            var sorted = values.OrderBy(v => v).ToList();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 != 0 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
        }

        private void SkipWhitespace()
        {
            while (_pos < _expr.Length && char.IsWhiteSpace(_expr[_pos]))
            {
                _pos++;
            }
        }
    }
}
