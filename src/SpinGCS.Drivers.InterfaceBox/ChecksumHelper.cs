namespace SpinGCS.Drivers.InterfaceBox;

public static class ChecksumHelper
{
    private static readonly ushort[] Crc16Table = PrecomputeCrc16Table();

    private static ushort[] PrecomputeCrc16Table()
    {
        var table = new ushort[256];
        for (int i = 0; i < 256; i++)
        {
            ushort crc = (ushort)i;
            for (int j = 0; j < 8; j++)
            {
                if ((crc & 1) != 0) crc = (ushort)((crc >> 1) ^ 0xA001);
                else crc >>= 1;
            }
            table[i] = crc;
        }
        return table;
    }

    public static byte CalculateXor(ReadOnlySpan<byte> data)
    {
        byte xor = 0;
        for (int i = 0; i < data.Length; i++)
        {
            xor ^= data[i];
        }
        return xor;
    }

    public static byte CalculateLrc(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        for (int i = 0; i < data.Length; i++)
        {
            sum += data[i];
        }
        return (byte)((~sum + 1) & 0xFF); // Two's complement
    }

    public static ushort CalculateCrc16Modbus(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < data.Length; i++)
        {
            byte idx = (byte)(crc ^ data[i]);
            crc = (ushort)((crc >> 8) ^ Crc16Table[idx]);
        }
        return crc;
    }
}
