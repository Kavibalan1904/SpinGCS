using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SpinGCS.Drivers.SerialAscii;

public enum SerialMode
{
    FreeRunningStream,
    PolledRequestResponse
}

public class SerialChannelConfig
{
    public int InputIndex { get; set; }
    public string RequestCommand { get; set; } = "?\r";
    public string? RegexPattern { get; set; } // e.g. @"(?<val>[-+]?\d*\.?\d+)"
    public int SubstringStart { get; set; }
    public int SubstringLength { get; set; }
    public double Scale { get; set; } = 1.0;
    public double Offset { get; set; }
    public string Unit { get; set; } = "mm";
}

public class SerialAsciiConfig
{
    public string PortName { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public string Parity { get; set; } = "None"; // None, Odd, Even, Mark, Space
    public string StopBits { get; set; } = "One"; // One, Two, OnePointFive
    public string Terminator { get; set; } = "\r\n";
    public SerialMode Mode { get; set; } = SerialMode.PolledRequestResponse;
    public int PollIntervalMs { get; set; } = 20;
    public List<SerialChannelConfig> Channels { get; set; } = [];
}

public static class SerialAsciiParser
{
    private static readonly ConcurrentDictionary<string, Regex> RegexCache = new();
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    public static bool TryParse(
        string rawLine,
        SerialChannelConfig channelConfig,
        out double parsedValue)
    {
        parsedValue = 0.0;
        if (string.IsNullOrWhiteSpace(rawLine)) return false;

        string trimmed = rawLine.Trim();

        // 1. Regex Parsing
        if (!string.IsNullOrEmpty(channelConfig.RegexPattern))
        {
            try
            {
                var regex = RegexCache.GetOrAdd(channelConfig.RegexPattern, p => new Regex(p, RegexOptions.Compiled, RegexTimeout));
                var match = regex.Match(trimmed);
                if (match.Success)
                {
                    string matchStr = match.Groups["val"].Success ? match.Groups["val"].Value : match.Value;
                    if (double.TryParse(matchStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                    {
                        parsedValue = val * channelConfig.Scale + channelConfig.Offset;
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
            {
                return false;
            }
            return false;
        }

        // 2. Substring Parsing with Spans (Zero Allocations)
        if (channelConfig.SubstringLength > 0 && channelConfig.SubstringStart + channelConfig.SubstringLength <= trimmed.Length)
        {
            var subSpan = trimmed.AsSpan(channelConfig.SubstringStart, channelConfig.SubstringLength).Trim();
            if (double.TryParse(subSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                parsedValue = val * channelConfig.Scale + channelConfig.Offset;
                return true;
            }
            return false;
        }

        // 3. Fallback direct numeric parse with Span
        if (double.TryParse(trimmed.AsSpan(), NumberStyles.Float, CultureInfo.InvariantCulture, out double directVal))
        {
            parsedValue = directVal * channelConfig.Scale + channelConfig.Offset;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Parses multi-channel hardware frames formatted as:
    /// SRT00000000 0810220 0000000 017 ch0 ch1 ch2 ch3 ch4 ch5 ch6 ch7 END
    /// </summary>
    public static bool TryParseSrtFrame(string rawLine, out double[] channelCounts)
    {
        channelCounts = [];
        if (string.IsNullOrWhiteSpace(rawLine)) return false;

        string trimmed = rawLine.Trim();
        int srtIdx = trimmed.IndexOf("SRT", StringComparison.Ordinal);
        int endIdx = trimmed.LastIndexOf("END", StringComparison.Ordinal);
        if (srtIdx < 0 || endIdx <= srtIdx) return false;

        string frame = trimmed.Substring(srtIdx, endIdx - srtIdx + 3);
        string[] tokens = frame.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 12) return false;
        if (!tokens[^1].Equals("END", StringComparison.Ordinal)) return false;

        double[] parsed = new double[8];
        int startChannelToken = tokens.Length - 9;
        for (int i = 0; i < 8; i++)
        {
            if (!double.TryParse(tokens[startChannelToken + i], NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                return false;
            }
            parsed[i] = val;
        }

        channelCounts = parsed;
        return true;
    }
}
