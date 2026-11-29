using Xunit;

namespace XinSpect.Tests;

public sealed class AppStartupRoutingTests
{
    [Fact]
    public void DeepAccessBroker優先於泛用CLI路由()
    {
        Assert.Equal(AppStartupRoute.DeepAccessBroker,
            App.ClassifyStartupArguments(["--enable-deep-access"]));
        Assert.Equal(AppStartupRoute.DeepAccessBroker,
            App.ClassifyStartupArguments(["--json", "--enable-deep-access"]));
    }

    [Fact]
    public void 一般雙破折號參數走CLI而無參數走桌面()
    {
        Assert.Equal(AppStartupRoute.Cli, App.ClassifyStartupArguments(["--json"]));
        Assert.Equal(AppStartupRoute.Interactive, App.ClassifyStartupArguments([]));
        Assert.Equal(AppStartupRoute.Interactive, App.ClassifyStartupArguments(null));
    }
}
