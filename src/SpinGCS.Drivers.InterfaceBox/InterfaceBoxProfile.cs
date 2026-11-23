using System.Text.Json.Serialization;

namespace SpinGCS.Drivers.InterfaceBox;

public enum TransportType
{
    Tcp,
    Serial,
    VirtualCom,
    UsbHid
}

public enum CommunicationMode
{
    Polled,
    FreeRunningStream
}

public enum FramingType
{
    Terminator,
    FixedLength,
    BinaryHeader
}

public enum ParserType
{
    Regex,
    ByteOffset
}

public enum ChecksumType
{
    None,
    Xor,
    Lrc,
    Crc16
}

public class InterfaceBoxProfile
{
    public string ProfileName { get; set; } = "PLACEHOLDER - Marposs H10 Interface Box";
    public string Description { get; set; } = "PLACEHOLDER – replace with the box's real protocol once manual is provided";
    public TransportType Transport { get; set; } = TransportType.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 55555;
    public string ComPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public string Parity { get; set; } = "None";
    public string StopBits { get; set; } = "One";

    public CommunicationMode Mode { get; set; } = CommunicationMode.Polled;
    public string InitHandshakeCommand { get; set; } = "INIT\r\n";
    public string ExpectedHandshakeResponse { get; set; } = "READY\r\n";

    public string RequestFormatPerInput { get; set; } = "READ:CH{index}\r\n";
    public FramingType Framing { get; set; } = FramingType.Terminator;
    public string Terminator { get; set; } = "\r\n";

    public ParserType Parser { get; set; } = ParserType.Regex;
    public string RegexPattern { get; set; } = @"CH(?<ch>\d+):(?<val>[-+]?\d*\.?\d+)";
    public int ByteOffsetStart { get; set; }
    public int ByteOffsetLength { get; set; }

    public ChecksumType Checksum { get; set; } = ChecksumType.None;
    public int TimeoutMs { get; set; } = 1000;
    public int NumberOfInputs { get; set; } = 8;
    public bool OutputIsEngineeringUnits { get; set; } = true;
    public string Unit { get; set; } = "mm";
    public double ScaleToMm { get; set; } = 1.0;
    public string? BoxZeroCommandFormat { get; set; } = "ZERO:CH{index}\r\n";
}
