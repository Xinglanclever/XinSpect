using Xunit;

namespace XinSpect.Tests;

public sealed class ReportIdentityMaskTests
{
    [Fact]
    public void 空識別碼在遮蔽模式仍顯示為不存在()
    {
        Assert.Equal("—", ReportService.Id(null, mask: true));
        Assert.Equal("—", ReportService.Id("  ", mask: true));
        Assert.Equal("（已遮蔽）", ReportService.Id("serial", mask: true));
    }
}
