using FluentAssertions;
using SpinGCS.Drivers.Modbus;
using Xunit;

namespace SpinGCS.Drivers.Tests;

public class ModbusDecoderTests
{
    [Fact]
    public void Decode_Int16_BigEndian_DecodesPositiveAndNegativeCorrectly()
    {
        // 0x04D2 = +1234
        ushort[] posRegs = [0x04D2];
        double posVal = ModbusDecoder.Decode(posRegs, ModbusDataType.Int16, ModbusByteOrder.BigEndian, scale: 0.01, offset: 0.0);
        posVal.Should().Be(12.34);

        // 0xFC2E = -978
        ushort[] negRegs = [0xFC2E];
        double negVal = ModbusDecoder.Decode(negRegs, ModbusDataType.Int16, ModbusByteOrder.BigEndian, scale: 1.0, offset: 0.0);
        negVal.Should().Be(-978.0);
    }

    [Fact]
    public void Decode_Int16_ByteSwap_SwapsBytesProperly()
    {
        // Big-endian 0x1234 swapped is 0x3412
        ushort[] swappedRegs = [0x3412];
        double val = ModbusDecoder.Decode(swappedRegs, ModbusDataType.Int16, ModbusByteOrder.ByteSwap);
        val.Should().Be(0x1234);
    }

    [Fact]
    public void Decode_Int32_AllFourByteOrders_DecodesExpectedValues()
    {
        // Target 32-bit int: 0x12345678 = 305419896
        // Big-endian (ABCD): reg0 = 0x1234, reg1 = 0x5678
        ushort[] abcd = [0x1234, 0x5678];
        ModbusDecoder.Decode(abcd, ModbusDataType.Int32, ModbusByteOrder.BigEndian).Should().Be(305419896);

        // Little-endian (DCBA): reg0 = 0x7856, reg1 = 0x3412
        ushort[] dcba = [0x7856, 0x3412];
        ModbusDecoder.Decode(dcba, ModbusDataType.Int32, ModbusByteOrder.LittleEndian).Should().Be(305419896);

        // WordSwap (CDAB): reg0 = 0x5678, reg1 = 0x1234
        ushort[] cdab = [0x5678, 0x1234];
        ModbusDecoder.Decode(cdab, ModbusDataType.Int32, ModbusByteOrder.WordSwap).Should().Be(305419896);

        // ByteSwap (BADC): reg0 = 0x3412, reg1 = 0x7856
        ushort[] badc = [0x3412, 0x7856];
        ModbusDecoder.Decode(badc, ModbusDataType.Int32, ModbusByteOrder.ByteSwap).Should().Be(305419896);
    }

    [Fact]
    public void Decode_Float32_IEEE754_DecodesAccurately()
    {
        // IEEE 754 32-bit float: 12.5f = 0x41480000 -> reg0 = 0x4148, reg1 = 0x0000
        ushort[] regs = [0x4148, 0x0000];
        double val = ModbusDecoder.Decode(regs, ModbusDataType.Float32, ModbusByteOrder.BigEndian);
        val.Should().Be(12.5);
    }
}
