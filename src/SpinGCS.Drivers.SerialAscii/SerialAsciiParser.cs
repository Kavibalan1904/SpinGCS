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
            var match = Regex.Match(trimmed, channelConfig.RegexPattern);
            if (match.Success)
            {
                string matchStr = match.Groups["val"].Success ? match.Groups["val"].Value : match.Value;
                if (double.TryParse(matchStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                {
                    parsedValue = val * channelConfig.Scale + channelConfig.Offset;
                    return true;
                }
            }
            return false;
        }

        // 2. Substring Parsing
        if (channelConfig.SubstringLength > 0 && channelConfig.SubstringStart + channelConfig.SubstringLength <= trimmed.Length)
        {
            string sub = trimmed.Substring(channelConfig.SubstringStart, channelConfig.SubstringLength).Trim();
            if (double.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                parsedValue = val * channelConfig.Scale + channelConfig.Offset;
                return true;
            }
            return false;
        }

        // 3. Fallback direct numeric parse
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double directVal))
        {
            parsedValue = directVal * channelConfig.Scale + channelConfig.Offset;
            return true;
        }

        return false;
    }
}
