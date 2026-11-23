namespace SpinGCS.Drivers.InterfaceBox;

public static class ChecksumHelper
{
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
            crc ^= data[i];
            for (int j = 0; j < 8; j++)
            {
                if ((crc & 0x0001) != 0)
                {
                    crc = (ushort)((crc >> 1) ^ 0xA001);
                }
                else
                {
                    crc >>= 1;
                }
            }
        }
        return crc;
    }
}
