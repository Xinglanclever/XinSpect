using Xunit;

namespace XinSpect.Tests;

/// <summary>只注入假的 SMBus／transport；驗證正式傳輸與事實投影不把缺值或未知模式當成數字。</summary>
public sealed class PmbusReaderRegressionTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const byte Address = 0x40;
    private const uint Base = FakeSmbusIo.Base;

    [Fact]
    public void Byte_read_fails_when_the_completed_transaction_has_no_data_port_value()
    {
        var inner = RespondingIo();
        var io = new DataPortFaultIo(inner, PmbusDecoder.CmdMfrId, failLow: true, failHigh: false);
        var transport = new PsuPmbusTransport(io, Base);

        Assert.Null(transport.ReadByte(Address, PmbusDecoder.CmdMfrId));
        Assert.DoesNotContain(Base + 6, io.Reads);
        AssertReadProtocol(inner, PmbusDecoder.CmdMfrId, word: false);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Word_read_requires_both_data_ports(bool failLow, bool failHigh)
    {
        var inner = RespondingIo(wordValue: 0x1234);
        var io = new DataPortFaultIo(inner, PmbusDecoder.CmdReadVin, failLow, failHigh);
        var transport = new PsuPmbusTransport(io, Base);

        Assert.Null(transport.ReadWord(Address, PmbusDecoder.CmdReadVin));
        AssertReadProtocol(inner, PmbusDecoder.CmdReadVin, word: true);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)0x5A)]
    [InlineData((byte)0xFF)]
    public void Successful_byte_values_including_zero_are_preserved(byte value)
    {
        var inner = RespondingIo(byteValue: value);
        var io = new DataPortFaultIo(inner, PmbusDecoder.CmdMfrId, failLow: false, failHigh: true);
        var transport = new PsuPmbusTransport(io, Base);

        Assert.Equal(value, transport.ReadByte(Address, PmbusDecoder.CmdMfrId));
        Assert.DoesNotContain(Base + 6, io.Reads);
        AssertReadProtocol(inner, PmbusDecoder.CmdMfrId, word: false);
    }

    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)0x0034)]
    [InlineData((ushort)0x1200)]
    [InlineData((ushort)0xABCD)]
    public void Successful_word_values_preserve_zero_bytes_and_little_endian_order(ushort value)
    {
        var inner = RespondingIo(wordValue: value);
        var transport = new PsuPmbusTransport(inner, Base);

        Assert.Equal(value, transport.ReadWord(Address, PmbusDecoder.CmdReadVin));
        AssertReadProtocol(inner, PmbusDecoder.CmdReadVin, word: true);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_missing_VIN_data_byte_does_not_publish_zero_through_the_real_transport(bool failLow, bool failHigh)
    {
        var inner = RespondingIo(wordValue: 0);
        var io = new DataPortFaultIo(inner, PmbusDecoder.CmdReadVin, failLow, failHigh);
        var facts = PsuPmbusFactsService.Collect(At, new PsuPmbusTransport(io, Base));

        Assert.Equal(4, facts.Count);
        var vin = Assert.Single(facts, f => f.Key == "psu.pmbus.vin");
        AssertReadError(vin);
        Assert.Equal("該命令 NAK", vin.UnavailableReason);
        Assert.Contains("命令未回應", vin.Value);
        Assert.All(facts.Where(f => f.Key != "psu.pmbus.vin"), f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(0d, f.NumericValue);
        });
        Assert.DoesNotContain(inner.Writes, w => w.Port == Base + 5 || w.Port == Base + 6);
        Assert.All(inner.Writes.Where(w => w.Port == Base + 4), w => Assert.Equal(1, w.Value & 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData((byte)0x20)]
    [InlineData((byte)0x40)]
    [InlineData((byte)0x60)]
    [InlineData((byte)0x80)]
    [InlineData((byte)0xA0)]
    [InlineData((byte)0xC0)]
    [InlineData((byte)0xE0)]
    public void VOUT_without_a_supported_mode_retains_raw_evidence_and_never_guesses_Linear11(byte? mode)
    {
        var facts = PsuPmbusFactsService.Collect(At, new RailTransport(mode, voutRaw: 1));
        var vout = Assert.Single(facts, f => f.Key == "psu.pmbus.vout");

        AssertReadError(vout);
        Assert.Equal("V", vout.Unit);
        Assert.Equal(At, vout.MeasuredAtUtc);
        Assert.Contains("無法解碼", vout.Value);
        Assert.Contains("原始 0x0001", vout.Source);
        Assert.Contains("VOUT_MODE", vout.UnavailableReason);
        if (mode is { } m)
        {
            Assert.Contains($"VOUT_MODE 0x{m:X2}", vout.Source);
            Assert.Contains($"VOUT_MODE 0x{m:X2}", vout.UnavailableReason);
            Assert.Contains("未支援", vout.UnavailableReason);
        }
        else
        {
            Assert.Contains("VOUT_MODE 未回應", vout.Source);
            Assert.Contains("VOUT_MODE 未回應", vout.UnavailableReason);
        }
        AssertOtherRails(facts);
    }

    [Theory]
    [InlineData((byte)0x00, (ushort)1, 1d)]
    [InlineData((byte)0x17, (ushort)2000, 3.90625)]
    [InlineData((byte)0x17, (ushort)0, 0d)]
    [InlineData((byte)0x1F, (ushort)16, 8d)]
    public void Supported_Linear16_mode_preserves_values_and_zero(byte mode, ushort raw, double expected)
    {
        var facts = PsuPmbusFactsService.Collect(At, new RailTransport(mode, raw));
        var vout = Assert.Single(facts, f => f.Key == "psu.pmbus.vout");

        Assert.Equal(FactAvailability.Present, vout.Availability);
        Assert.Equal(FactTrustLevel.Measured, vout.Trust);
        Assert.Equal(expected, vout.NumericValue);
        Assert.Null(vout.UnavailableReason);
        Assert.Contains($"原始 0x{raw:X4}（VOUT_MODE 0x{mode:X2}）", vout.Source);
        AssertOtherRails(facts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData((byte)0x00)]
    [InlineData((byte)0x20)]
    public void Missing_READ_VOUT_keeps_the_existing_command_failure_for_any_mode(byte? mode)
    {
        var facts = PsuPmbusFactsService.Collect(At, new RailTransport(mode, voutRaw: null));
        var vout = Assert.Single(facts, f => f.Key == "psu.pmbus.vout");

        AssertReadError(vout);
        Assert.Equal("該命令 NAK", vout.UnavailableReason);
        Assert.Contains("命令未回應", vout.Value);
        Assert.DoesNotContain("原始", vout.Source);
        AssertOtherRails(facts);
    }

    private static FakeSmbusIo RespondingIo(byte byteValue = 0x43, ushort wordValue = 0) => new()
    {
        Respond = (slave, command) => slave != Address ? null : command switch
        {
            PmbusDecoder.CmdMfrId => byteValue,
            PmbusDecoder.CmdVoutMode => (byte)0,
            _ => null,
        },
        WordRespond = (slave, _) => slave == Address ? wordValue : null,
    };

    private static void AssertReadProtocol(FakeSmbusIo io, byte command, bool word)
    {
        Assert.Equal(4, io.Writes.Count);
        Assert.Equal((byte)((Address << 1) | 1), Assert.Single(io.Writes, w => w.Port == Base + 4).Value);
        Assert.Equal(command, Assert.Single(io.Writes, w => w.Port == Base + 3).Value);
        Assert.Equal(word ? (byte)0x4C : (byte)0x48, Assert.Single(io.Writes, w => w.Port == Base + 2).Value);
        Assert.DoesNotContain(io.Writes, w => w.Port == Base + 5 || w.Port == Base + 6);
    }

    private static void AssertReadError(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason ?? "");
    }

    private static void AssertOtherRails(IReadOnlyList<HardwareFact> facts)
    {
        Assert.Equal(new[] { "psu.pmbus.vin", "psu.pmbus.vout", "psu.pmbus.pout", "psu.pmbus.temp1" }, facts.Select(f => f.Key));
        Assert.Equal(12d, Assert.Single(facts, f => f.Key == "psu.pmbus.vin").NumericValue);
        Assert.Equal(300d, Assert.Single(facts, f => f.Key == "psu.pmbus.pout").NumericValue);
        Assert.Equal(40d, Assert.Single(facts, f => f.Key == "psu.pmbus.temp1").NumericValue);
        Assert.All(facts.Where(f => f.Key != "psu.pmbus.vout"), f => Assert.Equal(FactAvailability.Present, f.Availability));
    }

    private sealed class DataPortFaultIo(FakeSmbusIo inner, byte failedCommand, bool failLow, bool failHigh) : ISmbusIo
    {
        private byte _command;
        public List<uint> Reads { get; } = new();

        public byte? In(uint port)
        {
            Reads.Add(port);
            if (_command == failedCommand && ((port == Base + 5 && failLow) || (port == Base + 6 && failHigh)))
                return null;
            return inner.In(port);
        }

        public bool Out(uint port, byte value)
        {
            if (port == Base + 3) _command = value;
            return inner.Out(port, value);
        }
    }

    private sealed class RailTransport(byte? mode, ushort? voutRaw) : PsuPmbusFactsService.ITransport
    {
        public byte? ReadByte(byte slave7, byte command) => slave7 != Address ? null : command switch
        {
            PmbusDecoder.CmdMfrId => (byte)0x43,
            PmbusDecoder.CmdVoutMode => mode,
            _ => null,
        };

        public ushort? ReadWord(byte slave7, byte command) => slave7 != Address ? null : command switch
        {
            PmbusDecoder.CmdReadVin => (ushort)12,
            PmbusDecoder.CmdReadVout => voutRaw,
            PmbusDecoder.CmdReadPout => (ushort)300,
            PmbusDecoder.CmdReadTemperature1 => (ushort)40,
            _ => null,
        };
    }
}
