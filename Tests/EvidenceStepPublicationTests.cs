using System.IO;
using Xunit;

namespace XinSpect.Tests;

public sealed class EvidenceStepPublicationTests
{
    private static void Publish(EvidenceLabService lab, string value)
        => typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.DriverInspectionFacts))!
            .SetValue(lab, new[] { new HardwareFact("test.publication", "test", "test", value, "",
                "injected provider", FactTrustLevel.Reported, false, DateTimeOffset.UtcNow) });

    [Fact]
    public void 成功前不發布部分事實而完成後整批通知()
    {
        var lab = new EvidenceLabService();
        int notifications = 0;
        lab.PropertyChanged += (_, _) => notifications++;
        EvidenceCollection.Measure(lab, "LoadDriverInspection", () =>
        {
            Publish(lab, "new");
            Assert.Empty(ReadOutsideScope(lab));
            Assert.Equal(0, notifications);
        }, budgetOverride: 0);
        Assert.Equal("new", Assert.Single(lab.DriverInspectionFacts).Value);
        Assert.True(notifications > 0);
    }

    private static IReadOnlyList<HardwareFact> ReadOutsideScope(EvidenceLabService lab)
    {
        using (ExecutionContext.SuppressFlow())
            return Task.Run(() => lab.DriverInspectionFacts).GetAwaiter().GetResult();
    }

    [Fact]
    public void 逾時先清舊值且晚到來源不能覆蓋新一輪()
    {
        var lab = new EvidenceLabService();
        Publish(lab, "old");
        using var release = new ManualResetEventSlim();
        using var finished = new ManualResetEventSlim();
        EvidenceCollection.Measure(lab, "LoadDriverInspection", () =>
        {
            release.Wait();
            try { Publish(lab, "late"); } finally { finished.Set(); }
        }, budgetOverride: 30);
        Assert.Empty(lab.DriverInspectionFacts);
        EvidenceCollection.Measure(lab, "LoadDriverInspection", () => Publish(lab, "fresh"), budgetOverride: 0);
        release.Set();
        Assert.True(finished.Wait(5000));
        Assert.Equal("fresh", Assert.Single(lab.DriverInspectionFacts).Value);
    }

    [Fact]
    public void 來源拋錯不得發布半成品且取消後不發布()
    {
        var lab = new EvidenceLabService();
        EvidenceCollection.Measure(lab, "LoadDriverInspection", () =>
        {
            Publish(lab, "partial"); throw new IOException("failed provider");
        }, budgetOverride: 0);
        Assert.Empty(lab.DriverInspectionFacts);
        using var cts = new CancellationTokenSource();
        EvidenceCollection.Measure(lab, "LoadDriverInspection", () =>
        {
            Publish(lab, "cancelled"); cts.Cancel();
        }, budgetOverride: 0, cancellationToken: cts.Token);
        Assert.Empty(lab.DriverInspectionFacts);
    }

    [Fact]
    public void 新輪或其他發布者撤銷舊步驟發布權()
    {
        var lab = new EvidenceLabService();
        var lease = lab.BeginMeasuredStep("LoadDriverInspection", 0, default);
        lab.RunMeasuredStep(lease, () => Publish(lab, "outdated"));
        lab.BeginMeasuredCollectionRound();
        Assert.False(lab.CommitMeasuredStep(lease));
        lease = lab.BeginMeasuredStep("LoadDriverInspection", 0, default);
        lab.RunMeasuredStep(lease, () => Publish(lab, "outdated"));
        Publish(lab, "direct current");
        Assert.False(lab.CommitMeasuredStep(lease));
        Assert.Equal("direct current", Assert.Single(lab.DriverInspectionFacts).Value);
    }
}
