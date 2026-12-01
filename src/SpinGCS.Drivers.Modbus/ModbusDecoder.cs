using System.Buffers.Binary;

namespace SpinGCS.Drivers.Modbus;

public enum ModbusDataType
{
    Int16,
    UInt16,
    Int32,
    UInt32,
    Float32
}

public enum ModbusByteOrder
{
    BigEndian,       // AB or ABCD
    LittleEndian,    // BA or DCBA
    WordSwap,        // CDAB
    ByteSwap         // BADC
}

public enum ModbusTransport
{
    Tcp,
    Rtu
}

public class ModbusChannelConfig
{
    public int InputIndex { get; set; }
    public ushort RegisterAddress { get; set; }
    public ushort RegisterCount { get; set; } = 1;
    public ModbusDataType DataType { get; set; } = ModbusDataType.Int16;
    public ModbusByteOrder ByteOrder { get; set; } = ModbusByteOrder.BigEndian;
    public double Scale { get; set; } = 1.0;
    public double Offset { get; set; }
    public string Unit { get; set; } = "V";
}

public class ModbusConfig
{
    public ModbusTransport Transport { get; set; } = ModbusTransport.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 502;
    public string ComPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public byte UnitId { get; set; } = 1;
    public int PollIntervalMs { get; set; } = 20; // 50 Hz default
    public List<ModbusChannelConfig> Channels { get; set; } = [];
}

public static class ModbusDecoder
{
    public static double Decode(
        ushort[] registers,
        ModbusDataType dataType,
        ModbusByteOrder byteOrder,
        double scale = 1.0,
        double offset = 0.0)
    {
        if (registers.Length == 0) return 0.0;

        double rawVal = 0.0;
        switch (dataType)
        {
            case ModbusDataType.UInt16:
            {
                ushort reg = registers[0];
                if (byteOrder == ModbusByteOrder.ByteSwap || byteOrder == ModbusByteOrder.LittleEndian)
                {
                    reg = BinaryPrimitives.ReverseEndianness(reg);
                }
                rawVal = reg;
                break;
            }

            case ModbusDataType.Int16:
            {
                ushort reg = registers[0];
                if (byteOrder == ModbusByteOrder.ByteSwap || byteOrder == ModbusByteOrder.LittleEndian)
                {
                    reg = BinaryPrimitives.ReverseEndianness(reg);
                }
                rawVal = (short)reg;
                break;
            }

            case ModbusDataType.UInt32:
            case ModbusDataType.Int32:
            case ModbusDataType.Float32:
            {
                if (registers.Length < 2)
                {
                    throw new ArgumentException("32-bit Modbus types require at least 2 registers", nameof(registers));
                }

                Span<byte> b = stackalloc byte[4];
                byte r0High = (byte)(registers[0] >> 8);
                byte r0Low = (byte)(registers[0] & 0xFF);
                byte r1High = (byte)(registers[1] >> 8);
                byte r1Low = (byte)(registers[1] & 0xFF);

                switch (byteOrder)
                {
                    case ModbusByteOrder.BigEndian: // ABCD
                        b[0] = r0High; b[1] = r0Low; b[2] = r1High; b[3] = r1Low;
                        break;
                    case ModbusByteOrder.LittleEndian: // DCBA
                        b[0] = r1Low; b[1] = r1High; b[2] = r0Low; b[3] = r0High;
                        break;
                    case ModbusByteOrder.WordSwap: // CDAB
                        b[0] = r1High; b[1] = r1Low; b[2] = r0High; b[3] = r0Low;
                        break;
                    case ModbusByteOrder.ByteSwap: // BADC
                        b[0] = r0Low; b[1] = r0High; b[2] = r1Low; b[3] = r1High;
                        break;
                }

                if (dataType == ModbusDataType.Int32)
                {
                    rawVal = BinaryPrimitives.ReadInt32BigEndian(b);
                }
                else if (dataType == ModbusDataType.UInt32)
                {
                    rawVal = BinaryPrimitives.ReadUInt32BigEndian(b);
                }
                else
                {
                    rawVal = BinaryPrimitives.ReadSingleBigEndian(b);
                }
                break;
            }
        }

        return rawVal * scale + offset;
    }
}
