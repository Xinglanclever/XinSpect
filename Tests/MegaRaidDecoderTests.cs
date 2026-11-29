using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// A23 RAID OOB 的契約：MFI 訊框標頭解碼（跨 FreeBSD/Linux 一致欄位）、狀態碼、
/// Redfish 包封結構解碼，與 OOB 三態分離（無 RAID → NotApplicable／有 → NotSupported）。
/// 解碼器只吃位元組緩衝與 JSON 字串——不碰 SMBus。
/// </summary>
public class MegaRaidDecoderTests
{
    [Fact]
    public void MFI訊框_欄位依標準偏移解碼而不讀入保留區()
    {
        // MFI fixed header: flags@0x10 and data_len@0x14; decoy values in cdb/context.
        var frame = new byte[0x18];
        frame[0] = 0x05; frame[1] = 0x20;
        frame[6] = 0xFF; frame[7] = 0xFE;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(0x10), 0x1234);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(0x14), 0x100);

        var f = MegaRaidDecoder.DecodeMfiFrame(frame);
        Assert.NotNull(f);
        Assert.Equal(0x05, f!.Command);
        Assert.Equal("DCMD", f.CommandName);
        Assert.Equal(0x20, f.SenseLength);
        Assert.Equal((ushort)0x1234, f.Flags);
        Assert.Equal("OK", f.CommandStatusName);
        Assert.Equal(256u, f.DataTransferLength);
    }

    [Fact]
    public void MFI訊框_過短拒解_狀態非OK如實帶碼_未知命令如實標()
    {
        Assert.Null(MegaRaidDecoder.DecodeMfiFrame(new byte[0x17]));

        var frame = new byte[0x18]; frame[0] = 0x99; frame[2] = 0x42;
        var f = MegaRaidDecoder.DecodeMfiFrame(frame);
        Assert.NotNull(f);
        Assert.Contains("0x99", f!.CommandName);
        Assert.Contains("0x42", f.CommandStatusName);
    }

    [Fact]
    public void MFI命令與狀態名_收錄子集查得到_未收錄如實標()
    {
        Assert.Equal("PD_SCSI_IO", MegaRaidDecoder.CommandName(0x04));
        Assert.Equal("OK", MegaRaidDecoder.CommandStatusName(0x00));
        Assert.Contains("未收錄", MegaRaidDecoder.CommandName(0xFE));
        Assert.Contains("未收錄", MegaRaidDecoder.CommandStatusName(0xFE));
    }

    [Fact]
    public void Redfish包封_集合成員數與錯誤訊息與非JSON()
    {
        var collection = RedfishSchemaDecoder.DecodeEnvelope("""
            { "@odata.id": "/redfish/v1/Chassis", "@odata.type": "#ChassisCollection",
              "Members": [ { "@odata.id": "/redfish/v1/Chassis/1" } ], "Members@odata.count": 1 }
            """);
        Assert.NotNull(collection);
        Assert.Equal("/redfish/v1/Chassis", collection!.OdataId);
        Assert.Equal(1, collection.MemberCount);

        var error = RedfishSchemaDecoder.DecodeEnvelope("""
            { "error": { "code": "Base.1.0.GeneralError", "message": "一般錯誤" } }
            """);
        Assert.NotNull(error);
        Assert.Contains("一般錯誤", error.ErrorBrief);

        Assert.Null(RedfishSchemaDecoder.DecodeEnvelope("不是 JSON"));
    }
}
